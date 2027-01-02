using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;

namespace Burroughs.Play;

/// <summary>Why two demons cannot be fused.</summary>
public enum Refusal { None, Barren, Unmet, TooStrong, Owned }

/// <summary>How far the player has got: everything the fusions look at outside their tables.</summary>
/// <param name="Raised">Whether a flag is raised.</param>
/// <param name="Met">Whether a demon has been beaten at least once: having recruited it is not enough (0x00223A34 counts the beaten ones, at the end of battle).</param>
/// <param name="Had">Whether a demon has already been in the party.</param>
/// <param name="Owns">Whether it is in the party now.</param>
/// <param name="Bought">Whether a Burroughs App has been taken.</param>
public sealed record Progress(int HeroLevel, Func<int, bool> Raised, Func<int, bool> Met, Func<int, bool> Had, Func<int, bool> Owns, Func<int, bool> Bought);

/// <summary>Two demons and what is born from them.</summary>
public sealed record Union(Fighter First, Fighter Second, int Child);

/// <summary>Who was born, how much experience the fusion leaves to everyone, and whether it came out of an accident.</summary>
public sealed record Birth(Fighter Child, int Gift, bool Stray)
{
    /// <summary>How much each one got, and how they all were before. In mid-battle it comes with the rewards, and there is nothing here.</summary>
    public IReadOnlyList<Gain> Gains { get; init; } = Array.Empty<Gain>();
    public IReadOnlyDictionary<Fighter, Before> Was { get; init; } = new Dictionary<Fighter, Before>();
}

/// <summary>One of the party before taking the points.</summary>
public sealed record Before(int Level, long Experience, int MaxHp, int MaxMp, FighterRecord Sheet)
{
    public static Dictionary<Fighter, Before> Of(IEnumerable<Fighter> all) => all.ToDictionary(f => f, f => new Before(f.Level, f.Experience, f.MaxHp, f.MaxMp, f.Record()));
}

/// <summary>
/// The Cathedral of Shadows: what is born, what is inherited, what goes wrong. The rules are read in the code of the game, function by function; the screen is another
/// matter.
/// </summary>
public sealed class Cathedral
{
    /// <summary>The Burroughs Apps that count here: four more slots for skills, and the gifted experience higher and higher.</summary>
    private const int FirstOwnSlotApp = 119, FirstSlotApp = 123, SlotApps = 4, Least = 4, Most = 8;
    private static readonly (int App, int By)[] Boosters = { (37, 1), (38, 2), (39, 4), (40, 6), (1, 9), (2, 12), (3, 15) };
    private const int Unbound = 41, Highest = 99;
    private static readonly (int App, float Times)[] Gifts = { (33, 1.2f), (34, 1.5f), (35, 2), (36, 3) };
    /// <summary>The race that halves the odds of not failing, and the one with a path of its own in accidents; the demon that comes out of them most often.</summary>
    private const int Unsteady = 0x23, Strays = 0x33, Usual = 0x218;

    private readonly FusionTable _pairs;
    private readonly FusionSheet[] _sheets;
    private readonly int[][] _born;
    private readonly Demon[] _demons;
    private readonly MidoOrder _order;
    private readonly IReadOnlyDictionary<int, Heirloom> _heirlooms;
    private readonly MishapSheet _mishaps;
    private readonly int _all;

    public IReadOnlyList<SpecialFusion> Specials { get; }
    /// <summary>The demons that ask for something and that Mido announces when they can be made (table 9, 0x00248790).</summary>
    public IReadOnlyList<int> Awaited { get; }

    /// <param name="skills">SkillData: used by the order of the skills, to know what boosts what.</param>
    public Cathedral(FusionTable pairs, TbcrFile demons, TbcrFile unite, TbcrFile inherit, TbcrFile? skills = null)
    {
        (_pairs, _heirlooms, _mishaps, Specials) = (pairs, Heirloom.ReadAll(inherit), MishapSheet.Read(unite), SpecialFusion.ReadAll(unite));
        var (table, foes) = (demons.Tables[0], demons.Tables[1]);
        _sheets = Enumerable.Range(0, table.RowCount).Select(i => FusionSheet.Read(i, table.Row(i), i < foes.RowCount ? foes.Row(i) : default)).ToArray();
        _demons = Enumerable.Range(0, table.RowCount).Select(i => Demon.Read(i, table.Row(i))).ToArray();
        _born = _demons.Select(d => d.Skills.Where(s => s != 0).ToArray()).ToArray();
        _order = new MidoOrder(_heirlooms, skills);
        _all = _sheets.Count(s => s.Exists);
        Awaited = unite.Tables.Count > 9 ? Enumerable.Range(0, unite.Tables[9].RowCount).Select(i => (int)BitConverter.ToUInt16(unite.Tables[9].Row(i))).ToArray() : Array.Empty<int>();
    }

