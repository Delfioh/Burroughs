using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;

namespace Burroughs.Play;

/// <summary>
/// L'ordine in cui Mido mette le abilità che un figlio può prendere (0x0029B3CC): decide l'elenco, che cosa prende "Recs." e che cosa passa nelle fusioni in battaglia.
/// Davanti il genere di cui la squadra ha meno, poi il valore; un punto in più al genere più comune fra le abilità di nascita e agli attacchi che una passiva dell'elenco
/// potenzia, uno in meno per ogni abilità già in fila dello stesso genere e dello stesso tipo. In fondo ciò che il figlio imparerà da solo, e le resistenze che non gli servono.
/// Provato contro Pocky il 30/12 su due coppie, uguale voce per voce.
/// </summary>
internal sealed class MidoOrder
{
    /// <summary>Il genere di ogni tipo di abilità (0x0040442E): sotto il 6 si ordinano prima di tutte le altre.</summary>
    private static readonly int[] Genres = { 0, 1, 2, 3, 3, 3, 3, 3, 3, 3, 4, 5, 5, 4, 5, 5 };
    private const int Others = 6, Guards = 5, Everything = 4000; // una cura completa non si potenzia

    private readonly IReadOnlyDictionary<int, Heirloom> _heirlooms;
    private readonly IReadOnlyDictionary<int, Passive> _passives;
    private readonly Skill[] _skills;

    public MidoOrder(IReadOnlyDictionary<int, Heirloom> heirlooms, TbcrFile? skills)
    {
        _heirlooms = heirlooms;
        _passives = skills == null ? new Dictionary<int, Passive>() : Passive.ReadAll(skills);
        _skills = skills == null ? Array.Empty<Skill>() : GameTables.Skills(skills);
    }

    /// <param name="child">Chi nasce; niente nella fusione in battaglia, dove il gioco non lo dice.</param>
    /// <param name="around">Le abilità di Flynn e di chi resta con lui, per sapere di che cosa c'è meno.</param>
    public int[] Sort(IEnumerable<int> pool, Demon? child, IEnumerable<int> around)
    {
        var born = child?.Skills.Where(s => s != 0).ToArray() ?? Array.Empty<int>();
        int[] genres = new int[Others + 1];
        foreach (int s in born) genres[GenreOf(s)]++;
        int favourite = Array.IndexOf(genres, genres.Max());
        if (favourite == Others) favourite = 0;

        List<int> plain = new(), boosts = new(), last = new();
        foreach (int s in pool)
        {
            int effect = _passives.GetValueOrDefault(s) is { Kind: Guards } p ? p.Effect : 0;
            if (child != null && child.Lessons.Any(l => l.Skill == s) || effect is >= 1 and <= 4 && child != null && !Helps(_passives[s], child)) last.Add(s);
            else (effect is 5 or 6 ? boosts : plain).Add(s);
        }
        boosts = boosts.OrderByDescending(s => _passives[s].Effect).ToList();
        last = last.OrderByDescending(RankOf).ThenBy(KindOf).ThenBy(s => s).ToList();
        var have = born.Concat(around).GroupBy(KindOf).ToDictionary(g => g.Key, g => g.Count());

        var done = new List<int>();
        if (boosts.FindIndex(b => born.Any(s => Lifts(b, s))) is >= 0 and var own) Take(boosts, own);
        Pick(s => GenreOf(s) != Others, scarce: true, together: true);
        Pick(s => GenreOf(s) == Others, scarce: false, together: false);
        Pick(_ => true, false, true);
        Pick(s => GenreOf(s) != Others, true, true);
        Pick(s => GenreOf(s) == Others, false, false);
        while (Pick(_ => true, false, true)) { }
        return done.Concat(boosts).Concat(last).ToArray();

        void Take(List<int> from, int at) { done.Add(from[at]); from.RemoveAt(at); }

        // 0x001DF7D0, 0x001CFED0, 0x001D00F8: la migliore, e insieme la passiva che la potenzia.
        bool Pick(Func<int, bool> fits, bool scarce, bool together)
        {
            int best = -1, few = 0;
            float most = 0;
            for (int i = 0; i < plain.Count; i++)
            {
                int s = plain[i];
                if (!fits(s)) continue;
                float worth = RankOf(s) + RankOf(s) * 0.01f;
                if (GenreOf(s) == favourite) worth++;
                if (boosts.Any(b => Lifts(b, s))) worth++;
                foreach (int d in done)
                {
                    if (GenreOf(d) == GenreOf(s)) worth--;
                    if (KindOf(d) == KindOf(s)) worth--;
                }
                int count = scarce ? have.GetValueOrDefault(KindOf(s)) : 0;
                if (best >= 0 && (count > few || count == few && (worth < most || worth == most && s > plain[best]))) continue;
                (best, few, most) = (i, count, worth);
            }
            if (best < 0) return false;
            int taken = plain[best];
            Take(plain, best);
            if (together && boosts.FindIndex(b => Lifts(b, taken)) is >= 0 and var with) Take(boosts, with);
            return true;
        }
    }

    private int KindOf(int skill) => _heirlooms.GetValueOrDefault(skill)?.Kind ?? 0;
    private int RankOf(int skill) => _heirlooms.GetValueOrDefault(skill)?.Rank ?? 0;
    private int GenreOf(int skill) => KindOf(skill) is var kind && kind < Genres.Length ? Genres[kind] : Others;

    /// <summary>Se una passiva potenzia un'abilità (0x0026A86C): stesso elemento, o le cure.</summary>
    private bool Lifts(int passive, int skill)
    {
        if (skill < 1 || skill >= _skills.Length || _passives.GetValueOrDefault(passive) is not { Effect: 5 or 6 } p) return false;
        var s = _skills[skill];
        return s.Kind switch { 0 or 1 => s.Element == p.Element, 3 => p.Element == Passive.Healing && (s.Heal != 0 ? s.Heal != Everything : s.HealPercent != 0), _ => false };
    }

    private static bool Helps(Passive p, Demon child) => p.Element >= child.Resistances.Length || Fighter.Prevails(child.Resistances[p.Element].Kind, p.Effect switch { 1 => 5, 2 => 1, var same => same });
}
