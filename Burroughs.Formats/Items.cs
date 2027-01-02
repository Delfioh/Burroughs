using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>The ailments that a cure removes, written with a single number in skills and items (0x0023DD94, 0x003BCE98).</summary>
public static class Cure
{
    /// <summary>The bit of the fallen: what removes it revives.</summary>
    public const int Death = 1 << 1;

    /// <returns>One bit per ailment, with the usual numbers.</returns>
    public static int Mask(int code) => code switch
    {
        0 => 0, 12 => 0x3E0, 14 => 0x7E2, 17 => 0x3E2, 18 => 0x1C0, 21 => 0x220, < 16 => 1 << code, _ => 0,
    };
}

/// <summary>
/// An item that can be used: a row of ItemTable 1 (128 bytes), counted from 1.
/// </summary>
/// <param name="Skill">The skill that it casts, without spending MP; 0 if it acts by itself.</param>
/// <param name="HpPercent">If not zero it counts instead of <paramref name="Hp"/>. The same goes for MP.</param>
/// <param name="Cures">One bit per ailment removed.</param>
/// <param name="Everyone">Applies to the whole party.</param>
/// <param name="Lasting">It is not used up.</param>
public sealed record Item(int Id, string Name, int Skill, int Hp, int Mp, int HpPercent, int MpPercent, int Cures, bool Everyone, bool InBattle, bool Lasting, int Most, int Price)
{
    public bool Revives => (Cures & Cure.Death) != 0;
    /// <summary>The kind (+0x6E, the four high bits): a demon uses only those of its skill, and only Flynn uses those without a kind (0x00394FAC).</summary>
    public int Trade { get; init; }
    /// <summary>Whether it can be used from the menu (+0x6D: 1 only there, 2 only in battle, 3 everywhere: 0x0028FF04).</summary>
    public bool Afield { get; init; }
    /// <summary>The stat that an incense raises for good, from 0; −1 if it is not an incense. The game looks at the item's number (0x0031C494).</summary>
    public int Incense { get; init; } = -1;
    /// <summary>How many hundredths of the level a grimoire gives (+0x74).</summary>
    public int Study { get; init; }
    /// <summary>Its place in lists (+0x6F): in battle it is always this one, whatever order was chosen in the menu (0x00219510, from 0x0019931C).</summary>
    public int Shelf { get; init; }
    /// <summary>How many App points a card gives (+0x76).</summary>
    public int Points { get; init; }

    public static Item Read(int id, ReadOnlySpan<byte> r)
    {
        if (r.Length < 0x7C) throw new ArgumentException($"Row of {r.Length} bytes: too short for an item.");
        return new Item(id, GameTables.Text(r[..32]), GameTables.U16(r, 0x62), GameTables.U16(r, 0x64), GameTables.U16(r, 0x66), r[0x68], r[0x69], Cure.Mask(r[0x6A] & 0x7F),
            (r[0x6A] & 0x80) != 0, r[0x6D] is 2 or 3, (r[0x6E] & 1) != 0, r[0x71], GameTables.U16(r, 0x78) | GameTables.U16(r, 0x7A) << 16) { Trade = r[0x6E] >> 4, Shelf = r[0x6F], Afield = r[0x6D] is 1 or 3, Study = GameTables.U16(r, 0x74), Points = GameTables.U16(r, 0x76), Incense = (r[0x6E] & 2) == 0 ? -1 : GameTables.U16(r, 0x60) switch { 31 => 0, 32 => 2, 33 => 1, 34 => 3, 35 => 4, _ => -1 } };
    }

    public static IReadOnlyDictionary<int, Item> ReadAll(TbcrFile itemTable)
    {
        var t = itemTable.Tables[1];
        return Enumerable.Range(0, t.RowCount).Where(i => t.Row(i)[0] != 0).ToDictionary(i => i + 1, i => Read(i + 1, t.Row(i)));
    }
}

/// <summary>Where a piece of equipment is worn, with the game's numbers.</summary>
public enum GearKind { Sword = 2, Gun = 3, Head = 4, Body = 5, Legs = 6, Accessory = 7, Bullets = 8 }

