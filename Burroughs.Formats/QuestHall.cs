using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Qualcuno con cui parlare dove si prendono gli incarichi: riga da 136 byte di quest_center/common/NpcHaichiTable.tbb.</summary>
/// <param name="Number">La sagoma e la ripresa, che danno anche l'ordine dell'elenco.</param>
/// <param name="Procedure">Che cosa dice, in quest_center/npc/n001: K è n001_01 ma la sua sagoma è la 5.</param>
/// <param name="After">La bandiera da cui c'è; <paramref name="Until"/> quella da cui non c'è più.</param>
public sealed record Patron(int Hall, int Number, string Name, string Procedure, int After, int Until)
{
    /// <summary>Che figura ha a Tokyo, dove ogni posto ne ha due: 1 l'uomo, 2 la donna.</summary>
    public int Kind { get; init; }

    /// <summary>La figura di chi sta a quel posto; 0 se non c'è nessuno, e allora si tira a sorte. Chi non è 1 né 2 si vede da uomo (0x003836A0).</summary>
    public static int LookAt(IEnumerable<Patron> here, int seat) => here.FirstOrDefault(p => p.Number == seat) is { } who ? who.Kind == 2 ? 2 : 1 : 0;

    public static Patron[] ReadAll(TbcrFile file) => CityTable.Rows(file.Tables[0], 136)
        .Select(r => new Patron(CityTable.U16(r, 0x60), CityTable.U16(r, 0x62), CityTable.Text(r, 0, 64), CityTable.Text(r, 0x6C, 16), CityTable.U16(r, 0x66), CityTable.U16(r, 0x68)) { Kind = CityTable.U16(r, 0x64) }).Where(p => p.Hall != 0).ToArray();

    /// <summary>Come si chiama il posto (quest_center/common/QcName.tbb).</summary>
    public static string HallName(TbcrFile names, int hall) => CityTable.Rows(names.Tables[0], 64).ElementAtOrDefault(hall) is { } row ? CityTable.Text(row, 0, 64) : "";

    /// <summary>Chi c'è adesso, nell'ordine dell'elenco.</summary>
    public static Patron[] In(IEnumerable<Patron> all, int hall, Func<int, bool> flag) =>
        all.Where(p => p.Hall == hall && (p.After == 0 || flag(p.After)) && (p.Until == 0 || !flag(p.Until))).GroupBy(p => p.Number).Select(g => g.First()).OrderBy(p => p.Number).ToArray();
}

/// <summary>
/// Le classifiche sulla lavagna (quest_center/common/RankingTable.tbb): quella dei samurai a Mikado, e a Tokyo quella dei cacciatori, che è il torneo dei
/// campioni. Non sono gare: i nomi si tirano a sorte, e chi in quel momento della storia ha più punti esce più facilmente in alto (0x003816E4).
/// </summary>
public sealed class Rankings
{
    public const int Places = 20;
    /// <summary>La riga del torneo, fra le materie di Tokyo; quella dopo è il risultato finale (0x00382D54).</summary>
    public const int Tournament = 4;
    /// <summary>Chi è primo comunque fra i samurai, fino alla bandiera 0x55: Hope (0x00382C80).</summary>
    public const int Leader = 8;
    /// <summary>I tre compagni di Flynn: finché la storia non li fa entrare in classifica si saltano.</summary>
    private static readonly int[] Prentices = { 3, 4, 5 };
    private readonly (string[] Subjects, (string Name, int Id, int Until, byte[] Points)[] Names)[] _lists;

    /// <summary>Le materie dei samurai: demoni battuti, fusioni, reclutati, reliquie.</summary>
    public IReadOnlyList<string> Subjects => _lists[0].Subjects;
    /// <summary>Le stesse per i cacciatori, più le due del torneo.</summary>
    public IReadOnlyList<string> HunterSubjects => _lists.Length > 1 ? _lists[1].Subjects : Array.Empty<string>();

