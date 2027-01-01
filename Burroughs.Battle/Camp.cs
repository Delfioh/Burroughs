using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>Curarsi dal menu, fuori dalla battaglia. Vale anche per chi sta in riserva.</summary>
public static class Camp
{
    /// <summary>
    /// Se a qualcuno serve (0x00259018, chiamata a vuoto). Chi rialza vuole un caduto; le altre vogliono uno in piedi a cui manchino PV, o con uno stato che tolgono. Con gli stati 2 e 10 un demone
    /// non riceve niente.
    /// </summary>
    public static bool Helps(Skill skill, Fighter target)
    {
        if (!target.Hero && (target.Has(2) || target.Has((int)Ailment.Lost))) return false;
        if ((skill.Cures & Cure.Death) != 0) return target.Fallen;
        if (!target.Standing) return false;
        return (skill.Cures & target.Ailments) != 0 || (skill.Heal > 0 || skill.HealPercent > 0) && target.Hp < target.MaxHp;
    }

    /// <summary>
    /// Lancia una magia di cura. Quelle per tutti prendono squadra e riserva insieme (0x0026C6D0, ventiquattro posti), le altre uno solo (0x0026C8C0). Se non serve a nessuno non succede niente e i PM restano.
    /// Quanto rende è lo stesso conto della battaglia (0x00262498).
    /// </summary>
    /// <returns>Se è servita a qualcuno.</returns>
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
    /// A battaglia vinta certe abilità passive rendono PV e PM, in parte del massimo; vale anche per la riserva. Chi è caduto o perso non riceve niente (0x003389C4).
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

    /// <summary>Quanti PV darebbe, per farlo vedere prima di confermare.</summary>
    public static int Worth(Fighter who, Skill skill, Fighter target) => BattleRules.Worth(who, skill, target);
    public static int Worth(Item item, Fighter target) => BattleRules.Amount(target.MaxHp, item.Hp, item.HpPercent);

    /// <summary>
    /// Se dal menu un oggetto fa qualcosa a uno (0x00232CFC, chiamata a vuoto): le cure come in battaglia, gli incensi finché la statistica non è a 999 (0x0031C494), i grimori finché
    /// l'esperienza del livello non è piena, le tessere solo al protagonista e finché i punti non sono al massimo (0x002E3380). Con gli stati 2 e 10 un demone non riceve niente, e un oggetto
    /// che lancia un'abilità di qui non serve mai.
    /// </summary>
    /// <param name="growth">Le tavole dell'esperienza; senza, i grimori non servono.</param>
    /// <param name="points">I punti App che si hanno.</param>
    public static bool Helps(Item item, Fighter target, Growth? growth, int points)
    {
        if (!item.Afield || item.Skill > 0 || !target.Hero && (target.Has(2) || target.Has((int)Ailment.Lost))) return false;
        return BattleRules.Helps(item, target) || target.Standing && (target.Scents(item.Incense) || item.Study > 0 && growth != null && target.Experience < growth.Next(target)
            || item.Points > 0 && target.Hero && points < MostPoints);
    }

    /// <summary>I punti App non passano di qui (0x0026E8A0).</summary>
    public const int MostPoints = 9999;

    /// <summary>
    /// Usa un oggetto dal menu (0x0026C97C). Un grimorio riempie l'esperienza ma non fa salire: il livello arriva coi risultati della prossima battaglia (misurato). Il gioco avrebbe anche una
    /// maledizione, una volta su quattro, per chi legge i due grimori: chiede però che l'oggetto abbia già fatto altro, e i grimori non fanno altro.
    /// I punti delle tessere li mette da parte chi chiama.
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
