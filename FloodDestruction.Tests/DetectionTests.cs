using ClassLibraryModel;
using FloodDestruction.Services.Analysis;
using FloodDestruction.Services.Geo;

namespace FloodDestruction.Tests;

public class DetectionTests
{
    private static readonly GridSpec Grid = new(new BoundingBox(68, 27, 68.01, 27.01), 100);

    private static PixelClass[] Classify(Action<float[], float[], bool[], float[], float[]>? change = null, int minimum = 1)
    {
        var n = Grid.Count;
        float[] pre = [.. Enumerable.Repeat(-10f, n)], post = [.. Enumerable.Repeat(-10f, n)], water = new float[n], slope = new float[n];
        bool[] district = [.. Enumerable.Repeat(true, n)];
        change?.Invoke(pre, post, district, water, slope);
        return FloodDetector.Classify(pre, post, district, water, slope, Create.Parameters() with { MinClusterPixels = minimum }, Grid);
    }

    [Theory]
    [InlineData(-10, -18, PixelClass.Flooded)]   // clear drop to a water-like signal
    [InlineData(-10, -14, PixelClass.Flooded)]   // exactly on both limits
    [InlineData(-10, -13, PixelClass.Dry)]       // darker, but not as dark as water
    [InlineData(-16, -18, PixelClass.Dry)]       // dark before as well
    [InlineData(-18, -10, PixelClass.Dry)]       // became brighter
    public void A_pixel_needs_both_a_drop_and_a_dark_signal(float before, float after, PixelClass expected) =>
        Assert.Equal(expected, Classify((pre, post, _, _, _) => (pre[5], post[5]) = (before, after))[5]);

    [Fact]
    public void Permanent_water_steep_land_missing_data_and_other_districts_are_not_flooded()
    {
        var classes = Classify((_, post, district, water, slope) =>
        {
            Array.Fill(post, -20);
            water[0] = 12; water[1] = 9;
            slope[2] = 6;
            post[3] = float.NaN;
            district[4] = false;
        });
        Assert.Equal([PixelClass.PermanentWater, PixelClass.Flooded, PixelClass.Dry, PixelClass.NoData, PixelClass.Outside], classes[..5]);
    }

    [Fact]
    public void Small_groups_are_removed_and_diagonal_neighbours_count()
    {
        var w = Grid.Width;
        var classes = Classify((_, post, _, _, _) =>
        {
            foreach (var i in new[] { 0, w + 1, 2 * w + 2, 5 * w + 6, 5 * w + 7 }) post[i] = -20;
        }, minimum: 3);
        Assert.Equal(3, classes.Count(c => c == PixelClass.Flooded));
        Assert.Equal(PixelClass.Dry, classes[5 * w + 6]);
    }

    [Fact]
    public void Mean_uses_linear_power_and_skips_missing_values()
    {
        var mean = FloodDetector.Mean([[0.1f, float.NaN, float.NaN], [0.3f, 0.2f, float.NaN]]);
        Assert.Equal(0.2f, mean[0], 5);
        Assert.Equal(0.2f, mean[1], 5);
        Assert.True(float.IsNaN(mean[2]));
        Assert.Equal(-10, FloodDetector.ToDecibel(0.1f), 4);
        Assert.True(float.IsNaN(FloodDetector.ToDecibel(0)));
    }

    [Fact]
    public void Median_filter_removes_a_single_bright_pixel_and_keeps_gaps()
    {
        var image = Enumerable.Repeat(1f, 25).ToArray();
        image[12] = 100;
        image[0] = float.NaN;
        var filtered = FloodDetector.MedianFilter(image, 5, 5);
        Assert.Equal(1, filtered[12]);
        Assert.True(float.IsNaN(filtered[0]));
    }

    [Fact]
    public void Slope_of_a_plane_rising_one_metre_per_metre_is_45_degrees()
    {
        var (dx, _) = Grid.SpacingMetres(0);
        var slope = FloodDetector.Slope([.. Enumerable.Range(0, Grid.Count).Select(i => (float)(i % Grid.Width * dx))], Grid);
        Assert.All(slope, s => Assert.Equal(45, s, 0.1));
    }
}
