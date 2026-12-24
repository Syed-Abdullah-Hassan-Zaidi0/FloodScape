namespace FloodDestruction.Services.Analysis;

/// <summary>Settings from the "FloodAnalysis" section of appsettings.json.</summary>
public sealed class AnalysisOptions
{
    /// <summary>Size of the analysis pixel. Smaller values are slower and use more memory.</summary>
    public double PixelSizeMetres { get; set; } = 60;
    /// <summary>Number of overflights averaged per period.</summary>
    public int MaxPassesPerPeriod { get; set; } = 2;
    public int MaxQueuedAnalyses { get; set; } = 10;
    public int MaxPeriodDays { get; set; } = 90;
}
