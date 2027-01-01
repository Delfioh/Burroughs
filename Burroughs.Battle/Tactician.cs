using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>A move by the automatic player. With no targets it passes.</summary>
/// <param name="Worth">What it is worth, in enemy HP, the rest of the turn included: used to compare and to understand.</param>
public sealed record Ploy(Skill? Skill, Item? Item, bool Gun, IReadOnlyList<Fighter> Targets, float Worth = 0)
{
    public bool Passes => Targets.Count == 0;
}

/// <summary>
/// How the pilot plays when it plays well. <b>Not part of the game</b>: it is a test player, used to find out whether one wins by playing well. Everything is measured in HP taken from the
/// enemies. For each move it looks at what it does and how many icons it leaves, and the icons left are worth what those who come after could do with them: this is why it passes
/// when someone else has the weak point, and why it avoids getting a hit blocked. One HP of ours is worth as much as it weighs in the race to who falls first.
/// It knows everyone's resistances and the enemies' skills, like one who has already read the Analyze; it does not know what they will do.
/// </summary>
public sealed class Tactician
{
    private readonly BattleRules _rules;
    private readonly Func<int, Skill?> _skillOf;

    public Tactician(BattleRules rules, Func<int, Skill?> skillOf) => (_rules, _skillOf) = (rules, skillOf);

    /// <summary>How much MP weigh: 0 they do not count. One who has a long way to go saves them.</summary>
    public float Thrift { get; init; } = 0.3f;

    /// <summary>An action reduced to what matters for the icons: how much it yields, and with what probability it costs half an icon, two or all of them.</summary>
    private readonly record struct Shot(float Gain, float Half, float Two, float All);

    private sealed record Scene(Fighter[] Ours, Fighter[] Foes, float Dealt, float Taken, float Turns, float Rate, Dictionary<Fighter, float> Menace, Dictionary<Fighter, float> Danger, Dictionary<Fighter, float> Best)
    {
        /// <summary>What one of our actions yields on average.</summary>
        public float Action => Dealt / Math.Max(1, Ours.Length);
        /// <summary>How many turns remain after this one, and no more than six: beyond that nothing is calculated.</summary>
        public float Horizon => Math.Clamp(Turns - 0.7f, 0, 6);
    }

    /// <param name="line">Who is still in line in this cycle, starting from the one acting now (<see cref="Rounds.Waiting"/>).</param>
    /// <param name="bag">The items they can use, with the skill each casts.</param>
    public Ploy Choose(Fighter who, IReadOnlyList<Fighter> line, TurnIcons icons, Battlefield field, IEnumerable<(Item Item, Skill? Cast)>? bag = null) =>
        Weigh(who, line, icons, field, bag).MaxBy(p => p.Worth)!;

