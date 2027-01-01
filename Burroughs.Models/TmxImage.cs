using System;
using System.Buffers.Binary;
using System.IO;

namespace Burroughs.Models;

/// <summary>Le vecchie immagini Atlus (.tmx) coi pixel a 4 bit. Sul 3DS ne resta qualcuna, come il fumo dei passi. L'opacità lì va da 0 a 128.</summary>
public static class TmxImage
{
    private const int Head = 0x40, Colours = 16;

    public static byte[] ToPng(ReadOnlySpan<byte> data)
    {
        if (data.Length < Head || !data[8..].StartsWith("TMX0"u8) || data[0x16] != 0x14) throw new InvalidDataException("Non è una TMX a 4 bit.");
        int width = BinaryPrimitives.ReadUInt16LittleEndian(data[0x12..]), height = BinaryPrimitives.ReadUInt16LittleEndian(data[0x14..]);
        var palette = data.Slice(Head, Colours * 4);
        var pixels = data[(Head + Colours * 4)..];
        if (pixels.Length < width * height / 2) throw new InvalidDataException("TMX troncata.");
        var rgba = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            var c = palette.Slice((pixels[i / 2] >> 4 * (i & 1) & 15) * 4, 4);
            c[..3].CopyTo(rgba.AsSpan(i * 4));
            rgba[i * 4 + 3] = (byte)Math.Min(255, c[3] * 2);
        }
        return Png.Encode(rgba, width, height);
    }
}
