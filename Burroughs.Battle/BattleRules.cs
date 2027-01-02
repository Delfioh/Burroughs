using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>How an action went, with the game's numbers. The worst outcome counts: the higher it is, the more it costs.</summary>
public enum Outcome { Normal = 0, Weak = 2, Critical = 3, Nothing = 4, Missed = 5, Blocked = 6, Reflected = 7, Absorbed = 8, Passed = 11 }

/// <summary>The Press Turn icons of the side acting: how many in all and how many still full. The others blink.</summary>
public readonly record struct TurnIcons(int Whole, int Total)
{
    /// <summary>Whether there is one more half icon than before: only then is the sound heard (0x00338294, 0x001E0CDC).</summary>
    public bool Halved(TurnIcons had) => Total - Whole > had.Total - had.Whole;

    /// <summary>
    /// What an action costs (0x0026C120). A normal action spends a blinking icon first; hitting a weak point
    /// or scoring a critical makes a full one blink instead of spending it; missing or being blocked costs two; being
    /// repelled or drained costs all of them.
    /// </summary>
    /// <param name="dearer">126 has been used (<see cref="Battlefield.Dearer"/>): missing and being blocked cost three.</param>
    public TurnIcons After(Outcome outcome, bool dearer = false)
    {
        bool blinking = Whole < Total;
        int lost = dearer ? 3 : 2;
        var (whole, total) = outcome switch
        {
            Outcome.Weak or Outcome.Critical => Whole > 0 ? (Whole - 1, Total) : (Whole, Total - 1),
            // passing uses the blinking ones first, unlike hitting a weak point
            Outcome.Passed => blinking ? (Whole, Total - 1) : (Whole - 1, Total),
            Outcome.Missed or Outcome.Blocked => (blinking ? Math.Min(Whole, Total - lost) : Whole - lost, Total - lost),
            Outcome.Reflected or Outcome.Absorbed => (0, 0),
            _ => (blinking ? Whole : Whole - 1, Total - 1),
        };
        return new TurnIcons(Math.Max(0, whole), Math.Max(0, total));
    }

    /// <summary>Gifted icons: they arrive already half lit, and in all they do not go past nine (0x0026C2F4, 0x0026C40C).</summary>
    public TurnIcons Plus(int more) => more <= 0 ? this : this with { Total = Math.Max(Total, Math.Min(Most, Total + more)) };
    public const int Most = 9;
}

/// <summary>What a skill looks at besides its recipient: whether one can escape from here, whether there is someone to summon in the stock, how many icons are left.</summary>
/// <param name="Stock">How many demons one has in all, fallen and stock included.</param>
public readonly record struct Odds(bool CanFlee = true, bool Bench = true, int Icons = 0, int Stock = 3);

/// <summary>A place in the line of an action's targets (<see cref="BattleRules.Line"/>).</summary>
/// <param name="Spared">Repels or drains: the action's effect does not open on them, the sphere does.</param>
public readonly record struct Queued(Fighter On, bool Spared);

/// <summary>One hit, on one target.</summary>
/// <param name="On">Who suffers its effects: if the hit is repelled, the one who dealt it.</param>
/// <param name="Hp">How much their HP change: negative if it is damage.</param>
public sealed record Hit(Fighter Target, Fighter On, Outcome Outcome, int Hp)
{
    /// <summary>A party demon going back to the stock: whoever draws removes it from the field.</summary>
    public bool Sent { get; init; }
    /// <summary>How much their MP change: negative if they were taken away.</summary>
    public int Mp { get; init; }
    /// <summary>The attacker pierced a defense that was really there (0x003BD4B4).</summary>
    public bool Pierced { get; init; }
    /// <summary>The wall notice: repelled or broken; 0 if it has nothing to do with it.</summary>
    public int Wall { get; init; }
    /// <summary>This is what returns to the one who drained, and it is seen after the hit's numbers (0x003CEBA8).</summary>
    public bool Back { get; init; }
    /// <summary>Killed by the death ailment, and not from a Light or Dark attack: the game says so (0x003CE1B0). If already fallen from the damage, no.</summary>
    public bool Slain { get; init; }
    /// <summary>The attack would have shifted their stats, but they were all at the bottom already (0x003CE9B0).</summary>
    public bool Full { get; init; }
}

/// <summary>A promised counterattack: who answers, and with which skill.</summary>
public sealed record Reply(Fighter Who, Passive With);

public sealed record ActionResult(Outcome Outcome, IReadOnlyList<Hit> Hits, IReadOnlyList<Fighter> Smirks)
{
    /// <summary>Who got Smirk as an ailment, from 139: the skill's sentence already says it, and the usual notice stays silent (0x003CB91C looks at +0x1C8).</summary>
    public IReadOnlyList<Fighter> Granted { get; init; } = Array.Empty<Fighter>();

    /// <summary>The HP paid by the user of the skill (Blood Ritual, Recarmdra): they are not a hit, and no number shows them (measured in the original).</summary>
    public Hit? Paid { get; init; }

    /// <summary>The counterattacks, in the order they arrive: after icons, contagion and poison, before the next turn.</summary>
    public IReadOnlyList<Reply> Replies { get; init; } = Array.Empty<Reply>();
}

/// <summary>
/// The rules of an action: hitting, how much damage, weak points, criticals, Smirk. Read in the code of the USA 1.0 version; next
/// to each is the address. The cycle of turns is in <see cref="Rounds"/>.
/// </summary>
public sealed partial class BattleRules
{
    private const int Strength = 0, Dexterity = 1, Magic = 2, Speed = 3, Luck = 4;

    private readonly GameRandom _random;
    /// <summary>While an action is tried on the copies (<see cref="Line"/>), whose each one is.</summary>
    private Dictionary<Fighter, Fighter>? _real;
    private readonly BattleNumbers _numbers;
    private readonly Difficulty _level;
    /// <summary>0 Prentice, 1 Fellow, 2 Master (0x0018B660). 1 and 2 have rules of their own for going first and for escaping.</summary>
    private readonly int _difficulty;

    public BattleRules(GameRandom random, BattleNumbers numbers, int difficulty = 0)
    {
        (_random, _numbers, _difficulty) = (random, numbers, difficulty);
        _level = numbers.Difficulties[Math.Clamp(difficulty, 0, numbers.Difficulties.Length - 1)];
    }

    /// <summary>A side's icons at the start of a turn (0x001FC644): one each, and enemies as many as their sheet says.</summary>
    public static TurnIcons IconsOf(IEnumerable<Fighter> side)
    {
        int all = Math.Min(9, side.Where(f => f.Standing).Sum(f => f.Icons));
        return new TurnIcons(all, all);
    }

    /// <summary>
    /// How likely the party is to move first (0x00338F30): 45, plus a fifth of the difference between the highest sum of Agility and
    /// Luck on this side and that on the other. On difficulty 0 it stays between 30 and 70, on 1 it is always 80. Measured to the exact point in six conditions.
    /// </summary>
    public int OpeningChance(Battlefield field)
    {
        int Best(bool enemies) => field.Team(enemies).Select(f => f.Stats[Speed] + f.Stats[Luck]).DefaultIfEmpty(0).Max();
        int chance = (int)(((int)((Best(false) - Best(true)) * 0.2f) + 45) * _level.Opening);
        return _difficulty switch { 0 => Math.Clamp(chance, 30, 70), 1 => 80, _ => chance };
    }