    public Rankings(TbcrFile file) => _lists = Enumerable.Range(0, Math.Min(2, file.Tables.Count / 2)).Select(k => (
        CityTable.Rows(file.Tables[2 * k], 32).Select(r => CityTable.Text(r, 0, 32)).ToArray(),
        CityTable.Rows(file.Tables[2 * k + 1], 32).Select(r => (CityTable.Text(r, 0, 22), CityTable.U16(r, 0x16), CityTable.U16(r, 0x18), r[0x1A..])).Where(n => n.Item1 != "").ToArray())).ToArray();

    /// <summary>A che punto è la storia: è la colonna dei punti da guardare (tabella a 0x0044DB62; a Tokyo la prima bandiera è un'altra).</summary>
    public static int Chapter(bool hunters, Func<int, bool> flag) => flag(442) ? 4 : flag(1608) ? 3 : flag(153) ? 2 : flag(hunters ? 108 : 37) ? 1 : 0;

    /// <summary>Quanto è probabile, su cento, che Flynn prenda un posto fra i samurai: incarichi secondari finiti e ciò che ha fatto in quella materia (0x003818B0).</summary>
    public static int Renown(int subject, int feats, int finished) => subject != 0 && feats < 10 ? 0 : Math.Min(80, feats / (subject == 0 ? 20 : 10) + finished / 10);

    /// <summary>La classifica dei samurai.</summary>
    /// <param name="flag">Una bandiera della storia: la 0x25 apre la classifica ai compagni dal settimo posto e a Flynn dal sesto, la 0x55 dal secondo e dal primo (0x00382BE8).</param>
    /// <param name="upTo">Un numero a caso, sotto quello dato.</param>
    /// <param name="renown">Vedi <see cref="Renown"/>.</param>
    public (string[] Names, int Mine) Samurai(Func<int, bool> flag, Func<int, int> upTo, int renown = 0, string hero = "") =>
        Draw(0, flag, !flag(0x55) ? Leader : 0, !flag(0x25) ? Places : !flag(0x55) ? 5 : 0, upTo, -1, renown, hero);

    /// <summary>La classifica dei cacciatori quando il torneo non c'è: come quella dei samurai, ma senza un primo fisso e con altre bandiere, 108 e 124 (0x00382C1C).</summary>
    public (string[] Names, int Mine) Ranked(Func<int, bool> flag, Func<int, int> upTo, int renown = 0, string hero = "") =>
        Draw(1, flag, 0, !flag(108) ? Places : !flag(124) ? 5 : 0, upTo, -1, renown, hero);

    /// <summary>Il torneo dei cacciatori: il posto di Flynn, se è in gara, lo decide la speranza (0x00381B68).</summary>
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
            // Chi non può ancora entrare lascia il posto a quello dopo di lui.
            int draw = upTo(left.Sum(n => n.Points[chapter]) + 1), who = left.FindIndex(n => (draw -= n.Points[chapter]) <= 0 && (i > opens || !Prentices.Contains(n.Id)));
            if (who < 0) { places.Add(""); continue; }
            places.Add(left[who].Name);
            left.RemoveAt(who);
        }
        return (places.ToArray(), at);
    }
}

/// <summary>Le classifiche già tirate: restano quelle per un quarto d'ora di gioco, anche uscendo e rientrando (0x00381B24, 0x00381BC8). Non si salvano.</summary>
public sealed class Slates
{
    private const int Lasts = 900;
    private readonly Dictionary<int, (string[] Names, int Mine)> _drawn = new();
    private readonly HashSet<int> _seen = new();
    private int _subject, _since;
    private Slates? _hunters;

    /// <summary>Quelle di Tokyo, che si tengono a parte (0x0028796C).</summary>
    public Slates Hunters => _hunters ??= new();
    /// <summary>Se questa materia è già tirata (0x00287958).</summary>
    public bool Has(int subject) => _drawn.ContainsKey(subject);

    /// <summary>Si entra: se è passato troppo si ricomincia.</summary>
    public void Enter(int seconds) { if (seconds < _since || seconds - _since > Lasts) Wipe(seconds); }
    public void Wipe(int seconds) { _drawn.Clear(); _seen.Clear(); _since = seconds; }

    /// <summary>La materia di questa volta: una non ancora vista, mai la stessa di fila; finite tutte si ricomincia.</summary>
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
