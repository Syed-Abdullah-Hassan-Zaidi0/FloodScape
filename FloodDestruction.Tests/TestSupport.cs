using System.Text.Json;
using ClassLibraryModel;
using FloodDestruction.Services.Analysis;
using FloodDestruction.Services.Geo;
using FloodDestruction.Services.Imagery;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace FloodDestruction.Tests;

/// <summary>Points the application code at the reference data copied to the output folder.</summary>
internal sealed class TestEnvironment : IHostEnvironment
{
    public string EnvironmentName { get; set; } = "Test";
    public string ApplicationName { get; set; } = "FloodDestruction";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}

/// <summary>Synthetic imagery with a known answer: everything west of a given longitude is flooded.</summary>
internal sealed class SyntheticSource(double floodedWestOf) : ISatelliteImagerySource
{
    public string Name => "Synthetic test data";
    public bool HasPostImages { get; init; } = true;
    public bool Fails { get; init; }
    public double PermanentWaterWestOf { get; init; } = double.MinValue;
    public double SteepWestOf { get; init; } = double.MinValue;

    public Task<IReadOnlyList<SatelliteScene>> SearchAsync(BoundingBox area, DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (Fails) throw new ImageryException("The satellite service is not available.");
        if (!HasPostImages && from.Year == 2022 && from.Month > 6) return Task.FromResult<IReadOnlyList<SatelliteScene>>([]);
        return Task.FromResult<IReadOnlyList<SatelliteScene>>([Scene("S1-" + from, from, 78)]);
    }

    public static SatelliteScene Scene(string id, DateOnly date, int orbit, double west = 60, double east = 75, string mode = "IW") =>
        new(id, "SENTINEL-1A", date.ToDateTime(new TimeOnly(1, 25), DateTimeKind.Utc), "descending", orbit, ["VV", "VH"], mode, Box(west, 20, east, 35));

    public static GeoPolygon Box(double west, double south, double east, double north) => GeoPolygon.FromGeoJson(JsonSerializer.SerializeToElement(new
    {
        type = "Polygon",
        coordinates = new[] { new[] { new[] { west, south }, [east, south], [east, north], [west, north], [west, south] } },
    }));

    public Task<float[]> ReadBackscatterAsync(SatelliteScene scene, string polarization, GridSpec grid, CancellationToken ct) =>
        Fill(grid, lon => scene.AcquiredUtc.Month > 6 && lon < floodedWestOf ? 0.01f : 0.1f); // -20 dB water, -10 dB land
    public Task<float[]> ReadWaterSeasonalityAsync(GridSpec grid, CancellationToken ct) => Fill(grid, lon => lon < PermanentWaterWestOf ? 12 : 0);
    public Task<float[]> ReadElevationAsync(GridSpec grid, CancellationToken ct) => Fill(grid, lon => lon < SteepWestOf ? (float)((lon - 60) * 50_000) : 50);
    public Task<float[]> ReadLandCoverAsync(GridSpec grid, CancellationToken ct) => Fill(grid, _ => 40);
    public string TileUrl(string itemId, string polarization) => "";

    private static Task<float[]> Fill(GridSpec grid, Func<double, float> value) =>
        Task.FromResult(Enumerable.Range(0, grid.Count).Select(i => value(grid.Longitude(i % grid.Width))).ToArray());
}

internal static class Create
{
    public static readonly TestEnvironment Environment = new();
    public static readonly DistrictCatalog Districts = new(Environment);

    public static AnalysisParameters Parameters(string district = "larkana") => new()
    {
        DistrictCode = district, PreStart = new(2022, 5, 1), PreEnd = new(2022, 5, 31), PostStart = new(2022, 8, 25), PostEnd = new(2022, 9, 12),
    };

    public static AnalysisStorage Storage(string folder) =>
        new(Environment, new ConfigurationBuilder().AddInMemoryCollection([new("Storage:Path", folder)]).Build());

    public static AnalysisProcessor Processor(ISatelliteImagerySource source, AnalysisStorage storage) =>
        new(source, Districts, new PopulationGrid(Environment), storage, Options.Create(new AnalysisOptions { PixelSizeMetres = 200 }));
}

/// <summary>A folder that is removed after the test.</summary>
internal sealed class TemporaryFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("flood-test-").FullName;
    public void Dispose() => Directory.Delete(Path, recursive: true);
}