    /// <summary>
    /// It is decided who moves first (0x00338F30), and the enemy scripts will know. If it is already decided no number is rolled. Fiends
    /// are not caught off guard by the sword: with one of them in the group it is rolled as usual.
    /// </summary>
    /// <param name="wave">It is the wave after another: if the encounter does not say, they move first three times out of ten, and neither stats nor difficulty count (0x00338FA4).</param>
    public bool EnemiesBegin(Battlefield field, Opening first = Opening.Drawn, bool wave = false)
    {
        if (wave && first == Opening.Drawn) { field.Ambushed = false; return field.EnemiesFirst = _random.UpTo(99) >= 70; }
        if (first == Opening.Ambush && field.Team(true).Any(f => f.Race == Fiend)) first = Opening.Drawn;
        field.Ambushed = first == Opening.Ambush;
        return field.EnemiesFirst = first == Opening.Enemies || first == Opening.Drawn && _random.UpTo(100) > OpeningChance(field);
    }

    private const int Fiend = 39;

    /// <summary>
    /// Struck on the map (0x001FCBD0): each enemy loses 5 to 15% of its maximum HP, one roll each. Verified over 80 rolls
    /// with the game's generator.
    /// </summary>
    public ActionResult Ambush(Battlefield field)
    {
        var hits = new List<Hit>();
        if (!field.Ambushed) return new ActionResult(Outcome.Normal, hits, Array.Empty<Fighter>());
        foreach (var f in field.Team(true).ToArray())
        {
            int lost = f.MaxHp * _random.Between(5, 15) / 100;
            f.Hp = Math.Max(0, f.Hp - lost);
            hits.Add(new Hit(f, f, Outcome.Normal, -lost));
        }
        return new ActionResult(Outcome.Normal, hits, Array.Empty<Fighter>());
    }

    /// <summary>
    /// How likely escape is (0x003BF40C), from 0 to 100: 50, plus the difference between the average Agilities, plus half of that between the
    /// average Lucks, plus 10 for each attempt already made. Partners and those who are down do not count. On difficulty 1 one always escapes, on 2 never;
    /// in encounters with flag 24 where one can escape (260-269) always (0x003BF430).
    /// </summary>
    public int FleeChance(Battlefield field)
    {
        if (Rooted) return 100;
        Fighter[] ours = field.Team(false).ToArray(), theirs = field.Team(true).ToArray();
        if (_difficulty is 1 or 2) return _difficulty == 1 ? 100 : 0;
        int Mean(Fighter[] side, int stat) => side.Length == 0 ? 0 : side.Sum(f => f.Stats[stat]) / side.Length;
        int Gap(int stat) => Mean(ours, stat) - Mean(theirs, stat);
        return Math.Clamp(50 + Gap(Speed) + Gap(Luck) / 2 + 10 * field.Flights, 0, 100);
    }

    /// <summary>The party tries to escape (0x003CA6DC). It costs all the icons however it goes: if it fails, the turn is lost.</summary>
    public bool Flee(Battlefield field)
    {
        bool away = _random.UpTo(99) < FleeChance(field);
        field.Flights = Math.Min(255, field.Flights + 1);
        return away;
    }

    /// <summary>Performs the action and applies its effects.</summary>
    /// <param name="skill">null for the normal attack.</param>
    /// <param name="gun">The normal attack is the gun's.</param>
    /// <param name="field">Used by the companions of whoever is hit, to answer; without it, only the one hit can answer.</param>
    public ActionResult Perform(Fighter who, Skill? skill, IReadOnlyList<Fighter> targets, Battlefield? field = null, bool gun = false)
    {
        var replies = new List<Reply>();
        var sword = who.Strike;
        if (gun && skill == null && who.Gun != null) who.Strike = who.Gun;
        ActionResult result;
        if (skill?.Dies == true) targets = targets.Where(t => t != who).ToArray(); // one who dies for the others does not benefit from it (0x00218598)
        try { result = Act(who, skill, targets, null, target => Promise(target, field, replies)); }
        finally { who.Strike = sword; }
        // the game queues them and empties the queue from the back: whoever signed up last answers first (measured)
        replies.Reverse();
        foreach (var hurt in result.Hits.Where(h => h.Outcome == Outcome.Normal && h.Hp < 0 && h.On == h.Target).Select(h => h.On).Distinct()) hurt.Struck++;
        if (skill?.Gambles == true && field != null) field.Dearer = true;
        if (skill?.Peaks == true) Array.Fill(who.Boosts, 3); // however it went with the target (0x003D5350, 3 from 0x0023DE58)
        // The price is paid at the end, however it went: one point is left, or nothing (0x003D5410, 0x003D54AC).
        if (skill is { Exhausts: true } or { Dies: true } && who.Standing)
        {
            int left = skill.Dies ? 0 : 1, paid = who.Hp - left;
            who.Hp = left;
            if (paid > 0) result = result with { Paid = new Hit(who, who, Outcome.Normal, -paid) };
        }
        return result with { Replies = replies };
    }

    /// <summary>
    /// In what order an action takes its targets (0x003CF724, 0x003D3F1C): the effect, sound, number and HP of each wait for their place in the line. A heal skips whoever does not
    /// need it, a buff does not, not even if already at the maximum (measured in the original with Media and Tarukaja); when hits fall at random each hit makes a place. The outcome is already decided when
    /// the scene starts: here the action is tried on the copies, with the rolls that will then really be used.
    /// </summary>
    public IReadOnlyList<Queued> Line(Fighter who, Item? item, Skill? skill, IReadOnlyList<Fighter> targets, Battlefield field, bool gun = false)
    {
        if (skill?.Dies == true) targets = targets.Where(t => t != who).ToArray();
        if (skill == null && item != null) return targets.Where(t => Helps(item, t)).Select(t => new Queued(t, false)).ToArray();
        if (skill?.Kind == 3) return targets.Where(t => Helps(skill, t)).Select(t => new Queued(t, false)).ToArray();
        if (!Scatters(who, skill, gun)) return targets.Select(t => new Queued(t, skill is not { Kind: > 2 } && Foresee(who, skill, gun, t).Fate is 3 or 4)).ToArray();
        uint dice = _random.State;
        var there = field.Shadow(out var of);
        try
        {
            _real = of.ToDictionary(p => p.Value, p => p.Key);
            var result = Perform(of[who], skill, targets.Select(t => of[t]).ToArray(), there, gun);
            return result.Hits.Where(h => !h.Back).Select(h => new Queued(_real[h.Target], h.Outcome is Outcome.Reflected or Outcome.Absorbed)).ToArray();
        }
        finally { (_random.State, _real) = (dice, null); }
    }

    /// <summary>How many places and hits each hit has ahead of it: the target's place plus how many it has already taken (0x003CD9CC), or all in a row if they fall at random. Whoever takes HP or MP gets them back
    /// at the end, and there the count is not needed.</summary>
    public static int[] Places(IReadOnlyList<Queued> line, IReadOnlyList<Hit> hits, bool scatters)
    {
        var (places, taken) = (new int[hits.Count], new Dictionary<Fighter, int>());
        for (int i = 0, all = 0; i < places.Length; i++)
        {
            if (hits[i].Back) continue;
            int nth = taken[hits[i].Target] = taken.TryGetValue(hits[i].Target, out int before) ? before + 1 : 0;
            places[i] = scatters ? all++ : (line.TakeWhile(q => q.On != hits[i].Target).Count() is var at && at < line.Count ? at : 0) + nth;
        }
        return places;
    }

