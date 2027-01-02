using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>
/// One of the figures of a horde, in the battle's 3D space.
/// </summary>
/// <param name="Art">The drawing: battle/devil/en{Art:000}.bin.</param>
/// <param name="Shade">Its color, from 0 to 1: those behind are darker. The game averages it with the light of the place.</param>
/// <param name="Scale">The size of one of its pixels.</param>
/// <param name="Row">The row, 0 in front.</param>
public readonly record struct HordeFigure(int Art, Vector3 Shade, float Scale, Vector3 At, int Row, int Column);

/// <summary>
/// Enemies made of many figures together, the Hordes: a single fighter, with a layout in battle/arngmt/{row}_{number}.earg. Bytes +0x9E and +0x9F of NKMBaseTable 1
/// say which (0x003343DC). Read as 0x002FE358 and 0x0033445C do.
/// </summary>
public static class Horde
{
    /// <summary>The figures that stay up in any case while the horde is alive.</summary>
    public const int Last = 3;

    private const int FigureSize = 32;

    /// <summary>The layout of each demon, or null if it is a single figure.</summary>
    public static string?[] Files(TbcrFile baseTable) => Enumerable.Range(0, baseTable.Tables[1].RowCount).Select(i =>
    {
        var r = baseTable.Tables[1].Row(i);
        return r[0x9E] == 0 && r[0x9F] == 0 ? null : $"{r[0x9E]:00}_{r[0x9F]:00}.earg";
    }).ToArray();

    /// <summary>The center of the horde, where the numbers come out (0x0023CF5C): from version 1300 it is at the head of the file. Null in the others.</summary>
    public static Vector3? Middle(ReadOnlySpan<byte> file, float depth = 0)
    {
        if (file.Length < 16 || !file[4..].StartsWith("1300"u8) || BinaryPrimitives.ReadUInt16LittleEndian(file[8..]) is var at && at + 12 > file.Length) return null;
        float F(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadSingleLittleEndian(b[o..]);
        return new Vector3(F(file, at), F(file, at + 4), F(file, at + 8) + depth);
    }

    public static HordeFigure[] Parse(ReadOnlySpan<byte> file, float depth = 0)
    {
        if (file.Length < 16) throw new InvalidDataException("Too short for a horde.");
        int version = 0;
        foreach (byte c in file.Slice(4, 4))
        {
            if (c is < (byte)'0' or > (byte)'9') throw new InvalidDataException("Unreadable horde version.");
            version = version * 10 + c - '0';
        }
        if (file[10] != 1) throw new InvalidDataException($"Horde of type {file[10]}, expected 1.");
        // at the head are the numbers that the artist composed it with: the figures are all written out after them
        int head = (version >= 1300 ? 0xF0 : 0xD8) + (version >= 1100 ? 4 : 0);
        int at = BinaryPrimitives.ReadUInt16LittleEndian(file[8..]), size = BinaryPrimitives.ReadInt32LittleEndian(file[12..]);
        if (at < 16 || size < head || at + (long)size > file.Length) throw new InvalidDataException("Truncated horde.");
        var all = new HordeFigure[(size - head) / FigureSize];
        for (int i = 0; i < all.Length; i++)
        {
            var r = file.Slice(at + head + i * FigureSize, FigureSize);
            float F(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadSingleLittleEndian(b[o..]);
            all[i] = new HordeFigure(BinaryPrimitives.ReadInt32LittleEndian(r), new Vector3(r[11], r[10], r[9]) / 255, F(r, 12),
                new Vector3(F(r, 16), version >= 1200 ? 0 : F(r, 20), F(r, 24) + depth), // from 1200 the written height does not count
                BinaryPrimitives.ReadUInt16LittleEndian(r[28..]), BinaryPrimitives.ReadUInt16LittleEndian(r[30..]));
        }
        return all;
    }

    /// <summary>
    /// The order in battle: in front of all goes the leader, the one of the first row closest to the middle, which swaps places with whoever was there
    /// (0x003348AC). It is the actual enemy: numbers and effects are on it.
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

    /// <summary>The order of arrival: the closest to the middle first, and each row behind counts as ten more units (0x0019D6CC).</summary>
    public static int[] Coming(System.Collections.Generic.IReadOnlyList<HordeFigure> all) =>
        Enumerable.Range(0, all.Count).OrderBy(i => (all[i].At + new Vector3(0, 0, all[i].Row * 10)).Length()).ToArray();

    /// <summary>
    /// The order of leaving: the farthest from the center first (0x001920C8), and the leader, which is the first, last (0x002556CC). Each row counts as ten units
    /// further ahead, and distances are compared to the hundredth.
    /// </summary>
    public static int[] Leaving(IReadOnlyList<HordeFigure> all) => Enumerable.Range(0, all.Count).OrderBy(i => i == 0).ThenByDescending(i =>
    {
        var at = all[i].At;
        return MathF.Round((at + new Vector3(0, 0, all[i].Row * 10)).Length() * 100);
    }).ToArray();

    /// <summary> How many figures are left: never fewer than one in ten, nor than three (0x002555AC). Agrees with the 28 hits measured in the original. </summary>
    public static int Left(int figures, int hp, int maxHp)
    {
        int least = Math.Max(Last, figures / 10);
        return hp <= 0 ? 0 : Math.Min(figures, Math.Max(least, (int)((figures + (long)least) * hp / Math.Max(1, maxHp))));
    }
}