    /// <summary>All the possible moves with their value.</summary>
    public IReadOnlyList<Ploy> Weigh(Fighter who, IReadOnlyList<Fighter> line, TurnIcons icons, Battlefield field, IEnumerable<(Item Item, Skill? Cast)>? bag = null)
    {
        var scene = Survey(field);
        if (scene.Foes.Length == 0) return new[] { new Ploy(null, null, false, Array.Empty<Fighter>()) };
        var after = Ahead(who, line, scene);
        var memo = new Dictionary<(int, int, int), float>();
        float Then(Outcome outcome) => Left(icons.After(outcome, field.Dearer), 0);
        float Left(TurnIcons now, int at)
        {
            if (now.Total <= 0 || after.Length == 0) return 0;
            if (memo.TryGetValue((now.Whole, now.Total, at), out float known)) return known;
            float best = Left(now.After(Outcome.Passed), at + 1);
            foreach (var s in after[at % after.Length]) best = Math.Max(best, s.Gain + Odds(s, now, at + 1));
            return memo[(now.Whole, now.Total, at)] = best;
        }
        float Odds(Shot s, TurnIcons now, int next) => s.Half * Left(now.After(Outcome.Weak), next) + s.Two * Left(now.After(Outcome.Missed, field.Dearer), next)
            + (1 - s.Half - s.Two - s.All) * Left(now.After(Outcome.Normal), next);
        float Spent(Shot s) => s.Half * Then(Outcome.Weak) + s.Two * Then(Outcome.Missed) + (1 - s.Half - s.Two - s.All) * Then(Outcome.Normal);

        var all = new List<Ploy> { new(null, null, false, Array.Empty<Fighter>(), Then(Outcome.Passed)) };
        void Shoot(Skill? skill, Item? item, bool gun, float cost)
        {
            var reach = skill?.Reach ?? (gun ? who.Gun! : who.Strike).Reach;
            foreach (var on in reach == Reach.OneFoe ? scene.Foes.Select(f => new[] { f }) : new[] { scene.Foes })
                if (Aim(who, skill, gun, on, scene) is { } shot) all.Add(new Ploy(skill, item, gun, on, shot.Gain - cost + Spent(shot)));
        }
        void Aid(Skill skill, Item? item, float cost)
        {
            foreach (var (on, gain) in Helped(who, skill, scene, field)) if (gain > 0) all.Add(new Ploy(skill, item, false, on, gain - cost + Then(Outcome.Normal)));
        }
        Shoot(null, null, false, 0);
        if (who.Gun != null) Shoot(null, null, true, 0);
        foreach (var s in who.Skills.Select(_skillOf).OfType<Skill>())
        {
            if (!s.Usable || who.CostOf(s) > who.Mp) continue;
            float cost = Thrift * scene.Action * who.CostOf(s) / Math.Max(1, who.MaxMp);
            if (s.Kind is 0 or 1 or 2 && Hostile(s.Reach)) Shoot(s, null, false, cost);
            else if (s.Kind is 3 or 4 && s.Reach != Reach.Everyone) Aid(s, null, cost);
        }
        // An item is something that is gone afterwards: on a tie something else is preferred.
        foreach (var (item, cast) in bag ?? Array.Empty<(Item, Skill?)>())
        {
            float cost = 0.25f * scene.Action;
            if (cast != null) { if (cast.Kind is 0 or 1 or 2 && Hostile(cast.Reach)) Shoot(cast, item, false, cost); else if (cast.Kind is 3 or 4 && cast.Reach != Reach.Everyone) Aid(cast, item, cost); }
            else foreach (var (on, gain) in Mended(item, scene, field)) if (gain > 0) all.Add(new Ploy(null, item, false, on, gain - cost + Then(Outcome.Normal)));
        }
        return all;
    }

    private static bool Hostile(Reach reach) => reach is Reach.OneFoe or Reach.AllFoes or Reach.RandomFoes;

    /// <summary>Where the battle stands: how much we take in a turn, how much they take, who threatens and who is at risk.</summary>
    private Scene Survey(Battlefield field)
    {
        Fighter[] ours = field.Team(false).ToArray(), foes = field.Side(true).ToArray();
        var (dealt, best) = Dealt(ours, foes);
        var (taken, menace, danger) = Taken(ours, foes);
        float theirs = foes.Sum(f => f.Hp), left = Math.Max(1, ours.Sum(f => f.Hp));
        return new Scene(ours, foes, Math.Max(1, dealt), taken, theirs / Math.Max(1, dealt), Math.Clamp(theirs / left, 0.1f, 10), menace, danger, best);
    }

    /// <summary>Everyone's best hit, added up: it is a turn without weak points.</summary>
    private (float All, Dictionary<Fighter, float> Best) Dealt(Fighter[] ours, Fighter[] foes)
    {
        var best = new Dictionary<Fighter, float>();
        foreach (var f in ours)
        {
            float most = 0;
            foreach (var (skill, gun) in Blows(f))
            {
                float sum = 0;
                bool stopped = false;
                foreach (var on in foes)
                {
                    var see = _rules.Foresee(f, skill, gun, on);
                    float gets = see.Fate != 0 ? 0 : Math.Min(on.Hp, see.Damage * see.Lands) * (see.Weak ? 1.4f : 1);
                    stopped |= see.Fate != 0;
                    sum = Reaches(skill, gun, f) switch { Reach.OneFoe => Math.Max(sum, gets), Reach.RandomFoes => sum + gets / foes.Length, _ => sum + gets };
                }
                most = Math.Max(most, stopped && Reaches(skill, gun, f) != Reach.OneFoe ? sum * 0.3f : sum);
            }
            best[f] = most;
        }
        return (best.Values.Sum(), best);
    }

    private static Reach Reaches(Skill? skill, bool gun, Fighter f) => skill?.Reach ?? (gun ? f.Gun! : f.Strike).Reach;