/// <summary>
/// A piece of equipment: a row of ItemTable 2 (168 bytes), whose number starts from 61.
/// </summary>
/// <param name="Stats">What it adds to Strength, Dexterity, Magic, Agility and Luck.</param>
/// <param name="Skill">The passive skill that it gives. Accessories only.</param>
/// <param name="Strike">What it hits with, if it is a weapon. For bullets, element, power, accuracy, ailment and critical count.</param>
/// <param name="Resistances">Those of body pieces and accessories. The percentage is an offset, possibly negative.</param>
/// <param name="Look">The model shown when worn: 8000 is pl08_000. See <see cref="Outfit"/>.</param>
public sealed record Gear(int Id, string Name, GearKind Kind, int[] Stats, int Hp, int Mp, int Skill, Strike Strike, Resistance[] Resistances, int Price, int Look = 0)
{
    public const int First = 61;
    /// <summary>Who the hit goes to, with the game's number.</summary>
    public int Aim { get; init; }
    /// <summary>Who wears it when the story gives it: bit 0 those who lean to Law, 1 those in the middle, 2 those who lean to Chaos (0x00395024).</summary>
    public int Sides { get; init; } = 7;
    public bool Suits(int leaning) => (Sides >> (leaning >= 9 ? 0 : leaning <= -9 ? 2 : 1) & 1) != 0;

    public static Gear Read(int id, ReadOnlySpan<byte> r)
    {
        if (r.Length < 0xA8) throw new ArgumentException($"Row of {r.Length} bytes: too short for a piece of equipment.");
        var stats = new int[5];
        for (int i = 0; i < 5; i++) stats[i] = (sbyte)r[0x61 + i];
        var resist = new Resistance[Resistance.Count];
        for (int i = 0; i < resist.Length; i++)
        {
            int raw = GameTables.U16(r, 0x74 + i * 2);
            resist[i] = new Resistance(raw >> 10, (raw & 0x3FF) << 22 >> 22); // ten signed bits
        }
        var kind = (GearKind)r[0x52];
        int hit = GameTables.U16(r, 0x54) | GameTables.U16(r, 0x56) << 16;
        var strike = new Strike(hit >> 20 & 0xFFF, Math.Max(1, r[0x58] & 15), Math.Max(1, r[0x58] >> 4), r[0x5A], 100, hit & 0x3FF)
            { Ailment = r[0x5B], AilmentChance = r[0x5C], Critical = r[0x6C], Tilts = r[0x6D] + r[0x6E] + r[0x6F] == 0 ? Strike.Even : new int[] { r[0x6D], r[0x6E], r[0x6F] }, Style = r[0xA4], Gun = kind == GearKind.Gun, Reach = Burroughs.Formats.Skill.ReachOf(r[0x59]) };
        return new Gear(id, GameTables.Text(r[..32]), kind, stats, (short)GameTables.U16(r, 0x66), (short)GameTables.U16(r, 0x68), GameTables.U16(r, 0x6A), strike,
            resist, GameTables.U16(r, 0x9C) | GameTables.U16(r, 0x9E) << 16, GameTables.U16(r, 0x70) * 1000 + GameTables.U16(r, 0x72)) { Aim = r[0x59], Sides = r[0x60] };
    }

    public static IReadOnlyDictionary<int, Gear> ReadAll(TbcrFile itemTable)
    {
        var t = itemTable.Tables[2];
        return Enumerable.Range(0, t.RowCount).Where(i => t.Row(i)[0] != 0).ToDictionary(i => i + First, i => Read(i + First, t.Row(i)));
    }

    /// <summary>
    /// A gun with its bullets (0x002475E4): the gun decides hits and targets, the bullets element, accuracy, ailment and critical, and the powers add up. Without
    /// bullets the gun does everything.
    /// </summary>
    public Strike With(Gear? bullets) => bullets == null ? Strike
        : bullets.Strike with { MinHits = Strike.MinHits, MaxHits = Strike.MaxHits, Power = Strike.Power + bullets.Strike.Power, Reach = Strike.Reach, Style = Strike.Style, Gun = true };
}
