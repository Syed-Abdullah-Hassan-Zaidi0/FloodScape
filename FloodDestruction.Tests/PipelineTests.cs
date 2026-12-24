using System.Text;
using ClassLibraryModel;
using FloodDestruction.Services.Analysis;
using FloodDestruction.Services.Geo;
using FloodDestruction.Services.Imagery;
using FloodDestruction.Services.Reports;

namespace FloodDestruction.Tests;

/// <summary>Runs the whole analysis on synthetic images whose flooded area is known.</summary>
public class PipelineTests
{
    private const double Middle = 68.2;

    private static async Task<AnalysisOutcome> RunAsync(SyntheticSource source, Guid? id = null, AnalysisStorage? storage = null)
    {
        using var folder = new TemporaryFolder();
        return await Create.Processor(source, storage ?? Create.Storage(folder.Path))
            .RunAsync(id ?? Guid.NewGuid(), Create.Parameters(), (_, _) => Task.CompletedTask, default);
    }

    private static double DistrictAreaWestOf(double longitude)
    {
        var boundary = Create.Districts.Find("larkana")!.Boundary;
        var grid = new GridSpec(boundary.Bounds, 60);
        var inside = boundary.Rasterise(grid);
        return grid.AreaHectares(i => inside[i] && grid.Longitude(i % grid.Width) < longitude);
    }

    [Fact]
    public async Task Flooded_area_and_exposure_match_the_known_flood()
    {
        var (summary, scenes, exposure) = await RunAsync(new SyntheticSource(Middle));
        var expected = DistrictAreaWestOf(Middle);
        Assert.Equal(expected, summary.FloodAreaHa, expected * 0.01);
        Assert.Equal(100, summary.CoveragePercent, 0.01);
        Assert.Equal(2, scenes.Count);
        var cropland = exposure.Single(e => e.Category == ExposureCategory.Cropland);
        Assert.Equal(summary.FloodAreaHa, cropland.ExposedValue, 0.01); // the synthetic land is all cropland
        Assert.Equal(summary.DistrictAreaHa, cropland.TotalValue, 0.01);
        Assert.Equal(0, exposure.Single(e => e.Category == ExposureCategory.BuiltUp).ExposedValue);
        var people = exposure.Single(e => e.Category == ExposureCategory.Population);
        Assert.InRange(people.ExposedValue, 1, people.TotalValue - 1);
    }

    [Fact]
    public async Task No_change_gives_no_flood() => Assert.Equal(0, (await RunAsync(new SyntheticSource(0))).Summary.FloodAreaHa);

    [Fact]
    public async Task Permanent_water_and_steep_land_are_not_counted()
    {
        Assert.Equal(0, (await RunAsync(new SyntheticSource(Middle) { PermanentWaterWestOf = Middle })).Summary.FloodAreaHa);
        Assert.Equal(0, (await RunAsync(new SyntheticSource(Middle) { SteepWestOf = Middle })).Summary.FloodAreaHa);
    }

    [Fact]
    public async Task Missing_images_and_service_failures_give_a_clear_message()
    {
        var missing = await Assert.ThrowsAsync<ImageryException>(() => RunAsync(new SyntheticSource(Middle) { HasPostImages = false }));
        Assert.NotEmpty(missing.Message);
        await Assert.ThrowsAsync<ImageryException>(() => RunAsync(new SyntheticSource(Middle) { Fails = true }));
    }

    [Fact]
    public async Task Layers_and_the_pdf_report_are_created()
    {
        using var folder = new TemporaryFolder();
        var storage = Create.Storage(folder.Path);
        var (id, source) = (Guid.NewGuid(), new SyntheticSource(Middle));
        var outcome = await RunAsync(source, id, storage);
        Assert.All(MapLayer.Public, layer => Assert.True(File.Exists(storage.LayerPath(id, layer)), layer));

        var (name, content) = new ReportBuilder(Create.Districts, storage, source).Build(new AnalysisRecord
        {
            Id = id, Parameters = Create.Parameters(), Status = AnalysisStatus.Completed,
            Summary = outcome.Summary, Scenes = outcome.Scenes, Exposure = outcome.Exposure,
        });
        Assert.Equal("flood-report-larkana-20220825-20220912.pdf", name);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(content, 0, 4));
        Assert.True(content.Length > 20_000);
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(37, "100 or fewer")]
    [InlineData(254_450, "254,000")]
    public void Population_is_rounded(double people, string expected) =>
        Assert.Equal(expected, Text.Value(new ExposureRecord(ExposureCategory.Population, people, 1, "people", "", "")));
}
