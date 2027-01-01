using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Gli stati che una cura toglie, scritti con un numero solo in abilità e oggetti (0x0023DD94, 0x003BCE98).</summary>
public static class Cure
{
    /// <summary>Il bit dei caduti: chi lo toglie fa rialzare.</summary>
    public const int Death = 1 << 1;

    /// <returns>Un bit per ogni stato, con i numeri di sempre.</returns>
    public static int Mask(int code) => code switch
    {
        0 => 0, 12 => 0x3E0, 14 => 0x7E2, 17 => 0x3E2, 18 => 0x1C0, 21 => 0x220, < 16 => 1 << code, _ => 0,
    };
}

/// <summary>Un oggetto che si usa: riga di ItemTable 1 (128 byte), contata da 1.</summary>
/// <param name="Skill">L'abilità che lancia, senza spendere PM; 0 se fa da sé.</param>
/// <param name="HpPercent">Se non è zero conta al posto di <paramref name="Hp"/>. Lo stesso vale per i PM.</param>
/// <param name="Cures">Un bit per ogni stato che toglie.</param>
/// <param name="Everyone">Vale per tutta la squadra.</param>
/// <param name="Lasting">Non si consuma.</param>
public sealed record Item(int Id, string Name, int Skill, int Hp, int Mp, int HpPercent, int MpPercent, int Cures, bool Everyone, bool InBattle, bool Lasting, int Most, int Price)
{
    public bool Revives => (Cures & Cure.Death) != 0;
    /// <summary>Il genere (+0x6E, i quattro bit alti): un demone usa solo quelli della sua abilità, quelli senza genere solo Flynn (0x00394FAC).</summary>
    public int Trade { get; init; }
    /// <summary>Se si usa dal menu (+0x6D: 1 solo lì, 2 solo in battaglia, 3 dappertutto: 0x0028FF04).</summary>
    public bool Afield { get; init; }
    /// <summary>La statistica che un incenso alza per sempre, da 0; −1 se non è un incenso. Il gioco guarda il numero dell'oggetto (0x0031C494).</summary>
    public int Incense { get; init; } = -1;
    /// <summary>Quanti centesimi del livello dà un grimorio (+0x74).</summary>
    public int Study { get; init; }
    /// <summary>Il posto negli elenchi (+0x6F): in battaglia è sempre questo, qualunque ordine si sia scelto nel menu (0x00219510, da 0x0019931C).</summary>
    public int Shelf { get; init; }
    /// <summary>Quanti punti App dà una tessera (+0x76).</summary>
    public int Points { get; init; }

    public static Item Read(int id, ReadOnlySpan<byte> r)
    {
        if (r.Length < 0x7C) throw new ArgumentException($"Riga da {r.Length} byte: troppo corta per un oggetto.");
        return new Item(id, GameTables.Text(r[..32]), GameTables.U16(r, 0x62), GameTables.U16(r, 0x64), GameTables.U16(r, 0x66), r[0x68], r[0x69], Cure.Mask(r[0x6A] & 0x7F),
            (r[0x6A] & 0x80) != 0, r[0x6D] is 2 or 3, (r[0x6E] & 1) != 0, r[0x71], GameTables.U16(r, 0x78) | GameTables.U16(r, 0x7A) << 16) { Trade = r[0x6E] >> 4, Shelf = r[0x6F], Afield = r[0x6D] is 1 or 3, Study = GameTables.U16(r, 0x74), Points = GameTables.U16(r, 0x76), Incense = (r[0x6E] & 2) == 0 ? -1 : GameTables.U16(r, 0x60) switch { 31 => 0, 32 => 2, 33 => 1, 34 => 3, 35 => 4, _ => -1 } };
    }

    public static IReadOnlyDictionary<int, Item> ReadAll(TbcrFile itemTable)
    {
        var t = itemTable.Tables[1];
        return Enumerable.Range(0, t.RowCount).Where(i => t.Row(i)[0] != 0).ToDictionary(i => i + 1, i => Read(i + 1, t.Row(i)));
    }
}

/// <summary>Dove si porta un pezzo di equipaggiamento, con i numeri del gioco.</summary>
public enum GearKind { Sword = 2, Gun = 3, Head = 4, Body = 5, Legs = 6, Accessory = 7, Bullets = 8 }

/// <summary>Un pezzo di equipaggiamento: riga di ItemTable 2 (168 byte), il cui numero comincia da 61.</summary>
/// <param name="Stats">Quanto aggiunge a Forza, Destrezza, Magia, Agilità e Fortuna.</param>
/// <param name="Skill">L'abilità passiva che dà. Solo gli accessori.</param>
/// <param name="Strike">Con che cosa colpisce, se è un'arma. Dei proiettili contano elemento, potenza, precisione, stato e critico.</param>
/// <param name="Resistances">Quelle di busto e accessorio. La percentuale è uno scarto, anche negativo.</param>
/// <param name="Look">Con che modello si vede addosso: 8000 è pl08_000. Vedi <see cref="Outfit"/>.</param>
public sealed record Gear(int Id, string Name, GearKind Kind, int[] Stats, int Hp, int Mp, int Skill, Strike Strike, Resistance[] Resistances, int Price, int Look = 0)
{
    public const int First = 61;
    /// <summary>A chi va il colpo, col numero del gioco.</summary>
    public int Aim { get; init; }
    /// <summary>Chi se lo mette quando è la storia a darglielo: bit 0 chi pende verso la legge, 1 chi sta nel mezzo, 2 chi pende verso il caos (0x00395024).</summary>
    public int Sides { get; init; } = 7;
    public bool Suits(int leaning) => (Sides >> (leaning >= 9 ? 0 : leaning <= -9 ? 2 : 1) & 1) != 0;

    public static Gear Read(int id, ReadOnlySpan<byte> r)
    {
        if (r.Length < 0xA8) throw new ArgumentException($"Riga da {r.Length} byte: troppo corta per un equipaggiamento.");
        var stats = new int[5];
        for (int i = 0; i < 5; i++) stats[i] = (sbyte)r[0x61 + i];
        var resist = new Resistance[Resistance.Count];
        for (int i = 0; i < resist.Length; i++)
        {
            int raw = GameTables.U16(r, 0x74 + i * 2);
            resist[i] = new Resistance(raw >> 10, (raw & 0x3FF) << 22 >> 22); // dieci bit con il segno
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
    /// Una pistola con i suoi proiettili (0x002475E4): colpi e bersagli li decide la pistola, elemento, precisione, stato e critico i
    /// proiettili, e le potenze si sommano. Senza proiettili fa tutto la pistola.
    /// </summary>
    public Strike With(Gear? bullets) => bullets == null ? Strike
        : bullets.Strike with { MinHits = Strike.MinHits, MaxHits = Strike.MaxHits, Power = Strike.Power + bullets.Strike.Power, Reach = Strike.Reach, Style = Strike.Style, Gun = true };
}
