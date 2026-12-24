namespace FloodDestruction.Services.Geo;

public readonly record struct BoundingBox(double West, double South, double East, double North)
{
    public bool Intersects(BoundingBox o) => West < o.East && East > o.West && South < o.North && North > o.South;
}

/// <summary>A north-up raster in geographic coordinates (EPSG:4326). Row 0 is the northern edge.</summary>
public sealed class GridSpec
{
    private const double EarthRadiusMetres = 6_371_007.2;
    private const double MetresPerDegree = Math.PI / 180 * EarthRadiusMetres;

    public GridSpec(BoundingBox bounds, double pixelSizeMetres)
    {
        Bounds = bounds;
        PixelSizeMetres = pixelSizeMetres;
        var cosine = Math.Cos((bounds.South + bounds.North) / 2 * Math.PI / 180);
        Width = Math.Max(1, (int)Math.Ceiling((bounds.East - bounds.West) * MetresPerDegree * cosine / pixelSizeMetres));
        Height = Math.Max(1, (int)Math.Ceiling((bounds.North - bounds.South) * MetresPerDegree / pixelSizeMetres));
    }

    public BoundingBox Bounds { get; }
    public double PixelSizeMetres { get; }
    public int Width { get; }
    public int Height { get; }
    public int Count => Width * Height;
    public double PixelWidth => (Bounds.East - Bounds.West) / Width;
    public double PixelHeight => (Bounds.North - Bounds.South) / Height;

    public double Longitude(int column) => Bounds.West + (column + 0.5) * PixelWidth;
    public double Latitude(int row) => Bounds.North - (row + 0.5) * PixelHeight;

    /// <summary>Ground area of a pixel, which shrinks towards the poles.</summary>
    public double PixelAreaHectares(int row) =>
        PixelWidth * MetresPerDegree * Math.Cos(Latitude(row) * Math.PI / 180) * PixelHeight * MetresPerDegree / 10_000;

    /// <summary>Total area of the pixels that satisfy a condition.</summary>
    public double AreaHectares(Func<int, bool> include)
    {
        double total = 0;
        for (var row = 0; row < Height; row++)
        {
            var count = 0;
            for (var i = row * Width; i < (row + 1) * Width; i++) if (include(i)) count++;
            total += count * PixelAreaHectares(row);
        }
        return total;
    }

    /// <summary>Ground distance between neighbouring pixel centres, east-west and north-south.</summary>
    public (double X, double Y) SpacingMetres(int row) =>
        (PixelWidth * MetresPerDegree * Math.Cos(Latitude(row) * Math.PI / 180), PixelHeight * MetresPerDegree);
}