    private IEnumerable<(Skill? Skill, bool Gun)> Blows(Fighter f)
    {
        yield return (null, false);
        if (f.Gun != null) yield return (null, true);
        foreach (var s in f.Skills.Select(_skillOf).OfType<Skill>())
            if (s.Kind is 0 or 1 && Hostile(s.Reach) && (f.Enemy || s.Usable && f.CostOf(s) <= f.Mp)) yield return (s, false);
    }

    /// <summary>
    /// What to expect from their turn: between the average of their hits and the worst, halfway, for as many icons as they have. A weak point gives them half a one.
    /// </summary>
    private (float All, Dictionary<Fighter, float> Menace, Dictionary<Fighter, float> Danger) Taken(Fighter[] ours, Fighter[] foes)
    {
        var menace = new Dictionary<Fighter, float>();
        var danger = ours.ToDictionary(f => f, _ => 0f);
        float all = 0;
        foreach (var e in foes)
        {
            var blows = Blows(e).Select(b =>
            {
                var gets = ours.Select(f => { var see = _rules.Foresee(e, b.Skill, b.Gun, f); return see.Fate != 0 ? 0 : see.Damage * see.Lands * (see.Weak ? 1.5f : 1 + see.Critical * 0.5f); }).ToArray();
                if (Reaches(b.Skill, b.Gun, e) is Reach.OneFoe or Reach.RandomFoes) for (int i = 0; i < gets.Length; i++) gets[i] /= ours.Length;
                return gets;
            }).ToArray();
            var worst = blows.MaxBy(b => b.Sum())!;
            float acts = Math.Max(1, e.Icons) * (e.Has((int)Ailment.Sleep) || e.Has((int)Ailment.Bind) ? 0.4f : e.Has((int)Ailment.Panic) ? 0.6f : 1), sum = 0;
            for (int i = 0; i < ours.Length; i++)
            {
                float one = acts * (blows.Average(b => b[i]) + worst[i]) / 2;
                danger[ours[i]] += one;
                sum += one;
            }
            menace[e] = sum;
            all += sum;
        }
        return (all, menace, danger);
    }

    /// <summary>What those who act next can do: first those still in line, then everyone again, from the fastest.</summary>
    private Shot[][] Ahead(Fighter who, IReadOnlyList<Fighter> line, Scene scene)
    {
        var shots = scene.Ours.ToDictionary(f => f, f => Blows(f).SelectMany(b =>
            (Reaches(b.Skill, b.Gun, f) == Reach.OneFoe ? scene.Foes.Select(e => new[] { e }) : new[] { scene.Foes }).Select(on => Aim(f, b.Skill, b.Gun, on, scene))).OfType<Shot>().ToArray());
        var round = scene.Ours.OrderByDescending(f => f.Stats[3] + (f.Hero ? 5 : 0)).ToArray();
        var next = line.Where(f => f != who && shots.ContainsKey(f)).ToList();
        while (next.Count < 18 && round.Length > 0) next.AddRange(round);
        return next.Select(f => shots[f]).ToArray();
    }

    /// <summary>An attack: how much it yields and what it costs. The worst outcome among all the targets it takes counts.</summary>
    private Shot? Aim(Fighter who, Skill? skill, bool gun, IReadOnlyList<Fighter> on, Scene scene)
    {
        float gain = 0, clean = 1, plain = 1, all = 0, smirks = 0;
        bool random = Reaches(skill, gun, who) == Reach.RandomFoes;
        float share = random ? 1f / on.Count : 1;
        foreach (var f in on)
        {
            var see = _rules.Foresee(who, skill, gun, f);
            if (see.Fate is 3 or 4)
            {
                all = 1 - (1 - all) * (1 - share);
                gain -= share * see.Damage * (see.Fate == 3 ? scene.Rate : 1);
                continue;
            }
            float lands = see.Fate == 1 ? 0 : see.Lands, bright = see.Weak ? 1 : see.Critical;
            clean *= 1 - share * (1 - lands);
            plain *= 1 - share * bright;
            smirks = Math.Max(smirks, lands * (see.Weak ? 0.3f : see.Critical * 0.85f));
            float worth = Prize(f, scene), damage = Math.Min(f.Hp, see.Damage), falls = see.Damage >= f.Hp ? lands : 0;
            gain += share * (lands * damage * worth + falls * 0.3f * scene.Rate * scene.Menace[f]);
            if (see.Fate == 0 && falls < 1) gain += share * lands * (1 - falls) * Curses(who, skill, f, scene);
            if (see.Fate == 0 && skill?.Shifts == true && on.Count == 1) gain += lands * Moved(new[] { f }, skill, scene);
        }
        if (skill?.DrainHp > 0 && gain > 0) gain += scene.Rate * 0.3f * Math.Min(who.MaxHp - who.Hp, gain * skill.DrainHp / 100);
        float rest = 1 - all;
        return new Shot(gain + smirks * 0.4f * scene.Best.GetValueOrDefault(who), rest * clean * (1 - plain), rest * (1 - clean), all);
    }

