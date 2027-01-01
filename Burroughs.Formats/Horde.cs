using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>Una delle figure di una schiera, nello spazio 3D della battaglia.</summary>
/// <param name="Art">Il disegno: battle/devil/en{Art:000}.bin.</param>
/// <param name="Shade">Il suo colore, da 0 a 1: chi sta dietro è più scuro. Il gioco ne fa la media con la luce del posto.</param>
/// <param name="Scale">Quanto è grande un suo pixel.</param>
/// <param name="Row">La fila, 0 davanti.</param>
public readonly record struct HordeFigure(int Art, Vector3 Shade, float Scale, Vector3 At, int Row, int Column);

/// <summary>
/// I nemici fatti di tante figure insieme, le Horde: un combattente solo, con una disposizione in battle/arngmt/{fila}_{numero}.earg.
/// Quale, lo dicono i byte +0x9E e +0x9F di NKMBaseTable 1 (0x003343DC). Letta come fanno 0x002FE358 e 0x0033445C.
/// </summary>
public static class Horde
{
    /// <summary>Le figure che restano comunque in piedi finché la schiera è viva.</summary>
    public const int Last = 3;

    private const int FigureSize = 32;

    /// <summary>La disposizione di ogni demone, o null se è una figura sola.</summary>
    public static string?[] Files(TbcrFile baseTable) => Enumerable.Range(0, baseTable.Tables[1].RowCount).Select(i =>
    {
        var r = baseTable.Tables[1].Row(i);
        return r[0x9E] == 0 && r[0x9F] == 0 ? null : $"{r[0x9E]:00}_{r[0x9F]:00}.earg";
    }).ToArray();

    /// <summary>Il centro della schiera, dove escono i numeri (0x0023CF5C): dalla versione 1300 è in testa al file. Null nelle altre.</summary>
    public static Vector3? Middle(ReadOnlySpan<byte> file, float depth = 0)
    {
        if (file.Length < 16 || !file[4..].StartsWith("1300"u8) || BinaryPrimitives.ReadUInt16LittleEndian(file[8..]) is var at && at + 12 > file.Length) return null;
        float F(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadSingleLittleEndian(b[o..]);
        return new Vector3(F(file, at), F(file, at + 4), F(file, at + 8) + depth);
    }

    public static HordeFigure[] Parse(ReadOnlySpan<byte> file, float depth = 0)
    {
        if (file.Length < 16) throw new InvalidDataException("Troppo corto per una schiera.");
        int version = 0;
        foreach (byte c in file.Slice(4, 4))
        {
            if (c is < (byte)'0' or > (byte)'9') throw new InvalidDataException("Versione della schiera illeggibile.");
            version = version * 10 + c - '0';
        }
        if (file[10] != 1) throw new InvalidDataException($"Schiera di tipo {file[10]}, atteso 1.");
        // in testa ci sono i numeri con cui l'ha composta chi disegnava: le figure sono già tutte scritte dopo
        int head = (version >= 1300 ? 0xF0 : 0xD8) + (version >= 1100 ? 4 : 0);
        int at = BinaryPrimitives.ReadUInt16LittleEndian(file[8..]), size = BinaryPrimitives.ReadInt32LittleEndian(file[12..]);
        if (at < 16 || size < head || at + (long)size > file.Length) throw new InvalidDataException("Schiera troncata.");
        var all = new HordeFigure[(size - head) / FigureSize];
        for (int i = 0; i < all.Length; i++)
        {
            var r = file.Slice(at + head + i * FigureSize, FigureSize);
            float F(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadSingleLittleEndian(b[o..]);
            all[i] = new HordeFigure(BinaryPrimitives.ReadInt32LittleEndian(r), new Vector3(r[11], r[10], r[9]) / 255, F(r, 12),
                new Vector3(F(r, 16), version >= 1200 ? 0 : F(r, 20), F(r, 24) + depth), // dalla 1200 l'altezza scritta non conta
                BinaryPrimitives.ReadUInt16LittleEndian(r[28..]), BinaryPrimitives.ReadUInt16LittleEndian(r[30..]));
        }
        return all;
    }

    /// <summary>
    /// L'ordine in campo: davanti a tutte va il capofila, quello della prima fila più vicino al mezzo, che si scambia di posto con chi c'era (0x003348AC).
    /// È lui il nemico: i numeri e gli effetti stanno su di lui.
    /// </summary>
    public static HordeFigure[] Lined(IEnumerable<HordeFigure> all)
    {
        var line = all.ToArray();
        if (line.Length == 0) return line;
        int front = line.Min(f => f.Row);
        for (int i = 1; i < line.Length; i++)
            if (line[i].Row == front && (line[0].Row != front || line[0].At.X * line[0].At.X > line[i].At.X * line[i].At.X)) (line[0], line[i]) = (line[i], line[0]);
        return line;
    }

    /// <summary>In che ordine arrivano: prima chi è più vicino al mezzo, e ogni fila dietro conta come dieci unità in più (0x0019D6CC).</summary>
    public static int[] Coming(System.Collections.Generic.IReadOnlyList<HordeFigure> all) =>
        Enumerable.Range(0, all.Count).OrderBy(i => (all[i].At + new Vector3(0, 0, all[i].Row * 10)).Length()).ToArray();

    /// <summary>
    /// In che ordine se ne vanno: prima le più lontane dal centro (0x001920C8), e il capofila, che è il primo, per ultimo (0x002556CC). Ogni fila conta
    /// come se stesse dieci unità più avanti, e le distanze si confrontano al centesimo.
    /// </summary>
    public static int[] Leaving(IReadOnlyList<HordeFigure> all) => Enumerable.Range(0, all.Count).OrderBy(i => i == 0).ThenByDescending(i =>
    {
        var at = all[i].At;
        return MathF.Round((at + new Vector3(0, 0, all[i].Row * 10)).Length() * 100);
    }).ToArray();

    /// <summary>
    /// Quante figure restano: mai meno di una su dieci né di tre (0x002555AC). Tornava già coi 28 colpi misurati in Pocky.
    /// </summary>
    public static int Left(int figures, int hp, int maxHp)
    {
        int least = Math.Max(Last, figures / 10);
        return hp <= 0 ? 0 : Math.Min(figures, Math.Max(least, (int)((figures + (long)least) * hp / Math.Max(1, maxHp))));
    }
}
