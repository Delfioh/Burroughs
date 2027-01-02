using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Burroughs.Formats;

/// <summary>What lies on the ground to be picked up. The numbers are the game's, and each has its model (0x0027C640).</summary>
public enum TreasureKind
{
    /// <summary>Crystals, which form again: only one per zone glitters.</summary>
    Crystal = 0, CrystalDeep = 6,
    Body = 1,
    /// <summary>An item left there by the story: it disappears when its flag is raised.</summary>
    Keepsake = 2,
    Chest = 3, ChestChained = 4, ChestPlain = 5,
    Locker = 7,
}

/// <summary>
/// A point where something is picked up (map/all/ms_takara_Table.tbb, 40 bytes).
/// </summary>
/// <param name="Row">The row number: the game remembers opened chests and taken crystals by it.</param>
/// <param name="After">The flag that must be raised, 0 if it does not matter; <paramref name="Until"/> the one that must not.</param>
/// <param name="Raises">The flag raised by picking it up.</param>
/// <param name="Fixed">The item, if it is always the same; otherwise it is drawn from <paramref name="Lot"/>.</param>
/// <param name="Script">The event that starts afterwards, if any.</param>
public sealed record Treasure(int Row, int Map, int Part, Vector3 At, float Facing, TreasureKind Kind, int After, int Until, int Raises, int Fixed, int Lot, string Script)
{
    public bool IsCrystal => Kind is TreasureKind.Crystal or TreasureKind.CrystalDeep;
    /// <summary>It stays where it is, open. Flynn must stand in front of it.</summary>
    public bool IsChest => Kind is TreasureKind.Chest or TreasureKind.ChestChained or TreasureKind.ChestPlain;
    /// <summary>Once opened, nothing more can be taken.</summary>
    public bool Once => IsChest || Kind is TreasureKind.Locker or TreasureKind.Body;

    /// <summary>Like <see cref="Doorway.Group"/> (0x0027CD20): -1 for the seven chests of map 18, zero for all the others.</summary>
    public int Group { get; init; }

    /// <summary>The same point, seen as a passage: only used to put the mark over it.</summary>
    public Doorway Spot => new(0x2000u + (uint)Row, 0, Map, Part, 0, 0, 0, 0, At, Facing, 0) { Group = Group };

    /// <summary>The wall around it, whether open or closed (0x0027B424); null if it can be walked through, like crystals and the fallen.</summary>
    public (Vector3[] Foot, float Height)? Wall => IsChest ? Fixture.Box(At, Facing, 80, 70, 36) : Kind == TreasureKind.Locker ? Fixture.Box(At, Facing, 60, 70, 36) : null;

    /// <summary>map/unit/, senza estensione.</summary>
    public string Model => Kind switch
    {
        TreasureKind.Crystal => "u001", TreasureKind.Body => "u002", TreasureKind.Keepsake => "u003", TreasureKind.Chest => "u004",
        TreasureKind.ChestChained => "u007", TreasureKind.ChestPlain => "u008", TreasureKind.CrystalDeep => "u009", _ => "u024",
    };

    public static IEnumerable<Treasure> ReadAll(TbcrFile table)
    {
        var rows = table.Tables[0];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            if (r[0] == 0xFF || r[0xB] > 7) continue;
            int end = Array.IndexOf(r, (byte)0, 0x18);
            string script = Encoding.ASCII.GetString(r, 0x18, (end < 0 ? r.Length : end) - 0x18);
            yield return new Treasure(i, r[0], r[1], Doorway.Vector(r, 2), Doorway.Short(r, 8), (TreasureKind)r[0xB],
                Doorway.Short(r, 0xC), Doorway.Short(r, 0xE), Doorway.Short(r, 0x10), Doorway.Short(r, 0x12), Doorway.Short(r, 0x14), Doorway.Short(r, 0x16) == 0 ? "" : script) { Group = (sbyte)r[0xA] };
        }
    }

    public bool Holds(Func<int, bool> flag) => (After == 0 || flag(After)) && (Until == 0 || !flag(Until));
}

