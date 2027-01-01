using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>
/// A che tappa sono le guardie che si spostano. Il tempo passa ovunque, anche in città e in battaglia (0x0010B510, trenta volte al secondo finché la partita conta il
/// suo tempo); la tappa cambia invece solo camminando o entrando in una zona (0x002F3BE0), una per volta, e dopo l'ultima si torna alla prima.
/// </summary>
public sealed class Patrols
{
    private int _mission;
    private readonly Dictionary<int, (int Stop, int Due)> _at = new();

    private int StopOf(Sentry s) => s.Mission == _mission && _at.TryGetValue(s.Slot, out var at) && at.Stop < s.Stops.Count ? at.Stop : 0;

    /// <summary>La guardia dov'è adesso. Per quelle che si spostano il posto scritto nella loro riga non conta.</summary>
    public Sentry Placed(Sentry s) => s.Stops.Count == 0 ? s : s with { Map = Current(s).Map, Part = Current(s).Part, At = Current(s).At, Facing = Current(s).Facing };

    public Stop Current(Sentry s) => s.Stops[StopOf(s)];

    /// <summary>Se è ora, passa alla tappa dopo. Un incarico nuovo fa ripartire tutte dalla prima (0x002741CC, 0x00273FA4).</summary>
    public bool Turn(Sentry s, int seconds)
    {
        if (s.Stops.Count == 0) return false;
        if (s.Mission != _mission) { _at.Clear(); _mission = s.Mission; }
        bool goes = _at.TryGetValue(s.Slot, out var at);
        if (goes && seconds < at.Due) return false;
        int next = goes ? (at.Stop + 1) % s.Stops.Count : 0;
        _at[s.Slot] = (next, seconds + s.Stops[next].Minutes * 60);
        return goes;
    }

    /// <summary>Per il salvataggio: l'incarico, poi tre numeri per guardia.</summary>
    public int[] Record() => _at.SelectMany(a => new[] { a.Key, a.Value.Stop, a.Value.Due }).Prepend(_mission).ToArray();

    public void Restore(int[]? from)
    {
        _at.Clear();
        _mission = from is { Length: > 0 } ? from[0] : 0;
        foreach (var a in (from ?? Array.Empty<int>()).Skip(1).Chunk(3)) if (a.Length == 3) _at[a[0]] = (a[1], a[2]);
    }
}
