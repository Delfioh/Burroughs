using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// Someone to talk to where quests are taken: a 136-byte row of quest_center/common/NpcHaichiTable.tbb.
/// </summary>
/// <param name="Number">The silhouette and the shot, which also give the order of the list.</param>
/// <param name="Procedure">What they say, in quest_center/npc/n001: K is n001_01 but his silhouette is 5.</param>
/// <param name="After">The flag from which they are there; <paramref name="Until"/> the one from which they no longer are.</param>
public sealed record Patron(int Hall, int Number, string Name, string Procedure, int After, int Until)
{
    /// <summary>Which figure it has in Tokyo, where every seat has two: 1 the man, 2 the woman.</summary>
    public int Kind { get; init; }

    /// <summary>
    /// The figure of whoever is at that seat; 0 if nobody is, and then it is drawn at random. Those who are neither 1 nor 2 show as a man (0x003836A0).
    /// </summary>
    public static int LookAt(IEnumerable<Patron> here, int seat) => here.FirstOrDefault(p => p.Number == seat) is { } who ? who.Kind == 2 ? 2 : 1 : 0;

    public static Patron[] ReadAll(TbcrFile file) => CityTable.Rows(file.Tables[0], 136)
        .Select(r => new Patron(CityTable.U16(r, 0x60), CityTable.U16(r, 0x62), CityTable.Text(r, 0, 64), CityTable.Text(r, 0x6C, 16), CityTable.U16(r, 0x66), CityTable.U16(r, 0x68)) { Kind = CityTable.U16(r, 0x64) }).Where(p => p.Hall != 0).ToArray();

    /// <summary>The name of the place (quest_center/common/QcName.tbb).</summary>
    public static string HallName(TbcrFile names, int hall) => CityTable.Rows(names.Tables[0], 64).ElementAtOrDefault(hall) is { } row ? CityTable.Text(row, 0, 64) : "";

    /// <summary>Who is there now, in the order of the list.</summary>
    public static Patron[] In(IEnumerable<Patron> all, int hall, Func<int, bool> flag) =>
        all.Where(p => p.Hall == hall && (p.After == 0 || flag(p.After)) && (p.Until == 0 || !flag(p.Until))).GroupBy(p => p.Number).Select(g => g.First()).OrderBy(p => p.Number).ToArray();
}

/// <summary>
/// The rankings on the board (quest_center/common/RankingTable.tbb): the samurai's in Mikado, and in Tokyo the hunters', which is the champions' tournament. They
/// are not races: names are drawn, and those who have more points at that moment of the story come out higher more easily (0x003816E4).
/// </summary>
public sealed class Rankings
{
    public const int Places = 20;
    /// <summary>The tournament's row, among Tokyo's subjects; the one after is the final result (0x00382D54).</summary>
    public const int Tournament = 4;
    /// <summary>Who is always first among the samurai, up to flag 0x55: Hope (0x00382C80).</summary>
    public const int Leader = 8;
    /// <summary>Flynn's three companions: they are skipped until the story lets them into the ranking.</summary>
    private static readonly int[] Prentices = { 3, 4, 5 };
    private readonly (string[] Subjects, (string Name, int Id, int Until, byte[] Points)[] Names)[] _lists;

    /// <summary>The samurai's subjects: demons beaten, fusions, recruits, relics.</summary>
    public IReadOnlyList<string> Subjects => _lists[0].Subjects;
    /// <summary>The same for the hunters, plus the two of the tournament.</summary>
    public IReadOnlyList<string> HunterSubjects => _lists.Length > 1 ? _lists[1].Subjects : Array.Empty<string>();

    public Rankings(TbcrFile file) => _lists = Enumerable.Range(0, Math.Min(2, file.Tables.Count / 2)).Select(k => (
        CityTable.Rows(file.Tables[2 * k], 32).Select(r => CityTable.Text(r, 0, 32)).ToArray(),
        CityTable.Rows(file.Tables[2 * k + 1], 32).Select(r => (CityTable.Text(r, 0, 22), CityTable.U16(r, 0x16), CityTable.U16(r, 0x18), r[0x1A..])).Where(n => n.Item1 != "").ToArray())).ToArray();

    /// <summary>How far the story is: which column of points to look at (table at 0x0044DB62; in Tokyo the first flag is another).</summary>
    public static int Chapter(bool hunters, Func<int, bool> flag) => flag(442) ? 4 : flag(1608) ? 3 : flag(153) ? 2 : flag(hunters ? 108 : 37) ? 1 : 0;

