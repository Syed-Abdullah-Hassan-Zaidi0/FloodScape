using ClassLibraryModel;
using FloodDestruction.Services.Analysis;

namespace FloodDestruction.Services.Reports;

public sealed record DataSource(string Name, string Use, string Licence, string Url);

/// <summary>Wording shared by the website and the PDF report, so that both always say the same.</summary>
public static class Text
{
    public static string Hectares(double value) => $"{value:N0} ha";
    public static string SquareKm(double hectares) => $"{hectares / 100:N0} km²";
    public static string Percent(double part, double whole) => whole > 0 ? $"{100 * part / whole:F1}%" : "n/a";
    public static string Period(DateOnly from, DateOnly to) => $"{from:d MMM yyyy} to {to:d MMM yyyy}";

    public static string ExposureName(string category) => category switch
    {
        ExposureCategory.Population => "Population potentially exposed",
        ExposureCategory.Cropland => "Cropland potentially exposed",
        ExposureCategory.BuiltUp => "Built-up land potentially exposed",
        _ => category,
    };

    /// <summary>Population is rounded, because the source does not support exact counts.</summary>
    public static string Value(ExposureRecord item) => Format(item.ExposedValue, item.Unit);
    public static string Total(ExposureRecord item) => Format(item.TotalValue, item.Unit);

    private static string Format(double value, string unit) => unit == "people"
        ? value >= 1000 ? $"{Math.Round(value / 1000) * 1000:N0}" : value >= 1 ? $"{Math.Ceiling(value / 100) * 100:N0} or fewer" : "0"
        : value is > 0 and < 10 ? $"{value:N1} {unit}" : $"{value:N0} {unit}";

    public static IEnumerable<string> Method(AnalysisParameters p, double pixelSize) =>
    [
        "Sentinel-1 IW images from the same satellite track are selected for both periods, so that the viewing angle is identical.",
        "The images are calibrated and radiometrically terrain corrected by the data provider (gamma nought).",
        $"Images of each period are averaged at {pixelSize:F0} m, and a 3x3 median filter reduces radar speckle.",
        $"A pixel counts as flooded when its {p.Polarization} signal fell by at least {p.ChangeThresholdDb:0.#} dB and is now below {p.WaterThresholdDb:0.#} dB.",
        $"Land with surface water in {FloodDetector.PermanentWaterMonths} or more months a year is excluded (JRC Global Surface Water).",
        $"Slopes above {p.MaxSlopeDegrees:0.#}° are excluded, because shadows there look like water (Copernicus DEM).",
        $"Groups of fewer than {p.MinClusterPixels} connected pixels are removed.",
        "The flood extent is overlaid on population, cropland and built-up data to estimate exposure.",
    ];

    public static readonly IReadOnlyList<string> Limitations =
    [
        "Results are estimates from satellite images and have not been checked against ground surveys.",
        "Flooding between buildings and under dense crops or trees is often invisible to radar, so built-up exposure is likely too low.",
        "Freshly irrigated or transplanted rice fields can look like flood water. A pre-flood period in the same crop stage reduces this.",
        "Satellites pass every few days, so the highest water level may have been missed. This is not real-time monitoring.",
        "Water depth, structural damage and financial loss are not measured.",
        "Population figures are for 2020 on a 1 km grid and assume an even spread inside each cell.",
    ];

    public static IReadOnlyList<DataSource> Sources(string imageryProvider) =>
    [
        new($"Copernicus Sentinel-1 RTC ({imageryProvider})", "radar images, 10 m, since October 2014", "CC BY 4.0. Contains modified Copernicus Sentinel data", "https://planetarycomputer.microsoft.com/dataset/sentinel-1-rtc"),
        new("JRC Global Surface Water", "permanent water, 30 m, 1984 to 2020", "Free with attribution to EC JRC/Google", "https://global-surface-water.appspot.com/"),
        new("Copernicus DEM GLO-30", "elevation and slope, 30 m", "Free. © DLR e.V. and Airbus Defence and Space GmbH, provided under Copernicus by the EU and ESA", "https://planetarycomputer.microsoft.com/dataset/cop-dem-glo-30"),
        new("ESA WorldCover 2021", "cropland and built-up land, 10 m", "CC BY 4.0", "https://worldcover2021.esa.int/"),
        new("WorldPop 2020", "population, 1 km", "CC BY 4.0", "https://www.worldpop.org/"),
        new("OpenStreetMap", "district boundaries and background map", "ODbL. © OpenStreetMap contributors", "https://www.openstreetmap.org/copyright"),
    ];
}
