using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace FloodDestruction.Services.Imagery;

/// <summary>Reads the band-first arrays (NumPy .npy) returned by the Planetary Computer data API.</summary>
public static partial class NpyReader
{
    public static (int Bands, int Height, int Width, float[] Values) Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 10 || bytes[0] != 0x93 || !bytes[1..6].SequenceEqual("NUMPY"u8))
            throw new InvalidDataException("The imagery service did not return a numeric array.");
        var wide = bytes[6] >= 2;
        var headerLength = wide ? BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]) : BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]);
        var headerStart = wide ? 12 : 10;
        var header = Encoding.ASCII.GetString(bytes.Slice(headerStart, headerLength));
        var match = HeaderPattern().Match(header);
        if (!match.Success || header.Contains("'fortran_order': True"))
            throw new InvalidDataException($"Unsupported array layout: {header.Trim()}");

        var bands = int.Parse(match.Groups["b"].Value);
        var height = int.Parse(match.Groups["h"].Value);
        var width = int.Parse(match.Groups["w"].Value);
        var body = bytes[(headerStart + headerLength)..];
        var values = new float[bands * height * width];
        switch (match.Groups["type"].Value)
        {
            case "<f4": MemoryMarshal.Cast<byte, float>(body)[..values.Length].CopyTo(values); break;
            case "|u1": for (var i = 0; i < values.Length; i++) values[i] = body[i]; break;
            case "<u2": for (var i = 0; i < values.Length; i++) values[i] = BinaryPrimitives.ReadUInt16LittleEndian(body[(i * 2)..]); break;
            case "<i2": for (var i = 0; i < values.Length; i++) values[i] = BinaryPrimitives.ReadInt16LittleEndian(body[(i * 2)..]); break;
            case var type: throw new InvalidDataException($"Unsupported array type {type}.");
        }
        return (bands, height, width, values);
    }

    [GeneratedRegex(@"'descr': '(?<type>[^']+)'.*'shape': \((?<b>\d+), (?<h>\d+), (?<w>\d+)\)")]
    private static partial Regex HeaderPattern();
}
