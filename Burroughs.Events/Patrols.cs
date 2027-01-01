using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>
/// Which stop the moving sentries are at. Time passes everywhere, in town and in battle too (0x0010B510, thirty times a second as long as the game counts its
/// time); the stop instead changes only by walking or entering an area (0x002F3BE0), one at a time, and after the last it goes back to the first.
/// </summary>
public sealed class Patrols
{
    private int _mission;
    private readonly Dictionary<int, (int Stop, int Due)> _at = new();

    private int StopOf(Sentry s) => s.Mission == _mission && _at.TryGetValue(s.Slot, out var at) && at.Stop < s.Stops.Count ? at.Stop : 0;

    /// <summary>The sentry where it is now. For those that move, the place written in their row does not count.</summary>
    public Sentry Placed(Sentry s) => s.Stops.Count == 0 ? s : s with { Map = Current(s).Map, Part = Current(s).Part, At = Current(s).At, Facing = Current(s).Facing };

    public Stop Current(Sentry s) => s.Stops[StopOf(s)];

    /// <summary>If it is time, moves on to the next stop. A new quest restarts all of them from the first (0x002741CC, 0x00273FA4).</summary>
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

    /// <summary>For the save: the quest, then three numbers per sentry.</summary>
    public int[] Record() => _at.SelectMany(a => new[] { a.Key, a.Value.Stop, a.Value.Due }).Prepend(_mission).ToArray();

    public void Restore(int[]? from)
    {
        _at.Clear();
        _mission = from is { Length: > 0 } ? from[0] : 0;
        foreach (var a in (from ?? Array.Empty<int>()).Skip(1).Chunk(3)) if (a.Length == 3) _at[a[0]] = (a[1], a[2]);
    }
}
