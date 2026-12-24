using System.Buffers.Binary;
using System.Text;
using FloodDestruction.Services.Analysis;
using FloodDestruction.Services.Geo;
using FloodDestruction.Services.Imagery;

namespace FloodDestruction.Tests;

public class GeoTests
{
    [Fact]
    public void Grid_area_matches_the_area_of_a_one_degree_cell()
    {
        // A cell from 27N to 28N, 1 degree wide: R^2 * dlon * (sin 28 - sin 27).
        var grid = new GridSpec(new BoundingBox(68, 27, 69, 28), 500);
        var expected = Math.Pow(6_371_007.2, 2) * Math.PI / 180 * (Math.Sin(28 * Math.PI / 180) - Math.Sin(27 * Math.PI / 180)) / 10_000;
        Assert.Equal(expected, grid.AreaHectares(_ => true), expected * 0.0001);
    }

    [Theory]
    [InlineData("larkana", 1895)]
    [InlineData("sukkur", 5108)]
    [InlineData("shikarpur", 2609)]
    public void District_boundaries_have_plausible_areas(string code, double squareKm) =>
        Assert.Equal(squareKm, Create.Districts.Find(code)!.AreaHectares / 100, squareKm * 0.02);

    [Fact]
    public void Polygon_holes_are_left_out()
    {
        var polygon = GeoPolygon.FromGeoJson(System.Text.Json.JsonDocument.Parse(
            """{"type":"Polygon","coordinates":[[[0,0],[9,0],[9,9],[0,9],[0,0]],[[3,3],[6,3],[6,6],[3,6],[3,3]]]}""").RootElement);
        var grid = new GridSpec(polygon.Bounds, 111_000);
        var mask = polygon.Rasterise(grid);
        Assert.True(mask[0]);
        Assert.False(mask[grid.Height / 2 * grid.Width + grid.Width / 2]);
    }

    [Fact]
    public void Numeric_arrays_are_read_and_other_content_is_rejected()
    {
        var header = "{'descr': '<f4', 'fortran_order': False, 'shape': (1, 1, 2), }\n";
        var bytes = new List<byte> { 0x93 };
        bytes.AddRange("NUMPY"u8.ToArray());
        bytes.AddRange([1, 0, (byte)header.Length, 0]);
        bytes.AddRange(Encoding.ASCII.GetBytes(header));
        bytes.AddRange(BitConverter.GetBytes(1.5f));
        bytes.AddRange(BitConverter.GetBytes(float.NaN));
        var (_, height, width, values) = NpyReader.Read([.. bytes]);
        Assert.Equal((1, 2), (height, width));
        Assert.Equal([1.5f, float.NaN], values);
        Assert.Throws<InvalidDataException>(() => NpyReader.Read("<html>error</html>"u8));
    }

    [Fact]
    public void Png_files_have_the_right_size()
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "x.png");
        PngWriter.Write(path, 3, 2, new uint[6]);
        var bytes = File.ReadAllBytes(path);
        Assert.Equal((3, 2), (BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20))));
    }

    [Fact]
    public void Images_are_only_compared_within_one_track_and_mode()
    {
        var district = Create.Districts.Find("larkana")!.Boundary;
        DateOnly may = new(2022, 5, 10), september = new(2022, 9, 5);
        var selected = SceneSelector.Select(
            [SyntheticSource.Scene("a", may, 78), SyntheticSource.Scene("b", may, 42), SyntheticSource.Scene("e", may, 5, mode: "EW")],
            [SyntheticSource.Scene("c", september, 78), SyntheticSource.Scene("d", september, 144), SyntheticSource.Scene("f", september, 5, mode: "EW")],
            "VV", district, 2);
        var only = Assert.Single(selected);
        Assert.Equal((78, "a", "c"), (only.RelativeOrbit, only.Pre.Single().ItemId, only.Post.Single().ItemId));
    }

    [Fact]
    public void Population_of_a_district_is_plausible()
    {
        var boundary = Create.Districts.Find("larkana")!.Boundary;
        var grid = new GridSpec(boundary.Bounds, 200);
        var inside = boundary.Rasterise(grid);
        Assert.InRange(new PopulationGrid(Create.Environment).PeopleIn(grid, i => inside[i]), 1_200_000, 2_200_000);
    }
}
