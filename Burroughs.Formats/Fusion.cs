using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>What is born from two demons (unite/UniteTbl.bin): the game does not compute it, the result of every pair is already written (0x00311D20).</summary>
public sealed class FusionTable
{
    private const int Row = 8;
    private readonly Dictionary<(int, int), int> _children = new();

    public int Count => _children.Count;

    /// <summary>First the size of the file, then one row per pair: the higher number, the lower one, the result.</summary>
    public static FusionTable Parse(ReadOnlySpan<byte> d)
    {
        if (d.Length < 4 || BinaryPrimitives.ReadInt32LittleEndian(d) != d.Length || (d.Length - 4) % Row != 0) throw new InvalidDataException("Not the fusion table.");
        var table = new FusionTable();
        table._children.EnsureCapacity(d.Length / Row);
        for (int at = 4; at < d.Length; at += Row)
            table._children[(GameTables.U16(d, at), GameTables.U16(d, at + 2))] = GameTables.U16(d, at + 4);
        return table;
    }

    /// <summary>The demon born from two, in any order; 0 if they make nothing together.</summary>
    public int Of(int a, int b) => _children.GetValueOrDefault((Math.Max(a, b), Math.Min(a, b)));
}

/// <summary>
/// What a demon's sheet says about fusions.
/// </summary>
/// <param name="Exists">A real row: the others are empty places.</param>
/// <param name="Barred">Never born from a fusion.</param>
/// <param name="Shy">Never comes out of an accident.</param>
/// <param name="Flag">The flag that makes it available, 0 if it always is.</param>
/// <param name="Known">The demon that must have been beaten for this one to be made, 0 if none.</param>
/// <param name="Stats">The sum of the five stats: used by the suggestions.</param>
/// <param name="Gift">The experience that it brings as a gift when born, before the multipliers.</param>
public sealed record FusionSheet(int Id, int Race, int Level, bool Exists, bool Barred, bool Shy, int Flag, int Known, int Stats, int Gift)
{
    /// <summary>The "Type" by which Stock is sorted (byte 5).</summary>
    public int Kind { get; init; }
    /// <summary>The resistances at birth, for the search.</summary>
    public Resistance[] Resistances { get; init; } = new Resistance[Resistance.Count];

    /// <param name="demon">The row of the demon table (0x0029ED44 for the conditions).</param> <param name="foe">The row of the same demon as an enemy: the gift is
    /// there (0x0029C360).</param>
    public static FusionSheet Read(int id, ReadOnlySpan<byte> demon, ReadOnlySpan<byte> foe)
    {
        uint bits = BinaryPrimitives.ReadUInt32LittleEndian(demon[0x2C..]);
        int known = GameTables.U16(demon, 0x34);
        return new(id, demon[0x02], demon[0x03], (demon[0x06] & 1) != 0, (bits & 0x200000) != 0, (bits & 0x1C00000) != 0, GameTables.U16(demon, 0x36),
            (known & 1) == 0 ? 0 : known > 1 ? known >> 1 : id, Total(demon), foe.Length < 0x74 ? 0 : BinaryPrimitives.ReadInt32LittleEndian(foe[0x70..])) { Resistances = Resist(demon), Kind = demon[0x05] };
    }

    private static Resistance[] Resist(ReadOnlySpan<byte> demon)
    {
        var all = new Resistance[Resistance.Count];
        for (int i = 0; i < all.Length && 0x6E + i * 2 <= demon.Length; i++) all[i] = Resistance.Decode(GameTables.U16(demon, 0x6C + i * 2));
        return all;
    }

    private static int Total(ReadOnlySpan<byte> demon)
    {
        int sum = 0;
        for (int i = 0; i < 5; i++) sum += GameTables.U16(demon, 0x1A + i * 2);
        return sum;
    }
}

/// <summary>
/// How a skill passes to the children (unite/InheritTable.tbb, table 1).
/// </summary>
/// <param name="Kind">The category, for the search and the suggestions.</param>
/// <param name="Rank">Its worth, from 0 to 31.</param>
/// <param name="Passes">Whether it can be inherited.</param>
/// <param name="Mutable">Whether it can mutate into another.</param>
/// <param name="Mutation">Whether another can mutate into it.</param>
public sealed record Heirloom(int Skill, int Kind, int Rank, bool Passes, bool Mutable = false, bool Mutation = false)
{
    public static Dictionary<int, Heirloom> ReadAll(TbcrFile file)
    {
        var table = file.Tables[1];
        return Enumerable.Range(0, table.RowCount).Select(i => Read(table.Row(i))).ToDictionary(h => h.Skill);
    }

    private static Heirloom Read(ReadOnlySpan<byte> r) => new(GameTables.U16(r, 0), r[2], r[3] & 0x1F, (r[3] & 0x20) != 0, (r[3] & 0x40) != 0, (r[3] & 0x80) != 0);
}

/// <summary>Special fusions: exact ingredients, from two to twelve, and a result (UniteTable, table 4, 0x0029FA74).</summary>
public sealed record SpecialFusion(int Number, int[] From, int Child)
{
    private const int Most = 12;

    public static SpecialFusion[] ReadAll(TbcrFile file)
    {
        var table = file.Tables[4];
        return Enumerable.Range(0, table.RowCount).Select(i => Read(table.Row(i))).Where(s => s.Child != 0 && s.From.Length > 0).ToArray();
    }

    private static SpecialFusion Read(ReadOnlySpan<byte> r)
    {
        var from = new List<int>();
        for (int i = 0; i < Most; i++) if (GameTables.U16(r, 2 + i * 2) is not 0 and var one) from.Add(one);
        return new(GameTables.U16(r, 0), from.ToArray(), GameTables.U16(r, 2 + Most * 2));
    }
}

/// <summary>
/// The numbers of the accidents (UniteTable, tables 0 and 7).
/// </summary>
/// <param name="Odds">Once in how many.</param>
/// <param name="Highest">The level beyond which none is looked for.</param>
/// <param name="Lifts">By how many levels the result rises, and with what weight.</param>
public sealed record MishapSheet(int Odds, int Highest, (int By, int Weight)[] Lifts)
{
    public static MishapSheet Read(TbcrFile file)
    {
        var first = file.Tables[0].Row(0);
        var lifts = file.Tables[7];
        return new(first[1], first[7], Enumerable.Range(0, lifts.RowCount).Select(i => Lift(lifts.Row(i))).ToArray());
    }

    private static (int, int) Lift(ReadOnlySpan<byte> r) => (r[0], (int)(BinaryPrimitives.ReadUInt32LittleEndian(r) >> 8));
}
