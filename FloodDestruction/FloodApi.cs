using ClassLibraryDAL;
using ClassLibraryModel;
using FloodDestruction.Services.Analysis;
using FloodDestruction.Services.Geo;
using FloodDestruction.Services.Reports;
using Microsoft.AspNetCore.Authentication;

namespace FloodDestruction;

/// <summary>HTTP endpoints for the map, downloads and signing out.</summary>
public static class FloodApi
{
    public static void MapFloodApi(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/districts.geojson", (DistrictCatalog districts) => Results.File(districts.GeoJsonPath, "application/geo+json"));

        api.MapGet("/analyses/{id:guid}", async (Guid id, AnalysisRepository repository, CancellationToken ct) =>
            await repository.GetAsync(id, ct) is { } analysis ? Results.Ok(analysis) : Results.NotFound());

        api.MapGet("/analyses/{id:guid}/layers/{layer}.png", (Guid id, string layer, AnalysisStorage storage, HttpContext context) =>
        {
            if (!MapLayer.Public.Contains(layer) || !File.Exists(storage.LayerPath(id, layer))) return Results.NotFound();
            context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            return Results.File(storage.LayerPath(id, layer), "image/png");
        });

        api.MapGet("/analyses/{id:guid}/report.pdf", async (Guid id, AnalysisRepository repository, ReportBuilder reports, CancellationToken ct) =>
        {
            if (await repository.GetAsync(id, ct) is not { Status: AnalysisStatus.Completed } analysis) return Results.NotFound();
            var (fileName, content) = reports.Build(analysis);
            await repository.SaveReportAsync(id, fileName, content.Length, ct);
            return Results.File(content, "application/pdf", fileName);
        }).RequireRateLimiting("reports");

        app.MapGet("/uploads/{name}", (string name, AnalysisStorage storage) =>
        {
            var path = Path.Combine(storage.UploadFolder, Path.GetFileName(name));
            return File.Exists(path) && UploadedImage.ContentType(path) is { } type ? Results.File(path, type) : Results.NotFound();
        });

        // The SameSite cookie keeps other websites from calling this.
        app.MapPost("/logout", async (HttpContext context) =>
        {
            await context.SignOutAsync();
            return Results.Redirect("/");
        }).DisableAntiforgery();
    }
}

/// <summary>Pictures that administrators add to articles.</summary>
public static class UploadedImage
{
    public const long MaxBytes = 5 * 1024 * 1024;

    public static string? ContentType(string path) => Path.GetExtension(path) switch
    {
        ".png" => "image/png", ".jpg" => "image/jpeg", ".webp" => "image/webp", _ => null,
    };

    /// <summary>Saves a picture under a new name. Returns null when the content is not a supported picture.</summary>
    public static async Task<string?> SaveAsync(byte[] content, AnalysisStorage storage)
    {
        ReadOnlySpan<byte> start = content;
        var extension = start.StartsWith((byte[])[0x89, 0x50, 0x4E, 0x47]) ? ".png"
            : start.StartsWith((byte[])[0xFF, 0xD8, 0xFF]) ? ".jpg"
            : start.Length > 12 && start[..4].SequenceEqual("RIFF"u8) && start[8..12].SequenceEqual("WEBP"u8) ? ".webp" : null;
        if (extension is null) return null;
        var name = Guid.NewGuid().ToString("N") + extension;
        await File.WriteAllBytesAsync(Path.Combine(storage.UploadFolder, name), content);
        return "/uploads/" + name;
    }
}
