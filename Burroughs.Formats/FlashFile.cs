using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace Burroughs.Formats;

/// <summary>A color that changes along a life, with two stops at most in between (0x002698F4). From 0 to 1.</summary>
public sealed record FlashTint(Vector4 From, Vector4 To, (Vector4 Colour, float At)[] Stops)
{
    public Vector4 Now(int step, int life) => FlashSpan.Walk(step, life, From, To, Stops, Vector4.Lerp);
}

/// <summary>A number that changes in the same way (0x00269768).</summary>
public sealed record FlashSpan(float From, float To, (float Value, float At)[] Stops)
{
    public float Now(int step, int life) => Walk(step, life, From, To, Stops, (a, b, share) => a + (b - a) * share);

    internal static T Walk<T>(int step, int life, T from, T to, (T Value, float At)[] stops, Func<T, T, float, T> mix)
    {
        if (life <= 0) return from;
        int since = 0;
        foreach (var (value, at) in stops)
        {
            int until = (int)(life * at);
            if (step < until) return mix(from, value, (step - since) / (float)(until - since));
            (from, since) = (value, until);
        }
        return life > since ? mix(from, to, Math.Min(1, (step - since) / (float)(life - since))) : to;
    }
}

/// <summary>The kinds of figure in the terminal's four flashes, with the names that they have in the effect editor.</summary>
public enum FlashKind
{
    Smoke = 0x101, Spark = 0x102, Orbit = 0x104, Screen = 0x502, Board = 0x701, Rays = 0xA01, Beams = 0xA04, Shards = 0xA05, Ring = 0xC01, Crown = 0xC02, Arcs = 0xD03, Swirl = 0xF04, Bands = 0x1003,
}

/// <summary>
/// A figure of an effect: when it starts, where it is, how it is turned and enlarged. Its numbers are read by their place in the file.
/// </summary>
/// <param name="Picture">The picture `effect/tex/be_NNNN`, counting from zero.</param>
/// <param name="Film">The pictures that it carries, one after the other; empty if it uses <paramref name="Picture"/>.</param>
public sealed record FlashNode(FlashKind Kind, string Name, int Start, Vector3 At, Quaternion Facing, float Zoom, byte[] Data, int Picture, FlashFrame[] Film)
{
    /// <summary>It ignores its own turn and faces the viewer (bit 0x20 of +0x68).</summary>
    public bool Faces { get; init; }
    /// <summary>The effect that its particles carry (kind 5 at +0x1C of the data; 0x0030F244).</summary>
    public FlashNode? Inner { get; init; }

    public int Whole(int at) => BinaryPrimitives.ReadInt32LittleEndian(Data.AsSpan(at));
    public float Real(int at) => BinaryPrimitives.ReadSingleLittleEndian(Data.AsSpan(at));
    public bool Yes(int at) => Data[at] != 0;
    public Vector4 Colour(int at) => new Vector4(Data[at], Data[at + 1], Data[at + 2], Data[at + 3]) / 255;

    public FlashTint Tint(int at)
    {
        var stops = new List<(Vector4, float)>();
        for (int i = 0; i < Math.Min((int)Data[at], 2); i++) stops.Add((Colour(at + 0xC + 8 * i), Real(at + 0x10 + 8 * i)));
        return new(Colour(at + 4), Colour(at + 8), stops.ToArray());
    }

    public FlashSpan Span(int at)
    {
        var stops = new List<(float, float)>();
        for (int i = 0; i < Math.Min((int)Data[at], 2); i++) stops.Add((Real(at + 0x14 + 8 * i), Real(at + 0x18 + 8 * i)));
        return new(Real(at + 4), Real(at + 8), stops.ToArray());
    }

    /// <summary>A point of the figure, in the effect's space.</summary>
    public Vector3 Place(Vector3 own) => At + Vector3.Transform(own * Zoom, Facing);
}

/// <summary>
/// A whole effect (`effect_editor/*.EPL`; 0x002A51DC): number of nodes at 0x80, where they start at 0x88, 192 bytes each. Names and places of each kind's fields
/// come from the editor left in the program (tables from 0x0044FEB0 to 0x0045E390).
/// </summary>
public static class FlashFile
{
    private const int Count = 0x80, First = 0x88, NodeSize = 192;

