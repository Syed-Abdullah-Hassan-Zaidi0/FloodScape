using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FloodDestruction.Services.Geo;

namespace FloodDestruction.Services.Imagery;

/// <summary>
/// Microsoft Planetary Computer: free, and needs no account for the endpoints used here.
/// Sentinel-1 frames are already calibrated and radiometrically terrain corrected.
/// </summary>
public sealed class PlanetaryComputerSource(HttpClient http, ILogger<PlanetaryComputerSource> logger) : ISatelliteImagerySource
{
    private const string Sentinel1 = "sentinel-1-rtc";
    private const int MaxTilePixels = 768;
    private const int Attempts = 4;

    /// <summary>Limits the load on the shared free service, whatever the number of users.</summary>
    private static readonly SemaphoreSlim Gate = new(5);

    public string Name => "Microsoft Planetary Computer";

    public async Task<IReadOnlyList<SatelliteScene>> SearchAsync(BoundingBox area, DateOnly from, DateOnly to, CancellationToken ct)
    {
        using var result = await SearchCatalogueAsync(Sentinel1, area, $"{from:yyyy-MM-dd}T00:00:00Z/{to:yyyy-MM-dd}T23:59:59Z", ct);
        return [.. result.RootElement.GetProperty("features").EnumerateArray().Select(feature =>
        {
            var p = feature.GetProperty("properties");
            return new SatelliteScene(
                feature.GetProperty("id").GetString()!,
                p.GetProperty("platform").GetString()!,
                p.GetProperty("datetime").GetDateTime().ToUniversalTime(),
                p.GetProperty("sat:orbit_state").GetString()!,
                p.GetProperty("sat:relative_orbit").GetInt32(),
                [.. p.GetProperty("sar:polarizations").EnumerateArray().Select(x => x.GetString()!)],
                p.GetProperty("sar:instrument_mode").GetString()!,
                GeoPolygon.FromGeoJson(feature.GetProperty("geometry")));
        }).OrderByDescending(s => s.AcquiredUtc)];
    }

    public Task<float[]> ReadBackscatterAsync(SatelliteScene scene, string polarization, GridSpec grid, CancellationToken ct) =>
        ReadAsync(Sentinel1, scene.ItemId, scene.Footprint.Bounds, polarization.ToLowerInvariant(), "average", grid, ct);

    public async Task<float[]> ReadWaterSeasonalityAsync(GridSpec grid, CancellationToken ct) =>
        Array.ConvertAll(await ReadMosaicAsync("jrc-gsw", null, "seasonality", "nearest", grid, ct), v => v > 12 ? float.NaN : v);

    public Task<float[]> ReadElevationAsync(GridSpec grid, CancellationToken ct) =>
        ReadMosaicAsync("cop-dem-glo-30", null, "data", "bilinear", grid, ct);

    public Task<float[]> ReadLandCoverAsync(GridSpec grid, CancellationToken ct) =>
        ReadMosaicAsync("esa-worldcover", "2021-01-01T00:00:00Z/2021-12-31T23:59:59Z", "map", "mode", grid, ct);

    public string TileUrl(string itemId, string polarization)
    {
        var maximum = polarization == "VV" ? "0.35" : "0.07";
        return $"{http.BaseAddress}data/v1/item/tiles/WebMercatorQuad/{{z}}/{{x}}/{{y}}@1x.png?collection={Sentinel1}" +
               $"&item={Uri.EscapeDataString(itemId)}&assets={polarization.ToLowerInvariant()}&rescale=0,{maximum}";
    }

    private async Task<float[]> ReadMosaicAsync(string collection, string? period, string asset, string resampling, GridSpec grid, CancellationToken ct)
    {
        using var result = await SearchCatalogueAsync(collection, grid.Bounds, period, ct);
        var items = result.RootElement.GetProperty("features").EnumerateArray()
            .Select(f => (Id: f.GetProperty("id").GetString()!, GeoPolygon.FromGeoJson(f.GetProperty("geometry")).Bounds)).ToList();
        if (items.Count == 0) throw new ImageryException($"The reference dataset {collection} has no data for this district.");

        var mosaic = new float[grid.Count];
        Array.Fill(mosaic, float.NaN);
        foreach (var part in await Task.WhenAll(items.Select(i => ReadAsync(collection, i.Id, i.Bounds, asset, resampling, grid, ct))))
            for (var i = 0; i < mosaic.Length; i++)
                if (float.IsNaN(mosaic[i])) mosaic[i] = part[i];
        return mosaic;
    }

