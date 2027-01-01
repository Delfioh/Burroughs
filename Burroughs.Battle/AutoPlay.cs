using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>Come combatte la squadra da sola: solo colpi normali, o cercando i punti deboli (App Auto-Pinpoint).</summary>
public enum AutoMode { Off, Plain, Pinpoint }

/// <summary>Che cosa fa chi gioca da solo. Senza bersagli passa.</summary>
public sealed record AutoMove(Skill? Skill, bool Gun, IReadOnlyList<Fighter> Targets);

/// <summary>
/// La battaglia automatica (0x001B5054, 0x003CA184, 0x003D0910). Senza App ognuno dà un colpo normale a chi ha meno PV. Con Auto-Pinpoint si guardano solo
/// i nemici di cui si conoscono le affinità (0x0029EC6C), e si prova in quest'ordine: il colpo normale su un punto debole, l'abilità che costa meno su un punto debole, il
/// colpo normale su chi non lo annulla, l'abilità che costa meno su chi non l'annulla. Se di qualcuno si sa tutto e non c'è niente che funzioni, si passa.
/// </summary>
public static class AutoPlay
{
    /// <param name="knows">Se di quel nemico si conoscono le affinità.</param>
    public static AutoMove Choose(AutoMode mode, Fighter who, IEnumerable<Fighter> foes, Func<int, Skill?> skillOf, Func<Fighter, bool> knows)
    {
        // Prima chi sta peggio; a parità resta l'ordine in campo.
        var all = foes.Where(f => f.Standing).OrderBy(f => f.Hp).ToArray();
        if (all.Length == 0) return new(null, false, all);
        // Il gioco scorre tutti e tiene l'ultimo fra i più deboli (0x00229B2C).
        var weakest = new[] { all.Last(f => f.Hp == all[0].Hp) };
        if (mode != AutoMode.Pinpoint) return new(null, false, Wide(who.Strike.Reach) ? all : weakest);

        var known = all.Where(knows).ToArray();
        var skills = Cheapest(who, skillOf).Where(s => who.CostOf(s) <= who.Mp).ToArray();
        if ((Blow(true) ?? Cast(true, 0, 1, 2) ?? Blow(false) ?? Cast(false, 0, 1) ?? Cast(false, 2)) is { } move) return move;
        // Senza niente di noto va su uno solo anche con un'arma che colpisce tutti (0x003D0CDC).
        return new(null, false, known.Length > 0 ? Array.Empty<Fighter>() : weakest);

        // Di spada, poi di pistola se ne porta una (0x003D12CC).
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

        // Su chi: il primo che va bene, o tutti se il colpo è per tutti e nessuno di quelli che si conoscono lo ferma.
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
    /// Le abilità dalla meno cara, come le mette in fila il gioco (0x002B7F0A, 0x002196A4): scambia i vicini, e una passiva vale quanto tutte. Quindi
    /// non la scavalca nessuno: chi sta dopo resta dopo, anche se costa meno.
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
