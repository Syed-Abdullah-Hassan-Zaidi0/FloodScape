using System.Text.Json;

namespace FloodDestruction.Services.Geo;

/// <summary>A polygon or multipolygon, treated with the even-odd rule so that holes work.</summary>
public sealed class GeoPolygon
{
    private GeoPolygon(List<(double X, double Y)[]> rings)
    {
        Rings = rings;
        var points = rings.SelectMany(r => r).ToList();
        Bounds = new BoundingBox(points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
    }

    public IReadOnlyList<(double X, double Y)[]> Rings { get; }
    public BoundingBox Bounds { get; }

    public static GeoPolygon FromGeoJson(JsonElement geometry)
    {
        var coordinates = geometry.GetProperty("coordinates");
        IEnumerable<JsonElement> rings = geometry.GetProperty("type").GetString() switch
        {
            "Polygon" => coordinates.EnumerateArray(),
            "MultiPolygon" => coordinates.EnumerateArray().SelectMany(p => p.EnumerateArray()),
            var type => throw new NotSupportedException($"Geometry type {type} is not supported."),
        };
        return new GeoPolygon([.. rings.Select(ring =>
            ring.EnumerateArray().Select(p => (p[0].GetDouble(), p[1].GetDouble())).ToArray())]);
    }

    /// <summary>Marks the pixels whose centre lies inside the polygon.</summary>
    public bool[] Rasterise(GridSpec grid)
    {
        var mask = new bool[grid.Count];
        var crossings = new List<double>();
        for (var row = 0; row < grid.Height; row++)
        {
            var y = grid.Latitude(row);
            crossings.Clear();
            foreach (var ring in Rings)
                for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
                {
                    var (a, b) = (ring[j], ring[i]);
                    if (a.Y > y != b.Y > y) crossings.Add(a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X));
                }
            crossings.Sort();
            for (var c = 0; c + 1 < crossings.Count; c += 2)
            {
                var first = Math.Max(0, (int)Math.Ceiling((crossings[c] - grid.Bounds.West) / grid.PixelWidth - 0.5));
                var last = Math.Min(grid.Width - 1, (int)Math.Floor((crossings[c + 1] - grid.Bounds.West) / grid.PixelWidth - 0.5));
                for (var column = first; column <= last; column++) mask[row * grid.Width + column] = true;
            }
        }
        return mask;
    }
}