    /// <summary>Hits fall at random among the targets, each on its own.</summary>
    public static bool Scatters(Fighter who, Skill? skill, bool gun) =>
        (skill?.Reach ?? (gun && who.Gun != null ? who.Gun : who.Strike).Reach) == Reach.RandomFoes && (skill?.Kind ?? 0) is 0 or 1 or 2;

    /// <summary>
    /// Uses an item. It either casts a skill, with all its rules but without spending MP, or heals for what is written: no rolls,
    /// and neither the user's Magic nor passives count (0x003BDCD8, 0x003BE55C, 0x003BCE98). It costs one icon like a normal action.
    /// </summary>
    /// <param name="cast">The skill it casts, if it casts one.</param>
    public ActionResult Use(Fighter who, Item item, Skill? cast, IReadOnlyList<Fighter> targets, Battlefield? field = null)
    {
        if (cast != null) return Perform(who, cast with { MpCost = 0 }, targets, field);
        var hits = targets.Select(t => Mend(t, Amount(t.MaxHp, item.Hp, item.HpPercent), Amount(t.MaxMp, item.Mp, item.MpPercent), item.Cures)).ToArray();
        who.Smirking = false;
        return new ActionResult(Outcome.Normal, hits, Array.Empty<Fighter>());
    }

    /// <summary>
    /// The end of an action that goes through no skill, attack or item: standing still, passing, swapping, a talk that costs, fusing, fleeing. All eighteen kinds of action
    /// end at 0x003CB060, which takes the Smirk away (0x0022AA5C). Measured for all of them but the fusion. A talk that costs nothing is not an action, and leaves it.
    /// </summary>
    public void Acted(Fighter who) { if (!Rooted) who.Smirking = false; }

    /// <summary>A skill cast in panic that does nothing this way (<see cref="Skill.Vain"/>): it costs as usual.</summary>
    public static ActionResult Waste(Fighter who, Skill skill, IReadOnlyList<Fighter> targets)
    {
        who.Mp = Math.Max(0, who.Mp - who.CostOf(skill));
        who.Smirking = false;
        return new ActionResult(Outcome.Nothing, targets.Select(t => new Hit(t, t, Outcome.Nothing, 0)).ToArray(), Array.Empty<Fighter>());
    }

    /// <summary>
    /// All four on the field have Smirk (0x003CBDA4): each recovers half of maximum HP and MP (0x003CA558), a single point with ailment 3. It applies
    /// only once as long as the four keep it; as soon as one loses it, it can happen again.
    /// </summary>
    /// <param name="done">Whether it has already happened: the caller keeps it until the next action.</param>
    /// <returns>Nothing if it is not the moment.</returns>
    public static IReadOnlyList<Hit> Compose(IReadOnlyList<Fighter?> party, ref bool done)
    {
        bool all = BattleNotices.AllOf(party), now = all && !done;
        done = all;
        return now ? party.Select(f =>
        {
            var (hp, mp) = (Math.Max(1, f!.MaxHp / 2), Math.Max(1, f.MaxMp / 2));
            if (f.Has((int)Ailment.Third)) (hp, mp) = (1, 1);
            return Mend(f, hp, mp, 0) with { Hp = hp, Mp = mp }; // the number is shown even to one who is already full (0x0027E1A0)
        }).ToArray() : Array.Empty<Hit>();
    }

    internal static int Amount(int most, int plain, int percent) => plain != 0 ? plain : percent != 0 ? Math.Max(1, most * percent / 100) : 0;

    /// <summary>Whether someone needs it (0x0028D27C, 0x003400A4): the game does not let it be used if nothing changes.</summary>
    public static bool Helps(Item item, Fighter target)
    {
        if (item.Revives) return target.Fallen;
        if (!target.Standing) return false;
        return item.Hp + item.HpPercent > 0 && target.Hp < target.MaxHp || item.Mp + item.MpPercent > 0 && target.Mp < target.MaxMp || (item.Cures & target.Ailments) != 0;
    }

    /// <summary>
    /// How many HP and MP would return to one, to show it on the bars before confirming (0x00259018 and 0x00232CFC, dry runs): never more than are missing. To a fallen one only what
    /// revives, and only HP; to one who is standing nothing from what revives. An item that casts a skill shows nothing (0x00232D0C).
    /// </summary>
    public static (int Hp, int Mp) Gain(Fighter who, Skill? skill, Item? item, Fighter target)
    {
        int cures = item?.Cures ?? skill?.Cures ?? 0;
        bool raises = (cures & Cure.Death) != 0 && (item != null || cures != Cure.Mask(17));
        if (item is { Skill: > 0 } || target.Astray || raises != target.Fallen) return (0, 0);
        int hp = item != null ? Amount(target.MaxHp, item.Hp, item.HpPercent) : skill != null ? Worth(who, skill, target) : 0;
        int mp = item != null && !raises ? Amount(target.MaxMp, item.Mp, item.MpPercent) : 0;
        if (target.Has((int)Ailment.Third)) (hp, mp) = (Math.Min(hp, 1), Math.Min(mp, 1));
        return (Math.Min(hp, target.MaxHp - target.Hp), Math.Min(mp, target.MaxMp - target.Mp));
    }

    /// <summary>
    /// HP, MP and ailments that are restored. One with ailment 3 recovers a single point at a time, whatever the cure. A fallen one
    /// gets back up only with something that removes death.
    /// </summary>
    /// <remarks>The number is how much the heal is worth, not how much was missing: Dia on one who lost 3 HP shows 70. For one who needs nothing none comes out; for one who needs even just one of the things they all come out:
    /// Soma shows HP even on those who have them full, and so does a cure that removes an ailment (0x0027E1A0, measured in the original with Dia, Recarmdra, Healing Water, Chakra Drop and Soma).</remarks>
    internal static Hit Mend(Fighter target, int hp, int mp, int cures)
    {
        if (target.Astray || !target.Standing && (cures & Cure.Death) == 0) return new Hit(target, target, Outcome.Nothing, 0);
        if (target.Has((int)Ailment.Third)) (hp, mp) = (Math.Min(hp, 1), Math.Min(mp, 1));
        int healed = Math.Min(hp, target.MaxHp - target.Hp), restored = Math.Min(mp, target.MaxMp - target.Mp), gone = target.Ailments & cures;
        target.Hp += healed;
        target.Mp += restored;
        target.Ailments &= ~cures;
        return healed > 0 || restored > 0 || gone != 0 ? new Hit(target, target, Outcome.Normal, hp) { Mp = mp } : new Hit(target, target, Outcome.Nothing, 0);
    }

    /// <summary>
    /// The counterattack: a normal attack that costs no icons, does not provoke another, and if repelled or drained is only
    /// blocked (0x003D3FC4). One who has meanwhile fallen asleep, been bound or panicked does not answer (0x0027E108).
    /// </summary>
    /// <returns>null if they can no longer answer, or if there is nobody left to answer.</returns>
    public ActionResult? Answer(Reply reply, Fighter against) =>
        !reply.Who.Standing || !against.Standing || Helpless(reply.Who) ? null : Act(reply.Who, null, new[] { against }, reply.With, null);

    /// <summary>
    /// Who answers a physical hit that landed (0x003CEDA8): first the one who took it (0x003BD34C), then each of their
    /// companions (0x003D0CF4). One roll for each skill, until one succeeds.
    /// </summary>
    private void Promise(Fighter target, Battlefield? field, List<Reply> replies)
    {
        void Try(Fighter f, Func<Passive, int> chance)
        {
            if (Helpless(f)) return;
            foreach (var p in f.Passives)
                if (chance(p) is > 0 and var c && (_random.UpTo(99) < c || Rooted)) { replies.Add(new Reply(f, p)); return; }
        }
        Try(target, p => p.Counter);
        foreach (var f in field?.Side(target.Enemy).Where(f => f != target).ToArray() ?? Array.Empty<Fighter>()) Try(f, p => p.AllyCounter);
    }

