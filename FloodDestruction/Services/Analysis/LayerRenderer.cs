using FloodDestruction.Services.Geo;

namespace FloodDestruction.Services.Analysis;

/// <summary>Turns analysis rasters into PNG layers in the Web Mercator projection used by the map.</summary>
public sealed class LayerRenderer(GridSpec grid)
{
    private const uint Transparent = 0;
    public const uint FloodColour = 0x2A78D6E6;
    public const uint WaterColour = 0x0B3C6FE0;
    public const uint CropColour = 0xEDA100F0;
    public const uint BuiltUpColour = 0xE34948FF;

    /// <summary>Display range of radar images in dB.</summary>
    public static (float Low, float High) DisplayRange(string polarization) => polarization == "VV" ? (-22, -4) : (-29, -11);

    public void Write(string path, Func<int, uint> colour)
    {
        var rows = MercatorRows(grid.Height);
        var pixels = new uint[grid.Count];
        Parallel.For(0, grid.Height, y =>
        {
            for (var x = 0; x < grid.Width; x++) pixels[y * grid.Width + x] = colour(rows[y] * grid.Width + x);
        });
        PngWriter.Write(path, grid.Width, grid.Height, pixels);
    }

    /// <summary>Writes an opaque, smaller picture with the district outline for the PDF report.</summary>
    public void WriteReportMap(string path, bool[] district, Func<int, uint> colour, int maxSide = 1000)
    {
        var step = Math.Max(1, (int)Math.Ceiling(Math.Max(grid.Width, grid.Height) / (double)maxSide));
        int width = grid.Width / step, height = grid.Height / step;
        var rows = MercatorRows(height);
        int Source(int x, int y) => rows[y] * grid.Width + x * step;
        var pixels = new uint[width * height];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var inside = district[Source(x, y)];
                var edge = inside && (x == 0 || y == 0 || x == width - 1 || y == height - 1 ||
                    !district[Source(x - 1, y)] || !district[Source(x + 1, y)] || !district[Source(x, y - 1)] || !district[Source(x, y + 1)]);
                var value = edge ? 0x111111FF : inside ? colour(Source(x, y)) : 0xFFFFFFFF;
                pixels[y * width + x] = value | 0xFF;
            }
        PngWriter.Write(path, width, height, pixels);
    }

    public static uint Gray(float db, (float Low, float High) range)
    {
        if (float.IsNaN(db)) return Transparent;
        var level = (uint)(Math.Clamp((db - range.Low) / (range.High - range.Low), 0, 1) * 255);
        return level << 24 | level << 16 | level << 8 | 0xFF;
    }

    /// <summary>Blue where the signal fell, red where it rose, grey where nothing changed (scale of 10 dB).</summary>
    public static uint Change(float differenceDb)
    {
        if (float.IsNaN(differenceDb)) return Transparent;
        var amount = Math.Clamp(Math.Abs(differenceDb) / 10, 0, 1);
        return Blend(0xF0EFEC, differenceDb < 0 ? 0x1C5CABu : 0xB3302Fu, amount);
    }

    public static uint Elevation(float metres, float low, float high) =>
        float.IsNaN(metres) ? Transparent : Blend(0xF3EAD8, 0x5B3A1E, Math.Clamp((metres - low) / Math.Max(1, high - low), 0, 1));

    private static uint Blend(uint from, uint to, float amount)
    {
        uint Channel(int shift) => (uint)(((from >> shift) & 0xFF) * (1 - amount) + ((to >> shift) & 0xFF) * amount);
        return Channel(16) << 24 | Channel(8) << 16 | Channel(0) << 8 | 0xFF;
    }

    /// <summary>For each output row at an even Mercator spacing, the grid row at that latitude.</summary>
    private int[] MercatorRows(int height)
    {
        static double Project(double latitude) => Math.Log(Math.Tan(Math.PI / 4 + latitude * Math.PI / 360));
        var (north, south) = (Project(grid.Bounds.North), Project(grid.Bounds.South));
        return [.. Enumerable.Range(0, height).Select(y =>
        {
            var latitude = (2 * Math.Atan(Math.Exp(north + (y + 0.5) / height * (south - north))) - Math.PI / 2) * 180 / Math.PI;
            return Math.Clamp((int)((grid.Bounds.North - latitude) / grid.PixelHeight), 0, grid.Height - 1);
        })];
    }
}
