# Floodscape

**See where the water went.** Satellite flood monitoring and exposure assessment for Larkana, Sukkur and Shikarpur in Sindh, Pakistan.

Floodscape compares Sentinel-1 radar images from before and after a flood, maps the newly flooded land, and estimates the people, cropland and built-up land inside it. It is a final year project for BS Information Technology at Air University.

![Floodscape home page](docs/screenshots/home.jpg)

## Results

Each analysis compares May of the same year with the flood season. Every one covers 100% of the district.

| District | Period | Flooded land | Share of district | People potentially exposed | Cropland potentially exposed |
|---|---|---:|---:|---:|---:|
| Larkana | 25 Aug to 12 Sep 2022 | 43,457 ha | 22.8% | 254,000 | 33,948 ha |
| Sukkur | 25 Aug to 12 Sep 2022 | 49,889 ha | 9.7% | 187,000 | 36,676 ha |
| Shikarpur | 25 Aug to 12 Sep 2022 | 70,728 ha | 27.1% | 303,000 | 52,458 ha |
| Larkana | 25 Aug to 20 Sep 2025 | 5,360 ha | 2.8% | 14,000 | 3,356 ha |
| Sukkur | 25 Aug to 20 Sep 2025 | 17,047 ha | 3.3% | 70,000 | 12,535 ha |
| Shikarpur | 25 Aug to 20 Sep 2025 | 7,592 ha | 2.9% | 25,000 | 4,581 ha |

As a dry-season check, Larkana from 29 November to 23 December 2026, compared with the weeks before it, shows only 12 ha.

These are satellite estimates. They have not been checked against ground surveys. See [Limitations](#limitations).

## Screenshots

**Sukkur, 2025 season.** Flood extent, layers and exposure.

![Flood map of Sukkur in 2025](docs/screenshots/sukkur-2025.jpg)

**Shikarpur, 2022 flood.** Before and after, side by side.

![Before and after comparison of Shikarpur in 2022](docs/screenshots/shikarpur-2022-compare.jpg)

| Choose a city | 3D flood model (illustration) |
|---|---|
| ![City selection](docs/screenshots/choose-city.jpg) | ![3D flood model](docs/screenshots/flood-model-3d.jpg) |

| Flood history of Pakistan | Prepare for floods |
|---|---|
| ![Chart of floods since 1950](docs/screenshots/flood-history.jpg) | ![Water depth illustration](docs/screenshots/prepare.jpg) |

![How radar sees water](docs/screenshots/method.jpg)

## Features

- **Flood map** for each city with your own dates, adjustable detection settings, swipe and side-by-side comparison, and layers with opacity.
- **Exposure estimates** for population, cropland and built-up land.
- **PDF report** with maps, figures, satellite images used, method and limitations.
- **History** of saved analyses, separate for each city.
- **Flood information:** interactive 3D model, floods since 1950, a comparison of 2010 and 2022, and six kinds of flood.
- **Prepare:** water depth illustration, emergency kit, safe water and health advice, and emergency numbers.
- **Contact form and admin area** protected by sign-in.

## Method

1. Select Sentinel-1 IW images from the same satellite track for both periods, so the viewing angle is identical.
2. Use calibrated, terrain-corrected images (gamma nought).
3. Average the images of each period at 60 m and apply a 3x3 median filter to reduce speckle.
4. Mark a pixel as flooded when its VV signal fell by at least 3 dB and is now below -14 dB.
5. Remove permanent water, slopes above 5 degrees, and groups of fewer than 8 connected pixels.
6. Overlay the flood extent on population, cropland and built-up data.

## Data sources

All sources are free. No paid service, API key or billing account is needed.

| Source | Used for | Licence |
|---|---|---|
| Copernicus Sentinel-1 RTC, through Microsoft Planetary Computer | Radar images | CC BY 4.0. Contains modified Copernicus Sentinel data |
| JRC Global Surface Water | Permanent water | Free with attribution to EC JRC/Google |
| Copernicus DEM GLO-30 | Elevation and slope | Free. © DLR e.V. and Airbus Defence and Space GmbH, provided under Copernicus by the EU and ESA |
| ESA WorldCover 2021 | Cropland and built-up land | CC BY 4.0 |
| WorldPop 2020 | Population, 1 km | CC BY 4.0 |
| OpenStreetMap | District boundaries and background map | ODbL. © OpenStreetMap contributors |

## Limitations

- Radar often misses water between buildings and under dense crops, so built-up exposure is likely too low.
- Irrigated or newly transplanted rice fields can look like flood water.
- Satellites pass every few days, so the highest water level may be missed. This is not real-time monitoring.
- Water depth, structural damage and financial loss are not measured.
- Population figures are for 2020 and assume an even spread inside each 1 km cell.

## Run it

You need Windows, the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), [SQL Server Express](https://www.microsoft.com/sql-server/sql-server-downloads) and an internet connection.

```powershell
git clone https://github.com/Syed-Abdullah-Hassan-Zaidi0/FloodAssessment.git
cd FloodAssessment/FloodDestruction
dotnet run --launch-profile http
```

Open <http://localhost:5128>. The app creates its database on the first start. Then open `/setup` once to create the administrator account.

If your SQL Server instance is not `.\SQLEXPRESS`, change `ConnectionStrings:FloodDatabase` in `FloodDestruction/appsettings.json`. `Start Flood Monitor.cmd` is a shortcut that expects the SDK in `H:\dotnet`.

A new copy starts without saved analyses. Choose a city, then **2022 flood** and **Run analysis**. This usually takes one to two minutes.

### Tests

```powershell
dotnet test FloodDestruction.Tests
```

Run this from the repository folder. The database tests need SQL Server Express. The live satellite test only runs when `FLOOD_LIVE_TESTS` is set to `1`, and needs the internet.

## Project structure

| Folder | Content |
|---|---|
| `FloodDestruction` | Blazor Server website, flood analysis, satellite data access and PDF reports |
| `ClassLibraryDAL` | Data access layer for SQL Server |
| `ClassLibraryModel` | Data models |
| `FloodDestruction.Tests` | Automated tests |

Built with .NET 10, Blazor Server, SQL Server Express, Leaflet, three.js and PDFsharp-MigraDoc.

## Team

Syed Abdullah Hassan Zaidi, Sabahat Shah and Ahmed Hassan
