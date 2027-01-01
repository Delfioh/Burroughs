using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>How the party fights on its own: plain attacks only, or looking for weak points (Auto-Pinpoint App).</summary>
public enum AutoMode { Off, Plain, Pinpoint }

/// <summary>What the automatic player does. With no targets it passes.</summary>
public sealed record AutoMove(Skill? Skill, bool Gun, IReadOnlyList<Fighter> Targets);

/// <summary>
/// Auto-battle (0x001B5054, 0x003CA184, 0x003D0910). Without the App everyone makes a plain attack on the one with the least HP. With Auto-Pinpoint only
/// the enemies whose affinities are known are looked at (0x0029EC6C), and this order is tried: the plain attack on a weak point, the cheapest skill on a weak point,
/// the plain attack on one that does not block it, the cheapest skill on one that does not block it. If everything is known about one of them and nothing works, it passes.
/// </summary>
public static class AutoPlay
{
    /// <param name="knows">Whether that enemy's affinities are known.</param>
    public static AutoMove Choose(AutoMode mode, Fighter who, IEnumerable<Fighter> foes, Func<int, Skill?> skillOf, Func<Fighter, bool> knows)
    {
        // The one worst off first; on a tie the field order stays.
        var all = foes.Where(f => f.Standing).OrderBy(f => f.Hp).ToArray();
        if (all.Length == 0) return new(null, false, all);
        // The game goes through all of them and keeps the last of the weakest (0x00229B2C).
        var weakest = new[] { all.Last(f => f.Hp == all[0].Hp) };
        if (mode != AutoMode.Pinpoint) return new(null, false, Wide(who.Strike.Reach) ? all : weakest);

        var known = all.Where(knows).ToArray();
        var skills = Cheapest(who, skillOf).Where(s => who.CostOf(s) <= who.Mp).ToArray();
        if ((Blow(true) ?? Cast(true, 0, 1, 2) ?? Blow(false) ?? Cast(false, 0, 1) ?? Cast(false, 2)) is { } move) return move;
        // With nothing known it goes for a single one, even with a weapon that hits all (0x003D0CDC).
        return new(null, false, known.Length > 0 ? Array.Empty<Fighter>() : weakest);

        // Sword first, then gun if one is carried (0x003D12CC).
        AutoMove? Blow(bool weak)
        {
            foreach (bool gun in who.Gun == null ? new[] { false } : new[] { false, true })
            {
                var strike = gun ? who.Gun! : who.Strike;
                if (Meets(null, strike, strike.Reach, weak) is { } on) return new(null, gun, on);
            }
            return null;
        }

        // 0x00227968
        AutoMove? Cast(bool weak, params int[] kinds)
        {
            foreach (var s in skills)
                if (kinds.Contains(s.Kind) && s.Reach is Reach.OneFoe or Reach.AllFoes or Reach.RandomFoes && Meets(s, who.Strike, s.Reach, weak) is { } on) return new(s, false, on);
            return null;
        }

        // On whom: the first that fits, or all of them if the hit is for all and none of the known ones stops it.
        Fighter[]? Meets(Skill? skill, Strike strike, Reach reach, bool weak)
        {
            bool found = false;
            foreach (var f in known)
            {
                var (stopped, soft) = BattleRules.Foresees(who, skill, strike, f);
                if (stopped && Wide(reach)) return null;
                if (stopped || weak && !soft || skill is { Ailment: not 0 } && (BattleRules.KindsOf(skill.Ailment).Sum(k => 1 << k) & f.Ailments) != 0) continue;
                if (!Wide(reach)) return new[] { f };
                found = true;
            }
            return found ? all : null;
        }
    }

    private static bool Wide(Reach reach) => reach is Reach.AllFoes or Reach.RandomFoes;

    /// <summary>
    /// The skills from the cheapest, as the game lines them up (0x002B7F0A, 0x002196A4): it swaps neighbors, and a passive counts as equal to all. So
    /// nothing jumps over it: what comes after stays after, even if it costs less.
    /// </summary>
    private static IEnumerable<Skill> Cheapest(Fighter who, Func<int, Skill?> skillOf)
    {
        var row = who.Skills.Select(skillOf).ToList();
        for (int i = 1; i < row.Count; i++)
        {
            var one = row[i];
            int at = i;
            while (at > 0 && one != null && row[at - 1] is { } before && who.CostOf(before) > who.CostOf(one)) at--;
            row.RemoveAt(i);
            row.Insert(at, one);
        }
        return row.OfType<Skill>();
    }
}