    /// <summary>The tables the probe put in a folder; nothing if one is missing.</summary>
    public static Cathedral? Open(string folder)
    {
        var read = new[] { "UniteTbl.bin", "NKMBaseTable.tbb", "UniteTable.tbb", "InheritTable.tbb", "SkillData.tbb" }.Select(n => Path.Combine(folder, n)).ToArray();
        if (!read.All(GameFiles.Exists)) return null;
        var t = read.Skip(1).Select(f => TbcrFile.Parse(GameFiles.ReadAllBytes(f))).ToArray();
        return new Cathedral(FusionTable.Parse(GameFiles.ReadAllBytes(read[0])), t[0], t[1], t[2], t[3]);
    }

    public FusionSheet? Sheet(int demon) => demon >= 0 && demon < _sheets.Length ? _sheets[demon] : null;

    /// <summary>The demon born from two; 0 if together they make nothing.</summary>
    public int Child(int a, int b) => a == b ? 0 : _pairs.Of(a, b);

    /// <summary>The highest level that can be fused: Flynn's, plus what the last Booster adds (0x0029E080).</summary>
    public static int Ceiling(int heroLevel, Func<int, bool> bought)
    {
        if (bought(Unbound)) return Highest;
        int more = 0;
        foreach (var (app, by) in Boosters) if (bought(app)) more = by;
        return Math.Min(heroLevel + more, Highest);
    }

    /// <summary>Whether it can be done now (0x0029ED44, 0x003C8FDC). The Cathedral also looks at Flynn's level, and a demon you already have is not made again.</summary>
    /// <param name="special">A special fusion: its demons are exactly those that are not born from pairs.</param>
    public Refusal Judge(int child, Progress now, bool special = false)
    {
        if (child == 0 || Sheet(child) is not { Exists: true } sheet || sheet.Barred && !special) return Refusal.Barren;
        if (!Ready(sheet, now)) return Refusal.Unmet;
        return sheet.Level > Ceiling(now.HeroLevel, now.Bought) ? Refusal.TooStrong : now.Owns(child) ? Refusal.Owned : Refusal.None;
    }

    private static bool Ready(FusionSheet s, Progress now) => (s.Flag == 0 || now.Raised(s.Flag)) && (s.Known == 0 || now.Met(s.Known));

    /// <summary>The innate skills. They are at the head of those to choose (0x0018307C, 0x00185B70): the child keeps only the chosen ones, and these can be left out.</summary>
    public IReadOnlyList<int> Native(int child) => _born[child];

    /// <summary>
    /// The skills that can be added (0x001E034C): those of the parents that can be inherited and that the child does not already have on its own, in Mido's order (<see cref="MidoOrder"/>).
    /// </summary>
    /// <param name="around">The skills of Flynn and of the remaining demons.</param>
    public int[] Choices(IEnumerable<int> parents, int child, IEnumerable<int> around) => _order.Sort(parents.Distinct().Where(Passes).Except(_born[child]), _demons[child], around);

    /// <summary>
    /// What passes on by itself in a mid-battle fusion (0x001D1728): all the parents' skills, even the ones that cannot be inherited, in Mido's order made without telling him
    /// who is born; only the first eight are looked at, and they fill the slots the innate skills leave.
    /// </summary>
    public int[] Hurried(IEnumerable<int> parents, int child, IEnumerable<int> around, int slots) =>
        _born[child].Concat(_order.Sort(parents, null, around).Take(8).Distinct().Except(_born[child]).Take(Math.Max(0, slots - _born[child].Length))).ToArray();

    /// <summary>The whole list you choose from: first the innate ones, then the parents' ones.</summary>
    public int[] Offered(IEnumerable<int> parents, int child, IEnumerable<int> around) => _born[child].Concat(Choices(parents, child, around)).ToArray();

