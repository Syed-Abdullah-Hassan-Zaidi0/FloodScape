using ClassLibraryModel;
using FloodDestruction.Services.Geo;

namespace FloodDestruction.Services.Analysis;

public enum PixelClass : byte { Outside, NoData, Dry, Flooded, PermanentWater }

/// <summary>The image processing steps of the flood analysis. Pure calculations without any input or output.</summary>
public static class FloodDetector
{
    /// <summary>A pixel that holds water in at least this many months a year counts as permanent water.</summary>
    public const int PermanentWaterMonths = 10;

    public static float ToDecibel(float linear) => linear > 0 ? 10 * MathF.Log10(linear) : float.NaN;

    /// <summary>Per-pixel mean of several images in linear power, ignoring missing values.</summary>
    public static float[] Mean(IReadOnlyList<float[]> images)
    {
        var result = new float[images[0].Length];
        Parallel.For(0, result.Length, i =>
        {
            float sum = 0;
            var count = 0;
            foreach (var image in images)
                if (image[i] > 0) { sum += image[i]; count++; }
            result[i] = count > 0 ? sum / count : float.NaN;
        });
        return result;
    }

    /// <summary>3x3 median, which removes radar speckle but keeps the edges of water bodies.</summary>
    public static float[] MedianFilter(float[] image, int width, int height)
    {
        var result = new float[image.Length];
        Parallel.For(0, height, row =>
        {
            Span<float> window = stackalloc float[9];
            for (var column = 0; column < width; column++)
            {
                var index = row * width + column;
                if (float.IsNaN(image[index])) { result[index] = float.NaN; continue; }
                var count = 0;
                for (var y = Math.Max(0, row - 1); y <= Math.Min(height - 1, row + 1); y++)
                    for (var x = Math.Max(0, column - 1); x <= Math.Min(width - 1, column + 1); x++)
                        if (!float.IsNaN(image[y * width + x])) window[count++] = image[y * width + x];
                window[..count].Sort();
                result[index] = window[count / 2];
            }
        });
        return result;
    }

    /// <summary>Slope in degrees from central differences.</summary>
    public static float[] Slope(float[] elevation, GridSpec grid)
    {
        var slope = new float[elevation.Length];
        Parallel.For(0, grid.Height, row =>
        {
            var (dx, dy) = grid.SpacingMetres(row);
            for (var column = 0; column < grid.Width; column++)
            {
                int left = Math.Max(0, column - 1), right = Math.Min(grid.Width - 1, column + 1);
                int up = Math.Max(0, row - 1), down = Math.Min(grid.Height - 1, row + 1);
                var x = (elevation[row * grid.Width + right] - elevation[row * grid.Width + left]) / ((right - left) * dx);
                var y = (elevation[down * grid.Width + column] - elevation[up * grid.Width + column]) / ((down - up) * dy);
                slope[row * grid.Width + column] = (float)(Math.Atan(Math.Sqrt(x * x + y * y)) * 180 / Math.PI);
            }
        });
        return slope;
    }

    /// <summary>
    /// A pixel is flooded when it became clearly darker and is now as dark as open water,
    /// is not permanent water, is not steep, and belongs to a large enough group.
    /// </summary>
    public static PixelClass[] Classify(float[] preDb, float[] postDb, bool[] district, float[] waterMonths, float[] slope,
        AnalysisParameters parameters, GridSpec grid)
    {
        var classes = new PixelClass[grid.Count];
        for (var i = 0; i < classes.Length; i++)
        {
            if (!district[i]) classes[i] = PixelClass.Outside;
            else if (waterMonths[i] >= PermanentWaterMonths) classes[i] = PixelClass.PermanentWater;
            else if (float.IsNaN(preDb[i]) || float.IsNaN(postDb[i])) classes[i] = PixelClass.NoData;
            else if (preDb[i] - postDb[i] >= parameters.ChangeThresholdDb && postDb[i] <= parameters.WaterThresholdDb
                     && !(slope[i] > parameters.MaxSlopeDegrees)) classes[i] = PixelClass.Flooded;
            else classes[i] = PixelClass.Dry;
        }
        RemoveSmallClusters(classes, grid.Width, grid.Height, parameters.MinClusterPixels);
        return classes;
    }

    /// <summary>Turns groups of touching flooded pixels (including diagonals) that are too small back to dry.</summary>
    private static void RemoveSmallClusters(PixelClass[] classes, int width, int height, int minimum)
    {
        var visited = new bool[classes.Length];
        var cluster = new List<int>();
        for (var start = 0; start < classes.Length; start++)
        {
            if (visited[start] || classes[start] != PixelClass.Flooded) continue;
            cluster.Clear();
            cluster.Add(start);
            visited[start] = true;
            for (var next = 0; next < cluster.Count; next++)
            {
                var (row, column) = Math.DivRem(cluster[next], width);
                for (var y = Math.Max(0, row - 1); y <= Math.Min(height - 1, row + 1); y++)
                    for (var x = Math.Max(0, column - 1); x <= Math.Min(width - 1, column + 1); x++)
                    {
                        var index = y * width + x;
                        if (visited[index] || classes[index] != PixelClass.Flooded) continue;
                        visited[index] = true;
                        cluster.Add(index);
                    }
            }
            if (cluster.Count < minimum) foreach (var index in cluster) classes[index] = PixelClass.Dry;
        }
    }
}
