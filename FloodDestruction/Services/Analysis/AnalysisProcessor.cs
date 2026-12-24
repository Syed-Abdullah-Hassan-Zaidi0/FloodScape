using ClassLibraryModel;
using FloodDestruction.Services.Geo;
using FloodDestruction.Services.Imagery;
using Microsoft.Extensions.Options;

namespace FloodDestruction.Services.Analysis;

public sealed record AnalysisOutcome(AnalysisSummary Summary, IReadOnlyList<SceneRecord> Scenes, IReadOnlyList<ExposureRecord> Exposure);

/// <summary>Runs a complete flood analysis: images, detection, exposure and map layers.</summary>
public sealed class AnalysisProcessor(
    ISatelliteImagerySource source, DistrictCatalog districts, PopulationGrid population, AnalysisStorage storage,
    IOptions<AnalysisOptions> options)
{
    /// <summary>Raise when the calculation changes, so that stored results are not reused.</summary>
    private const int AlgorithmVersion = 1;
    private const float Cropland = 40, BuiltUp = 50;
    private const string LandCoverDataset = "ESA WorldCover 10 m v200 (CC BY 4.0)";

    public string EngineVersion => $"{AlgorithmVersion}/{options.Value.PixelSizeMetres}/{options.Value.MaxPassesPerPeriod}/{source.Name}";

    public async Task<AnalysisOutcome> RunAsync(Guid id, AnalysisParameters p, Func<int, string, Task> report, CancellationToken ct)
    {
        var district = districts.Find(p.DistrictCode) ?? throw new ImageryException("Unknown district.");
        var bounds = district.Boundary.Bounds;

        await report(5, "Searching for Sentinel-1 images");
        var search = await Task.WhenAll(source.SearchAsync(bounds, p.PreStart, p.PreEnd, ct), source.SearchAsync(bounds, p.PostStart, p.PostEnd, ct));
        if (search[0].Count == 0) throw new ImageryException("No Sentinel-1 image is available for the pre-flood period. Choose a longer or different period.");
        if (search[1].Count == 0) throw new ImageryException("No Sentinel-1 image is available for the post-flood period. Choose a longer or different period.");
        var orbits = SceneSelector.Select(search[0], search[1], p.Polarization, district.Boundary, options.Value.MaxPassesPerPeriod);
        if (orbits.Count == 0)
            throw new ImageryException("The two periods have no images from the same satellite track, so they cannot be compared. Use periods of at least 12 days.");

        var grid = new GridSpec(bounds, options.Value.PixelSizeMetres);
        var mask = district.Boundary.Rasterise(grid);

        await report(10, "Loading reference data");
        string Key(string name) => $"{district.Code}_{name}_{grid.Width}x{grid.Height}";
        var waterTask = storage.CachedAsync(Key("water"), grid.Count, () => source.ReadWaterSeasonalityAsync(grid, ct), ct);
        var elevationTask = storage.CachedAsync(Key("elevation"), grid.Count, () => source.ReadElevationAsync(grid, ct), ct);
        var landCoverTask = storage.CachedAsync(Key("landcover"), grid.Count, () => source.ReadLandCoverAsync(grid, ct), ct);
        await Task.WhenAll(waterTask, elevationTask, landCoverTask);
        var (water, elevation, landCover) = (await waterTask, await elevationTask, await landCoverTask);

        var pre = Empty(grid);
        var post = Empty(grid);
        for (var i = 0; i < orbits.Count; i++)
        {
            var orbit = orbits[i];
            await report(20 + 60 * i / orbits.Count, $"Reading radar images of satellite track {orbit.RelativeOrbit} ({i + 1} of {orbits.Count})");
            var before = await CompositeAsync(orbit.Pre, p.Polarization, grid, ct);
            await report(20 + 60 * (2 * i + 1) / (2 * orbits.Count), $"Reading radar images of satellite track {orbit.RelativeOrbit} ({i + 1} of {orbits.Count})");
            var after = await CompositeAsync(orbit.Post, p.Polarization, grid, ct);
            for (var k = 0; k < grid.Count; k++)
                if (float.IsNaN(pre[k]) && !float.IsNaN(before[k]) && !float.IsNaN(after[k])) (pre[k], post[k]) = (before[k], after[k]);
        }

        await report(82, "Detecting flooded land");
        var classes = FloodDetector.Classify(pre, post, mask, water, FloodDetector.Slope(elevation, grid), p, grid);
        if (!Array.Exists(classes, c => c is PixelClass.Dry or PixelClass.Flooded))
            throw new ImageryException("The images found do not cover this district in both periods. Choose longer periods.");

        await report(88, "Calculating exposure");
        var districtArea = grid.AreaHectares(i => mask[i]);
        var noDataArea = grid.AreaHectares(i => classes[i] == PixelClass.NoData);
        var summary = new AnalysisSummary
        {
            DistrictAreaHa = districtArea,
            FloodAreaHa = grid.AreaHectares(i => classes[i] == PixelClass.Flooded),
            PermanentWaterHa = grid.AreaHectares(i => classes[i] == PixelClass.PermanentWater),
            CoveragePercent = 100 * (1 - noDataArea / districtArea),
            PixelSizeMetres = grid.PixelSizeMetres,
            West = bounds.West, South = bounds.South, East = bounds.East, North = bounds.North,
        };
        bool Flooded(int i) => classes[i] == PixelClass.Flooded;
        ExposureRecord LandCover(string category, float code) => new(category,
            grid.AreaHectares(i => Flooded(i) && landCover[i] == code), grid.AreaHectares(i => mask[i] && landCover[i] == code),
            "ha", LandCoverDataset, "2021");
        ExposureRecord[] exposure =
        [
            new(ExposureCategory.Population, population.PeopleIn(grid, Flooded), population.PeopleIn(grid, i => mask[i]),
                "people", PopulationGrid.Dataset, PopulationGrid.DatasetDate),
            LandCover(ExposureCategory.Cropland, Cropland),
            LandCover(ExposureCategory.BuiltUp, BuiltUp),
        ];

        await report(92, "Drawing map layers");
        RenderLayers(id, p, grid, mask, pre, post, classes, landCover, elevation);

        var scenes = orbits.SelectMany(o => o.Pre.Select(s => s.ToRecord(ScenePeriod.Pre)).Concat(o.Post.Select(s => s.ToRecord(ScenePeriod.Post))));
        return new AnalysisOutcome(summary, [.. scenes], exposure);
    }

    private async Task<float[]> CompositeAsync(IReadOnlyList<SatelliteScene> scenes, string polarization, GridSpec grid, CancellationToken ct)
    {
        var images = await Task.WhenAll(scenes.Select(s => source.ReadBackscatterAsync(s, polarization, grid, ct)));
        return Array.ConvertAll(FloodDetector.MedianFilter(FloodDetector.Mean(images), grid.Width, grid.Height), FloodDetector.ToDecibel);
    }

    private void RenderLayers(Guid id, AnalysisParameters p, GridSpec grid, bool[] mask, float[] pre, float[] post,
        PixelClass[] classes, float[] landCover, float[] elevation)
    {
        storage.CreateFolder(id);
        var renderer = new LayerRenderer(grid);
        var range = LayerRenderer.DisplayRange(p.Polarization);
        var heights = elevation.Where((v, i) => mask[i] && !float.IsNaN(v)).Order().ToArray();
        float low = heights.Length == 0 ? 0 : heights[heights.Length / 50], high = heights.Length == 0 ? 1 : heights[^(heights.Length / 50 + 1)];

        void Layer(string name, Func<int, uint> colour) => renderer.Write(storage.LayerPath(id, name), i => mask[i] ? colour(i) : 0);
        uint If(bool condition, uint colour) => condition ? colour : 0;

        Layer(MapLayer.Pre, i => LayerRenderer.Gray(pre[i], range));
        Layer(MapLayer.Post, i => LayerRenderer.Gray(post[i], range));
        Layer(MapLayer.Change, i => LayerRenderer.Change(post[i] - pre[i]));
        Layer(MapLayer.Elevation, i => LayerRenderer.Elevation(elevation[i], low, high));
        Layer(MapLayer.Flood, i => If(classes[i] == PixelClass.Flooded, LayerRenderer.FloodColour));
        Layer(MapLayer.Water, i => If(classes[i] == PixelClass.PermanentWater, LayerRenderer.WaterColour));
        Layer(MapLayer.FloodedCropland, i => If(classes[i] == PixelClass.Flooded && landCover[i] == Cropland, LayerRenderer.CropColour));
        Layer(MapLayer.FloodedBuiltUp, i => If(classes[i] == PixelClass.Flooded && landCover[i] == BuiltUp, LayerRenderer.BuiltUpColour));

        renderer.WriteReportMap(storage.LayerPath(id, MapLayer.ReportPre), mask, i => LayerRenderer.Gray(pre[i], range));
        renderer.WriteReportMap(storage.LayerPath(id, MapLayer.ReportPost), mask, i => LayerRenderer.Gray(post[i], range));
        renderer.WriteReportMap(storage.LayerPath(id, MapLayer.ReportFlood), mask, i => classes[i] switch
        {
            PixelClass.Flooded => LayerRenderer.FloodColour,
            PixelClass.PermanentWater => LayerRenderer.WaterColour,
            PixelClass.NoData => 0xC9A0A0FF,
            _ => 0xE4E3DEFF,
        });
    }

    private static float[] Empty(GridSpec grid)
    {
        var values = new float[grid.Count];
        Array.Fill(values, float.NaN);
        return values;
    }
}

/// <summary>Names of the rendered layers.</summary>
public static class MapLayer
{
    public const string Pre = "pre", Post = "post", Change = "change", Elevation = "elevation", Flood = "flood", Water = "water",
        FloodedCropland = "flood-cropland", FloodedBuiltUp = "flood-builtup",
        ReportPre = "report-pre", ReportPost = "report-post", ReportFlood = "report-flood";

    public static readonly IReadOnlySet<string> Public =
        new HashSet<string> { Pre, Post, Change, Elevation, Flood, Water, FloodedCropland, FloodedBuiltUp };
}
