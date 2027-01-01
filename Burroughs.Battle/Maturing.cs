using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>How far a demon's transformation has got (0x0033C074).</summary>
public enum Change { None, Near, Ready }

/// <summary>What happens to a demon that has just levelled up, besides learning. It is all decided together, before showing it (0x0018D2A0).</summary>
public sealed record Omens(bool Mutates, bool Whispers, Change Change, bool Gives)
{
    public static readonly Omens None = new(false, false, Change.None, false);
    public bool Any => this != None;
}

/// <summary>
/// Demon growth: mutating skills, gifts, whispers and transformations. The rules are those of the program, the percentages those of its tables.
/// </summary>
public sealed class Maturing
{
    /// <summary>The Apps that help mutations and gifts.</summary>
    public const int Mutagen = 5, Generous = 6;
    private const int Hint = 2, LastSkill = 500, FondOfChange = 500, FondOfGiving = 400;

    private readonly GrowEvents _events;
    private readonly IReadOnlyDictionary<int, Heirloom> _worth;

    public Maturing(GrowEvents events, IReadOnlyDictionary<int, Heirloom> worth) => (_events, _worth) = (events, worth);

    /// <param name="who">The demon, already levelled up.</param>
    /// <param name="from">The previous level.</param>
    /// <param name="knew">What it knew before.</param>
    /// <param name="fondness">How fond of Flynn it is.</param>
    /// <param name="owned">The demons in the party: it does not transform into one already there.</param>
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

    /// <summary>Which slot mutates, and into what; skill 0 if none is found (0x0033C308, 0x0033C0C4).</summary>
    public (int Slot, int Skill) Mutation(Fighter who, Func<int, bool> bought, GameRandom dice)
    {
        var slots = Mutable(who);
        if (slots.Length == 0) return (-1, 0);
        int slot = slots[dice.UpTo(slots.Length - 1)], rank = Shift(_worth[who.Skills[slot]].Rank, dice);
        if (bought(Mutagen)) rank++;
        var barred = who.Skills.Concat(who.Sheet?.Lessons.Select(l => l.Skill) ?? Array.Empty<int>()).ToHashSet();
        var fit = _worth.Values.Where(h => h.Mutation && h.Rank == rank && h.Skill is > 0 and <= LastSkill && !barred.Contains(h.Skill)).Select(h => h.Skill).Order().ToArray();
        // The game rolls from zero to how many there are minus one, and then counts from one: zero finds nothing, and the last never comes out.
        int pick = fit.Length == 0 ? 0 : dice.UpTo(fit.Length - 1);
        return (slot, pick == 0 ? 0 : fit[pick - 1]);
    }

    /// <summary>
    /// What a newly acquired demon learns with App 55 (0x0033BB94): the rank is that of its best skill, three times in a hundred one higher,
    /// and if there is nothing new there it goes down. It goes into the first empty slot; if there is none, nothing.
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

    /// <summary>The item it brings (0x0033BB28): one of the twelve common ones, or one time in fourteen one of the twelve rare ones; with the App, two.</summary>
    public int Present(Fighter who, Func<int, bool> bought, GameRandom dice)
    {
        int kind = dice.UpTo(GrowEvents.Kinds - 1);
        bool rare = dice.UpTo(13) < (bought(Generous) ? 2 : 1);
        return who.Sheet is { } sheet && _events.Gifts.TryGetValue(sheet.Gift, out var row) ? row[kind + (rare ? GrowEvents.Kinds : 0)] : 0;
    }

    /// <summary>The new skill takes the place of the old one.</summary>
    public static void Mutate(Fighter who, int slot, int skill) => who.Put(skill, slot);
}
