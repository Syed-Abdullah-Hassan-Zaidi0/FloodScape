using FloodDestruction.Services.Geo;
using FloodDestruction.Services.Imagery;

namespace FloodDestruction.Services.Analysis;

/// <summary>The images of one satellite track that are compared with each other.</summary>
public sealed record OrbitSelection(int RelativeOrbit, IReadOnlyList<SatelliteScene> Pre, IReadOnlyList<SatelliteScene> Post);

/// <summary>
/// Picks images so that before and after are always seen from the same track. Comparing different
/// viewing angles would show changes that have nothing to do with flooding.
/// </summary>
public static class SceneSelector
{
    private const int MaxOrbits = 3;
    private const double CompleteCoverage = 0.995;
    private const double UsefulGain = 0.02;

    public static IReadOnlyList<OrbitSelection> Select(IReadOnlyList<SatelliteScene> pre, IReadOnlyList<SatelliteScene> post,
        string polarization, GeoPolygon district, int maxPassesPerPeriod)
    {
        var grid = new GridSpec(district.Bounds, 1000);
        var inside = district.Rasterise(grid);
        var total = inside.Count(x => x);

        var candidates = Usable(pre).GroupBy(s => s.RelativeOrbit)
            .Join(Usable(post).GroupBy(s => s.RelativeOrbit), g => g.Key, g => g.Key, (a, b) =>
            {
                var selection = new OrbitSelection(a.Key, LatestPasses(a, maxPassesPerPeriod), LatestPasses(b, maxPassesPerPeriod));
                var before = Covered(selection.Pre, grid);
                var after = Covered(selection.Post, grid);
                return (Selection: selection, Covered: before.Zip(after, (x, y) => x && y).ToArray());
            }).ToList();

        var chosen = new List<OrbitSelection>();
        var covered = new bool[grid.Count];
        while (candidates.Count > 0 && chosen.Count < MaxOrbits && Share(covered) < CompleteCoverage)
        {
            var best = candidates.MaxBy(c => Share([.. covered.Zip(c.Covered, (x, y) => x || y)]));
            var combined = covered.Zip(best.Covered, (x, y) => x || y).ToArray();
            if (Share(combined) - Share(covered) < UsefulGain) break;
            covered = combined;
            chosen.Add(best.Selection);
            candidates.Remove(best);
        }
        return chosen;

        IEnumerable<SatelliteScene> Usable(IEnumerable<SatelliteScene> scenes) =>
            scenes.Where(s => s.InstrumentMode == "IW" && s.Polarizations.Contains(polarization));
        double Share(bool[] mask) => (double)mask.Where((x, i) => x && inside[i]).Count() / total;
    }

    /// <summary>Consecutive frames of one overflight share a date and together form a pass.</summary>
    private static List<SatelliteScene> LatestPasses(IEnumerable<SatelliteScene> scenes, int count) =>
        [.. scenes.GroupBy(s => DateOnly.FromDateTime(s.AcquiredUtc)).OrderByDescending(g => g.Key).Take(count).SelectMany(g => g)];

    private static bool[] Covered(IEnumerable<SatelliteScene> scenes, GridSpec grid) =>
        scenes.Select(s => s.Footprint.Rasterise(grid)).Aggregate(new bool[grid.Count], (a, b) => [.. a.Zip(b, (x, y) => x || y)]);
}
