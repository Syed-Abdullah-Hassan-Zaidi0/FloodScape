using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ClassLibraryModel;
using Microsoft.Data.SqlClient;

namespace ClassLibraryDAL;

public sealed class AnalysisRepository(Database database)
{
    public Task SaveDistrictAsync(string code, string name, double areaHa, string source, CancellationToken ct = default) =>
        database.ExecuteAsync("""
            UPDATE dbo.Districts SET Name=@name, AreaHa=@area, BoundarySource=@source WHERE Code=@code;
            IF @@ROWCOUNT = 0 INSERT dbo.Districts(Code, Name, AreaHa, BoundarySource) VALUES(@code, @name, @area, @source);
            """, ct, ("@code", code), ("@name", name), ("@area", areaHa), ("@source", source));

    /// <summary>Returns an identical analysis that is finished or in progress, or creates a new one.</summary>
    /// <param name="p">What to analyse.</param>
    /// <param name="engineVersion">Identifies the algorithm and its settings, so that outdated results are not reused.</param>
    /// <param name="ct">Cancels the operation.</param>
    public async Task<(Guid Id, bool Created)> GetOrCreateAsync(AnalysisParameters p, string engineVersion, CancellationToken ct = default)
    {
        var id = Guid.NewGuid();
        await using var connection = await database.OpenAsync(ct);
        await using var command = Database.Command(connection, null, """
            SET XACT_ABORT ON;
            BEGIN TRAN;
            DECLARE @existing UNIQUEIDENTIFIER = (SELECT TOP 1 Id FROM dbo.Analyses WITH (UPDLOCK, HOLDLOCK)
                WHERE ParametersHash=@hash AND Status IN ('Queued','Running','Completed') ORDER BY RequestedUtc DESC);
            IF @existing IS NULL
                INSERT dbo.Analyses(Id, ParametersHash, DistrictCode, PreStart, PreEnd, PostStart, PostEnd, Polarization,
                    ChangeThresholdDb, WaterThresholdDb, MaxSlopeDegrees, MinClusterPixels, Status, StageMessage)
                VALUES(@id, @hash, @district, @preStart, @preEnd, @postStart, @postEnd, @pol, @change, @water, @slope, @cluster,
                    'Queued', N'Waiting to start');
            COMMIT;
            SELECT ISNULL(@existing, @id);
            """,
            ("@id", id), ("@hash", Hash(p, engineVersion)), ("@district", p.DistrictCode),
            ("@preStart", p.PreStart), ("@preEnd", p.PreEnd), ("@postStart", p.PostStart), ("@postEnd", p.PostEnd),
            ("@pol", p.Polarization), ("@change", p.ChangeThresholdDb), ("@water", p.WaterThresholdDb),
            ("@slope", p.MaxSlopeDegrees), ("@cluster", p.MinClusterPixels));
        var result = (Guid)(await command.ExecuteScalarAsync(ct))!;
        return (result, result == id);
    }

    public Task ReportProgressAsync(Guid id, int progress, string message, CancellationToken ct = default) =>
        database.ExecuteAsync("UPDATE dbo.Analyses SET Status='Running', Progress=@progress, StageMessage=@message WHERE Id=@id", ct,
            ("@id", id), ("@progress", progress), ("@message", message));

    public Task FailAsync(Guid id, string error, CancellationToken ct = default) =>
        database.ExecuteAsync("""
            UPDATE dbo.Analyses SET Status='Failed', StageMessage=NULL, ErrorMessage=@error, CompletedUtc=SYSUTCDATETIME() WHERE Id=@id
            """, ct, ("@id", id), ("@error", error.Length > 1000 ? error[..1000] : error));

    /// <summary>The queue lives in memory, so work left over from a previous run can never finish.</summary>
    public Task<int> FailInterruptedAsync(CancellationToken ct = default) =>
        database.ExecuteAsync("""
            UPDATE dbo.Analyses SET Status='Failed', StageMessage=NULL, CompletedUtc=SYSUTCDATETIME(),
                ErrorMessage=N'The application stopped before this analysis finished. Please run it again.'
            WHERE Status IN ('Queued','Running')
            """, ct);