    private static bool Helpless(Fighter f) => f.Has((int)Ailment.Panic) || f.Has((int)Ailment.Sleep) || f.Has((int)Ailment.Bind);

    /// <param name="reply">The counterattack skill, if it is one.</param>
    /// <param name="struck">Called for each target that a physical hit reached and that is still standing.</param>
    private ActionResult Act(Fighter who, Skill? skill, IReadOnlyList<Fighter> targets, Passive? reply, Action<Fighter>? struck)
    {
        // an enemy never runs out of MP: if they are not enough it casts anyway and stays at zero (measured; 0x003D55E8)
        if (skill != null) who.Mp = Math.Max(0, who.Mp - who.CostOf(skill));
        var hits = new List<Hit>();
        List<Fighter> smirks = new(), granted = new();
        var blights = new List<(Fighter On, int Ailments)>();
        var moved = new List<Fighter>();
        bool wasSmirking = who.Smirking;
        int kind = skill?.Kind ?? 0;
        int least = skill?.MinHits ?? who.Strike.MinHits, most = skill?.MaxHits ?? who.Strike.MaxHits;
        // how many hits: a single roll for the whole action, all numbers equally likely (0x003CF884)
        int count = kind is 0 or 1 or 2 && least < most ? Rooted ? most : least + _random.UpTo(most - least) : Math.Max(1, least);
        // An attack can shift stats too (0x003CE8BC): those of the one who takes it, or of the one who dealt it if it comes back. Not if it is dodged,
        // blocked or drained, and only once the hits are over: this action's damage is not affected.
        void Strike(Fighter target, int blows)
        {
            // no damage and no roll: a demon leaves, on anyone else it has failed (0x003D4214)
            if (skill?.Banishes == true) { bool goes = !target.Hero && !target.Guest && !target.Enemy; hits.Add(new Hit(target, target, goes ? Outcome.Normal : Outcome.Missed, 0) { Sent = goes }); return; }
            int first = hits.Count;
            Strikes(who, skill, target, blows, hits, smirks, blights, reply, struck);
            if (skill?.Drains == true && Returned(who, skill, target, hits.Skip(first)) is { } back) hits.Add(back);
            if (skill?.Shifts != true || hits.Count == 0 || hits[^1] is not { Outcome: not (Outcome.Missed or Outcome.Blocked or Outcome.Absorbed) } last) return;
            moved.Add(last.On);
            if (Enumerable.Range(0, 3).All(i => skill.Boosts[i] == 0 || last.On.Boosts[i] == (skill.Boosts[i] > 0 ? 3 : -3))) hits[^1] = last with { Full = true };
        }
        if ((skill?.Reach ?? (reply == null ? who.Strike.Reach : Reach.OneFoe)) == Reach.RandomFoes && kind is 0 or 1 or 2)
        {
            // each hit picks its target and goes its own way, accuracy and critical included
            for (; count > 0 && who.Standing && targets.Where(t => t.Standing).ToArray() is { Length: > 0 } left; count--)
                Strike(left[_random.UpTo(left.Length - 1)], 1);
        }
        else foreach (var target in targets)
        {
            if (kind is 0 or 1 or 2 || skill?.Dooms > 0) Strike(target, count);
            else if (kind == 3) { hits.Add(Heal(who, skill!, target)); if (skill!.Shifts) moved.Add(target); }
            else if (skill?.Summons == true)
            {
                if (skill.Heal > 0 && target.Fallen) Mend(target, Worth(who, skill, target), 0, Cure.Death); // no number (seen in the original)
                hits.Add(new Hit(target, target, Outcome.Normal, 0));
            }
            else
            {
                // ailments are rolled for any skill (0x003CCD84): 117 gives panic to its user, 139 gives Smirk
                int given = Inflicts(who, skill, target), smirk = 1 << (int)Ailment.Smirk;
                if ((given & smirk) != 0) { smirks.Add(target); granted.Add(target); }
                if ((given & ~smirk) != 0) blights.Add((target, given & ~smirk));
                hits.Add(new Hit(target, target, Shift(skill!, target) || given != 0 ? Outcome.Normal : Outcome.Nothing, 0));
            }
        }
        // Ailments arrive when the action is over: one put to sleep by the first hit can still dodge the second (measured). Whoever
        // receives one loses Smirk (0x003BD0A8)
        foreach (var (on, given) in blights)
            if (on.Standing)
            {
                // The wind only carries off party demons: from enemies and from Flynn the game removes it at once (0x003BD164).
                int ailments = on.Enemy || on.Hero ? given & ~(1 << (int)Ailment.Lost) : given;
                if (ailments != 0) (on.Ailments, on.Smirking) = (on.Ailments | ailments, Rooted && on.Smirking);
            }
        foreach (var on in moved) if (on.Standing) Shift(skill!, on);
        // Smirk lasts for a single action, whatever it is (0x003CADC8), but that same action can grant a new one.
        if (wasSmirking) Acted(who);
        foreach (var f in smirks) if (f.Standing) f.Smirking = true;
        if (kind is 0) who.Charged = false;
        if (kind is 1) who.Concentrated = false;
        return new ActionResult(hits.Count == 0 ? Outcome.Normal : hits.Max(h => h.Outcome), hits, smirks.Where(f => f.Smirking).Distinct().ToArray()) { Granted = granted };
    }

