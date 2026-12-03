using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace ClubLibertador.Api.Infrastructure.Media;

/// <summary>
/// Sample images for the seed, drawn in code (no third-party images): a solid-color 16:9 PNG with one large white letter, the
/// business's initial.
/// </summary>
public static class PlaceholderImage
{
    public const int Width = 1200;
    public const int Height = 675;

    private const int GlyphColumns = 5;
    private const int GlyphRows = 7;
    private const int Scale = 48;

    /// <summary>5×7 glyphs, one string per row, for A–Z.</summary>
    private static readonly string[] Glyphs =
    [
        "01110100011000111111100011000110001", "11110100011000111110100011000111110", "01110100011000010000100001000101110",
        "11110100011000110001100011000111110", "11111100001000011110100001000011111", "11111100001000011110100001000010000",
        "01110100011000010111100011000101111", "10001100011000111111100011000110001", "01110001000010000100001000010001110",
        "00111000100001000010000101001001100", "10001100101010011000101001001010001", "10000100001000010000100001000011111",
        "10001110111010110101100011000110001", "10001100011100110101100111000110001", "01110100011000110001100011000101110",
        "11110100011000111110100001000010000", "01110100011000110001101011001001101", "11110100011000111110101001001010001",
        "01111100001000001110000010000111110", "11111001000010000100001000010000100", "10001100011000110001100011000101110",
        "10001100011000110001100010101000100", "10001100011000110101101011010101010", "10001100010101000100010101000110001",
        "10001100010101000100001000010000100", "11111000010001000100010001000011111",
    ];

    /// <summary>A <see cref="Width"/>×<see cref="Height"/> PNG of <paramref name="color"/> with <paramref name="letter"/> (A–Z) centered.</summary>
    public static byte[] Png(string letter, (byte R, byte G, byte B) color)
    {
        var glyph = GlyphFor(letter);
        var rows = new byte[Height * ((Width * 3) + 1)];
        var left = (Width - (GlyphColumns * Scale)) / 2;
        var top = (Height - (GlyphRows * Scale)) / 2;
        for (var y = 0; y < Height; y++)
        {
            var row = y * ((Width * 3) + 1);
            for (var x = 0; x < Width; x++)
            {
                var ink = glyph is not null && IsInk(glyph, x - left, y - top);
                rows[row + 1 + (x * 3)] = ink ? (byte)255 : color.R;
                rows[row + 2 + (x * 3)] = ink ? (byte)255 : color.G;
                rows[row + 3 + (x * 3)] = ink ? (byte)255 : color.B;
            }
        }

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Height);
        header[8] = 8;
        header[9] = 2;
        WriteChunk(png, "IHDR", header);
        WriteChunk(png, "IDAT", Compress(rows));
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    private static string? GlyphFor(string letter)
    {
        var first = string.IsNullOrEmpty(letter) ? ' ' : char.ToUpperInvariant(letter[0]);
        return first is >= 'A' and <= 'Z' ? Glyphs[first - 'A'] : null;
    }

    private static bool IsInk(string glyph, int x, int y) =>
        x >= 0 && y >= 0 && x < GlyphColumns * Scale && y < GlyphRows * Scale
        && glyph[((y / Scale) * GlyphColumns) + (x / Scale)] == '1';

    private static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    private static void WriteChunk(Stream png, string type, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        png.Write(number);
        var typeAndData = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type, typeAndData);
        data.CopyTo(typeAndData, 4);
        png.Write(typeAndData);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc32(typeAndData));
        png.Write(number);
    }

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }
}
