using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Burroughs.Formats;

/// <summary>A color, from 0 to 1.</summary>
public readonly record struct Tone(float R, float G, float B, float A)
{
    public static readonly Tone White = new(1, 1, 1, 1);
}

/// <summary>
/// How a cutout is colored: a size of its own, if the cutout has none, and a color per corner.
/// </summary>
/// <param name="Corners">Around: top left, bottom left, bottom right, top right. Shaded cutouts tell it.</param>
/// <param name="Flat">Color only: the cutout can point to a whole texture too, but the game does not use it.</param>
public sealed record SpritePaint(int Width, int Height, float Alpha, Tone[] Corners, bool Flat = false);

/// <summary>
/// A cutout of the interface.
/// </summary>
/// <param name="Texture">Position in <see cref="SpriteTable.Textures"/>.</param>
/// <param name="X">Where it starts in the texture; width and height 0 mean "no texture, only color".</param>
/// <param name="OffsetX">How far to move it from the point where it is drawn.</param>
public sealed record SpritePart(int Texture, int X, int Y, int Width, int Height, int OffsetX, int OffsetY, bool FlipX, bool FlipY, SpritePaint? Paint, int Flags)
{
    public bool Plain => Width == 0 || Height == 0 || Paint is { Flat: true };
}

/// <summary>
/// The cutouts of a family of interface textures (tex/NAME.ttd, textures in tex/stex/NAME/). A cutout is called by its number, counted over the whole family. Read
/// as 0x002C5B04 does.
/// </summary>
public sealed class SpriteTable
{
    private const int PaintSize = 0x50, PartSize = 20, TextureSize = 16;

    public string Name { get; private init; } = "";
    public IReadOnlyList<string> Textures { get; private init; } = Array.Empty<string>();
    /// <summary>
    /// The cutouts, with their number. Several textures can claim the same cutout (of 613 drawings in devbu, 167 have none of their own): here each carries the
    /// name of the last one that claims it, and those of the others are repeated at the end, after the originals. Starting from a texture, use <see
    /// cref="Numbered"/>.
    /// </summary>
    public IReadOnlyList<SpritePart> Parts { get; private init; } = Array.Empty<SpritePart>();
    private (int First, int Count)[] _own = Array.Empty<(int, int)>();

    /// <summary>A cutout with the game's number: a thousand per texture (0x002BF6D0, 0x0024C3F8). -1 if it does not exist.</summary>
    public int Numbered(int number) => number >= 0 && number / 1000 < _own.Length && _own[number / 1000] is var own && number % 1000 < own.Count ? own.First + number % 1000 : -1;