    /// <summary>
    /// A burst on one target (0x003CCCD8). All the dice rolls are in the game's order, measured by comparing with the
    /// log of the original: a single roll to hit, the ailments, a single one for the critical, then the damage of each hit.
    /// </summary>
    private void Strikes(Fighter who, Skill? skill, Fighter target, int count, List<Hit> hits, List<Fighter> smirks, List<(Fighter, int)> blights, Passive? reply, Action<Fighter>? struck)
    {
        int element = skill?.Element ?? who.Strike.Element;
        bool only = skill?.Kind == 2; // it only inflicts ailments, with no damage and no hit roll
        var meets = Face(target, element, who, skill?.Kind ?? 0);
        // one that only inflicts ailments is also blocked by whoever is immune to any one of them (0x002283B4)
        int fate = meets.Fate != 0 ? meets.Fate : only && Immune(Curse.Of(who, skill), target) ? 1 : 0;
        if (reply != null && fate != 0) fate = 1;
        bool turned = fate != 0;
        if (!turned && !only && !Lands(who, skill, target)) { hits.Add(new Hit(target, target, Outcome.Missed, 0)); return; }
        int ailments = Inflicts(who, skill, target);
        // the critical is rolled even against one who blocks, repels or drains
        bool weak = meets.Weak || only && KindsOf(skill!.Ailment).Any(k => Meets(element, target, k).Weak);
        var quality = Quality(who, skill, target, element, weak);
        bool critical = quality == Outcome.Critical;
        // Its element breaks it, but not if the hit is a critical: the game leaves before marking it (0x002291B0, 0x002291FC, 0x003CDE74)
        int wall = turned ? fate == 3 && Walled(target, element) ? BattleNotices.Repelled : 0 : target.Wall > 0 && element == target.Wall - 1 && !critical ? BattleNotices.Broken : 0;
        if (wall == BattleNotices.Broken) target.Wall = 0;
        float whole = (turned ? Whole(meets.Percent) : meets.Percent * 0.01f) * Pleroma(who, element);
        if (quality == Outcome.Weak) whole *= 1.25f;
        if (reply != null) whole *= reply.CounterPower * 0.01f;
        // blocked, repelled or drained, only one hit of the burst counts
        if (turned) { TrySmirk(target, critical, smirks); count = 1; }
        if (fate == 1 && element is 6 or 7) target.Tetraja = false; // it has done its job (0x003D469C)

        var on = target;
        var outcome = fate switch { 1 => Outcome.Blocked, 3 => Outcome.Reflected, 4 => Outcome.Absorbed, _ => quality };
        bool off = fate == 1;
        if (fate == 3)
        {
            // The hit comes back. The game asks "does it hit?" again against the one who threw it, roll included, but it only
            // uses the answer for Light and Dark, which fizzle out if that one also blocks, repels or drains (0x003CD00C).
            // Everything else always arrives, and the resistance of the one who threw it does not reduce it. The critical is lost.
            on = who;
            bool safe = Face(who, element, who, skill?.Kind ?? 0).Fate != 0;
            if (!safe && !only) Lands(who, skill, who);
            ailments = Inflicts(who, skill, who);
            off = safe && (element is 6 or 7) && skill != null;
            critical = false;
        }
        if (only) hits.Add(new Hit(target, on, outcome is Outcome.Normal or Outcome.Weak && ailments == 0 ? Outcome.Nothing : outcome, 0));
        else for (int i = 0; i < count && on.Standing; i++)
        {
            // only the first hit of a burst is critical (0x003CD320)
            float scale = !critical ? whole : i == 0 ? whole * 1.5f : whole * 1.5f * (2 / 3f); // then it goes back by multiplying, and a sliver is lost (0x00228B14)
            int damage = Damage(who, skill, on, scale), drained = DamageMp(who, skill, on, scale), way = off ? 0 : outcome == Outcome.Absorbed ? 1 : -1;
            int had = on.Mp;
            on.Mp = Math.Clamp(on.Mp + way * drained, 0, on.MaxMp);
            hits.Add(Apply(target, on, outcome, way * damage) with { Pierced = meets.Pierced && fate == 0, Wall = wall, Mp = outcome == Outcome.Absorbed ? on.Mp - had : way * drained });
        }
        if (on.Standing && !on.Spared && (ailments & Kills) != 0)
        {
            on.Hp = 0;
            on.Fall();
            if (Curse.Of(who, skill).Element is not (6 or 7)) hits[^1] = hits[^1] with { Slain = true };
        }
        if (on.Standing && ailments != 0) blights.Add((on, ailments));
        // a critical that is blocked or drained also counts for the Smirk of whoever scored it (0x003CE6A4)
        if (quality != Outcome.Normal && fate != 3 && !(only && !turned && ailments == 0)) TrySmirk(who, quality == Outcome.Critical, smirks);
        // one left standing only thanks to Endure answers too (measured)
        if (fate == 0 && (skill?.Kind ?? 0) == 0 && target.Standing) struck?.Invoke(target);
    }

    /// <summary>
    /// What returns to the one who drains (0x003CDB9C, 0x003CEBA8): the percentage of all damage, even beyond the HP the target had. Nothing if the
    /// hit is blocked, drained or repelled. One with ailment 3 gets back a single point.
    /// </summary>
    private static Hit? Returned(Fighter who, Skill skill, Fighter target, IEnumerable<Hit> given)
    {
        var landed = given.Where(h => h.On == target && h.Outcome is not (Outcome.Blocked or Outcome.Absorbed or Outcome.Reflected)).ToArray();
        int hp = landed.Sum(h => Math.Max(0, -h.Hp) * skill.DrainHp / 100), mp = landed.Sum(h => Math.Max(0, -h.Mp) * skill.DrainMp / 100);
        if (!who.Standing || hp + mp == 0) return null;
        if (who.Has((int)Ailment.Third)) (hp, mp) = (Math.Min(hp, 1), Math.Min(mp, 1));
        (who.Hp, who.Mp) = (Math.Min(who.MaxHp, who.Hp + hp), Math.Min(who.MaxMp, who.Mp + mp));
        return new Hit(who, who, Outcome.Normal, hp) { Mp = mp, Back = true };
    }

    private const int Kills = 1 << 1;

    /// <summary>The ailment an action can inflict: the skill's, or the weapon's if it is a normal attack (0x002475E4).</summary>
    private readonly record struct Curse(int Ailment, int Chance, bool Sure, int Element)
    {
        public static Curse Of(Fighter who, Skill? skill) => skill == null
            ? new Curse(who.Strike.Ailment, who.Strike.AilmentChance, false, who.Strike.Element)
            : new Curse(skill.Ailment, skill.AilmentChance, skill.SureAilment, skill.Element);
    }

    internal static int[] KindsOf(int ailment) => ailment switch
    {
        0 => Array.Empty<int>(), 19 or 20 => new[] { 5, 6, 7, 8, 9 }, 22 => new[] { 5, 6, 7, 8, 9, 3 }, _ => new[] { ailment },
    };

    /// <summary>Which resistance slot each ailment looks at (0x00246554).</summary>
    private static Guard Meets(int element, Fighter target, int kind)
    {
        int slot = kind == 1 ? element : kind == 3 ? 9 : kind is >= 5 and <= 10 ? kind + 6 : 0;
        var face = Face(target, slot, null, 2);
        return target.Passives.Any(p => (p.Protects & 1 << slot) != 0) ? face with { Fate = 1 } : face;
    }

    /// <summary>How a hit would end, without rolling dice: whether it is stopped (0x002283B4) and whether it finds a weak point, which one with Smirk does not have (0x00228CAC).</summary>
    internal static (bool Stopped, bool Weak) Foresees(Fighter who, Skill? skill, Strike strike, Fighter target)
    {
        int element = skill?.Element ?? strike.Element;
        var meets = Face(target, element, who, skill?.Kind ?? 0);
        var kinds = skill?.Kind == 2 ? KindsOf(skill.Ailment).Select(k => Meets(element, target, k)).Prepend(meets).ToArray() : new[] { meets };
        return (kinds.Any(m => m.Fate != 0), !target.Smirking && kinds.Any(m => m.Weak));
    }

    private static bool Immune(Curse curse, Fighter target) => KindsOf(curse.Ailment).Any(k => Meets(curse.Element, target, k).Fate != 0);

    /// <summary>That ailment does nothing to them (0x002462A0).</summary>
    public static bool Shrugs(Fighter target, int ailment) => KindsOf(ailment).Any(k => Meets(6, target, k).Fate != 0);

    /// <param name="Fate">1 blocks, 3 repels, 4 drains, 0 the hit goes through.</param>
    /// <param name="Pierced">The attacker pierces, and without it would have done less. One who drains with zero in the table does not count (0x003BD470).</param>
    private readonly record struct Guard(int Fate, bool Weak, int Percent, bool Pierced = false);