    /// <summary>How much one HP of that enemy is worth: more if it threatens a lot and has few left.</summary>
    private static float Prize(Fighter f, Scene scene) => 1 + Math.Min(3, 0.5f * scene.Rate * scene.Menace[f] * Math.Min(scene.Turns, 4) / Math.Max(1, f.Hp));

    private float Curses(Fighter who, Skill? skill, Fighter on, Scene scene)
    {
        if ((skill?.Ailment ?? who.Strike.Ailment) == 0) return 0;
        float P(int kind) => _rules.Afflicts(who, skill, on, kind);
        float turn = scene.Rate * scene.Menace[on] * Math.Min(1, scene.Turns);
        return P(1) * (on.Hp * Prize(on, scene) + 0.3f * scene.Rate * scene.Menace[on]) + Math.Max(P((int)Ailment.Sleep), P((int)Ailment.Bind)) * turn + P((int)Ailment.Panic) * 0.6f * turn
            + P((int)Ailment.Poison) * Math.Min(on.Hp, Math.Min(100, on.MaxHp / 8f) * Math.Min(3, scene.Turns)) + P((int)Ailment.Sick) * 0.3f * turn;
    }

    /// <summary>Healers and buffers: whom it is worth using them on, and how much.</summary>
    private IEnumerable<(IReadOnlyList<Fighter> On, float Gain)> Helped(Fighter who, Skill skill, Scene scene, Battlefield field)
    {
        bool foes = Hostile(skill.Reach);
        var side = foes ? scene.Foes : skill.Aim == 4 ? new[] { who } : (skill.Cures & Cure.Death) != 0 ? field.Fighters.Where(f => !f.Enemy && !f.Guest).ToArray() : scene.Ours;
        var groups = skill.Reach is Reach.OneFoe or Reach.OneAlly ? side.Select(f => new[] { f }) : new[] { side };
        foreach (var on in groups.Select(g => g.Where(f => BattleRules.Helps(skill, f)).ToArray()))
        {
            if (on.Length == 0) continue;
            float gain = skill.Kind == 3 ? on.Sum(f => Healed(f, BattleRules.Worth(who, skill, f), skill.Cures, scene)) : 0;
            if (skill.Shifts || skill.Inverts || skill.Grants != 0) gain += Moved(on.Where(f => f.Standing).ToArray(), skill, scene);
            yield return (on, gain);
        }
    }

    private static IEnumerable<(IReadOnlyList<Fighter> On, float Gain)> Mended(Item item, Scene scene, Battlefield field)
    {
        var side = field.Fighters.Where(f => !f.Enemy && !f.Guest && BattleRules.Helps(item, f)).ToArray();
        foreach (var on in item.Everyone ? new[] { side } : side.Select(f => new[] { f }))
            if (on.Length > 0) yield return (on, on.Sum(f => Healed(f, BattleRules.Amount(f.MaxHp, item.Hp, item.HpPercent), item.Cures, scene)
                + (item.Mp + item.MpPercent > 0 && f.Mp * 4 < f.MaxMp ? 0.5f * scene.Action : 0)));
    }