    /// <summary>From the highest, then by category and by number (0x002DCA40).</summary>
    private IEnumerable<int> Best(IEnumerable<int> skills) => skills.Select(s => (Skill: s, Heirloom: _heirlooms.GetValueOrDefault(s)))
        .OrderByDescending(s => s.Heirloom?.Rank).ThenBy(s => s.Heirloom?.Kind).ThenBy(s => s.Skill).Select(s => s.Skill);

    /// <summary>All the pairs that give something feasible, even if the demon is too strong or already there: you are told when you choose it.</summary>
    public IEnumerable<Union> Unions(IReadOnlyList<Fighter> demons, Progress now)
    {
        for (int i = 0; i < demons.Count; i++)
            for (int j = i + 1; j < demons.Count; j++)
                if (Child(demons[i].Demon, demons[j].Demon) is not 0 and var child && Judge(child, now) is not (Refusal.Barren or Refusal.Unmet)) yield return new(demons[i], demons[j], child);
    }

    /// <summary>The special recipes that are visible (0x0029FCAC): the demon can be made, and you have or have had at least one ingredient.</summary>
    public SpecialFusion[] Visible(Progress now) => Specials.Where(s => Sheet(s.Child) is { Exists: true } sheet && Ready(sheet, now) && s.From.Any(d => now.Owns(d) || now.Had(d))).ToArray();

    /// <summary>What has become possible (0x0031172C): the demons with a condition that is now satisfied, and the recipes whose ingredients you have all had (0x0029BA58).</summary>
    public (int[] Demons, SpecialFusion[] Recipes) Open(Progress now) => (Awaited.Where(d => Sheet(d) is { } sheet && Ready(sheet, now)).Distinct().ToArray(),
        Visible(now).Where(s => s.From.All(d => now.Owns(d) || now.Had(d))).ToArray());

    /// <summary>Mido's advice (0x001DE238): the first three different demons by score, among those that can be made right away.</summary>
    public Union[] Recommended(IReadOnlyList<Fighter> demons, Progress now) => Unions(demons, now).Where(u => Judge(u.Child, now) == Refusal.None)
        .OrderByDescending(Score).ThenBy(u => u.Child).DistinctBy(u => u.Child).Take(3).ToArray();

    /// <summary>Twenty per level, the stats, and five times the value of every skill the child can have (0x002626FC).</summary>
    public int Score(Union u) => _sheets[u.Child].Level * 20 + _sheets[u.Child].Stats + 5 * u.First.Skills.Concat(u.Second.Skills).Concat(_born[u.Child]).Distinct().Where(Passes).Sum(s => _heirlooms[s].Rank);

    /// <summary>How much a skill is worth, from 0 to 31; nothing if the table does not know it.</summary>
    public int? RankOf(int skill) => _heirlooms.GetValueOrDefault(skill)?.Rank;

    /// <summary>The skills the child can have: the innate ones and the parents' ones, if they can be inherited.</summary>
    public HashSet<int> Pool(Union u) => u.First.Skills.Concat(u.Second.Skills).Concat(_born[u.Child]).Where(Passes).ToHashSet();
    public int? KindOf(int skill) => _heirlooms.GetValueOrDefault(skill)?.Kind;
    /// <summary>Those that can be searched for: they can be inherited, and belong to the requested group (0x002A0560).</summary>
    public IEnumerable<int> Inheritable(int? kind) => _heirlooms.Values.Where(h => h.Passes && (kind == null || h.Kind == kind)).Select(h => h.Skill);
    /// <summary>The demons that can be made now, to choose one by one.</summary>
    public IEnumerable<int> Makeable(Progress now) => _sheets.Where(s => s.Exists && Judge(s.Id, now) is not (Refusal.Barren or Refusal.Unmet)).Select(s => s.Id);

    private bool Passes(int skill) => _heirlooms.GetValueOrDefault(skill) is { Passes: true };

    /// <summary>The same for Flynn, with Apps of their own (0x0029AD98).</summary>
    public static int OwnSlots(Func<int, bool> bought) => Math.Min(Least + Enumerable.Range(FirstOwnSlotApp, SlotApps).Count(bought), Most);

    /// <summary>How many skills a demon can hold: four, and one more for each slot App (0x0029CB94).</summary>
    public static int Slots(Func<int, bool> bought) => Math.Min(Least + Enumerable.Range(FirstSlotApp, SlotApps).Count(bought), Most);

