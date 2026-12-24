using System.Threading.Channels;
using ClassLibraryDAL;
using ClassLibraryModel;
using FloodDestruction.Services.Geo;
using FloodDestruction.Services.Imagery;
using Microsoft.Extensions.Options;

namespace FloodDestruction.Services.Analysis;

/// <summary>Validates analysis requests and processes them one at a time in the background.</summary>
public sealed class AnalysisQueue(
    AnalysisRepository repository, AnalysisProcessor processor, AnalysisStorage storage, DistrictCatalog districts,
    IOptions<AnalysisOptions> options, ILogger<AnalysisQueue> logger) : BackgroundService
{
    /// <summary>First year with regular Sentinel-1 coverage.</summary>
    public static readonly DateOnly EarliestDate = new(2014, 10, 10);

    private readonly Channel<(Guid Id, AnalysisParameters Parameters)> _channel = Channel.CreateUnbounded<(Guid, AnalysisParameters)>();
    private int _waiting;

    /// <summary>Returns the problem with a request, or null when it can run.</summary>
    public string? Validate(AnalysisParameters p)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var maximum = options.Value.MaxPeriodDays;
        if (districts.Find(p.DistrictCode) is null) return "Choose a district.";
        if (p.PreStart > p.PreEnd || p.PostStart > p.PostEnd) return "Each period must start before it ends.";
        if (p.PreStart < EarliestDate) return $"Sentinel-1 images start on {EarliestDate:d MMMM yyyy}.";
        if (p.PostEnd > today) return "The post-flood period cannot end in the future.";
        if (p.PreEnd >= p.PostStart) return "The pre-flood period must end before the post-flood period starts.";
        if (p.PreEnd.DayNumber - p.PreStart.DayNumber > maximum || p.PostEnd.DayNumber - p.PostStart.DayNumber > maximum)
            return $"A period can be at most {maximum} days long.";
        if (p.Polarization is not ("VV" or "VH")) return "The polarisation must be VV or VH.";
        if (p.ChangeThresholdDb is not (>= 0.5 and <= 15)) return "The change threshold must be between 0.5 and 15 dB.";
        if (p.WaterThresholdDb is not (>= -35 and <= -5)) return "The water threshold must be between -35 and -5 dB.";
        if (p.MaxSlopeDegrees is not (>= 1 and <= 45)) return "The slope limit must be between 1 and 45 degrees.";
        if (p.MinClusterPixels is not (>= 1 and <= 500)) return "The smallest group must be between 1 and 500 pixels.";
        return null;
    }

    /// <summary>Starts an analysis, or returns the identical one that already exists.</summary>
    public async Task<(Guid? Id, string? Error)> SubmitAsync(AnalysisParameters parameters, CancellationToken ct = default)
    {
        if (Validate(parameters) is { } problem) return (null, problem);
        if (Volatile.Read(ref _waiting) >= options.Value.MaxQueuedAnalyses)
            return (null, "Many analyses are already waiting. Please try again in a few minutes.");

        var (id, created) = await repository.GetOrCreateAsync(parameters, processor.EngineVersion, ct);
        if (created)
        {
            Interlocked.Increment(ref _waiting);
            _channel.Writer.TryWrite((id, parameters));
        }
        return (id, null);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var (id, parameters) in _channel.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                logger.LogInformation("Analysis {Id} started for {District}", id, parameters.DistrictCode);
                var outcome = await processor.RunAsync(id, parameters, (progress, message) =>
                    repository.ReportProgressAsync(id, progress, message, stoppingToken), stoppingToken);
                await repository.CompleteAsync(id, outcome.Summary, outcome.Scenes, outcome.Exposure, stoppingToken);
                logger.LogInformation("Analysis {Id} completed: {Area:F0} ha flooded", id, outcome.Summary.FloodAreaHa);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return; // marked as interrupted at the next start
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Analysis {Id} failed", id);
                storage.Delete(id);
                await TryRecordFailureAsync(id, ex is ImageryException ? ex.Message : "The analysis stopped because of an unexpected error. The details are in the application log.");
            }
            finally
            {
                Interlocked.Decrement(ref _waiting);
            }
        }
    }

    private async Task TryRecordFailureAsync(Guid id, string message)
    {
        try
        {
            await repository.FailAsync(id, message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The failure of analysis {Id} could not be stored", id);
        }
    }
}
