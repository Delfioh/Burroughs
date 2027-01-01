using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>
/// Experience and levels (battle/PlayerGrow.tbb). Measured in the original, protagonist and demons, also with several enemies at once.
/// </summary>
/// <param name="Steps">What each level costs: the first entry takes from 1 to 2.</param>
/// <param name="Raised">For demons, the cost as a percentage by how many levels they have gained with us: ten entries, the last applies to all the others.</param>
/// <param name="Gaps">The gain as a percentage by the level difference with the enemy: entry 10 is even, before it the enemy is stronger.</param>
public sealed record Growth(uint[] Steps, ushort[] Raised, ushort[] Gaps)
{
    public const int Top = 99, PointsPerLevel = 5;

    /// <summary>HP, MP and growth per level of the protagonist with nothing on.</summary>
    public (int Hp, int Mp, int HpPerLevel, int MpPerLevel) Own { get; init; }

    /// <summary>HP and MP at a level (0x003C1CDC): base + growth × level, and 45% of the MP.</summary>
    public static (int Hp, int Mp) Body(int level, int hp, int hpPerLevel, int mp, int mpPerLevel) =>
        (Math.Min(9999, hp + hpPerLevel * level), Math.Min(9999, (mp + mpPerLevel * level) * 45 / 100));

    public (int Hp, int Mp) Hero(int level) => Body(level, Own.Hp, Own.HpPerLevel, Own.Mp, Own.MpPerLevel);

    /// <summary>Which stat a point goes to (0x003C23C4). One already at 999 takes none; −1 if none can.</summary>
    public static int Lean(int[] leanings, int[] stats, GameRandom dice)
    {
        var open = leanings.Select((w, i) => stats[i] >= 999 ? 0 : w).ToArray();
        int all = open.Sum();
        if (all == 0) return -1;
        int roll = dice.UpTo(all - 1), at = 0;
        while (roll >= open[at]) roll -= open[at++];
        return at;
    }

    public static Growth Read(TbcrFile file)
    {
        static T[] All<T>(TblTable t, Func<int, T> one) => Enumerable.Range(0, t.RowCount).Select(one).ToArray();
        var t = file.Tables;
        return new Growth(All(t[1], i => BitConverter.ToUInt32(t[1].Row(i))), All(t[2], i => BitConverter.ToUInt16(t[2].Row(i))),
            All(t[3], i => BitConverter.ToUInt16(t[3].Row(i)))) { Own = (t[0].Row(0)[10], t[0].Row(0)[11], t[0].Row(0)[12], t[0].Row(0)[13]) };
    }

    /// <summary>How much the protagonist needs from one level to the next (0x002961CC); 0 if already at the top.</summary>
    public long Next(int level) => level >= Top ? 0 : Steps[level - 1];

    /// <summary>How much experience the current level wants: the calculation differs for the protagonist and for demons.</summary>
    public long Next(Fighter who) => who.Sheet is { } born ? Next(who.Level, born.Level) : Next(who.Level);

    /// <summary>The measure of a quest's experience: one at the top uses the row of the level below (0x00333F9C), and their demons still learn.</summary>
    public long Measure(int level) => Next(Math.Min(level, Top - 1));

    /// <summary>The same for a demon, which costs more the more it has grown since it joined us (0x00295F04).</summary>
    /// <param name="born">The level on its sheet.</param>
    public long Next(int level, int born)
    {
        int grown = level - born + 1;
        return Next(level) * (grown <= 0 ? 100 : Raised[Math.Min(grown, 10) - 1]) / 100;
    }

