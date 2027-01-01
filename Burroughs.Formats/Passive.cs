using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// Un'abilità passiva: riga di SkillData 1 (60 byte), trovata per numero (0x002840B8). I campi sono quelli che le regole di
/// battaglia leggono, quelli che cambiano PV, PM e statistiche, e l'esperienza.
/// </summary>
/// <param name="Element">L'elemento di cui parla; 20 sono le cure.</param>
/// <param name="Effect">1 resiste, 2 annulla, 3 riflette, 4 assorbe, 5 potenzia del 25%, 6 del 50%.</param>
/// <param name="Endure">1 resta in piedi con 1 PV, 2 con tutti. Una volta per battaglia.</param>
/// <param name="Protects">Un bit per ogni casella delle resistenze (9, 11-16) che annulla.</param>
/// <param name="Pierces">L'elemento che non si ferma davanti a chi annulla, assorbe o resiste; −1 se nessuno.</param>
/// <param name="Critical">Punti percentuali in più, sulla probabilità di critico che c'è già.</param>
/// <param name="Shelter">Quanto toglie, in percentuale, alla probabilità di subire uno stato alterato.</param>
/// <param name="Reaction">Gradini di Agilità che non si perdono, oltre a quelli dei potenziamenti (0x00256264).</param>
public sealed record Passive(int Id, int Element, int Effect, int Endure, int Protects, int Pierces, int Critical, int Shelter, int Reaction)
{
    /// <summary>Probabilità, su 100, di rispondere a chi lo colpisce, e a chi colpisce un compagno.</summary>
    public int Counter { get; init; }
    public int AllyCounter { get; init; }
    /// <summary>La forza della risposta, in percentuale di un attacco normale.</summary>
    public int CounterPower { get; init; } = 100;

    /// <summary>Quanto fa crescere PV e PM, in percentuale, e quanto aggiunge alle cinque statistiche (0x002DAD3C).</summary>
    public int HpPercent { get; init; }
    public int MpPercent { get; init; }
    public int[] Stats { get; init; } = new int[5];
    /// <summary>Di che cosa parla (+0x38, bit da 6 a 10): 5 una resistenza o un potenziamento, 10 PV, PM e statistiche.</summary>
    public int Kind { get; init; }
    /// <summary>Il posto in ordine alfabetico, fra tutte le abilità (+0x22).</summary>
    public int Letter { get; init; }
    /// <summary>L'esperienza che prende un demone, in percentuale; 0 se non la cambia.</summary>
    public int Learning { get; init; }

    /// <summary>Che cosa rende a battaglia vinta (+0x38, bit da 2 a 4): 1 il 10% dei PV, 2 il 7% dei PM, 3 tutto, 4 il 5% dei PV, 5 il 3,5% dei PM (0x003389C4).</summary>
    public int Respite { get; init; }

    /// <summary>Se un demone può insegnarla a Flynn (+0x38, bit 30 spento, 0x0026A9FC). Resta sempre al primo livello.</summary>
    public bool Whispers { get; init; }

    /// <summary>Che genere di oggetti lascia usare in battaglia a un demone (+0x35, 0x00394FAC): 1 i rimedi, 5 le pietre e i gas. Vedi <see cref="Item.Trade"/>.</summary>
    public int Handles { get; init; }

    public const int Healing = 20;

    public static Passive Read(ReadOnlySpan<byte> r)
    {
        if (r.Length < 0x3C) throw new ArgumentException($"Riga da {r.Length} byte: troppo corta per un'abilità passiva.");
        uint bits = (uint)(GameTables.U16(r, 0x38) | GameTables.U16(r, 0x3A) << 16);
        int protects = (bits >> 22 & 1) != 0 ? 1 << 9 : 0; // 0x0022AAAC: il bit 22 è la casella 9, dal 24 in poi quelle da 11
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