    public static IReadOnlyList<FlashNode> Read(byte[] file)
    {
        int I(int at) => BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at));
        float F(int at) => BinaryPrimitives.ReadSingleLittleEndian(file.AsSpan(at));
        // The file starts with an offset that applies to every part (measured in the original: the trails of the second flash turn around node + header + place of
        // the flash).
        var all = new List<FlashNode>();
        // Inside there is only the data, without a node: whoever carries it gives it place and size.
        FlashNode Within(int p) => new((FlashKind)(I(p + 4) << 8 | I(p + 0xC)), "", 0, default, Quaternion.Identity, 1, file[(p + I(p + 0x10))..(p + I(p + 0x10) + I(p + 0x14))],
            I(p + 0x20) > 0 && I(p + 0x24) == 4 ? I(p + I(p + 0x20)) : 0, Array.Empty<FlashFrame>());
        for (int i = 0; i < I(Count); i++)
        {
            int o = I(First) + NodeSize * i, p = I(o + 0x90);
            int kind = I(p + 4) << 8 | I(p + 0xC), data = p + I(p + 0x10);
            // With bit 2 it uses another node's picture.
            int from = (I(o + 0x98) & 2) != 0 ? I(I(First) + NodeSize * I(o + 0x94) + 0x90) : p, image = I(from + 0x20) == 0 ? 0 : from + I(from + 0x20);
            var film = image > 0 && image + 4 <= file.Length && Encoding.ASCII.GetString(file, image, 4) == "TLP0" ? FlashFrame.ReadPack(file, image) : Array.Empty<FlashFrame>();
            all.Add(new((FlashKind)kind, Encoding.ASCII.GetString(file, o + 0x9C, 8).TrimEnd('\0'), I(o + 0x80), new(F(0) + F(o + 0x40), F(4) + F(o + 0x44), F(8) + F(o + 0x48)),
                Quaternion.Conjugate(new(F(o + 0x50), F(o + 0x54), F(o + 0x58), F(o + 0x5C))), F(o + 0x60), file[data..(data + I(p + 0x14))],
                film.Length == 0 && image > 0 && I(from + 0x24) == 4 ? Own((FlashKind)kind) ?? I(image) : 0, film) { Faces = (I(o + 0x68) & 0x20) != 0, Inner = I(p + 0x1C) == 5 && I(p + 0x20) > 0 ? Within(p + I(p + 0x20)) : null });
        }
        return all;
    }

    /// <summary>
    /// Rays and bands discard the number written in the file and always use their own picture (0x002D1674, then 0x00324420, 0x00321590 and 0x00316C24).
    /// </summary>
    private static int? Own(FlashKind kind) => kind switch { FlashKind.Beams => 0x12, FlashKind.Shards => 0x13, FlashKind.Bands => 0x14, _ => null };
}

/// <summary>The pictures that the smoke of the flashes carries: 256 colors, a palette shuffled in blocks of eight, transparency from 0 to 128.</summary>
public sealed record FlashFrame(int Width, int Height, byte[] Rgba)
{
    private const int Head = 0x40, Palette = 1024, Indexed = 0x13;

    /// <summary>TLP0: how many at +4, then a sixteen-byte row for each; every picture starts at its TMX0, eight bytes after the beginning.</summary>
    internal static FlashFrame[] ReadPack(byte[] file, int at)
    {
        int many = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at + 4));
        var all = new List<FlashFrame>();
        for (int o = at + 16; all.Count < many && o + 4 <= file.Length; o += 4)
            if (file.AsSpan(o, 4).SequenceEqual("TMX0"u8) && Read(file, o - 8) is { } one) { all.Add(one); o += Head + Palette; }
        return all.ToArray();
    }

    private static FlashFrame? Read(byte[] file, int at)
    {
        int wide = BinaryPrimitives.ReadInt16LittleEndian(file.AsSpan(at + 0x12)), high = BinaryPrimitives.ReadInt16LittleEndian(file.AsSpan(at + 0x14));
        int colours = at + Head, dots = colours + Palette;
        if (file[at + 0x16] != Indexed || dots + wide * high > file.Length) return null;
        var rgba = new byte[wide * high * 4];
        for (int i = 0; i < wide * high; i++)
        {
            int n = file[dots + i], c = colours + 4 * (n & ~0x18 | (n & 8) << 1 | (n & 16) >> 1);
            for (int k = 0; k < 3; k++) rgba[i * 4 + k] = file[c + k];
            rgba[i * 4 + 3] = (byte)Math.Min(255, file[c + 3] * 2);
        }
        return new(wide, high, rgba);
    }
}
