using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Eden.Gameplay.Exploration;

namespace Eden.Protocol.Exploration;

public sealed record DiscoverySampleOrigin(Uri Origin)
{
    public const string AssetRoot = "/discovery-training/v1/";

    public string Address(int key) => new Uri(Origin, AssetRoot + FormattableString.Invariant($"{key}.png")).AbsoluteUri;
}

public static class DiscoverySampleAsset
{
    private const int Width = DiscoveryTraining.ImageSize;
    private const int Stride = 1 + Width * 3;
    private const int GridSpacing = Width / 6;
    private const uint CrcPolynomial = 0xEDB88320;

    public static byte[] Png(int key)
    {
        var sample = DiscoveryTraining.Sample(key);
        byte[] pixels = new byte[Width * Stride];
        for (int y = 0; y < Width; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                bool grid = x % GridSpacing == 0 || y % GridSpacing == 0;
                Pixel(x, y, grid ? (byte)48 : (byte)16, grid ? (byte)63 : (byte)25, grid ? (byte)83 : (byte)40);
            }
        }
        foreach (var point in sample.Dots)
        {
            int x = (int)Math.Round(point.X * (Width - 1));
            int y = (int)Math.Round(point.Y * (Width - 1));
            Pixel(x, y, 117, 218, 238);
            Pixel(x + 1, y, 77, 148, 192);
        }

        using MemoryStream output = new();
        output.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Span<byte> header = stackalloc byte[13];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header, Width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], Width);
        header[8] = 8;
        header[9] = 2;
        WriteChunk(output, "IHDR", header);
        using MemoryStream compressed = new();
        using (ZLibStream deflate = new(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            deflate.Write(pixels);
        }
        WriteChunk(output, "IDAT", compressed.GetBuffer().AsSpan(0, checked((int)compressed.Length)));
        WriteChunk(output, "IEND", []);
        return output.ToArray();

        void Pixel(int x, int y, byte red, byte green, byte blue)
        {
            int offset = y * Stride + x * 3 + 1;
            pixels[offset] = red;
            pixels[offset + 1] = green;
            pixels[offset + 2] = blue;
        }
    }

    private static void WriteChunk(Stream output, string name, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        output.Write(number);
        byte[] type = Encoding.ASCII.GetBytes(name);
        output.Write(type);
        output.Write(data);
        uint crc = Checksum(Checksum(uint.MaxValue, type), data) ^ uint.MaxValue;
        BinaryPrimitives.WriteUInt32BigEndian(number, crc);
        output.Write(number);
    }

    private static uint Checksum(uint crc, ReadOnlySpan<byte> bytes)
    {
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc >> 1) ^ ((crc & 1) != 0 ? CrcPolynomial : 0);
            }
        }
        return crc;
    }
}