    /// <summary>How much a heal is worth: the risk of falling that it removes, and a little the HP themselves. One who is standing is worth the turns they have left to play.</summary>
    private static float Healed(Fighter f, int hp, int cures, Scene scene)
    {
        float worth = (scene.Best.TryGetValue(f, out float own) ? own : scene.Action) * Math.Min(scene.Turns, 4) + scene.Action;
        if (!f.Standing)
        {
            if (f.Astray || (cures & Cure.Death) == 0) return 0;
            float danger = scene.Danger.Count == 0 ? 0 : scene.Danger.Values.Average();
            return scene.Turns < 0.7f ? 0 : worth * (1 - 0.7f * Falls(Math.Max(1, Math.Min(f.MaxHp, hp)), danger));
        }
        int healed = Math.Min(hp, f.MaxHp - f.Hp);
        float gain = healed <= 0 ? 0 : worth * (Falls(f.Hp, scene.Danger[f]) - Falls(f.Hp + healed, scene.Danger[f])) + 0.25f * scene.Rate * healed * Math.Min(1, scene.Horizon);
        int gone = f.Ailments & cures;
        bool Goes(Ailment a) => (gone & 1 << (int)a) != 0;
        if (Goes(Ailment.Sleep) || Goes(Ailment.Bind)) gain += 0.8f * scene.Action; else if (Goes(Ailment.Panic)) gain += 0.5f * scene.Action;
        if (Goes(Ailment.Poison)) gain += 0.3f * scene.Rate * f.MaxHp / 8f * Math.Min(2, scene.Turns);
        if (Goes(Ailment.Sick)) gain += 0.3f * scene.Action;
        return gain;
    }

    /// <summary>The risk of falling before the next turn, with those HP and that expected damage: one half when they are about equal.</summary>
    private static float Falls(float hp, float danger) => danger <= 0 ? 0 : 1 / (1 + MathF.Exp((hp / danger - 1.3f) * 3));

    /// <summary>
    /// How much buffs, debuffs, shields and charges are worth: they are tried on, the calculations of the two turns are redone, and everything is put back as it was.
    /// </summary>
    private float Moved(Fighter[] on, Skill skill, Scene scene)
    {
        if (on.Length == 0) return 0;
        var was = on.Select(f => ((int[])f.Boosts.Clone(), f.Tetrakarn, f.Makarakarn, f.Tetraja)).ToArray();
        float lasting = 0, once = 0;
        try
        {
            if (skill.Shifts || skill.Inverts)
            {
                foreach (var f in on) for (int i = 0; i < 3; i++) { int now = Skill.Shifted(f.Boosts[i], skill.Boosts[i]); f.Boosts[i] = skill.Inverts ? -now : now; }
                lasting = Math.Max(1, Dealt(scene.Ours, scene.Foes).All) - scene.Dealt + scene.Rate * (scene.Taken - Taken(scene.Ours, scene.Foes).All);
            }
            if ((skill.Grants & (Ward.Tetrakarn | Ward.Makarakarn | Ward.Tetraja)) != 0)
            {
                foreach (var f in on) (f.Tetrakarn, f.Makarakarn, f.Tetraja) = (f.Tetrakarn | (skill.Grants & Ward.Tetrakarn) != 0, f.Makarakarn | (skill.Grants & Ward.Makarakarn) != 0, f.Tetraja | (skill.Grants & Ward.Tetraja) != 0);
                once = scene.Rate * (scene.Taken - Taken(scene.Ours, scene.Foes).All) * Math.Min(1, scene.Turns);
            }
        }
        finally { for (int i = 0; i < on.Length; i++) { Array.Copy(was[i].Item1, on[i].Boosts, 3); (on[i].Tetrakarn, on[i].Makarakarn, on[i].Tetraja) = (was[i].Tetrakarn, was[i].Makarakarn, was[i].Tetraja); } }
        // A charge multiplies the next hit by two and a half: it is worth it only if there is still someone to hit afterwards.
        if ((skill.Grants & (Ward.Charge | Ward.Concentrate)) != 0 && scene.Turns > 1.5f) once += on.Sum(f => (skill.Grants & Ward.Charge) != 0 && !f.Charged || (skill.Grants & Ward.Concentrate) != 0 && !f.Concentrated ? 1.2f * Peak(f, (skill.Grants & Ward.Charge) != 0 ? 0 : 1, scene) : 0);
        return 0.8f * lasting * scene.Horizon + once;
    }

    /// <summary>The strongest hit of that kind, on one target.</summary>
    private float Peak(Fighter f, int kind, Scene scene) =>
        Blows(f).Where(b => (b.Skill?.Kind ?? 0) == kind).SelectMany(b => scene.Foes.Select(e => { var see = _rules.Foresee(f, b.Skill, b.Gun, e); return see.Fate != 0 ? 0 : Math.Min(e.Hp, see.Damage) * see.Lands; })).DefaultIfEmpty(0).Max();
}
