using System.IO.Compression;
using System.Runtime.InteropServices;

namespace FloodDestruction.Services.Analysis;

/// <summary>Files on disk: rendered map layers per analysis and cached reference rasters.</summary>
public sealed class AnalysisStorage(IHostEnvironment environment, IConfiguration configuration)
{
    private readonly string _root = configuration["Storage:Path"] is { Length: > 0 } path
        ? path : Path.Combine(environment.ContentRootPath, "App_Data");

    public string UploadFolder => Directory.CreateDirectory(Path.Combine(_root, "uploads")).FullName;
    public string KeyFolder => Directory.CreateDirectory(Path.Combine(_root, "keys")).FullName;

    public string LayerPath(Guid analysis, string layer) => Path.Combine(_root, "analyses", analysis.ToString("N"), layer + ".png");

    public void CreateFolder(Guid analysis) => Directory.CreateDirectory(Path.GetDirectoryName(LayerPath(analysis, "x"))!);

    public void Delete(Guid analysis)
    {
        var folder = Path.GetDirectoryName(LayerPath(analysis, "x"))!;
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    /// <summary>Reference rasters do not change, so they are downloaded once per district.</summary>
    public async Task<float[]> CachedAsync(string key, int count, Func<Task<float[]>> load, CancellationToken ct)
    {
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "cache")).FullName, key + ".bin.gz");
        var values = new float[count];
        if (File.Exists(path))
        {
            await using var stream = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
            stream.ReadExactly(MemoryMarshal.AsBytes(values.AsSpan()));
            return values;
        }

        values = await load();
        var temporary = path + ".tmp";
        await using (var stream = new GZipStream(File.Create(temporary), CompressionLevel.Fastest))
            stream.Write(MemoryMarshal.AsBytes(values.AsSpan()));
        File.Move(temporary, path, overwrite: true);
        return values;
    }
}