    public async Task CompleteAsync(Guid id, AnalysisSummary s, IEnumerable<SceneRecord> scenes,
        IEnumerable<ExposureRecord> exposure, CancellationToken ct = default)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);

        async Task Run(string sql, params (string, object?)[] parameters)
        {
            await using var command = Database.Command(connection, transaction, sql, parameters);
            await command.ExecuteNonQueryAsync(ct);
        }

        foreach (var scene in scenes)
            await Run("""
                INSERT dbo.AnalysisScenes(AnalysisId, Period, ItemId, Platform, AcquiredUtc, OrbitState, RelativeOrbit, Polarizations, InstrumentMode)
                VALUES(@id, @period, @item, @platform, @acquired, @orbit, @relative, @pol, @mode)
                """, ("@id", id), ("@period", scene.Period.ToString()), ("@item", scene.ItemId), ("@platform", scene.Platform),
                ("@acquired", scene.AcquiredUtc), ("@orbit", scene.OrbitState), ("@relative", scene.RelativeOrbit),
                ("@pol", scene.Polarizations), ("@mode", scene.InstrumentMode));

        foreach (var item in exposure)
            await Run("""
                INSERT dbo.ExposureResults(AnalysisId, Category, ExposedValue, TotalValue, Unit, Dataset, DatasetDate)
                VALUES(@id, @category, @exposed, @total, @unit, @dataset, @date)
                """, ("@id", id), ("@category", item.Category), ("@exposed", item.ExposedValue), ("@total", item.TotalValue),
                ("@unit", item.Unit), ("@dataset", item.Dataset), ("@date", item.DatasetDate));

        await Run("""
            UPDATE dbo.Analyses SET Status='Completed', Progress=100, StageMessage=NULL, CompletedUtc=SYSUTCDATETIME(),
                DistrictAreaHa=@district, FloodAreaHa=@flood, PermanentWaterHa=@water, CoveragePercent=@coverage,
                PixelSizeMetres=@pixel, West=@west, South=@south, East=@east, North=@north WHERE Id=@id
            """, ("@id", id), ("@district", s.DistrictAreaHa), ("@flood", s.FloodAreaHa), ("@water", s.PermanentWaterHa),
            ("@coverage", s.CoveragePercent), ("@pixel", s.PixelSizeMetres),
            ("@west", s.West), ("@south", s.South), ("@east", s.East), ("@north", s.North));

        await transaction.CommitAsync(ct);
    }

    public async Task<AnalysisRecord?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var analysis = (await database.QueryAsync("SELECT * FROM dbo.Analyses WHERE Id=@id", MapAnalysis, ct, ("@id", id))).FirstOrDefault();
        return analysis is null ? null : (await WithExposureAsync([analysis], ct))[0] with
        {
            Scenes = await database.QueryAsync("SELECT * FROM dbo.AnalysisScenes WHERE AnalysisId=@id ORDER BY AcquiredUtc, ItemId",
                r => new SceneRecord(Enum.Parse<ScenePeriod>((string)r["Period"]), (string)r["ItemId"], (string)r["Platform"],
                    Utc(r["AcquiredUtc"]), (string)r["OrbitState"], (int)r["RelativeOrbit"], (string)r["Polarizations"],
                    (string)r["InstrumentMode"]), ct, ("@id", id))
        };
    }

    /// <summary>Most recent analyses first, without their scenes.</summary>
    public async Task<IReadOnlyList<AnalysisRecord>> ListAsync(string? districtCode = null, bool completedOnly = false,
        int take = 50, CancellationToken ct = default)
    {
        var rows = await database.QueryAsync("""
            SELECT TOP (@take) * FROM dbo.Analyses
            WHERE (@district IS NULL OR DistrictCode=@district) AND (@completed=0 OR Status='Completed')
            ORDER BY RequestedUtc DESC
            """, MapAnalysis, ct, ("@take", take), ("@district", districtCode), ("@completed", completedOnly));
        return await WithExposureAsync(rows, ct);
    }

    public Task<int> DeleteAsync(Guid id, CancellationToken ct = default) =>
        database.ExecuteAsync("DELETE dbo.Analyses WHERE Id=@id AND Status IN ('Completed','Failed')", ct, ("@id", id));

    public Task SaveReportAsync(Guid analysisId, string fileName, int sizeBytes, CancellationToken ct = default) =>
        database.ExecuteAsync("INSERT dbo.Reports(AnalysisId, FileName, SizeBytes) VALUES(@id, @name, @size)", ct,
            ("@id", analysisId), ("@name", fileName), ("@size", sizeBytes));

    public async Task<IReadOnlyList<ReportRecord>> ListReportsAsync(int take = 50, CancellationToken ct = default) =>
        await database.QueryAsync("SELECT TOP (@take) * FROM dbo.Reports ORDER BY CreatedUtc DESC",
            r => new ReportRecord((int)r["Id"], (Guid)r["AnalysisId"], (string)r["FileName"], (int)r["SizeBytes"], Utc(r["CreatedUtc"])),
            ct, ("@take", take));

    private async Task<List<AnalysisRecord>> WithExposureAsync(List<AnalysisRecord> analyses, CancellationToken ct)
    {
        if (analyses.Count == 0) return analyses;
        var ids = string.Join(',', analyses.Select(a => a.Id));
        var rows = await database.QueryAsync("""
            SELECT e.* FROM dbo.ExposureResults e JOIN STRING_SPLIT(@ids, ',') s ON e.AnalysisId = CAST(s.value AS UNIQUEIDENTIFIER) ORDER BY e.Id
            """, r => (Id: (Guid)r["AnalysisId"], Item: new ExposureRecord((string)r["Category"], (double)r["ExposedValue"],
                (double)r["TotalValue"], (string)r["Unit"], (string)r["Dataset"], (string)r["DatasetDate"])), ct, ("@ids", ids));
        var byId = rows.ToLookup(r => r.Id, r => r.Item);
        return analyses.ConvertAll(a => a with { Exposure = byId[a.Id].ToList() });
    }

    private static AnalysisRecord MapAnalysis(SqlDataReader r) => new()
    {
        Id = (Guid)r["Id"],
        Parameters = new AnalysisParameters
        {
            DistrictCode = (string)r["DistrictCode"],
            PreStart = DateOnly.FromDateTime((DateTime)r["PreStart"]),
            PreEnd = DateOnly.FromDateTime((DateTime)r["PreEnd"]),
            PostStart = DateOnly.FromDateTime((DateTime)r["PostStart"]),
            PostEnd = DateOnly.FromDateTime((DateTime)r["PostEnd"]),
            Polarization = (string)r["Polarization"],
            ChangeThresholdDb = (double)r["ChangeThresholdDb"],
            WaterThresholdDb = (double)r["WaterThresholdDb"],
            MaxSlopeDegrees = (double)r["MaxSlopeDegrees"],
            MinClusterPixels = (int)r["MinClusterPixels"],
        },
        Status = Enum.Parse<AnalysisStatus>((string)r["Status"]),
        Progress = (int)r["Progress"],
        StageMessage = r["StageMessage"] as string,
        ErrorMessage = r["ErrorMessage"] as string,
        RequestedUtc = Utc(r["RequestedUtc"]),
        CompletedUtc = r["CompletedUtc"] is DateTime completed ? Utc(completed) : null,
        Summary = r["FloodAreaHa"] is DBNull ? null : new AnalysisSummary
        {
            DistrictAreaHa = (double)r["DistrictAreaHa"],
            FloodAreaHa = (double)r["FloodAreaHa"],
            PermanentWaterHa = (double)r["PermanentWaterHa"],
            CoveragePercent = (double)r["CoveragePercent"],
            PixelSizeMetres = (double)r["PixelSizeMetres"],
            West = (double)r["West"], South = (double)r["South"], East = (double)r["East"], North = (double)r["North"],
        },
    };

    private static DateTime Utc(object value) => DateTime.SpecifyKind((DateTime)value, DateTimeKind.Utc);

    private static string Hash(AnalysisParameters p, string engineVersion)
    {
        var text = string.Create(CultureInfo.InvariantCulture,
            $"{engineVersion}|{p.DistrictCode}|{p.PreStart:O}|{p.PreEnd:O}|{p.PostStart:O}|{p.PostEnd:O}|{p.Polarization}|{p.ChangeThresholdDb}|{p.WaterThresholdDb}|{p.MaxSlopeDegrees}|{p.MinClusterPixels}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
