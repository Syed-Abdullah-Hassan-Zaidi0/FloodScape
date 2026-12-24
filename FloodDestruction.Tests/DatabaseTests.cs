using ClassLibraryDAL;
using ClassLibraryModel;
using FloodDestruction.Services.Analysis;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FloodDestruction.Tests;

/// <summary>Creates a separate database on the local SQL Server Express and drops it afterwards.</summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    private const string Server = @"Server=.\SQLEXPRESS;Integrated Security=True;TrustServerCertificate=True;Database=";
    private readonly string _name = "FloodDestruction_Unit_" + Guid.NewGuid().ToString("N");
    public Database Database { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await ExecuteAsync("master", $"CREATE DATABASE [{_name}]");
        // A table of the previous version, whose articles must be taken over.
        await ExecuteAsync(_name, """
            CREATE TABLE Sukkur(pid INT PRIMARY KEY IDENTITY(1,1), heading VARCHAR(200), info VARCHAR(1000), imageURL4 VARCHAR(100));
            INSERT Sukkur(heading, info, imageURL4) VALUES('Old article', 'Old text', NULL);
            """);
        Database = new Database(Server + _name);
        await Database.InitialiseAsync();
        await Database.InitialiseAsync(); // a second start must change nothing
        foreach (var d in Create.Districts.All) await new AnalysisRepository(Database).SaveDistrictAsync(d.Code, d.Name, d.AreaHectares, d.BoundarySource);
    }

    public Task DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        return ExecuteAsync("master", $"ALTER DATABASE [{_name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_name}]");
    }

    private static async Task ExecuteAsync(string database, string sql)
    {
        await using var connection = new SqlConnection(Server + database);
        await connection.OpenAsync();
        await new SqlCommand(sql, connection).ExecuteNonQueryAsync();
    }
}

public class DatabaseTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private readonly AnalysisRepository _analyses = new(fixture.Database);
    private readonly SiteRepository _site = new(fixture.Database);

    [Fact]
    public async Task Old_articles_are_copied_once()
    {
        var item = Assert.Single(await _site.ListContentAsync(ContentSection.Sukkur), i => i.Heading == "Old article");
        Assert.Equal("Old text", item.Info);
    }

    [Fact]
    public async Task Identical_requests_share_one_analysis_until_it_fails()
    {
        var p = Create.Parameters() with { MaxSlopeDegrees = 6 };
        var requests = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => _analyses.GetOrCreateAsync(p, "1")));
        var id = Assert.Single(requests.Select(r => r.Id).Distinct());
        Assert.Single(requests, r => r.Created);
        await _analyses.FailAsync(id, "No images");
        Assert.Equal((AnalysisStatus.Failed, "No images"), ((await _analyses.GetAsync(id))!.Status, (await _analyses.GetAsync(id))!.ErrorMessage));
        Assert.True((await _analyses.GetOrCreateAsync(p, "1")).Created);
        Assert.True((await _analyses.GetOrCreateAsync(p, "2")).Created);
    }

    [Fact]
    public async Task The_queue_processes_stores_and_reports_failures()
    {
        using var folder = new TemporaryFolder();
        var storage = Create.Storage(folder.Path);
        async Task<AnalysisRecord> RunAsync(SyntheticSource source, AnalysisParameters p)
        {
            using var queue = new AnalysisQueue(_analyses, Create.Processor(source, storage), storage, Create.Districts,
                Options.Create(new AnalysisOptions()), NullLogger<AnalysisQueue>.Instance);
            await queue.StartAsync(default);
            var (id, error) = await queue.SubmitAsync(p);
            Assert.Null(error);
            AnalysisRecord record;
            var deadline = DateTime.UtcNow.AddSeconds(40);
            do { await Task.Delay(100); record = (await _analyses.GetAsync(id!.Value))!; }
            while (record.Status is AnalysisStatus.Queued or AnalysisStatus.Running && DateTime.UtcNow < deadline);
            await queue.StopAsync(default);
            return record;
        }

        var done = await RunAsync(new SyntheticSource(68.2), Create.Parameters("shikarpur"));
        Assert.Equal(AnalysisStatus.Completed, done.Status);
        Assert.Equal(3, done.Exposure.Count);
        Assert.Equal(2, done.Scenes.Count);
        Assert.Contains(await _analyses.ListAsync("shikarpur", completedOnly: true), a => a.Id == done.Id && a.Summary!.FloodAreaHa == done.Summary!.FloodAreaHa);
        await _analyses.SaveReportAsync(done.Id, "x.pdf", 10);
        Assert.Contains(await _analyses.ListReportsAsync(), r => r.AnalysisId == done.Id);
        Assert.Equal(1, await _analyses.DeleteAsync(done.Id));
        Assert.Null(await _analyses.GetAsync(done.Id));

        var failed = await RunAsync(new SyntheticSource(68.2) { Fails = true }, Create.Parameters("sukkur"));
        Assert.Equal((AnalysisStatus.Failed, "The satellite service is not available."), (failed.Status, failed.ErrorMessage));
    }

    [Fact]
    public void Invalid_requests_are_rejected()
    {
        using var folder = new TemporaryFolder();
        var storage = Create.Storage(folder.Path);
        using var queue = new AnalysisQueue(_analyses, Create.Processor(new SyntheticSource(0), storage), storage, Create.Districts,
            Options.Create(new AnalysisOptions()), NullLogger<AnalysisQueue>.Instance);
        var good = Create.Parameters();
        Assert.Null(queue.Validate(good));
        foreach (var bad in new[]
                 {
                     good with { DistrictCode = "karachi" }, good with { PreStart = new(2022, 6, 1) }, good with { PreStart = new(2013, 1, 1) },
                     good with { PostEnd = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2) }, good with { PreEnd = new(2022, 8, 26) },
                     good with { PreStart = new(2022, 1, 1) }, good with { Polarization = "HH" }, good with { ChangeThresholdDb = double.NaN },
                     good with { WaterThresholdDb = 0 }, good with { MaxSlopeDegrees = 90 }, good with { MinClusterPixels = 0 },
                 })
            Assert.NotNull(queue.Validate(bad));
    }

    [Fact]
    public async Task Only_the_first_administrator_can_be_created_and_text_is_stored_safely()
    {
        Assert.False(await _site.HasUsersAsync());
        Assert.True(await _site.CreateFirstAdministratorAsync("first", "hash"));
        Assert.False(await _site.CreateFirstAdministratorAsync("second", "hash"));
        Assert.Null(await _site.GetUserAsync("' OR 1=1 --"));
        await _site.AddMessageAsync("O'Neil", "a@example.com", "'); DROP TABLE Users; -- سیلاب");
        var message = Assert.Single(await _site.ListMessagesAsync());
        Assert.Equal("'); DROP TABLE Users; -- سیلاب", message.Message);
        await _site.DeleteMessageAsync(message.Id);
        Assert.Empty(await _site.ListMessagesAsync());
    }
}
