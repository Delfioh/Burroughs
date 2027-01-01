using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;

namespace Burroughs.Play;

/// <summary>
/// Un demone insegna a Flynn (stato 17 dei risultati, 0x001CE98C). Ciò che Flynn sa già sale di un livello da sé, appena si apre; il resto lo si mette a mano, casella per casella,
/// e lo si può disfare. Fino all'ultimo sì non cambia niente: poi vale tutto insieme (0x001CFAB4).
/// </summary>
public sealed class Whispering
{
    private readonly int[] _own, _shown;
    private readonly List<int> _placed = new(); // le caselle riempite a mano, in ordine

    /// <param name="own">Ciò che Flynn sa adesso.</param>
    /// <param name="room">Quante caselle ha.</param>
    /// <param name="teaches">Se un'abilità si può insegnare (0x0026A9FC).</param>
    public Whispering(IEnumerable<int> own, int room, IReadOnlyList<int> theirs, Func<int, bool> teaches)
    {
        _own = own.Concat(Enumerable.Repeat(0, 8)).Take(Math.Max(room, own.Count())).ToArray();
        _shown = _own.ToArray();
        Theirs = theirs.ToArray();
        _taught = Theirs.Where(teaches).ToHashSet();
    }
    private readonly HashSet<int> _taught;

    public IReadOnlyList<int> Theirs { get; }
    /// <summary>Le caselle di Flynn come sarebbero: 0 è vuota.</summary>
    public IReadOnlyList<int> Shown => _shown;
    /// <summary>Quella casella guadagna un livello: Flynn la sapeva, e il demone la insegna.</summary>
    public bool Grows(int slot) => _shown[slot] is not 0 and var s && _own.Contains(s) && _taught.Contains(s);
    /// <summary>L'abilità è già passata a Flynn, nuova o più forte.</summary>
    public bool Given(int skill) => _taught.Contains(skill) && _shown.Contains(skill);
    /// <summary>Il demone può ancora darla.</summary>
    public bool Offers(int skill) => _taught.Contains(skill) && !_shown.Contains(skill);
    /// <summary>C'è qualcosa da disfare con B.</summary>
    public bool Undoes => _placed.Count > 0;
    /// <summary>La casella da cui si comincia: la prima vuota, o quella dov'era il cursore.</summary>
    public int StartAt(int last) => Array.IndexOf(_shown, 0) is >= 0 and var free ? free : last;

    public void Place(int skill, int slot)
    {
        if (!Offers(skill)) return;
        _placed.Remove(slot);
        _shown[slot] = skill;
        if (_own[slot] != skill) _placed.Add(slot);
    }

    /// <summary>Disfa l'ultima: la casella torna com'era. Se ciò che c'era intanto stava altrove, anche quel posto torna com'era (0x001C897C).</summary>
    /// <returns>La casella toccata.</returns>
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

    /// <summary>Che cosa saprà Flynn, e a che livello.</summary>
    /// <param name="rank">Il livello di adesso.</param>
    /// <param name="highest">Fin dove può salire.</param>
    public (int Skill, int Rank)[] Outcome(Func<int, int> rank, Func<int, int> highest) =>
        _shown.Select((s, i) => (s, !_own.Contains(s) ? 1 : Grows(i) && rank(s) < highest(s) ? rank(s) + 1 : rank(s))).Where(s => s.s != 0).ToArray();
}