    /// <summary>
    /// How much one gets from a beaten enemy (0x0021446C): a quarter of what it is worth, corrected for the level difference,
    /// never less than 1. One who is dead gets nothing: the caller decides that.
    /// </summary>
    /// <param name="worth">The experience written on the enemy's sheet; for several enemies, the sum.</param>
    /// <param name="enemyLevel">For several enemies, the highest level.</param>
    /// <param name="bonuses">For demons, the percentages of the passive skills that change it.</param>
    /// <param name="bench">A demon that is not on the field gets three tenths.</param>
    /// <param name="whole">Experience gained by talking is not divided by four (0x00223268, the same in everything else).</param>
    public int Share(int worth, int enemyLevel, int level, IEnumerable<int>? bonuses = null, bool bench = false, bool whole = false)
    {
        if (worth <= 0) return 0;
        int quarter = whole ? worth : Math.Max(worth / 4, 1);
        int own = Eased(quarter, bonuses);
        int share = own * Gap(level, enemyLevel) / 100;
        if (share == 0 && own != 0) share = 1;
        if (bench) share = (int)(share * 0.3f);
        return Math.Max(share, 1);
    }

    /// <summary>
    /// Adds the experience and levels up while it is enough; the rest is kept. For a demon the surcharge is that of the level it starts from,
    /// even if it goes up four at once (0x003C1E6C).
    /// </summary>
    public (int Level, long Left) Rise(int level, long had, long gained, int? born = null)
    {
        long left = had + gained;
        var price = Price(level, born);
        while (level < Top)
        {
            long cost = price(level);
            if (left < cost) break;
            left -= cost;
            level++;
        }
        return (level, left);
    }

    /// <summary>What each level costs one who starts from this one.</summary>
    public Func<int, long> Price(int from, int? born)
    {
        int grown = born is { } b ? from - b + 1 : 0, percent = grown <= 0 ? 100 : Raised[Math.Min(grown, 10) - 1];
        return level => Next(level) * percent / 100;
    }

    /// <summary>
    /// After a victory, each takes their share and levels up. First the fallen are counted, who get nothing, then everyone leaves the battle:
    /// one who gains a level is also cured of poison.
    /// </summary>
    /// <param name="field">Who was on the field, protagonist included.</param>
    /// <param name="bench">The demons left out.</param>
    /// <param name="gifts">The fusions done in the meantime: how much they leave and at what level the child was born (0x001F81EC).</param>
    public IReadOnlyList<Gain> Reward(Spoils spoils, IEnumerable<Fighter> field, IEnumerable<Fighter> bench, GameRandom dice, params (int Worth, int Level)[] gifts)
    {
        var all = new List<Gain>();
        foreach (var (who, resting) in field.Select(f => (f, false)).Concat(bench.Select(f => (f, true))).Where(x => !x.f.Guest))
        {
            bool fell = !who.Learns;
            who.Leave();
            int share = Share(spoils.Experience, spoils.Level, who.Level, Learnings(who), resting) + Share(spoils.Talk, spoils.TalkLevel, who.Level, Learnings(who), resting, whole: true) + gifts.Sum(g => Present(who, g.Worth, g.Level));
            if (fell || share <= 0) continue;
            all.Add(Take(who, share, dice));
        }
        return all;
    }

    /// <summary>
    /// A completed quest (0x002CDE7C): the same figure to everyone, whatever their level; three tenths to those left out, but at least one. The
    /// fallen get nothing.
    /// </summary>
    public IReadOnlyList<Gain> Study(int worth, IEnumerable<Fighter> field, IEnumerable<Fighter> bench, GameRandom dice)
    {
        if (worth <= 0) return Array.Empty<Gain>();
        int fewer = Math.Max((int)(worth * 0.3f), 1);
        return field.Select(f => (f, worth)).Concat(bench.Select(f => (f, fewer))).Where(x => x.f.Learns)
            .Select(x => Take(x.f, Eased(x.Item2, Learnings(x.f)), dice)).ToArray();
    }

    /// <summary>
    /// The experience a fusion leaves (0x002CE234): everyone gets it, the stock and the newborn included, corrected by how much stronger each one is than the
    /// newborn. It is not divided by four as in battle, and off the field it is not worth less.
    /// </summary>
    /// <param name="level">The level it was born at.</param>
    public IReadOnlyList<Gain> Bestow(int worth, int level, IEnumerable<Fighter> all, GameRandom dice) => worth <= 0 ? Array.Empty<Gain>()
        : all.Where(f => f.Learns).Select(f => Take(f, Present(f, worth, level), dice)).ToArray();