    /// <summary>
    /// How an element is taken, table and passive skills together (0x002462A0, 0x002283B4). Draining comes before
    /// repelling, repelling before blocking. One who resists, however they do it, halves the table's percentage
    /// once, in integers: 50 becomes 25, 25 becomes 12. One who pierces an element is stopped only by one who repels.
    /// Tetrakarn repels physical hits and Makarakarn spells, whatever the element, except those with none (17); Makarakarn always
    /// repels Light and Dark, and Tetraja blocks them.
    /// </summary>
    private static Guard Face(Fighter target, int element, Fighter? from, int kind)
    {
        var table = target.Against(element);
        bool Is(int kind, int effect) => table.Kind == kind || target.Passives.Any(p => p.Element == element && p.Effect == effect);
        bool pierces = from != null && from.Passives.Any(p => p.Pierces == element);
        bool soul = element is 6 or 7;
        bool mirror = element != 17 && (kind == 0 && target.Tetrakarn || kind == 1 && target.Makarakarn) || soul && target.Makarakarn || Walled(target, element);
        int fate = Is(4, 4) && !pierces ? 4 : Is(3, 3) || mirror ? 3 : (Is(1, 2) || soul && target.Tetraja) && !pierces ? 1 : 0;
        int percent = Is(5, 1) ? table.Percent * 50 / 100 : table.Percent;
        return new Guard(fate, table.Kind == 2, pierces ? Math.Max(100, percent) : percent, pierces && percent < 100 && !(percent == 0 && Is(4, 4)));
    }

    /// <summary>The bosses' wall repels every element that is not its own (0x002464F0).</summary>
    private static bool Walled(Fighter target, int element) => target.Wall > 0 && element != 17 && element != target.Wall - 1;

    /// <summary>
    /// How the menu announces a hit (0x002462A0, 0x002292AC), with the numbers of <see cref="Resistance"/>: repelling comes before draining, then
    /// blocking, weak and resisting. That the attacker pierces is said separately.
    /// </summary>
    public static (int Kind, bool Pierced) Facing(Fighter target, int element, int kind, Fighter? from)
    {
        if (element is < 0 or >= Resistance.Count) return (0, false);
        int table = target.Against(element).Kind;
        bool Is(int kind, int effect) => table == kind || target.Passives.Any(p => p.Element == element && p.Effect == effect);
        bool soul = element is 6 or 7;
        bool mirror = kind == 0 && target.Tetrakarn || kind == 1 && target.Makarakarn || soul && target.Makarakarn || Walled(target, element);
        int all = Is(3, 3) || mirror ? 3 : Is(4, 4) ? 4 : Is(1, 2) || soul && target.Tetraja ? 1 : table == 2 ? 2 : Is(5, 1) ? 5 : 0;
        return (all, from != null && from.Passives.Any(p => p.Pierces == element));
    }

    /// <summary>Skills that boost an element multiply together (0x003BDC10).</summary>
    private static float Pleroma(Fighter who, int element)
    {
        float all = 1;
        foreach (var p in who.Passives) if (p.Element == element) all *= p.Effect switch { 5 => 1.25f, 6 => 1.5f, _ => 1 };
        return all;
    }

    /// <summary>
    /// Ailments (0x003BD508): the skill's probability, plus a quarter of the Agility difference and half of the
    /// Luck one, with a spread of 5%, never below half nor above double, times the target's resistance to that ailment.
    /// Those inflicted by a normal attack use the same calculation.
    /// </summary>
    private int Inflicts(Fighter who, Skill? skill, Fighter target)
    {
        var curse = Curse.Of(who, skill);
        if (curse.Ailment == 0 || target.Sheltered) return 0;
        int[] kinds = KindsOf(curse.Ailment);
        if (curse.Chance != 255 && Immune(curse, target)) return 0;
        int all = kinds.Sum(k => 1 << k);
        if (curse.Chance == 255) return all;
        if (Rooted) all &= ~(1 << (int)Ailment.Lost); // the wind carries nobody off, but its die is rolled (0x003BD894)
        if (curse.Sure) return all;
        float chance = curse.Chance, most = chance * 2, least = chance / 2;
        chance += (who.Stats[Speed] - target.Stats[Speed]) * 0.25f + (who.Stats[Luck] - target.Stats[Luck]) * 0.5f + who.Bonus(skill, Upgrade.Ailment);
        foreach (int kind in kinds)
        {
            float shift = _random.Between(-5, 5); // with flag 24 it rolls anyway and ignores it (0x003BD9F0)
            float now = chance + (Rooted ? 0 : shift) * 0.01f * chance;
            if (kind is not (1 or 2 or 4 or 10)) now *= 1 - target.Passives.Sum(p => p.Shelter) * 0.01f; // before the limit: sheltering does not go below half (0x003BDABC)
            var meets = Meets(curse.Element, target, kind);
            now = Math.Min(most, Math.Max(least, now)) * (meets.Percent * 0.01f);
            if (!target.Enemy) now *= _level.AilmentsToAllies;
            int tilt = kind == Tilt.Ailment && (kind == 5 || target.Enemy && kind == 1 || !target.Enemy && kind == 3) ? Tilt.By : 0;
            // instant death that does not come from Light or Dark has one more roll, on the same percentage as Death's Door: 100 Flynn, 0 bosses (+0x216, 0x003BDB68)
            if (kind == 1 && curse.Element is not (6 or 7) && target.Doomed <= _random.UpTo(99)) (now, tilt) = (-1, -1);
            if (!Rooted && (int)now + tilt < _random.UpTo(99)) all &= ~(1 << kind);
        }
        return all;
    }

    private static float Whole(int percent) => percent == 0 ? 1 : percent * 0.01f;

    private static Hit Apply(Fighter target, Fighter on, Outcome outcome, int change)
    {
        int before = on.Hp;
        on.Hp = Math.Clamp(on.Hp + change, 0, on.MaxHp);
        if (before > 0 && !on.Standing) Endure(on);
        if (!on.Standing) on.Fall();
        return new Hit(target, on, outcome, change); // even with full HP one sees how much is drained (seen in the original: 37 on the unhurt Minotaur)
    }

    /// <summary>
    /// Who does not fall (0x00228140): Endure leaves 1 HP, Enduring Soul gives them all back. Each once per battle and per species, and one who
    /// has both uses the second first.
    /// </summary>
    internal static void Endure(Fighter f)
    {
        if (f.Spared) { f.Hp = 1; return; }
        int which = f.Passives.Select(p => p.Endure).Where(e => e != 0 && !f.Endured.Contains((f.Hero, f.Enemy, f.Demon, e))).DefaultIfEmpty(0).Max();
        if (which == 0) return;
        f.Endured.Add((f.Hero, f.Enemy, f.Demon, which));
        f.Hp = which == 2 && !f.Has((int)Ailment.Third) ? f.MaxHp : 1;
        f.Held = which;
    }

    /// <summary>One's alignment: 0 Law, 1 neutral, 2 Chaos. Without this, everyone is neutral.</summary>
    public Func<Fighter, int> Side { get; init; } = _ => 1;

    /// <summary>The alignment from the game's values (0x00337500): 4, 1 and 5 of byte +5 of the sheet, or of Flynn's (<see cref="SideOf"/>).</summary>
    public static int SideFrom(int value) => value switch { 1 => 1, 5 => 2, _ => 0 };
    /// <summary>Flynn's alignment from how far he leans (0x00247344): from 9 up Law, from -9 down Chaos.</summary>
    public static int SideOf(int leaning) => leaning <= -9 ? 2 : leaning >= 9 ? 0 : 1;

    /// <summary>The guided battle does not roll (manager +0xE0, bit 0x20000000): neither to hit, nor for criticals, nor on damage.</summary>
    public bool Steady { get; init; }
    /// <summary>The wind carries nobody off (+0x44A0, bit 0x40000, 0x003BD88C), and Smirk is neither gained from hits nor lost (0x0022AA5C).</summary>
    public bool Rooted { get; init; }