    /// <summary>
    /// How likely, out of a hundred, Flynn is to take a place among the samurai: side quests done and what he has done in that subject (0x003818B0).
    /// </summary>
    public static int Renown(int subject, int feats, int finished) => subject != 0 && feats < 10 ? 0 : Math.Min(80, feats / (subject == 0 ? 20 : 10) + finished / 10);

    /// <summary>
    /// The samurai's ranking.
    /// </summary>
    /// <param name="flag">A story flag: 0x25 opens the ranking to the companions from seventh place and to Flynn from sixth, 0x55 from second and from first
    /// (0x00382BE8).</param>
    /// <param name="upTo">A random number, below the given one.</param>
    /// <param name="renown">See <see cref="Renown"/>.</param>
    public (string[] Names, int Mine) Samurai(Func<int, bool> flag, Func<int, int> upTo, int renown = 0, string hero = "") =>
        Draw(0, flag, !flag(0x55) ? Leader : 0, !flag(0x25) ? Places : !flag(0x55) ? 5 : 0, upTo, -1, renown, hero);

    /// <summary>
    /// The hunters' ranking when there is no tournament: like the samurai's, but without a fixed first and with other flags, 108 and 124 (0x00382C1C).
    /// </summary>
    public (string[] Names, int Mine) Ranked(Func<int, bool> flag, Func<int, int> upTo, int renown = 0, string hero = "") =>
        Draw(1, flag, 0, !flag(108) ? Places : !flag(124) ? 5 : 0, upTo, -1, renown, hero);

    /// <summary>The hunters' tournament: Flynn's place, if he is in it, is decided by hope (0x00381B68).</summary>
    public (string[] Names, int Mine) Hunters(Func<int, bool> flag, Func<int, int> upTo, int mine, string hero = "") => Draw(1, flag, 0, 0, upTo, mine, 0, hero);

    private (string[], int) Draw(int list, Func<int, bool> flag, int leader, int opens, Func<int, int> upTo, int mine, int renown, string hero)
    {
        int chapter = Chapter(list == 1, flag);
        var left = _lists[list].Names.Where(n => n.Points[chapter] > 0 && (n.Until == 0 || !flag(n.Until))).ToList();
        var places = new List<string>();
        int at = -1;
        if (leader != 0 && left.FindIndex(n => n.Id == leader) is >= 0 and var first) { places.Add(left[first].Name); left.RemoveAt(first); }
        for (int i = places.Count; i < Places; i++)
        {
            if (mine >= 0 ? mine == i : at < 0 && i >= opens && upTo(100) < renown) { places.Add(hero); at = i; continue; }
            // Those who cannot be in yet leave their place to the next.
            int draw = upTo(left.Sum(n => n.Points[chapter]) + 1), who = left.FindIndex(n => (draw -= n.Points[chapter]) <= 0 && (i > opens || !Prentices.Contains(n.Id)));
            if (who < 0) { places.Add(""); continue; }
            places.Add(left[who].Name);
            left.RemoveAt(who);
        }
        return (places.ToArray(), at);
    }
}

/// <summary>
/// The rankings already drawn: they stay the same for a quarter of an hour of play, even when leaving and coming back (0x00381B24, 0x00381BC8). They are not saved.
/// </summary>
public sealed class Slates
{
    private const int Lasts = 900;
    private readonly Dictionary<int, (string[] Names, int Mine)> _drawn = new();
    private readonly HashSet<int> _seen = new();
    private int _subject, _since;
    private Slates? _hunters;

    /// <summary>Tokyo's, kept apart (0x0028796C).</summary>
    public Slates Hunters => _hunters ??= new();
    /// <summary>Whether this subject has already been drawn (0x00287958).</summary>
    public bool Has(int subject) => _drawn.ContainsKey(subject);

    /// <summary>On entering: if too much time has passed it starts over.</summary>
    public void Enter(int seconds) { if (seconds < _since || seconds - _since > Lasts) Wipe(seconds); }
    public void Wipe(int seconds) { _drawn.Clear(); _seen.Clear(); _since = seconds; }

    /// <summary>This time's subject: one not seen yet, never the same twice in a row; when all are seen it starts over.</summary>
    public int Next(int many, Func<int, int> upTo)
    {
        if (_seen.Count >= many) _seen.Clear();
        for (int skip = upTo(many), i = 0, idle = 0; many > 1; i = (i + 1) % many)
        {
            if (_seen.Contains(i)) continue;
            if (skip > 0) { skip--; continue; }
            if (i == _subject && idle++ < many) continue;
            _subject = i;
            break;
        }
        _seen.Add(_subject);
        return _subject;
    }

    public (string[] Names, int Mine) Of(int subject, Func<(string[], int)> draw) => _drawn.TryGetValue(subject, out var known) ? known : _drawn[subject] = draw();
}
