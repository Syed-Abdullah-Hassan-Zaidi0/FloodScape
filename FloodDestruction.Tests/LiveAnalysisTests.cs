using ClassLibraryModel;
using FloodDestruction.Services.Analysis;
using FloodDestruction.Services.Geo;
using FloodDestruction.Services.Imagery;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit.Abstractions;

namespace FloodDestruction.Tests;

/// <summary>Runs against the real satellite service. Enable with the environment variable FLOOD_LIVE_TESTS=1.</summary>
public class LiveAnalysisTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("larkana", "VV", -14.0)]
    [InlineData("larkana", "VH", -21.0)]
    public async Task The_2022_flood_is_detected(string district, string polarization, double waterThreshold)
    {
        if (Environment.GetEnvironmentVariable("FLOOD_LIVE_TESTS") != "1") return;
        var environment = new TestEnvironment();
        var folder = Environment.GetEnvironmentVariable("FLOOD_LIVE_OUTPUT") ?? Path.Combine(Path.GetTempPath(), "flood-live");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection([new("Storage:Path", folder)]).Build();
        var http = new HttpClient { BaseAddress = new Uri("https://planetarycomputer.microsoft.com/api/"), Timeout = TimeSpan.FromSeconds(100) };
        var processor = new AnalysisProcessor(new PlanetaryComputerSource(http, NullLogger<PlanetaryComputerSource>.Instance),
            new DistrictCatalog(environment), new PopulationGrid(environment), new AnalysisStorage(environment, configuration),
            Options.Create(new AnalysisOptions()));
        var id = Guid.NewGuid();

        var outcome = await processor.RunAsync(id, new AnalysisParameters
        {
            DistrictCode = district, Polarization = polarization, WaterThresholdDb = waterThreshold,
            PreStart = new(2022, 5, 1), PreEnd = new(2022, 5, 31), PostStart = new(2022, 8, 25), PostEnd = new(2022, 9, 12),
        }, (progress, message) => { output.WriteLine($"{DateTime.Now:HH:mm:ss} {progress}% {message}"); return Task.CompletedTask; }, default);

        output.WriteLine($"{id:N} {outcome.Summary}");
        foreach (var item in outcome.Exposure) output.WriteLine(item.ToString());
        foreach (var scene in outcome.Scenes) output.WriteLine(scene.ToString());
        Assert.InRange(outcome.Summary.CoveragePercent, 95, 100);
        Assert.InRange(outcome.Summary.FloodAreaHa, 10_000, outcome.Summary.DistrictAreaHa);
    }
}