    /// <summary>
    /// Neither the hit nor the damage is rolled: the guided battle (0x00228814, 0x00228F98, 0x003BE508) and those with flag 24 (0x00228834, 0x00228FDC, 0x003BDF18).
    /// With 24, in addition, the number of hits is the maximum (0x003CF830), chance passives always trigger (0x003BD3CC, 0x003BF10C) and difficulty does not touch damage (0x003BECA8, 0x003BEFDC).
    /// </summary>
    private bool Diceless => Steady || Rooted;

    /// <summary>Hit or miss (0x002283B4). Between 50 and 98 in 100, almost only by Agility difference.</summary>
    public bool Lands(Fighter who, Skill? skill, Fighter target)
    {
        // one who is asleep, bound or sick does not dodge
        if (target.Has((int)Ailment.Sleep) || target.Has((int)Ailment.Bind) || target.Has((int)Ailment.Sick) || Diceless) return true;
        return _random.UpTo(99) <= (int)Chance(who, skill, target);
    }

    public float Chance(Fighter who, Skill? skill, Fighter target)
    {
        if (who.Smirking && !target.Smirking) return 100;
        if (!who.Smirking && target.Smirking) return 15;
        float chance = (95 + (who.Stats[Speed] - target.Stats[Speed]) * 0.35f + (who.Stats[Luck] - target.Stats[Luck]) * 0.1f)
            * Step(_numbers.Agility, who.Boosts[(int)Boost.Agility]) * Step(_numbers.Agility, -target.Boosts[(int)Boost.Agility])
            * Step(_numbers.Agility, who.Passives.Sum(p => p.Reaction)) * Step(_numbers.Agility, -target.Passives.Sum(p => p.Reaction))
            * (skill?.Accuracy ?? who.Strike.Accuracy) / 100f;
        chance = Math.Clamp(chance, 50, 98);
        return who.Enemy ? chance : chance * _level.AllyAccuracy;
    }

    /// <summary>
    /// Weak point, critical or ordinary hit (0x00228B30). The weak point comes first: one who hits it does not score a critical.
    /// Only physical and gun hits can score a critical, and one with Smirk is safe from both.
    /// </summary>
    private Outcome Quality(Fighter who, Skill? skill, Fighter target, int element, bool weak)
    {
        if (target.Smirking) { if (!Diceless && (element is 0 or 1 || skill?.Kind == 0)) _random.UpTo(99); return Outcome.Normal; }
        if (weak) return Outcome.Weak;
        if (element is not (0 or 1) && skill?.Kind != 0 || Diceless) return Outcome.Normal;
        return _random.UpTo(99) <= CriticalChance(who, skill, target, element) ? Outcome.Critical : Outcome.Normal;
    }

    private static int CriticalChance(Fighter who, Skill? skill, Fighter target, int element)
    {
        int chance = Math.Clamp((skill?.Critical ?? who.Strike.Critical) + (int)((who.Stats[Luck] - target.Stats[Luck]) * 0.25f) + 1, 1, 99);
        chance = chance * (int)((1 + who.Passives.Sum(p => p.Critical) * 0.01f) * 100) / 100;
        // with Smirk a normal attack almost always scores a critical, less with the gun
        if (who.Smirking && skill == null) chance = Math.Clamp(chance, element == 1 ? 70 : 95, 99);
        return chance;
    }

    /// <summary>
    /// The damage (0x003BDCD8, which calls 0x003BEDD0 for physical hits and 0x003BEB40 for spells). No stat of the
    /// target reduces it: resistances, buffs and ailments count.
    /// </summary>
    private int Damage(Fighter who, Skill? skill, Fighter target, float scale) => Dulled(target, Whole(who, skill, target, scale));

    /// <summary>The ailment that takes hold more or less in this encounter: see <see cref="Burroughs.Formats.Formation.Tilt"/>.</summary>
    public (int Ailment, int By) Tilt { get; set; }

    /// <summary>The enemies are behind a barrier: any hit takes one from them, of HP and of MP (0x003CD430). A script raises and removes it, against Xi Wangmu.</summary>
    public bool Warded { get; set; }
    private int Dulled(Fighter target, int damage) => Warded && target.Enemy ? Math.Min(1, damage) : damage;

    private int Whole(Fighter who, Skill? skill, Fighter target, float scale)
    {
        if (skill != null)
        {
            if (skill.Dooms > 0) return Math.Min(target.Hp - 1, target.Has(skill.Dooms) && target.Doomed > _random.UpTo(99) ? target.Hp - 1 : 1);
            if (skill.LeavesOne) return Math.Max(0, target.Hp - 1);
            if (skill.HpPercent == 50) return target.Hp - target.Hp / 2;
            if (skill.HpPercent > 0) return target.Hp * skill.HpPercent / 100;
            // at most 999, and nothing if they stop none (0x003BDF58, 0x003BE124)
            if (skill.FixedDamage > 0) return !skill.CountsGuards ? skill.FixedDamage : Math.Min(999, skill.FixedDamage * Enumerable.Range(0, 8).Count(e => target.Against(e).Kind is not (0 or 2 or 5)));
            if (skill.HalvesMp || skill.Robs != 0 || skill.DrainMp != 0 && skill.DrainHp == 0) return 0; // and does not roll
        }
        int damage = Rolled(Raw(who, skill, target, scale));
        return skill?.DrainHp > 0 ? Math.Min(damage, target.MaxHp) : damage; // the maximum, not what is left (0x003BE538)
    }

    /// <summary>
    /// The MP damage (0x003BE55C), which only spells do: the same calculation as HP, with its own roll, and never more than are left. Or half of
    /// those left, with no roll.
    /// </summary>
    private int DamageMp(Fighter who, Skill? skill, Fighter target, float scale)
    {
        if (skill is not { Kind: 1, Robs: 0 }) return 0;
        if (skill.HalvesMp) return Dulled(target, target.Mp / 2);
        return skill.DrainMp == 0 ? 0 : Dulled(target, Math.Min(Rolled(Raw(who, skill, target, scale)), target.Mp));
    }

    /// <summary>How much macca it takes (0x003BCE40): always from Flynn's purse, whoever uses it.</summary>
    public static int Robbed(int macca, int left) => left == 0 ? 0 : macca * (100 - left) / 100;

    /// <summary>The damage spread.</summary>
    private int Rolled(int damage)
    {
        if (damage <= 0 || Diceless) return damage;
        damage += _random.UpTo(15);
        // The game calls 0x003BDCD8 a second time for heals (0x003CD3CC): it rolls too, and the number is wasted. With MP it does the same.
        _random.UpTo(15);
        return damage;
    }

