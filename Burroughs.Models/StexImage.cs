using System;
using System.Buffers.Binary;
using System.IO;
using SPICA.Formats.CtrH3D.Texture;
using SPICA.PICA.Commands;

namespace Burroughs.Models;

/// <summary>Le texture Atlus (.stex): un'intestazione da 0x80 byte davanti ai pixel del 3DS.</summary>
public sealed record StexImage(int Width, int Height, byte[] Rgba)
{
    public static bool IsStex(ReadOnlySpan<byte> data) => data.StartsWith("STEX"u8);

    public byte[] ToPng() => Png.Encode(Rgba, Width, Height);

    public static StexImage Parse(ReadOnlySpan<byte> data)
    {
        if (!IsStex(data) || data.Length < 0x24) throw new InvalidDataException("Non è una texture STEX.");
        int width = I32(data, 0x0C), height = I32(data, 0x10), at = I32(data, 0x20);
        int type = I32(data, 0x14), layout = I32(data, 0x18);
        var format = (layout, type) switch
        {
            (0x6752, 0x1401) => PICATextureFormat.RGBA8,
            (0x6754, 0x1401) => PICATextureFormat.RGB8,
            (0x6752, 0x8034) => PICATextureFormat.RGBA5551,
            (0x6754, 0x8363) => PICATextureFormat.RGB565,
            (0x6752, 0x8033) => PICATextureFormat.RGBA4,
            (0x6758, 0x1401) => PICATextureFormat.LA8,
            (0x6757, 0x1401) => PICATextureFormat.L8,
            (0x6756, 0x1401) => PICATextureFormat.A8,
            (0x6758, 0x6760) => PICATextureFormat.LA4,
            (0x6757, 0x6761) => PICATextureFormat.L4,
            (0x6756, 0x6761) => PICATextureFormat.A4,
            (0x675A, _) => PICATextureFormat.ETC1,
            (0x675B, _) => PICATextureFormat.ETC1A4,
            _ => throw new InvalidDataException($"Formato di pixel sconosciuto: {layout:X4}, {type:X4}."),
        };
        // La misura scritta nell'intestazione a volte è più grande dei dati: si calcola dal formato.
        if (width is < 8 or > 2048 || height is < 8 or > 2048) throw new InvalidDataException($"Texture da {width}x{height}.");
        long size = GlbWriter.SizeOf(format, width, height);
        if (at < 0 || at + size > data.Length) throw new InvalidDataException("Mancano dei pixel.");
        var texture = new H3DTexture { Name = "stex", Width = width, Height = height, Format = format, RawBuffer = data.Slice(at, (int)size).ToArray() };
        return new StexImage(width, height, GlbWriter.Pixels(texture).Pixels);
    }

    private static int I32(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadInt32LittleEndian(s[at..]);
}