    private int Present(Fighter who, int worth, int level) => worth <= 0 ? 0 : Math.Max(1, Eased(worth, Learnings(who)) * Gap(who.Level, level) / 100);

    /// <summary>How many hundredths one of that level gets from something that has another (0x00250F58).</summary>
    private int Gap(int level, int other) => Gaps[Math.Clamp(level - other + 10, 0, Gaps.Length - 1)];

    private static IEnumerable<int>? Learnings(Fighter who) => who.Hero ? null : who.Passives.Select(p => p.Learning);

    private static int Eased(int worth, IEnumerable<int>? bonuses)
    {
        // In float as in the game: 0.3 and the percentages are not exact, and the truncation feels it.
        float product = 1;
        foreach (int percent in bonuses ?? Array.Empty<int>()) if (percent != 0) product = percent * 0.01f * product;
        return worth * (int)(product * 100f) / 100;
    }

    public Gain Take(Fighter who, int share, GameRandom dice)
    {
        int[] knew = who.Skills;
        int before = who.Level;
        (int level, who.Experience) = Rise(who.Level, who.Experience, share, who.Sheet?.Level);
        who.Rise(level, this, dice);
        return new Gain(who, share, before) { Learned = who.Skills.Except(knew).ToArray(), Knew = knew };
    }
}

/// <summary>What one got after the victory.</summary>
public sealed record Gain(Fighter Who, int Experience, int From)
{
    public int Levels => Who.Level - From;
    /// <summary>The skills learned on their own, because there was room.</summary>
    public IReadOnlyList<int> Learned { get; init; } = Array.Empty<int>();
    /// <summary>What they knew before.</summary>
    public IReadOnlyCollection<int> Knew { get; init; } = Array.Empty<int>();
}

/// <summary>What the beaten enemies leave (0x003BE9F8): experience and money added up, the level of the strongest, the items drawn at random.</summary>
public sealed record Spoils(int Experience, int Macca, int Level, IReadOnlyDictionary<int, int> Items)
{
    /// <summary>The game rolls for items when each enemy falls, not at the end: here only the order matters. More than six kinds do not fit.</summary>
    /// <param name="first">How many, at the head of the list, are of the first wave: for all the others items drop with 50 points more (manager +0x44B7).</param>
    public static Spoils Of(IEnumerable<EnemySheet> beaten, GameRandom dice, int first = int.MaxValue)
    {
        int at = 0;
        var items = new Dictionary<int, int>();
        int experience = 0, macca = 0, level = 0;
        foreach (var e in beaten)
        {
            (experience, macca, level) = (experience + e.Experience, macca + e.Macca, Math.Max(level, e.Level));
            int more = at++ < first ? 0 : 50;
            foreach (var (item, percent) in e.Drops)
                if (percent + more > dice.UpTo(99) && (items.ContainsKey(item) || items.Count < 6)) items[item] = items.GetValueOrDefault(item) + 1;
        }
        return new Spoils(experience, macca, level, items);
    }

    /// <summary>Plus what had been given to them while talking (0x003C10F8): whoever falls gives everything back.</summary>
    public Spoils Returning(IEnumerable<Fighter> fallen)
    {
        var items = new Dictionary<int, int>(Items);
        int macca = Macca;
        foreach (var f in fallen)
        {
            macca += f.Purse;
            foreach (int item in f.Presents.Where(i => i > 0))
                if (items.ContainsKey(item) || items.Count < 6) items[item] = items.GetValueOrDefault(item) + 1;
        }
        return this with { Macca = macca, Items = items };
    }

    /// <summary>What was gained by talking: a separate count (manager +0x1B4), with the highest level among those talked to (0x003CFB78).</summary>
    public int Talk { get; init; }
    public int TalkLevel { get; init; }
}