    /// <summary>The damage before the spread.</summary>
    private int Raw(Fighter who, Skill? skill, Fighter target, float scale)
    {
        // Order matters: results that are exact integers fall one side or the other depending on the rounding at each step, and the game truncates at the end.
        bool magic = skill?.Kind == 1;
        float result = skill == null ? who.Stats[who.Strike.Gun ? Dexterity : Strength] + who.Strike.Power
            : skill.Power + (magic ? who.Stats[Magic] : who.Stats[Dexterity] + who.Stats[Strength] * 0.5f) * 4.5f;
        // the attacker: Smirk is worth as much as the maximum buff, in place of whatever is there (0x0022A824)
        float strength = who.Smirking ? _numbers.Power[^1] : Step(_numbers.Power, who.Boosts[(int)Boost.Attack]);
        if (magic ? who.Concentrated : who.Charged) strength *= 2.5f;
        if (magic && who.Swollen > 0) strength *= 1.25f; // 0x0022A9BC
        strength *= Step(_numbers.Power, -target.Boosts[(int)Boost.Defense]); // the two strengths together, before touching the damage (0x003BEE88)
        result *= 1 / 3f; // it multiplies by one third, it does not divide by three (0x003BEFA8)
        result *= scale;
        result *= strength;
        result *= who.Enemy ? 0.8f : 1;
        result *= who.Strike.Percent * 0.01f;
        if (skill != null) result = result / ((skill.MinHits + skill.MaxHits) * 0.5f) + who.Bonus(skill, Upgrade.Power); // the normal attack does not divide by the number of hits
        if (!Rooted) result *= target.Enemy ? _level.ToEnemies : _level.ToAllies;
        // Judgement, Holy Wrath, Sea of Chaos and the like weigh more on a single alignment; so do two swords, Sophia's Sword and Longinus (0x003BED18, 0x003BF020)
        if ((skill?.Tilts ?? who.Strike.Tilts)[Math.Clamp(Side(_real?.GetValueOrDefault(target) ?? target), 0, 2)] is > 0 and var tilt) result *= tilt * 0.01f;
        int damage = (int)result;
        if (magic && skill!.Drains) damage = Math.Min(100, damage / 3); // 0x003BE214
        if (who.Has((int)Ailment.Sick)) damage -= damage * 25 / 100;
        if (target.Has((int)Ailment.Sleep)) damage += damage * 25 / 100;
        return damage;
    }

    private static float Step(float[] ladder, int boost) => ladder[Math.Clamp(boost, -3, 3) + 3];

    /// <summary>
    /// Smirk (0x0022899C). It is tried by whoever hits a weak point or scores a critical, and by whoever blocks, repels or drains.
    /// </summary>
    private void TrySmirk(Fighter f, bool critical, List<Fighter> to)
    {
        int chance = critical ? 85 : f.Enemy ? 40 : 30;
        if (f.Enemy && f.HpPercent <= 40) chance = Math.Max(chance, 70); // an enemy in bad shape smirks more readily
        chance = (int)((f.Enemy ? _level.EnemySmirk : _level.AllySmirk) * chance);
        if (_random.UpTo(99) < chance && !Rooted) to.Add(f); // the die is rolled anyway (0x0022AA5C)
    }

    /// <summary>
    /// Whether one needs it (0x0023D5E4): missing HP or an ailment it removes, a buff that moves, a shield or a charge they do not have yet.
    /// Among those that revive only 17, Recarmdra, is also of use to one who is standing.
    /// </summary>
    public static bool Helps(Skill skill, Fighter target)
    {
        if (skill.Opaque || skill.Escapes || skill.Recalls || skill.Icons > 0) return true; // does not depend on who receives it
        if (skill.Beams) return target.Standing && target.Ailments == 0;
        bool heals = skill.Heal > 0 || skill.HealPercent > 0, moves = skill.Inverts || skill.Boosts.Any(b => b != 0);
        if (!heals && !moves && skill.Cures == 0 && skill.Grants == 0 && !skill.Swells && skill.Stretches == 0) return true; // nothing to check: the game lets it through
        if ((skill.Cures & Cure.Death) != 0 && target.Fallen) return true;
        if (!target.Standing) return false;
        if (heals && target.Hp < target.MaxHp && ((skill.Cures & Cure.Death) == 0 || skill.Cures == Cure.Mask(17))) return true;
        if ((skill.Cures & target.Ailments) != 0) return true;
        if (moves && Enumerable.Range(0, 3).Any(i => skill.Inverts ? target.Boosts[i] != 0 : Skill.Shifted(target.Boosts[i], skill.Boosts[i]) != target.Boosts[i])) return true;
        if (skill.Swells && target.Swollen <= 0 || skill.Stretches > 0 && !target.Stretched) return true;
        bool Lacks(Ward one, bool has) => (skill.Grants & one) != 0 && !has;
        return Lacks(Ward.Tetrakarn, target.Tetrakarn) || Lacks(Ward.Makarakarn, target.Makarakarn) || Lacks(Ward.Tetraja, target.Tetraja)
            || Lacks(Ward.Charge, target.Charged) || Lacks(Ward.Concentrate, target.Concentrated);
    }

    /// <summary>Gray in the list: a heal or a buff (kinds 3, 4, 7, 8 and 9) that right now is of no use to any of those it goes to (0x0028D5C4).</summary>
    public static bool Idle(Skill skill, Fighter who, IEnumerable<Fighter> friends, IEnumerable<Fighter> foes, Odds? odds = null)
    {
        if (skill.Kind is not (3 or 4 or 7 or 8 or 9)) return false;
        var (flee, bench, icons, stock) = odds ?? new Odds(true, true, 0);
        if (skill.Escapes) return !flee;            // 0x0023D99C
        if (skill.Recalls) return !bench;           // 0x0033FE88
        if (skill.Summons) return stock < (who.Hero ? 1 : 2); // having one demon is enough, wherever it is; a demon needs another one (0x0033FD64)
        if (skill.Icons > 0) return icons >= 8;     // 0x0023DA08
        if (skill.Peaks && who.Boosts.All(b => b < 3)) return false; // 0x0023DA8C
        var asked = skill.Aim switch { 0 or 1 => foes, 4 => new[] { who }, 5 or 6 => friends.Concat(foes), _ => friends };
        return !asked.Any(t => Helps(skill, t));
    }

    /// <summary>Who comes in with 127, in the order of the places: standing and not strayed, from the highest level; on a tie the lowest race (0x0032B580).</summary>
    public static Fighter[] Strongest(IEnumerable<Fighter> squad, int seats) =>
        squad.Where(f => !f.Hero && !f.Guest && f.Standing && !f.Astray).OrderByDescending(f => f.Level).ThenBy(f => f.Race).Take(seats).ToArray();

    /// <summary>Heals are always worth the same: the healer's Magic does not count (0x003BDCD8, kind 3).</summary>
    internal static Hit Heal(Fighter who, Skill skill, Fighter target)
    {
        return Mend(target, Worth(who, skill, target), 0, skill.Cures);
    }

    internal static int Worth(Fighter who, Skill skill, Fighter target) =>
        skill.Heal == 4000 ? target.MaxHp : skill.HealPercent > 0 ? target.MaxHp * skill.HealPercent / 100 : (int)(skill.Heal * Pleroma(who, Passive.Healing) + who.Bonus(skill, Upgrade.Heal));

    private static bool Shift(Skill skill, Fighter target)
    {
        bool any = false;
        for (int i = 0; i < 3; i++)
        {
            int now = Skill.Shifted(target.Boosts[i], skill.Boosts[i]);
            if (skill.Inverts) now = -now;
            any |= now != target.Boosts[i];
            target.Boosts[i] = now;
        }
        void Give(Ward one, ref bool has) { if ((skill.Grants & one) != 0) { any |= !has; has = true; } }
        Give(Ward.Tetrakarn, ref target.Tetrakarn);
        Give(Ward.Makarakarn, ref target.Makarakarn);
        Give(Ward.Tetraja, ref target.Tetraja);
        Give(Ward.Charge, ref target.Charged);
        Give(Ward.Concentrate, ref target.Concentrated);
        if (skill.Swells) (target.Swollen, any) = (3, true);
        any |= target.Stretch(skill.Stretches);
        if (skill.Walls > 0) (target.Wall, any) = (skill.Walls, true);
        return any;
    }
}
