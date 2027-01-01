using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace Burroughs.Formats;

/// <summary>Un colore che cambia lungo una vita, con al più due tappe in mezzo (0x002698F4). Da 0 a 1.</summary>
public sealed record FlashTint(Vector4 From, Vector4 To, (Vector4 Colour, float At)[] Stops)
{
    public Vector4 Now(int step, int life) => FlashSpan.Walk(step, life, From, To, Stops, Vector4.Lerp);
}

/// <summary>Un numero che cambia allo stesso modo (0x00269768).</summary>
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

/// <summary>I generi di figure che stanno nei quattro lampi del terminale, col nome che hanno nell'editor degli effetti.</summary>
public enum FlashKind
{
    Smoke = 0x101, Spark = 0x102, Orbit = 0x104, Screen = 0x502, Board = 0x701, Rays = 0xA01, Beams = 0xA04, Shards = 0xA05, Ring = 0xC01, Crown = 0xC02, Arcs = 0xD03, Swirl = 0xF04, Bands = 0x1003,
}

/// <summary>Una figura di un effetto: quando comincia, dov'è, com'è voltata e quanto è ingrandita. I suoi numeri si leggono dal posto che hanno nel file.</summary>
/// <param name="Picture">L'immagine `effect/tex/be_NNNN`, contando da zero.</param>
/// <param name="Film">Le immagini che si porta dentro, una dopo l'altra; vuoto se usa <paramref name="Picture"/>.</param>
public sealed record FlashNode(FlashKind Kind, string Name, int Start, Vector3 At, Quaternion Facing, float Zoom, byte[] Data, int Picture, FlashFrame[] Film)
{
    /// <summary>Lascia stare il suo verso e mostra la faccia a chi guarda (bit 0x20 di +0x68).</summary>
    public bool Faces { get; init; }
    /// <summary>L'effetto che le sue particelle portano in testa (tipo 5 a +0x1C dei dati; 0x0030F244).</summary>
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

    /// <summary>Un punto della figura, nel posto dell'effetto.</summary>
    public Vector3 Place(Vector3 own) => At + Vector3.Transform(own * Zoom, Facing);
}

/// <summary>
/// Un effetto intero (`effect_editor/*.EPL`; 0x002A51DC): quanti nodi a 0x80, dove cominciano a 0x88, 192 byte l'uno. I nomi e i posti dei campi di ogni genere li dice l'editor rimasto
/// nel programma (tabelle da 0x0044FEB0 a 0x0045E390).
/// </summary>
public static class FlashFile
{
    private const int Count = 0x80, First = 0x88, NodeSize = 192;

    public static IReadOnlyList<FlashNode> Read(byte[] file)
    {
        int I(int at) => BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at));
        float F(int at) => BinaryPrimitives.ReadSingleLittleEndian(file.AsSpan(at));
        // Il file comincia con uno spostamento, che vale per tutte le parti (misurato in Pocky: le scie del secondo lampo girano attorno a nodo + intestazione + posto del lampo).
        var all = new List<FlashNode>();
        // Dentro ci sono solo i dati, senza nodo: posto e misura glieli dà chi lo porta.
        FlashNode Within(int p) => new((FlashKind)(I(p + 4) << 8 | I(p + 0xC)), "", 0, default, Quaternion.Identity, 1, file[(p + I(p + 0x10))..(p + I(p + 0x10) + I(p + 0x14))],
            I(p + 0x20) > 0 && I(p + 0x24) == 4 ? I(p + I(p + 0x20)) : 0, Array.Empty<FlashFrame>());
        for (int i = 0; i < I(Count); i++)
        {
            int o = I(First) + NodeSize * i, p = I(o + 0x90);
            int kind = I(p + 4) << 8 | I(p + 0xC), data = p + I(p + 0x10);
            // Col bit 2 usa l'immagine di un altro nodo.
            int from = (I(o + 0x98) & 2) != 0 ? I(I(First) + NodeSize * I(o + 0x94) + 0x90) : p, image = I(from + 0x20) == 0 ? 0 : from + I(from + 0x20);
            var film = image > 0 && image + 4 <= file.Length && Encoding.ASCII.GetString(file, image, 4) == "TLP0" ? FlashFrame.ReadPack(file, image) : Array.Empty<FlashFrame>();
            all.Add(new((FlashKind)kind, Encoding.ASCII.GetString(file, o + 0x9C, 8).TrimEnd('\0'), I(o + 0x80), new(F(0) + F(o + 0x40), F(4) + F(o + 0x44), F(8) + F(o + 0x48)),
                Quaternion.Conjugate(new(F(o + 0x50), F(o + 0x54), F(o + 0x58), F(o + 0x5C))), F(o + 0x60), file[data..(data + I(p + 0x14))],
                film.Length == 0 && image > 0 && I(from + 0x24) == 4 ? Own((FlashKind)kind) ?? I(image) : 0, film) { Faces = (I(o + 0x68) & 0x20) != 0, Inner = I(p + 0x1C) == 5 && I(p + 0x20) > 0 ? Within(p + I(p + 0x20)) : null });
        }
        return all;
    }

    /// <summary>Raggi e fasce scartano il numero scritto nel file e usano sempre la loro immagine (0x002D1674, poi 0x00324420, 0x00321590 e 0x00316C24).</summary>
    private static int? Own(FlashKind kind) => kind switch { FlashKind.Beams => 0x12, FlashKind.Shards => 0x13, FlashKind.Bands => 0x14, _ => null };
}

/// <summary>Le immagini che il fumo dei lampi si porta dentro: 256 colori, una tavolozza mescolata a blocchi di otto, trasparenza da 0 a 128.</summary>
public sealed record FlashFrame(int Width, int Height, byte[] Rgba)
{
    private const int Head = 0x40, Palette = 1024, Indexed = 0x13;

    /// <summary>TLP0: quante a +4, poi una riga da sedici byte per ognuna; ogni immagine comincia al suo TMX0, otto byte dopo l'inizio.</summary>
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
