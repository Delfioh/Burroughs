using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>Healing from the menu, outside battle. It also applies to those in the stock.</summary>
public static class Camp
{
    /// <summary>
    /// Whether someone needs it (0x00259018, dry run). Revival wants a fallen one; the others want a standing one who is missing HP, or has an ailment they remove. With ailments 2 and 10 a demon
    /// receives nothing.
    /// </summary>
    public static bool Helps(Skill skill, Fighter target)
    {
        if (!target.Hero && (target.Has(2) || target.Has((int)Ailment.Lost))) return false;
        if ((skill.Cures & Cure.Death) != 0) return target.Fallen;
        if (!target.Standing) return false;
        return (skill.Cures & target.Ailments) != 0 || (skill.Heal > 0 || skill.HealPercent > 0) && target.Hp < target.MaxHp;
    }

    /// <summary>
    /// Casts a healing spell. Those for all take party and stock together (0x0026C6D0, twenty-four slots), the others a single one (0x0026C8C0). If nobody needs it nothing happens and the MP stay.
    /// How much it restores is the same calculation as in battle (0x00262498).
    /// </summary>
    /// <returns>Whether it helped anyone.</returns>
    public static bool Cast(Fighter who, Skill skill, IEnumerable<Fighter> targets)
    {
        if (!skill.Afield || !who.Standing || who.Mp < who.CostOf(skill)) return false;
        var helped = targets.Where(t => Helps(skill, t)).ToArray();
        if (helped.Length == 0) return false;
        foreach (var t in helped) BattleRules.Heal(who, skill, t);
        who.Mp -= who.CostOf(skill);
        return true;
    }

    /// <summary>
    /// When a battle is won some passive skills give back HP and MP, as a share of the maximum; this applies to the stock too. Whoever is fallen or lost receives nothing (0x003389C4).
    /// </summary>
    public static void Respite(IEnumerable<Fighter> all)
    {
        foreach (var f in all.Where(f => f.Standing && !f.Has(2) && !f.Has((int)Ailment.Lost)))
        {
            float hp = 0, mp = 0;
            foreach (var p in f.Passives)
                (hp, mp) = p.Respite switch { 1 => (hp + 10, mp), 2 => (hp, mp + 7), 3 => (100, 100), 4 => (hp + 5, mp), 5 => (hp, mp + 3.5f), _ => (hp, mp) };
            f.Hp = Math.Min(f.MaxHp, f.Hp + (int)(f.MaxHp * Math.Min(hp, 100) * 0.01f));
            f.Mp = Math.Min(f.MaxMp, f.Mp + (int)(f.MaxMp * Math.Min(mp, 100) * 0.01f));
        }
    }

    /// <summary>How much HP it would give, to show it before confirming.</summary>
    public static int Worth(Fighter who, Skill skill, Fighter target) => BattleRules.Worth(who, skill, target);
    public static int Worth(Item item, Fighter target) => BattleRules.Amount(target.MaxHp, item.Hp, item.HpPercent);

    /// <summary>
    /// Whether an item from the menu does something to one (0x00232CFC, dry run): healing as in battle, incenses while the stat is not at 999 (0x0031C494), grimoires while
    /// the level's experience is not full, cards only on the protagonist and while the points are not at the maximum (0x002E3380). With ailments 2 and 10 a demon receives nothing, and an item
    /// that casts a skill never works from here.
    /// </summary>
    /// <param name="growth">The experience tables; without them, grimoires do nothing.</param>
    /// <param name="points">The App points held.</param>
    public static bool Helps(Item item, Fighter target, Growth? growth, int points)
    {
        if (!item.Afield || item.Skill > 0 || !target.Hero && (target.Has(2) || target.Has((int)Ailment.Lost))) return false;
        return BattleRules.Helps(item, target) || target.Standing && (target.Scents(item.Incense) || item.Study > 0 && growth != null && target.Experience < growth.Next(target)
            || item.Points > 0 && target.Hero && points < MostPoints);
    }

    /// <summary>App points cannot go past this (0x0026E8A0).</summary>
    public const int MostPoints = 9999;

    /// <summary>
    /// Uses an item from the menu (0x0026C97C). A grimoire fills the experience but does not raise the level: the level comes with the results of the next battle (measured). The game would also have a
    /// curse, one time in four, for whoever reads the two grimoires: but it requires the item to have already done something else, and grimoires do nothing else.
    /// The points from cards are stored by the caller.
    /// </summary>
    public static bool Use(Item item, IEnumerable<Fighter> targets, Growth? growth = null, int points = 0)
    {
        var helped = targets.Where(t => Helps(item, t, growth, points)).ToArray();
        foreach (var t in helped)
        {
            if (item.Incense >= 0) t.Scent(item.Incense);
            if (item.Study > 0 && growth != null) t.Experience = Math.Min(growth.Next(t), t.Experience + growth.Next(t) * item.Study / 100);
            BattleRules.Mend(t, BattleRules.Amount(t.MaxHp, item.Hp, item.HpPercent), BattleRules.Amount(t.MaxMp, item.Mp, item.MpPercent), item.Cures);
        }
        return helped.Length > 0;
    }
}
