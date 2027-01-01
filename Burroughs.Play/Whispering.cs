using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;

namespace Burroughs.Play;

/// <summary>
/// A demon teaches Flynn (state 17 of the results, 0x001CE98C). What Flynn already knows goes up one level by itself, as soon as it opens; the rest is placed by hand, slot by slot,
/// and can be undone. Until the last yes nothing changes: then everything applies together (0x001CFAB4).
/// </summary>
public sealed class Whispering
{
    private readonly int[] _own, _shown;
    private readonly List<int> _placed = new(); // the slots filled by hand, in order

    /// <param name="own">What Flynn knows now.</param>
    /// <param name="room">How many slots he has.</param>
    /// <param name="teaches">Whether a skill can be taught (0x0026A9FC).</param>
    public Whispering(IEnumerable<int> own, int room, IReadOnlyList<int> theirs, Func<int, bool> teaches)
    {
        _own = own.Concat(Enumerable.Repeat(0, 8)).Take(Math.Max(room, own.Count())).ToArray();
        _shown = _own.ToArray();
        Theirs = theirs.ToArray();
        _taught = Theirs.Where(teaches).ToHashSet();
    }
    private readonly HashSet<int> _taught;

    public IReadOnlyList<int> Theirs { get; }
    /// <summary>Flynn's slots as they would be: 0 is empty.</summary>
    public IReadOnlyList<int> Shown => _shown;
    /// <summary>That slot gains a level: Flynn knew it, and the demon teaches it.</summary>
    public bool Grows(int slot) => _shown[slot] is not 0 and var s && _own.Contains(s) && _taught.Contains(s);
    /// <summary>The skill has already passed to Flynn, new or stronger.</summary>
    public bool Given(int skill) => _taught.Contains(skill) && _shown.Contains(skill);
    /// <summary>The demon can still give it.</summary>
    public bool Offers(int skill) => _taught.Contains(skill) && !_shown.Contains(skill);
    /// <summary>There is something to undo with B.</summary>
    public bool Undoes => _placed.Count > 0;
    /// <summary>The slot you start from: the first empty one, or the one where the cursor was.</summary>
    public int StartAt(int last) => Array.IndexOf(_shown, 0) is >= 0 and var free ? free : last;

    public void Place(int skill, int slot)
    {
        if (!Offers(skill)) return;
        _placed.Remove(slot);
        _shown[slot] = skill;
        if (_own[slot] != skill) _placed.Add(slot);
    }

    /// <summary>Undoes the last one: the slot goes back to how it was. If what was there was meanwhile elsewhere, that place too goes back to how it was (0x001C897C).</summary>
    /// <returns>The slot touched.</returns>
    public int Undo()
    {
        int slot = _placed[^1];
        for (int back = slot; back >= 0;)
        {
            _placed.Remove(back);
            int was = _own[back];
            _shown[back] = was;
            int here = back;
            back = was == 0 ? -1 : Enumerable.Range(0, _shown.Length).Where(i => i != here && _shown[i] == was).DefaultIfEmpty(-1).First();
        }
        return slot;
    }

    /// <summary>What Flynn will know, and at what level.</summary>
    /// <param name="rank">The current level.</param>
    /// <param name="highest">How far it can go up.</param>
    public (int Skill, int Rank)[] Outcome(Func<int, int> rank, Func<int, int> highest) =>
        _shown.Select((s, i) => (s, !_own.Contains(s) ? 1 : Grows(i) && rank(s) < highest(s) ? rank(s) + 1 : rank(s))).Where(s => s.s != 0).ToArray();
}
