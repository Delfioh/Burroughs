using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// A passive skill: a row of SkillData 1 (60 bytes), found by number (0x002840B8). The fields are those read by the battle rules, those that change HP, MP and
/// stats, and experience.
/// </summary>
/// <param name="Element">The element that it is about; 20 is healing.</param>
/// <param name="Effect">1 resists, 2 nullifies, 3 repels, 4 drains, 5 boosts by 25%, 6 by 50%.</param>
/// <param name="Endure">1 stays up with 1 HP, 2 with all of them. Once per battle.</param>
/// <param name="Protects">One bit for each resistance slot (9, 11-16) that it nullifies.</param>
/// <param name="Pierces">The element that does not stop at those who nullify, drain or resist; −1 if none.</param>
/// <param name="Critical">Percentage points added to the existing critical chance.</param>
/// <param name="Shelter">How much it takes off, as a percentage, the chance of getting an ailment.</param>
/// <param name="Reaction">Agility steps that are not lost, besides those of the buffs (0x00256264).</param>
public sealed record Passive(int Id, int Element, int Effect, int Endure, int Protects, int Pierces, int Critical, int Shelter, int Reaction)
{
    /// <summary>Chance, out of 100, of answering those who hit it, and those who hit an ally.</summary>
    public int Counter { get; init; }
    public int AllyCounter { get; init; }
    /// <summary>The strength of the answer, as a percentage of a normal attack.</summary>
    public int CounterPower { get; init; } = 100;

    /// <summary>Quanto fa crescere PV e PM, in percentuale, e quanto aggiunge alle cinque statistiche (0x002DAD3C).</summary>
    public int HpPercent { get; init; }
    public int MpPercent { get; init; }
    public int[] Stats { get; init; } = new int[5];
    /// <summary>What it is about (+0x38, bits 6 to 10): 5 a resistance or a boost, 10 HP, MP and stats.</summary>
    public int Kind { get; init; }
    /// <summary>Its place in alphabetical order, among all skills (+0x22).</summary>
    public int Letter { get; init; }
    /// <summary>The experience that a demon gets, as a percentage; 0 if it does not change it.</summary>
    public int Learning { get; init; }

    /// <summary>
    /// What it gives back when a battle is won (+0x38, bits 2 to 4): 1 10% of HP, 2 7% of MP, 3 everything, 4 5% of HP, 5 3.5% of MP (0x003389C4).
    /// </summary>
    public int Respite { get; init; }

    /// <summary>Whether a demon can teach it to Flynn (+0x38, bit 30 off, 0x0026A9FC). It always stays at the first level.</summary>
    public bool Whispers { get; init; }

    /// <summary>What kind of items it lets a demon use in battle (+0x35, 0x00394FAC): 1 remedies, 5 stones and gases. See <see cref="Item.Trade"/>.</summary>
    public int Handles { get; init; }

    public const int Healing = 20;

    public static Passive Read(ReadOnlySpan<byte> r)
    {
        if (r.Length < 0x3C) throw new ArgumentException($"Row of {r.Length} bytes: too short for a passive skill.");
        uint bits = (uint)(GameTables.U16(r, 0x38) | GameTables.U16(r, 0x3A) << 16);
        int protects = (bits >> 22 & 1) != 0 ? 1 << 9 : 0; // 0x0022AAAC: bit 22 is slot 9, from 24 on those from 11
        for (int i = 0; i < 6; i++) if ((bits >> 24 + i & 1) != 0) protects |= 1 << 11 + i;
        bool grows = (bits >> 6 & 31) == 10;
        return new Passive(GameTables.U16(r, 0x20), (int)(bits >> 11 & 31), (int)(bits >> 16 & 15), (int)(bits & 3), protects, r[0x32] - 1, r[0x30], r[0x2E], r[0x31])
            { Letter = GameTables.U16(r, 0x22), Kind = (int)(bits >> 6 & 31), Respite = (int)(bits >> 2 & 7), Whispers = (bits >> 30 & 1) == 0, Handles = r[0x35], Counter = r[0x26], AllyCounter = r[0x27], CounterPower = r[0x2D] == 0 ? 100 : r[0x2D],
              Learning = r[0x2F], HpPercent = grows ? r[0x24] * 10 : 0, MpPercent = grows ? r[0x25] * 10 : 0, Stats = grows ? new int[] { r[0x28], r[0x29], r[0x2A], r[0x2B], r[0x2C] } : new int[5] };
    }

    public static IReadOnlyDictionary<int, Passive> ReadAll(TbcrFile skillData)
    {
        var t = skillData.Tables[1];
        return Enumerable.Range(0, t.RowCount).Select(i => Read(t.Row(i))).Where(p => p.Id != 0).GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());
    }
}