    /// <summary>
    /// The gifted experience (0x0029C360): that of the sheet times the multiplier of the highest App. The game adds a share for each different ancestor (0x0029C7C8),
    /// but the mark that tells them apart (+0x38) is zero in all sheets: only one ancestor ever counts, out of as many as there are demons.
    /// </summary>
    public int Gift(int child, Func<int, bool> bought)
    {
        float times = 1;
        foreach (var (app, more) in Gifts) if (bought(app)) times = more;
        float worth = _sheets[child].Gift * (1f / _all + 1f);
        return (int)(worth * times + 0.9f);
    }

    // ---- accidents

    /// <summary>
    /// Whether the fusion goes wrong (0x003C8B18): once in sixty-four, twice as often with a parent of the unstable race. With a fallen parent it is twice
    /// as likely, with both three times (state 1 at +0x44, set by whoever reaches zero HP: 0x0027F66C).
    /// </summary>
    /// <param name="fallen">How many of the two parents are fallen.</param>
    public bool Slips(int a, int b, GameRandom dice, int fallen = 0)
    {
        int odds = _sheets[a].Race == Unsteady || _sheets[b].Race == Unsteady ? _mishaps.Odds >> 1 : _mishaps.Odds;
        return dice.UpTo(odds / (fallen + 1) - 1) == 1;
    }

    /// <summary>Who is born instead of the wanted one (0x003C94E0); 0 if nobody is found, and then the fusion succeeds.</summary>
    public int Stray(int a, int b, int wanted, Progress now, GameRandom dice)
    {
        var aim = _sheets[wanted];
        int level = Math.Min(Lift(dice) + aim.Level, 255);
        if (dice.UpTo(99) < 5)
        {
            if (Sheet(Usual) is { Exists: true } && !now.Owns(Usual)) return Usual;
            for (int low = 1; low < level; low++) if (At(low) is not 0 and var small) return small;
        }
        // Whoever has already had one of that race sees fewer of them.
        int chance = _sheets.Any(s => s.Race == Strays && now.Had(s.Id)) ? 10 : 25;
        if (dice.UpTo(99) < chance && _sheets.Where(s => s.Race == Strays && s.Level <= level && Fits(s)).OrderByDescending(s => s.Level).ThenBy(s => s.Id).FirstOrDefault() is { } stray) return stray.Id;
        if (At(level) is not 0 and var same) return same;
        for (int up = 1; up <= 5; up++) if (level + up <= _mishaps.Highest && At(level + up) is not 0 and var above) return above;
        return level > aim.Level ? At(level - 1) : 0;

        bool Fits(FusionSheet s) => s.Exists && !s.Shy && Ready(s, now) && s.Id != wanted && s.Id != a && s.Id != b && !now.Owns(s.Id);
        int At(int wantedLevel)
        {
            var all = _sheets.Where(s => s.Level == wantedLevel && Fits(s)).ToArray();
            return all.Length switch { 0 => 0, 1 => all[0].Id, _ => all[dice.UpTo(all.Length - 1)].Id };
        }
    }

    private int Lift(GameRandom dice)
    {
        int at = dice.UpTo(_mishaps.Lifts.Sum(l => l.Weight) - 1), sum = 0;
        foreach (var (by, weight) in _mishaps.Lifts) if (at < (sum += weight)) return by;
        return 0;
    }

    /// <summary>
    /// The skills of one born from an accident are not chosen (0x001893FC). Its own ones that cannot be inherited stay; the others go into the pile with those that could be
    /// chosen: the first four slots take the highest, the others at random. The accident race keeps all of its own and fills the remaining slots.
    /// </summary>
    public int[] StraySkills(int child, int[] choices, int slots, GameRandom dice)
    {
        var own = _born[child];
        bool keeps = _sheets[child].Race == Strays;
        var kept = own.Where(s => keeps || !Passes(s)).Take(slots).ToList();
        var pile = choices.Concat(keeps ? Array.Empty<int>() : own.Where(Passes)).Distinct().Except(kept).ToList();
        pile = Best(pile).ToList();
        while (kept.Count < slots && pile.Count > 0)
        {
            int at = keeps || kept.Count < Least ? 0 : dice.UpTo(pile.Count - 1);
            kept.Add(pile[at]);
            pile.RemoveAt(at);
        }
        return kept.ToArray();
    }
}
