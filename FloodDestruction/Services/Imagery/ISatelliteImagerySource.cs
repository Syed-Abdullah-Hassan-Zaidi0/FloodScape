using ClassLibraryModel;
using FloodDestruction.Services.Geo;

namespace FloodDestruction.Services.Imagery;

/// <summary>One Sentinel-1 frame as listed in the source's catalogue.</summary>
public sealed record SatelliteScene(
    string ItemId, string Platform, DateTime AcquiredUtc, string OrbitState, int RelativeOrbit,
    string[] Polarizations, string InstrumentMode, GeoPolygon Footprint)
{
    public SceneRecord ToRecord(ScenePeriod period) => new(period, ItemId, Platform, AcquiredUtc, OrbitState, RelativeOrbit,
        string.Join("+", Polarizations), InstrumentMode);
}

/// <summary>Where imagery and reference rasters come from. Implementations must be free to use.</summary>
public interface ISatelliteImagerySource
{
    string Name { get; }

    /// <summary>Sentinel-1 frames over an area, newest first. The end date is inclusive.</summary>
    Task<IReadOnlyList<SatelliteScene>> SearchAsync(BoundingBox area, DateOnly from, DateOnly to, CancellationToken ct);

    /// <summary>Linear backscatter (gamma nought) on the grid. Pixels without data are NaN.</summary>
    Task<float[]> ReadBackscatterAsync(SatelliteScene scene, string polarization, GridSpec grid, CancellationToken ct);

    /// <summary>Months per year (0-12) with surface water. Pixels without data are NaN.</summary>
    Task<float[]> ReadWaterSeasonalityAsync(GridSpec grid, CancellationToken ct);

    /// <summary>Surface elevation in metres.</summary>
    Task<float[]> ReadElevationAsync(GridSpec grid, CancellationToken ct);

    /// <summary>ESA WorldCover 2021 class codes.</summary>
    Task<float[]> ReadLandCoverAsync(GridSpec grid, CancellationToken ct);

    /// <summary>Map tile address of one frame at full resolution.</summary>
    string TileUrl(string itemId, string polarization);
}

/// <summary>An expected failure whose message can be shown to the user.</summary>
public sealed class ImageryException(string message, Exception? inner = null) : Exception(message, inner);
