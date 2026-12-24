namespace ClassLibraryModel;

public enum AnalysisStatus { Queued, Running, Completed, Failed }

/// <summary>Everything that determines the outcome of a flood analysis.</summary>
public sealed record AnalysisParameters
{
    public required string DistrictCode { get; init; }
    public required DateOnly PreStart { get; init; }
    public required DateOnly PreEnd { get; init; }
    public required DateOnly PostStart { get; init; }
    public required DateOnly PostEnd { get; init; }
    /// <summary>VV or VH.</summary>
    public string Polarization { get; init; } = "VV";
    /// <summary>Minimum fall in backscatter (dB) between the two periods.</summary>
    public double ChangeThresholdDb { get; init; } = 3;
    /// <summary>Backscatter (dB) below which a post-flood pixel can be open water.</summary>
    public double WaterThresholdDb { get; init; } = -14;
    public double MaxSlopeDegrees { get; init; } = 5;
    public int MinClusterPixels { get; init; } = 8;
}

public sealed record AnalysisRecord
{
    public Guid Id { get; init; }
    public required AnalysisParameters Parameters { get; init; }
    public AnalysisStatus Status { get; init; }
    public int Progress { get; init; }
    public string? StageMessage { get; init; }
    public string? ErrorMessage { get; init; }
    public DateTime RequestedUtc { get; init; }
    public DateTime? CompletedUtc { get; init; }
    public AnalysisSummary? Summary { get; init; }
    public IReadOnlyList<SceneRecord> Scenes { get; init; } = [];
    public IReadOnlyList<ExposureRecord> Exposure { get; init; } = [];
}

public sealed record AnalysisSummary
{
    public double DistrictAreaHa { get; init; }
    public double FloodAreaHa { get; init; }
    public double PermanentWaterHa { get; init; }
    /// <summary>Share of the district (0-100) with valid imagery in both periods.</summary>
    public double CoveragePercent { get; init; }
    public double PixelSizeMetres { get; init; }
    public double West { get; init; }
    public double South { get; init; }
    public double East { get; init; }
    public double North { get; init; }
}

public enum ScenePeriod { Pre, Post }

public sealed record SceneRecord(
    ScenePeriod Period, string ItemId, string Platform, DateTime AcquiredUtc, string OrbitState,
    int RelativeOrbit, string Polarizations, string InstrumentMode);

public static class ExposureCategory
{
    public const string Population = "Population";
    public const string Cropland = "Cropland";
    public const string BuiltUp = "BuiltUp";
}

/// <summary>Reference data that falls inside the detected flood extent. Exposure, not verified damage.</summary>
public sealed record ExposureRecord(
    string Category, double ExposedValue, double TotalValue, string Unit, string Dataset, string DatasetDate);
