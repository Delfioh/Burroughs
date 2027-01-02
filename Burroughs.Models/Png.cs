using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;

namespace Burroughs.Models;

/// <summary>32-bit PNG, without System.Drawing (which exists only on Windows).</summary>
public static class Png
{
    private static readonly uint[] Crc = MakeCrc();

    /// <param name="rgba">Righe dall'alto in basso.</param>
    public static byte[] Encode(byte[] rgba, int width, int height)
    {
        if (rgba.Length < width * height * 4) throw new ArgumentException("Not enough pixels.", nameof(rgba));
        using var body = new MemoryStream();
        using (var z = new ZLibStream(body, CompressionLevel.Optimal, leaveOpen: true))
            for (int y = 0; y < height; y++)
            {
                z.WriteByte(0);
                z.Write(rgba, y * width * 4, width * 4);
            }

        using var png = new MemoryStream();
        png.Write(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10 });
        Span<byte> head = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(head, width);
        BinaryPrimitives.WriteInt32BigEndian(head[4..], height);
        head[8] = 8;  // bit per canale
        head[9] = 6;  // RGBA
        head[10] = head[11] = head[12] = 0;
        Chunk(png, "IHDR"u8, head);
        Chunk(png, "IDAT"u8, body.ToArray());
        Chunk(png, "IEND"u8, default);
        return png.ToArray();
    }

    private static void Chunk(Stream to, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> n = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(n, data.Length);
        to.Write(n);
        to.Write(type);
        to.Write(data);
        uint crc = uint.MaxValue;
        foreach (byte b in type) crc = Crc[(crc ^ b) & 255] ^ (crc >> 8);
        foreach (byte b in data) crc = Crc[(crc ^ b) & 255] ^ (crc >> 8);
        BinaryPrimitives.WriteUInt32BigEndian(n, ~crc);
        to.Write(n);
    }

    private static uint[] MakeCrc()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[i] = c;
        }
        return table;
    }
}
