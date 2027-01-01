using System;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>Che cosa ci si aspetta da un'azione su uno, senza tirare dadi.</summary>
/// <param name="Fate">1 annulla, 3 riflette, 4 assorbe, 0 il colpo passa.</param>
/// <param name="Lands">Quanto è probabile che colpisca, da 0 a 1.</param>
/// <param name="Weak">Colpisce un punto debole.</param>
/// <param name="Critical">Quanto è probabile il critico, da 0 a 1.</param>
/// <param name="Damage">I PV che toglie se va a segno, in media, tutti i colpi compresi.</param>
public readonly record struct Forecast(int Fate, float Lands, bool Weak, float Critical, float Damage);

public sealed partial class BattleRules
{
    /// <summary>
    /// Non è del gioco: serve a chi gioca da solo (<see cref="Tactician"/>). Le formule sono quelle di un'azione vera, con la media al posto dei tiri; il
    /// generatore non si tocca.
    /// </summary>
    public Forecast Foresee(Fighter who, Skill? skill, bool gun, Fighter target)
    {
        var sword = who.Strike;
        if (gun && skill == null && who.Gun != null) who.Strike = who.Gun;
        try
        {
            int element = skill?.Element ?? who.Strike.Element, kind = skill?.Kind ?? 0;
            var meets = Face(target, element, who, kind);
            bool only = kind == 2;
            int fate = meets.Fate != 0 ? meets.Fate : only && Immune(Curse.Of(who, skill), target) ? 1 : 0;
            bool weak = !target.Smirking && (meets.Weak || only && KindsOf(skill!.Ailment).Any(k => Meets(element, target, k).Weak));
            bool sure = only || Diceless || target.Has((int)Ailment.Sleep) || target.Has((int)Ailment.Bind) || target.Has((int)Ailment.Sick);
            float lands = sure ? 1 : Math.Clamp((Chance(who, skill, target) + 1) / 100, 0, 1);
            float critical = weak || target.Smirking || Diceless || element is not (0 or 1) && kind != 0 ? 0 : Math.Min(1, (CriticalChance(who, skill, target, element) + 1) / 100f);
            if (only) return new(fate, lands, weak, 0, 0);
            float scale = (fate == 0 ? meets.Percent * 0.01f : Whole(meets.Percent)) * Pleroma(who, element) * (weak ? 1.25f : 1);
            float hits = fate != 0 ? 1 : ((skill?.MinHits ?? who.Strike.MinHits) + (skill?.MaxHits ?? who.Strike.MaxHits)) / 2f;
            float one = Usual(who, skill, fate == 3 ? who : target, scale);
            return new(fate, lands, weak, critical, one * hits + (critical > 0 ? one * critical * 0.5f : 0)); // solo il primo colpo è critico
        }
        finally { who.Strike = sword; }
    }

    private float Usual(Fighter who, Skill? skill, Fighter target, float scale)
    {
        if (skill != null)
        {
            if (skill.Dooms > 0) return target.Has(skill.Dooms) ? (target.Hp - 1) * Math.Min(1, target.Doomed / 100f) : 1;
            if (skill.LeavesOne) return Math.Max(0, target.Hp - 1);
            if (skill.HpPercent > 0) return target.Hp * skill.HpPercent / 100f;
            if (skill.FixedDamage > 0) return !skill.CountsGuards ? skill.FixedDamage : Math.Min(999, skill.FixedDamage * Enumerable.Range(0, 8).Count(e => target.Against(e).Kind is not (0 or 2 or 5)));
            if (skill.HalvesMp || skill.Robs != 0 || skill.DrainMp != 0 && skill.DrainHp == 0) return 0;
            if (skill.Kind is 0 or 1 && skill.Power == 0) return 0; // Hama e Mudo: contano solo per la morte che danno
        }
        int raw = Raw(who, skill, target, scale);
        return raw <= 0 ? 0 : raw + (Diceless ? 0 : 7.5f);
    }

    /// <summary>Quanto è probabile che dia quello stato, da 0 a 1 (0x003BD508 senza l'oscillazione).</summary>
    public float Afflicts(Fighter who, Skill? skill, Fighter target, int kind)
    {
        var curse = Curse.Of(who, skill);
        if (curse.Ailment == 0 || target.Sheltered || !KindsOf(curse.Ailment).Contains(kind) || target.Has(kind)) return 0;
        if (curse.Chance == 255) return 1;
        if (Immune(curse, target)) return 0;
        if (curse.Sure) return 1;
        float chance = curse.Chance + (who.Stats[Speed] - target.Stats[Speed]) * 0.25f + (who.Stats[Luck] - target.Stats[Luck]) * 0.5f + who.Bonus(skill, Upgrade.Ailment);
        if (kind is not (1 or 2 or 4 or 10)) chance *= 1 - target.Passives.Sum(p => p.Shelter) * 0.01f;
        chance = Math.Min(curse.Chance * 2, Math.Max(curse.Chance / 2f, chance)) * Meets(curse.Element, target, kind).Percent * 0.01f;
        if (!target.Enemy) chance *= _level.AilmentsToAllies;
        return Rooted ? 1 : Math.Clamp(chance / 100, 0, 1);
    }
}