    /// <summary>Reads one asset in tiles, resampled to the grid.</summary>
    private async Task<float[]> ReadAsync(string collection, string itemId, BoundingBox itemBounds, string asset, string resampling,
        GridSpec grid, CancellationToken ct)
    {
        var values = new float[grid.Count];
        Array.Fill(values, float.NaN);
        var tiles = new List<Task>();
        for (var top = 0; top < grid.Height; top += MaxTilePixels)
            for (var left = 0; left < grid.Width; left += MaxTilePixels)
            {
                var (row, column) = (top, left);
                var height = Math.Min(MaxTilePixels, grid.Height - row);
                var width = Math.Min(MaxTilePixels, grid.Width - column);
                var bounds = new BoundingBox(
                    grid.Bounds.West + column * grid.PixelWidth, grid.Bounds.North - (row + height) * grid.PixelHeight,
                    grid.Bounds.West + (column + width) * grid.PixelWidth, grid.Bounds.North - row * grid.PixelHeight);
                if (bounds.Intersects(itemBounds)) tiles.Add(ReadTileAsync(row, column, height, width, bounds));
            }
        await Task.WhenAll(tiles);
        return values;

        async Task ReadTileAsync(int row, int column, int height, int width, BoundingBox b)
        {
            var url = string.Create(CultureInfo.InvariantCulture,
                $"data/v1/item/bbox/{b.West:F7},{b.South:F7},{b.East:F7},{b.North:F7}/{width}x{height}.npy?collection={collection}&item={Uri.EscapeDataString(itemId)}&assets={asset}&resampling={resampling}");
            var bytes = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, url), ct);
            if (bytes.Length == 0) return; // the tile lies outside the image
            var (bands, h, w, data) = NpyReader.Read(bytes);
            if (h != height || w != width || bands < 2) throw new InvalidDataException("The imagery service returned an unexpected image size.");
            var valid = (bands - 1) * h * w; // the last band is the validity mask
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                    if (data[valid + y * w + x] > 0) values[(row + y) * grid.Width + column + x] = data[y * w + x];
        }
    }

    private async Task<JsonDocument> SearchCatalogueAsync(string collection, BoundingBox area, string? period, CancellationToken ct)
    {
        var query = new Dictionary<string, object>
        {
            ["collections"] = new[] { collection },
            ["bbox"] = new[] { area.West, area.South, area.East, area.North },
            ["limit"] = 250,
        };
        if (period is not null) query["datetime"] = period;
        return JsonDocument.Parse(await SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, "stac/v1/search") { Content = JsonContent.Create(query) }, ct));
    }

    /// <summary>Sends a request, retrying when the service is busy. An empty result means the area is outside the image.</summary>
    private async Task<byte[]> SendAsync(Func<HttpRequestMessage> createRequest, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            Exception? failure = null;
            HttpStatusCode? status = null;
            await Gate.WaitAsync(ct);
            try
            {
                using var request = createRequest();
                using var response = await http.SendAsync(request, ct);
                if (response.IsSuccessStatusCode) return await response.Content.ReadAsByteArrayAsync(ct);
                status = response.StatusCode;
                var body = await response.Content.ReadAsStringAsync(ct);
                if (body.Contains("outside bounds", StringComparison.OrdinalIgnoreCase)) return [];
                logger.LogWarning("Imagery service answered {Status} (attempt {Attempt}): {Body}", (int)status, attempt, body[..Math.Min(300, body.Length)]);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException || ex is TaskCanceledException && !ct.IsCancellationRequested)
            {
                failure = ex;
                logger.LogWarning("Imagery request failed (attempt {Attempt}): {Message}", attempt, ex.Message);
            }
            finally
            {
                Gate.Release();
            }

            var temporary = status is null or HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout || (int)status >= 500;
            if (!temporary || attempt == Attempts)
                throw new ImageryException(status switch
                {
                    HttpStatusCode.TooManyRequests => "The free satellite service is limiting requests at the moment. Please try again in a few minutes.",
                    null => "The satellite service could not be reached. Check the internet connection and try again.",
                    _ => $"The satellite service could not process the request (code {(int)status}). Please try again later.",
                }, failure);
            await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), ct);
        }
    }
}
