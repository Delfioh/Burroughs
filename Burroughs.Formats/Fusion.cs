using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Che cosa nasce da due demoni (unite/UniteTbl.bin): il gioco non lo calcola, ha già scritto il risultato di ogni coppia (0x00311D20).</summary>
public sealed class FusionTable
{
    private const int Row = 8;
    private readonly Dictionary<(int, int), int> _children = new();

    public int Count => _children.Count;

    /// <summary>In testa la misura del file, poi una riga per coppia: il numero più alto, il più basso, il risultato.</summary>
    public static FusionTable Parse(ReadOnlySpan<byte> d)
    {
        if (d.Length < 4 || BinaryPrimitives.ReadInt32LittleEndian(d) != d.Length || (d.Length - 4) % Row != 0) throw new InvalidDataException("Non è la tabella delle fusioni.");
        var table = new FusionTable();
        table._children.EnsureCapacity(d.Length / Row);
        for (int at = 4; at < d.Length; at += Row)
            table._children[(GameTables.U16(d, at), GameTables.U16(d, at + 2))] = GameTables.U16(d, at + 4);
        return table;
    }

    /// <summary>Il demone che nasce da due, in qualunque ordine; 0 se insieme non fanno niente.</summary>
    public int Of(int a, int b) => _children.GetValueOrDefault((Math.Max(a, b), Math.Min(a, b)));
}

/// <summary>Ciò che la scheda di un demone dice delle fusioni.</summary>
/// <param name="Exists">Una riga vera: le altre sono posti vuoti.</param>
/// <param name="Barred">Non nasce mai da una fusione.</param>
/// <param name="Shy">Non esce da un incidente.</param>
/// <param name="Flag">La bandiera che lo rende disponibile, 0 se lo è sempre.</param>
/// <param name="Known">Il demone che bisogna avere battuto perché questo si possa fare, 0 se non serve.</param>
/// <param name="Stats">La somma delle cinque statistiche: serve ai consigli.</param>
/// <param name="Gift">L'esperienza che porta in dono nascendo, prima dei moltiplicatori.</param>
public sealed record FusionSheet(int Id, int Race, int Level, bool Exists, bool Barred, bool Shy, int Flag, int Known, int Stats, int Gift)
{
    /// <summary>Il "Type" con cui si ordina la riserva (byte 5).</summary>
    public int Kind { get; init; }
    /// <summary>Le resistenze di nascita, per la ricerca.</summary>
    public Resistance[] Resistances { get; init; } = new Resistance[Resistance.Count];

    /// <param name="demon">La riga della tabella dei demoni (0x0029ED44 per le condizioni).</param>
    /// <param name="foe">La riga dello stesso demone come nemico: il dono sta lì (0x0029C360).</param>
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

/// <summary>Come un'abilità passa ai figli (unite/InheritTable.tbb, tabella 1).</summary>
/// <param name="Kind">La categoria, per la ricerca e per i consigli.</param>
/// <param name="Rank">Quanto vale: da 0 a 31.</param>
/// <param name="Passes">Se si può ereditare.</param>
/// <param name="Mutable">Se può mutare in un'altra.</param>
/// <param name="Mutation">Se un'altra può mutare in lei.</param>
public sealed record Heirloom(int Skill, int Kind, int Rank, bool Passes, bool Mutable = false, bool Mutation = false)
{
    public static Dictionary<int, Heirloom> ReadAll(TbcrFile file)
    {
        var table = file.Tables[1];
        return Enumerable.Range(0, table.RowCount).Select(i => Read(table.Row(i))).ToDictionary(h => h.Skill);
    }

    private static Heirloom Read(ReadOnlySpan<byte> r) => new(GameTables.U16(r, 0), r[2], r[3] & 0x1F, (r[3] & 0x20) != 0, (r[3] & 0x40) != 0, (r[3] & 0x80) != 0);
}

/// <summary>Le fusioni speciali: ingredienti precisi, da due a dodici, e un risultato (UniteTable, tabella 4, 0x0029FA74).</summary>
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

/// <summary>I numeri degli incidenti (UniteTable, tabelle 0 e 7).</summary>
/// <param name="Odds">Una volta su quante.</param>
/// <param name="Highest">Il livello oltre il quale non si cerca.</param>
/// <param name="Lifts">Di quanti livelli sale chi ne esce, e con che peso.</param>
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
