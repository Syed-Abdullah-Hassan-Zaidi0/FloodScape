using FloodDestruction.Services.Geo;
using Microsoft.Extensions.Caching.Memory;

namespace FloodDestruction.Services.Imagery;

public sealed record SatellitePass(DateOnly Date, string Platform, string OrbitState, int RelativeOrbit, int Frames);

/// <summary>Lists Sentinel-1 overflights, remembering the answers to avoid repeated catalogue requests.</summary>
public sealed class ObservationService(ISatelliteImagerySource source, IMemoryCache cache)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    public async Task<IReadOnlyList<SatellitePass>> ListAsync(District district, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var key = (district.Code, from, to);
        if (cache.TryGetValue(key, out IReadOnlyList<SatellitePass>? passes)) return passes!;
        var scenes = await source.SearchAsync(district.Boundary.Bounds, from, to, ct);
        passes = [.. scenes.GroupBy(s => (Date: DateOnly.FromDateTime(s.AcquiredUtc), s.RelativeOrbit))
            .Select(g => new SatellitePass(g.Key.Date, g.First().Platform, g.First().OrbitState, g.Key.RelativeOrbit, g.Count()))
            .OrderByDescending(p => p.Date)];
        return cache.Set(key, passes, Lifetime);
    }

    public async Task<SatellitePass?> LatestAsync(District district, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return (await ListAsync(district, today.AddDays(-30), today, ct)).FirstOrDefault();
    }
}
