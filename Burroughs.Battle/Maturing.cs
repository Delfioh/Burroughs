using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>A che punto è la trasformazione di un demone (0x0033C074).</summary>
public enum Change { None, Near, Ready }

/// <summary>Che cosa succede a un demone che è appena salito di livello, oltre a imparare. Si decide tutto insieme, prima di mostrarlo (0x0018D2A0).</summary>
public sealed record Omens(bool Mutates, bool Whispers, Change Change, bool Gives)
{
    public static readonly Omens None = new(false, false, Change.None, false);
    public bool Any => this != None;
}

/// <summary>
/// La crescita dei demoni: abilità che mutano, doni, sussurri e trasformazioni. Le regole sono quelle del programma, le percentuali delle sue tabelle.
/// </summary>
public sealed class Maturing
{
    /// <summary>Le App che aiutano le mutazioni e i doni.</summary>
    public const int Mutagen = 5, Generous = 6;
    private const int Hint = 2, LastSkill = 500, FondOfChange = 500, FondOfGiving = 400;

    private readonly GrowEvents _events;
    private readonly IReadOnlyDictionary<int, Heirloom> _worth;

    public Maturing(GrowEvents events, IReadOnlyDictionary<int, Heirloom> worth) => (_events, _worth) = (events, worth);

    /// <param name="who">Il demone, già salito.</param>
    /// <param name="from">Il livello di prima.</param>
    /// <param name="knew">Che cosa sapeva prima.</param>
    /// <param name="fondness">Quanto vuole bene a Flynn.</param>
    /// <param name="owned">I demoni della squadra: in uno che c'è già non ci si trasforma.</param>
    public Omens Read(Fighter who, int from, IReadOnlyCollection<int> knew, int fondness, Func<int, bool> bought, Func<int, bool> owned, GameRandom dice)
    {
        if (who.Sheet is not { } sheet || who.Level <= from) return Omens.None;
        int levels = who.Level - from;
        bool Luck(int percent) { for (int i = 0; i < levels; i++) if (dice.UpTo(99) < percent) return true; return false; }
        bool whispers = !who.Whispered && sheet.Finished(from, who.Level, knew);
        bool mutates = Mutable(who).Length > 0 && Luck(sheet.Mutates + fondness / FondOfChange + (bought(Mutagen) ? 30 : 0));
        return new(mutates, whispers, Turns(who, owned), Luck(sheet.Gives + fondness / FondOfGiving + (bought(Generous) ? 40 : 0)));
    }

    public static Change Turns(Fighter who, Func<int, bool> owned) => who.Sheet is not { Evolves: > 0 } sheet || owned(sheet.Evolves) ? Change.None
        : who.Level >= sheet.EvolvesAt ? Change.Ready : who.Level + Hint >= sheet.EvolvesAt ? Change.Near : Change.None;

    private int[] Mutable(Fighter who) => Enumerable.Range(0, who.Skills.Length).Where(i => _worth.GetValueOrDefault(who.Skills[i]) is { Mutable: true }).ToArray();

    /// <summary>Quale casella muta, e in che cosa; abilità 0 se non se ne trova una (0x0033C308, 0x0033C0C4).</summary>
    public (int Slot, int Skill) Mutation(Fighter who, Func<int, bool> bought, GameRandom dice)
    {
        var slots = Mutable(who);
        if (slots.Length == 0) return (-1, 0);
        int slot = slots[dice.UpTo(slots.Length - 1)], rank = Shift(_worth[who.Skills[slot]].Rank, dice);
        if (bought(Mutagen)) rank++;
        var barred = who.Skills.Concat(who.Sheet?.Lessons.Select(l => l.Skill) ?? Array.Empty<int>()).ToHashSet();
        var fit = _worth.Values.Where(h => h.Mutation && h.Rank == rank && h.Skill is > 0 and <= LastSkill && !barred.Contains(h.Skill)).Select(h => h.Skill).Order().ToArray();
        // Il gioco tira da zero a quante sono meno una, e poi conta da uno: lo zero non trova niente, e l'ultima non esce mai.
        int pick = fit.Length == 0 ? 0 : dice.UpTo(fit.Length - 1);
        return (slot, pick == 0 ? 0 : fit[pick - 1]);
    }

    /// <summary>
    /// Quello che un demone appena preso impara con l'App 55 (0x0033BB94): il grado è quello della sua abilità migliore, tre volte su cento uno in più,
    /// e se lì non c'è niente di nuovo si scende. Va nella prima casella vuota; se non ce n'è, niente.
    /// </summary>
    public int Lesson(Fighter who, GameRandom dice)
    {
        var own = who.Sheet?.Lessons.Select(l => l.Skill).ToArray() ?? Array.Empty<int>();
        var barred = who.Skills.Concat(own).ToHashSet();
        int rank = (who.Sheet?.Skills ?? who.Skills).Select(s => _worth.GetValueOrDefault(s)?.Rank ?? 0).DefaultIfEmpty(0).Max();
        if (dice.UpTo(99) < 3) rank++;
        for (; rank >= 0; rank--)
        {
            var fit = _worth.Values.Where(h => h.Mutation && h.Rank == rank && h.Skill is > 0 and <= LastSkill && !barred.Contains(h.Skill)).Select(h => h.Skill).Order().ToArray();
            if (fit.Length == 0) continue;
            int skill = fit[dice.UpTo(fit.Length - 1)];
            if (who.Skills.Count(s => s > 0) >= Slots) return 0;
            who.Put(skill, Array.IndexOf(who.Skills, 0));
            return skill;
        }
        return 0;
    }

    private const int Slots = 8;

    private int Shift(int rank, GameRandom dice)
    {
        if (!_events.Shifts.TryGetValue(rank, out var odds)) return rank;
        int roll = dice.UpTo(99), sum = 0, step = 0;
        for (; step < odds.Length; step++) if ((sum += odds[step]) > roll) break;
        return step switch { 0 when rank >= 2 => rank - 2, 1 when rank > 0 => rank - 1, 3 => rank + 1, 4 => rank + 2, _ => rank };
    }

    /// <summary>L'oggetto che porta (0x0033BB28): uno dei dodici comuni, o una volta su quattordici dei dodici rari; con l'App, due.</summary>
    public int Present(Fighter who, Func<int, bool> bought, GameRandom dice)
    {
        int kind = dice.UpTo(GrowEvents.Kinds - 1);
        bool rare = dice.UpTo(13) < (bought(Generous) ? 2 : 1);
        return who.Sheet is { } sheet && _events.Gifts.TryGetValue(sheet.Gift, out var row) ? row[kind + (rare ? GrowEvents.Kinds : 0)] : 0;
    }

    /// <summary>L'abilità nuova prende il posto della vecchia.</summary>
    public static void Mutate(Fighter who, int slot, int skill) => who.Put(skill, slot);
}
