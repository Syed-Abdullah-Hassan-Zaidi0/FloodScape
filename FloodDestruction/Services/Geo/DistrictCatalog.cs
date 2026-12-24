using System.Text.Json;

namespace FloodDestruction.Services.Geo;

public sealed record District(string Code, string Name, GeoPolygon Boundary, double AreaHectares, string BoundarySource);

/// <summary>The three study districts, read from App_Data/reference/districts.geojson.</summary>
public sealed class DistrictCatalog
{
    public DistrictCatalog(IHostEnvironment environment)
    {
        GeoJsonPath = Path.Combine(environment.ContentRootPath, "App_Data", "reference", "districts.geojson");
        using var document = JsonDocument.Parse(File.ReadAllBytes(GeoJsonPath));
        All = [.. document.RootElement.GetProperty("features").EnumerateArray().Select(feature =>
        {
            var properties = feature.GetProperty("properties");
            var boundary = GeoPolygon.FromGeoJson(feature.GetProperty("geometry"));
            var grid = new GridSpec(boundary.Bounds, 100);
            var mask = boundary.Rasterise(grid);
            return new District(
                properties.GetProperty("code").GetString()!, properties.GetProperty("name").GetString()!, boundary,
                grid.AreaHectares(i => mask[i]),
                $"{properties.GetProperty("source").GetString()}, retrieved {properties.GetProperty("retrieved").GetString()}");
        })];
    }

    public string GeoJsonPath { get; }
    public IReadOnlyList<District> All { get; }

    public District? Find(string? code) =>
        All.FirstOrDefault(d => string.Equals(d.Code, code, StringComparison.OrdinalIgnoreCase));

    public string NameOf(string code) => Find(code)?.Name ?? code;
}
