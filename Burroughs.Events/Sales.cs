using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>
/// Le offerte dei negozi (0x00107208, e 0x003C2818 a partita nuova). La giornata ha 24 fasi da un quarto d'ora di gioco (0x001074DC conta i secondi, come il
/// tempo della partita); a ogni fase ogni reparto tira la sua.
/// </summary>
public sealed class Sales
{
    public const int PhaseSeconds = 900;
    private const int Grouped = 1000, Closed = 1640, Reopened = 471, Smith = 8, Apothecary = 9;

    private struct Slot { public int Percent, Done, Left; }

    private readonly Dictionary<(int Shop, bool Goods, int Shelf), Slot> _slots = new();
    private int _phases = -1; // quante ne sono cominciate, meno una

    /// <summary>Quanto si paga di quel reparto, su cento.</summary>
    public int Percent(int shop, bool goods, int shelf) => _slots.TryGetValue((shop, goods, shelf), out var s) && s.Percent != 0 ? s.Percent : 100;

    /// <summary>Porta le offerte a quel secondo di gioco, una fase alla volta.</summary>
    /// <param name="upTo">Un numero a caso da 0 a quello dato, compreso.</param>
    public void Reach(int seconds, IReadOnlyList<SaleRow> rows, Func<int, bool> flag, Func<int, int> upTo)
    {
        int now = seconds / PhaseSeconds;
        while (_phases < now)
        {
            _phases++;
            foreach (var row in rows) Turn(row, _phases % SaleRow.PhasesInDay, flag, upTo);
        }
    }

    private void Turn(SaleRow row, int phase, Func<int, bool> flag, Func<int, int> upTo)
    {
        var key = (row.Shop, row.Goods, row.Shelf);
        var slot = _slots.GetValueOrDefault(key);
        if (phase == 0) slot.Done = 0;
        if (slot.Left > 1) { slot.Left--; _slots[key] = slot; return; }
        slot.Left = 0;
        var (percent, chance, lasts) = row.Phases[phase];
        int then = slot.Percent;
        if (chance == 0) then = 0;
        else if (chance < Grouped) { if (upTo(99) < chance && percent != 0) then = percent; }
        else
        {
            // Una volta al giorno per gruppo: le probabilità delle fasi già passate si sommano, così all'ultima capita di sicuro.
            int group = chance / Grouped, bit = 1 << group - 1;
            if ((slot.Done & bit) == 0)
            {
                int sum = row.Phases.Take(phase + 1).Select(p => p.Chance).Where(c => c > group * Grouped && c < (group + 1) * Grouped).Sum(c => c - group * Grouped);
                if (upTo(99) < sum) (then, slot.Done) = (percent, slot.Done | bit);
            }
        }
        // Finché i negozi di Mikado sono fuori gioco non fanno offerte.
        if (flag(Closed) && !flag(Reopened) && (row.Goods ? row.Shop == Apothecary : row.Shop == Smith)) slot = default;
        else if (slot.Percent == 0 != (then == 0)) (slot.Percent, slot.Left) = (then, lasts);
        _slots[key] = slot;
    }

    /// <summary>Per il salvataggio: le fasi, poi sei numeri per reparto.</summary>
    public int[] Record() => _slots.SelectMany(s => new[] { s.Key.Shop, s.Key.Goods ? 1 : 0, s.Key.Shelf, s.Value.Percent, s.Value.Done, s.Value.Left }).Prepend(_phases).ToArray();

    /// <summary>Un salvataggio di prima delle offerte comincia adesso, dalla fase in cui è.</summary>
    public void Restore(int[]? from, int seconds)
    {
        _slots.Clear();
        _phases = from is { Length: > 0 } ? from[0] : seconds / PhaseSeconds - 1;
        for (int i = 1; i + 5 < from?.Length; i += 6) _slots[(from[i], from[i + 1] == 1, from[i + 2])] = new Slot { Percent = from[i + 3], Done = from[i + 4], Left = from[i + 5] };
    }
}