    public static SpriteTable Parse(ReadOnlySpan<byte> d)
    {
        if (d.Length < 0x30 || !d.StartsWith("20"u8)) throw new InvalidDataException("Not a table of clips.");
        int I(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadInt32LittleEndian(s[at..]);
        short S(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadInt16LittleEndian(s[at..]);
        float F(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadSingleLittleEndian(s[at..]);
        int paintsAt = I(d, 0x14), paintCount = I(d, 0x18), partsAt = I(d, 0x1C), partCount = I(d, 0x20), texturesAt = I(d, 0x24), textureCount = I(d, 0x28), namesAt = I(d, 0x2C);
        Fits(d, paintsAt, paintCount, PaintSize);
        Fits(d, partsAt, partCount, PartSize);
        Fits(d, texturesAt, textureCount, TextureSize);

        var paints = new SpritePaint[paintCount];
        for (int i = 0; i < paintCount; i++)
        {
            var p = d.Slice(paintsAt + i * PaintSize, PaintSize);
            var corners = new Tone[4];
            for (int c = 0; c < 4; c++) corners[c] = new Tone(F(p, 0x10 + c * 16), F(p, 0x14 + c * 16), F(p, 0x18 + c * 16), F(p, 0x1C + c * 16));
            paints[i] = new SpritePaint(S(p, 0), S(p, 2), F(p, 8), corners, I(p, 4) == 1);
        }
        var parts = new SpritePart[partCount];
        var names = new string[textureCount];
        var own = new (int First, int Count)[textureCount];
        for (int t = 0; t < textureCount; t++)
        {
            var r = d.Slice(texturesAt + t * TextureSize, TextureSize);
            int first = I(r, 0), name = namesAt + I(r, 8), count = I(r, 12) & 0xFF;
            // The count is in a single byte: 461 cutouts become 205. The real one goes up to the next texture, which is not always the next row.
            int next = partCount;
            for (int k = 0; k < textureCount; k++) if (I(d, texturesAt + k * TextureSize) is var other && other > first && other < next) next = other;
            if ((next - first & 0xFF) == count) count = next - first;
            if (first < 0 || count < 0 || first + count > partCount || name < namesAt || name >= d.Length) throw new InvalidDataException($"Texture {t} outside the table.");
            var text = d[name..];
            int end = text.IndexOf((byte)0);
            own[t] = (first, count);
            names[t] = Encoding.ASCII.GetString(end < 0 ? text : text[..end]);
            for (int i = first; i < first + count; i++)
            {
                var p = d.Slice(partsAt + i * PartSize, PartSize);
                int paint = I(p, 12);
                if (paint >= paintCount) throw new InvalidDataException($"Clip {i} uses a missing color.");
                parts[i] = new SpritePart(t, S(p, 0), S(p, 2), S(p, 4) & 0x7FFF, S(p, 6) & 0x7FFF, S(p, 8), S(p, 10), S(p, 4) < 0, S(p, 6) < 0, paint < 0 ? null : paints[paint], I(p, 16));
            }
        }
        for (int i = 0; i < partCount; i++) if (parts[i] == null) throw new InvalidDataException($"Clip {i} has no texture.");
        var all = new List<SpritePart>(parts);
        for (int t = 0; t < textureCount; t++)
        {
            var (first, count) = own[t];
            if (Array.TrueForAll(parts[first..(first + count)], p => p.Texture == t)) continue;
            own[t] = (all.Count, count);
            for (int i = first; i < first + count; i++) all.Add(parts[i] with { Texture = t });
        }
        var title = d.Slice(4, 16);
        int stop = title.IndexOf((byte)0);
        return new SpriteTable { Name = Encoding.ASCII.GetString(stop < 0 ? title : title[..stop]), Textures = names, Parts = all, _own = own };
    }

    private static void Fits(ReadOnlySpan<byte> d, int at, int count, int size)
    {
        if (at < 0 || count < 0 || at + (long)count * size > d.Length) throw new InvalidDataException("Truncated table of clips.");
    }
}

/// <summary>A group of cutouts to draw together (tex/NAMEGroupTable.tgd).</summary> <param name="Items">Number of the cutout in its texture, and offset.</param>
public sealed record SpriteGroup(int Id, (int Part, int X, int Y)[] Items)
{
    /// <summary>The same cutouts with the game's number, a thousand per texture (0x002BF558): for sheets that have more than one.</summary>
    public int[] Numbers { get; init; } = Array.Empty<int>();

    public static SpriteGroup[] ReadAll(ReadOnlySpan<byte> d)
    {
        if (d.Length < 0x40) throw new InvalidDataException("Not a table of groups.");
        int count = BinaryPrimitives.ReadInt32LittleEndian(d[0x20..]), at = 0x40;
        if (count < 0 || count > d.Length) throw new InvalidDataException("Truncated table of groups.");
        var groups = new SpriteGroup[count];
        for (int i = 0; i < count; i++)
        {
            if (at + 12 > d.Length || at + 12 + d[at + 4] * 20 > d.Length) throw new InvalidDataException("Truncated table of groups.");
            var items = new (int, int, int)[d[at + 4]];
            var numbers = new int[items.Length];
            for (int k = 0; k < items.Length; k++)
            {
                var x = d.Slice(at + 12 + k * 20, 20);
                numbers[k] = BinaryPrimitives.ReadInt32LittleEndian(x) * 1000 + BinaryPrimitives.ReadInt32LittleEndian(x[4..]);
                items[k] = (BinaryPrimitives.ReadInt32LittleEndian(x[4..]), BinaryPrimitives.ReadInt32LittleEndian(x[8..]), BinaryPrimitives.ReadInt32LittleEndian(x[12..]));
            }
            groups[i] = new SpriteGroup(d[at], items) { Numbers = numbers };
            at += 12 + items.Length * 20;
        }
        return groups;
    }
}