/// <summary>What can come out of a chest (map/all/TakaraTable.tbb): up to four items with a weight, and a flag that allows them.</summary>
public sealed record TreasureLot((int Item, int Weight, int Flag)[] Entries)
{
    /// <summary>Table 0 says which row of table 1.</summary>
    public static TreasureLot[] ReadAll(TbcrFile table)
    {
        var lots = Enumerable.Range(0, table.Tables[1].RowCount).Select(i =>
        {
            var r = table.Tables[1].Row(i).ToArray();
            return new TreasureLot(Enumerable.Range(0, 4).Select(k => ((int)GameTables.U16(r, k * 8), (int)GameTables.U16(r, k * 8 + 2), (int)GameTables.U16(r, k * 8 + 4))).ToArray());
        }).ToArray();
        var first = table.Tables[0];
        return Enumerable.Range(0, first.RowCount).Select(i => GameTables.U16(first.Row(i), 0)).Select(i => i < lots.Length ? lots[i] : new(Array.Empty<(int, int, int)>())).ToArray();
    }

    /// <summary>
    /// 0x0021E6F8. The number goes from 0 to the total minus one and the first one that the sum reaches, included, is taken: so the first of the list has one point
    /// more than its weight says, and the last one less. It is so in the game.
    /// </summary>
    /// <param name="upTo">A random number from 0 to the given one, included.</param>
    /// <returns>0 if there is nothing to take.</returns>
    public int Draw(Func<int, int> upTo, Func<int, bool> flag)
    {
        var here = Entries.Where(e => e.Item != 0 && (e.Flag == 0 || flag(e.Flag))).ToArray();
        int all = here.Sum(e => e.Weight), sum = 0;
        if (all == 0) return 0;
        int drawn = upTo(all - 1);
        foreach (var e in here) if (drawn <= (sum += e.Weight)) return e.Item;
        return 0;
    }
}

/// <summary>
/// An item's name and family: enough to name it and give it its icon, whatever it is.
/// </summary>
/// <param name="Family">1 is used, 2-8 is worn (<see cref="GearKind"/>), 9 relic, 10 and 11 goods, 0 key item.</param>
/// <param name="Element">For what is used: its element, 10 if it heals. For key items: which icon, 0 the key, 15 the quest cart (`+0x53`).</param>
public sealed record Thing(int Id, string Name, int Family, int Element = -1)
{
    /// <summary>Its place among things of its kind, and the one in alphabetical order. Relics and bags do not have them.</summary>
    public int Rank { get; init; }
    public int Letter { get; init; }

    /// <summary>In ItemTable the six groups are not in number order: where each one starts.</summary>
    private static readonly int[] First = { 831, 1, Gear.First, 951, 1151, 1951 };

    public static IReadOnlyDictionary<int, Thing> ReadAll(TbcrFile itemTable)
    {
        var all = new Dictionary<int, Thing>();
        for (int t = 0; t < First.Length && t < itemTable.Tables.Count; t++)
            for (int i = 0; i < itemTable.Tables[t].RowCount; i++)
            {
                var r = itemTable.Tables[t].Row(i);
                if (r[0] == 0) continue;
                int id = First[t] + i;
                all[id] = new Thing(id, GameTables.Text(r[..32]), t switch { 0 => 0, 1 => 1, 2 => r[0x52], 3 => 9, 4 => 10, _ => 11 }, t switch { 1 => r[0x6C], 0 => r[0x53], _ => -1 })
                {
                    Rank = t switch { 0 => r[0x54], 1 => r[0x6F], 2 => GameTables.U16(r, 0x98), _ => 0 }, Letter = t switch { 0 => r[0x55], 1 => r[0x70], 2 => GameTables.U16(r, 0xA6), _ => 0 },
                };
            }
        return all;
    }
}
