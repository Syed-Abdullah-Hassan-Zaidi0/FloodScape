using BitMiracle.LibTiff.Classic;
using FloodDestruction.Services.Geo;

namespace FloodDestruction.Services.Analysis;

/// <summary>WorldPop 2020 population counts for Pakistan on a grid of about 1 km.</summary>
public sealed class PopulationGrid
{
    public const string Dataset = "WorldPop Pakistan population count, 1 km (CC BY 4.0)";
    public const string DatasetDate = "2020";

    private readonly float[] _people;
    private readonly int _width, _height;
    private readonly double _west, _north, _cellWidth, _cellHeight;

    public PopulationGrid(IHostEnvironment environment)
    {
        var path = Path.Combine(environment.ContentRootPath, "App_Data", "reference", "pak_ppp_2020_1km_Aggregated.tif");
        Tiff.SetErrorHandler(new SilentTiffErrors()); // the library warns about every GeoTIFF tag
        using var tiff = Tiff.Open(path, "r") ?? throw new FileNotFoundException("The population dataset is missing.", path);
        _width = tiff.GetField(TiffTag.IMAGEWIDTH)[0].ToInt();
        _height = tiff.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
        var scale = tiff.GetField((TiffTag)33550)[1].ToDoubleArray();
        var tie = tiff.GetField((TiffTag)33922)[1].ToDoubleArray();
        (_cellWidth, _cellHeight, _west, _north) = (scale[0], scale[1], tie[3], tie[4]);

        _people = new float[_width * _height];
        if (tiff.IsTiled())
        {
            int tileWidth = tiff.GetField(TiffTag.TILEWIDTH)[0].ToInt(), tileHeight = tiff.GetField(TiffTag.TILELENGTH)[0].ToInt();
            var tile = new byte[tiff.TileSize()];
            for (var top = 0; top < _height; top += tileHeight)
                for (var left = 0; left < _width; left += tileWidth)
                {
                    tiff.ReadTile(tile, 0, left, top, 0, 0);
                    for (var y = 0; y < Math.Min(tileHeight, _height - top); y++)
                        Buffer.BlockCopy(tile, y * tileWidth * 4, _people, ((top + y) * _width + left) * 4, Math.Min(tileWidth, _width - left) * 4);
                }
        }
        else
        {
            var line = new byte[tiff.ScanlineSize()];
            for (var row = 0; row < _height; row++)
            {
                tiff.ReadScanline(line, row);
                Buffer.BlockCopy(line, 0, _people, row * _width * 4, _width * 4);
            }
        }
    }

    /// <summary>People per pixel of the grid, assuming an even spread inside each population cell.</summary>
    public double PeopleIn(GridSpec grid, Func<int, bool> include)
    {
        var share = grid.PixelWidth * grid.PixelHeight / (_cellWidth * _cellHeight);
        double total = 0;
        for (var row = 0; row < grid.Height; row++)
        {
            var y = (int)Math.Floor((_north - grid.Latitude(row)) / _cellHeight);
            if (y < 0 || y >= _height) continue;
            for (var column = 0; column < grid.Width; column++)
            {
                if (!include(row * grid.Width + column)) continue;
                var x = (int)Math.Floor((grid.Longitude(column) - _west) / _cellWidth);
                if (x >= 0 && x < _width && _people[y * _width + x] > 0) total += _people[y * _width + x] * share;
            }
        }
        return total;
    }
}

internal sealed class SilentTiffErrors : TiffErrorHandler
{
    public override void WarningHandler(Tiff tif, string method, string format, params object[] args) { }
    public override void WarningHandlerExt(Tiff tif, object clientData, string method, string format, params object[] args) { }
}
