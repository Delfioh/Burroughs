using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;
using Godot;

namespace Burroughs.Viewer;

/// <summary>Le pagine di Mido fatte di sole righe: che cosa chiedergli, le condizioni della ricerca, e l'elenco da cui se ne sceglie una (unite/SearchTable.tbb).</summary>
public partial class CampMenu
{
    private const int TalkCommand = 47, TooMany = 22, NotEnoughMacca = 21, Yields = 11, RunWord = 77, ResetWord = 71, SkipWord = 68, ChangeWord = 128, CancelWord = 76, FusionWord = 75, SummonWord = 50, OldWord = 65, NewWord = 64, AllWord = 66;

    /// <summary>I gruppi delle abilità, nell'ordine di InheritTable, coi nomi del gioco (0x00403390), e dopo quelli delle resistenze (0x004033E4).</summary>
    private static readonly string[] SkillTypes =
    {
        "Phys", "Gun", "Fire", "Ice", "Elec", "Force", "Almighty", "Light", "Dark", "Healing", "Special", "Status Ailment", "Strengthen", "Weaken", "Other",
        "Affinity", "Pleroma", "Auto-Life Aid", "Auto-Mana Aid", "Auto-Item", "Auto-Other",
    };
    private static readonly string[] AffinityNames = { "Phys", "Gun", "Fire", "Ice", "Elec", "Force", "Light", "Dark" };

    /// <param name="On">Di una condizione sì o no, se è accesa.</param>
    /// <param name="Open">Di una riga che ne nasconde altre, se è aperta.</param>
    /// <param name="Now">Nella tendina, la scelta che vale già.</param>
    private sealed record Plain(string Name, string Value, string Help, Action Do, bool? On = null, bool? Open = null, bool Now = false, int Topic = -1);

    private SearchLine[] _conditions = Array.Empty<SearchLine>();
    private MidoTopic[] _topics = Array.Empty<MidoTopic>();
    private string _midoScript;
    /// <summary>Le guide di chi sceglie una fusione, in coda a SearchTable.tbb; e le frasi del compendio, bible.mbm.</summary>
    private string[] _guides = Array.Empty<string>();
    private byte[] _bible;
    private Plain[] _plain = Array.Empty<Plain>();
    private FusionSearch _wanted = new();
    private readonly HashSet<SearchKind> _unfolded = new();
    private int _asked, _askedTop;
    private string _yields;
    /// <summary>Quanti demoni e in quanti modi, detto da Mido; se le condizioni di adesso sono già state contate, e che cosa ne è uscito.</summary>
    private string _count;
    private Union[] _found;
    private readonly Dictionary<int, string> _races = new();
    /// <summary>Mido sta parlando: il menu si toglie di mezzo e passa i tasti a chi racconta.</summary>
    private bool _lectures;
    public bool Lectures => _lectures;
    private int _shelf;

    private void ReadMido(string folder)
    {
        string table = Path.Combine(folder, "SearchTable.tbb"), script = Path.Combine(folder, "unite");
        if (!File.Exists(table)) return;
        var read = TbcrFile.Parse(File.ReadAllBytes(table));
        _conditions = SearchLine.ReadAll(read);
        _topics = MidoTopic.ReadAll(read);
        if (read.Tables.Count > 2 && read.Tables[2] is var guides) _guides = Enumerable.Range(0, guides.RowCount).Select(i => GameTables.TextOf(guides.Row(i)[1..])).ToArray();
        string bible = Path.Combine(folder, "bible.mbm");
        if (File.Exists(bible)) _bible = File.ReadAllBytes(bible);
        if (File.Exists(script + ".bf")) _midoScript = script;
    }

    private bool CanTalk => _midoScript != null && Teller != null && HasCathedral;

    private void Show(Page page, IEnumerable<Plain> rows, int row = 0)
    {
        _plain = rows.ToArray();
        (_page, _row) = (page, Math.Clamp(row, 0, Math.Max(0, _plain.Length - 1)));
        _top = Math.Clamp(_top, Math.Max(0, _row - (page == Page.Topics ? ResultsShown : LinesShown) + 1), _row);
    }

    // ---- le domande

    private void OpenTopics(int row = 0) => Show(Page.Topics, _topics.Where(t => t.Flag == 0 || !Story.Underway || Story.Flags.Contains(t.Flag))
        .Select(t => new Plain(t.Title, "", Menu(CampCommand.Mido)[_mido].Help, () => { Story.Now.Heard.Add(t.Id); Lecture(t.Procedure); }, Topic: t.Id)), row);

    /// <summary>Una procedura di unite.bf, per posto. In città chi racconta sta sotto il menu: finché parla si scambiano.</summary>
    private void Lecture(int procedure)
    {
        if (!CanTalk) return;
        Teller.StartWithMido(_midoScript, procedure);
        Listen();
    }

    private void Listen()
    {
        _lectures = true;
        if (GetParent() is CanvasLayer shelf && shelf.Layer >= Director.Shelf) (_shelf, shelf.Layer) = (shelf.Layer, Director.Shelf - 1);
    }

    private void StepLecture()
    {
        if (!_lectures) return;
        if (Paces) Teller.Step();
        if (Teller.Running) return;
        _lectures = false;
        Teller.Stage.Leave();
        Teller.Stage.News = null;
        if (_shelf != 0 && GetParent() is CanvasLayer shelf) (shelf.Layer, _shelf) = (_shelf, 0);
    }

    /// <summary>Chi racconta va avanti da solo (in città) o coi nostri passi (sulla mappa, che a menu aperto sta ferma).</summary>
    public bool Paces { get; init; }

    /// <summary>Entrando: la prima volta Mido si presenta, e se si vuole fa lezione; poi dice chi si può fare di nuovo, se c'è qualcuno.</summary>
    private void Greet()
    {
        if (CanTalk && Story.Underway) Lecture(0);
    }

    // ---- le condizioni

    private bool OpenSearch(int row = 0)
    {
        if (_conditions.Length == 0) { Tally(); return SearchUnions(); }
        if (_page == Page.Fuse) (_found, _count) = (null, null);
        var rows = new List<Plain>();
        foreach (var line in _conditions)
        {
            if (line.Folds)
            {
                bool open = _unfolded.Contains(line.Kind);
                rows.Add(new(line.Name, "", line.Help, () => Unfold(line.Kind), Open: open));
                if (!open) break; // ogni gruppo sta dentro a quello prima (misurato in Pocky)
            }
            else rows.Add(new(line.Name, Chosen(line.Kind), line.Help, () => { if (line.Toggles) { Flip(line.Kind); OpenSearch(_row); Tally(); } else Offer(line); }, On: line.Toggles ? Set(line.Kind) : null));
        }
        Show(Page.Search, rows, row);
        return true;
    }

    /// <summary>Aprendo, l'elenco scorre in fondo, se ci sta anche la riga scelta (misurato in Pocky).</summary>
    private void Unfold(SearchKind kind)
    {
        bool opens = !_unfolded.Remove(kind);
        if (opens) _unfolded.Add(kind);
        OpenSearch(_row);
        if (opens) _top = Math.Clamp(_plain.Length - LinesShown, 0, _row);
    }

    private bool Set(SearchKind kind) => kind switch
    {
        SearchKind.TopTen => _wanted.TopTen, SearchKind.NewOnly => _wanted.NewOnly, SearchKind.Compendium => _wanted.Records, _ => _wanted.NoElements,
    };

    private string Chosen(SearchKind kind) => kind switch
    {
        SearchKind.Include => Listed(_wanted.With), SearchKind.Exclude => Listed(_wanted.Without),
        SearchKind.Race => _wanted.Race is { } race ? _races.GetValueOrDefault(race, "") : "", SearchKind.Demon => _wanted.Demon is { } demon ? Party.NameOf(demon) : "",
        SearchKind.SkillType => _wanted.SkillType is { } type ? SkillTypes[type - 1] : "", SearchKind.SkillName => _wanted.Skill is { } skill ? SkillOf(skill).Name : "",
        SearchKind.Affinity => _wanted.Affinity is { } element ? AffinityNames[element] : "",
        _ => "",
    };

    private static string Listed(int[] demons) => string.Join(", ", demons.Select(Party.NameOf));

    private void Flip(SearchKind kind) => _wanted = kind switch
    {
        SearchKind.TopTen => _wanted with { TopTen = !_wanted.TopTen }, SearchKind.NewOnly => _wanted with { NewOnly = !_wanted.NewOnly },
        SearchKind.Compendium => _wanted with { Records = !_wanted.Records }, _ => _wanted with { NoElements = !_wanted.NoElements },
    };

    /// <summary>La tendina da cui scegliere. In cima, "Don't specify". Demoni e razze sono quelli che si possono fare e che si sono già avuti (0x002A043C); le abilità, quelle già viste.</summary>
    private void Offer(SearchLine line)
    {
        (_asked, _askedTop, _under, _dropped) = (_row, _top, _plain, _time);
        var now = Story.Now.Progress;
        var rules = Party.Cathedral;
        var rows = new List<Plain> { Choice(Anything, _wanted with
        {
            With = line.Kind == SearchKind.Include ? Array.Empty<int>() : _wanted.With, Without = line.Kind == SearchKind.Exclude ? Array.Empty<int>() : _wanted.Without,
            Race = line.Kind == SearchKind.Race ? null : _wanted.Race, Demon = line.Kind == SearchKind.Demon ? null : _wanted.Demon, Skill = line.Kind == SearchKind.SkillName ? null : _wanted.Skill,
            SkillType = line.Kind == SearchKind.SkillType ? null : _wanted.SkillType, Affinity = line.Kind == SearchKind.Affinity ? null : _wanted.Affinity,
        }, line.Kind == SearchKind.SkillName ? "" : null) };
        int[] met = rules.Makeable(now).Where(d => !Story.Underway || Story.Now.Registered.Contains(d) || Story.Now.Beaten.Contains(d)).ToArray();
        switch (line.Kind)
        {
            // Due al massimo: il terzo prende il posto del primo.
            case SearchKind.Include: rows.AddRange(Arrived.Select(f => Choice(f.Name, _wanted with { With = Two(_wanted.With, f.Demon) }))); break;
            case SearchKind.Exclude: rows.AddRange(Arrived.Select(f => Choice(f.Name, _wanted with { Without = Two(_wanted.Without, f.Demon) }))); break;
            case SearchKind.Race:
                foreach (int d in met) _races[rules.Sheet(d)!.Race] = Party.RaceNamed(d);
                rows.AddRange(met.GroupBy(d => rules.Sheet(d)!.Race).OrderBy(g => g.Key).Select(g => Choice(Party.RaceNamed(g.First()), _wanted with { Race = g.Key, Demon = null })));
                break;
            case SearchKind.Demon:
                rows.AddRange(met.Where(d => _wanted.Race == null || rules.Sheet(d)!.Race == _wanted.Race).OrderBy(d => rules.Sheet(d)!.Race).ThenByDescending(d => rules.Sheet(d)!.Level)
                    .Select(d => Choice(Party.NameOf(d), _wanted with { Demon = d })));
                break;
            case SearchKind.SkillType: rows.AddRange(SkillTypes.Select((name, i) => (name, i)).Where(t => rules.Inheritable(t.i + 1).Any()).Select(t => Choice(t.name, _wanted with { SkillType = t.i + 1, Skill = null }))); break;
            case SearchKind.SkillName:
                rows.AddRange(rules.Inheritable(_wanted.SkillType).Where(s => !Story.Underway || Story.Now.Skilled(s)).OrderBy(s => s)
                    .Select(s => Choice(SkillOf(s).Name, _wanted with { Skill = s }, SkillOf(s).Help)));
                break;
            case SearchKind.Affinity: rows.AddRange(AffinityNames.Select((name, i) => Choice(name, _wanted with { Affinity = i }))); break;
        }
        // Si apre sulla prima riga; in verde quella che vale già.
        string chosen = Chosen(line.Kind);
        _top = 0;
        Show(Page.Pick, rows.Select((r, i) => r with { Now = chosen == "" ? i == 0 : i > 0 && chosen.Split(", ").Contains(r.Name) }));

        Plain Choice(string name, FusionSearch then, string help = null) => new(name, "", help ?? line.Help, () => { _wanted = then; Settle(); Tally(); });
        static int[] Two(int[] had, int one) => had.Contains(one) ? had : had.Append(one).TakeLast(2).ToArray();
    }

    /// <summary>Chiusa la tendina, le condizioni sono dove si erano lasciate.</summary>
    private void Settle()
    {
        _top = _askedTop;
        OpenSearch(_asked);
    }

    /// <summary>X: nessuna condizione. Suona come per tornare indietro.</summary>
    private void Unask()
    {
        _wanted = new();
        OpenSearch(_row);
        Tally();
        _heard(BattleMenu.Leaves);
    }

    /// <summary>Quanto c'è: Mido lo dice a ogni condizione cambiata, e alla prima Y se non ne è cambiata nessuna (misurato in Pocky; il conto è 0x001DE238). Da noi sta nella guida, finché il cursore non si muove.</summary>
    private void Tally()
    {
        var rules = Party.Cathedral;
        IReadOnlyList<Burroughs.Battle.Fighter> from = Arrived;
        // Col compendio il gioco guarda solo le schede vicine al livello che si può fare (0x001DEA48).
        if (_wanted.Records)
        {
            int cap = Math.Min(Cathedral.Ceiling(Story.Now.Progress.HeroLevel, Story.Now.Apps.Contains), 99), low = Math.Clamp(cap - 10, 1, 76);
            from = Arrived.Concat(Story.Now.Ledger.Keys.Where(d => Arrived.All(f => f.Demon != d)).Select(Story.Now.Recorded).Where(f => f != null && f.Level >= low && f.Level <= Math.Max(cap, 11))).ToArray();
        }
        var found = rules.Unions(from, Story.Now.Progress).Where(u => _wanted.Fits(u, rules, Story.Now.Registered.Contains)).ToArray();
        _found = found;
        _count = TooWide ? _midoSays.GetValueOrDefault(TooMany) : _yields == null ? null : string.Format(_yields, found.Select(u => u.Child).Distinct().Count(), found.Length);
    }

    private bool TooWide => _conditions.Length > 0 && _found.Length > (_wanted.Records ? FusionSearch.MostWithRecords : FusionSearch.Most);

    /// <summary>Y: le coppie che vanno bene, e i demoni che ne nascono. Se non si è ancora contato niente, conta e basta.</summary>
    private bool SearchUnions()
    {
        if (_found == null) { Tally(); return true; }
        var rules = Party.Cathedral;
        if (TooWide) { Say(TooMany); return true; }
        _unions = _wanted.TopTen ? FusionSearch.Best(_found, rules).ToArray() : _found;
        _results = Story.Now.Ranked(_unions.Select(u => u.Child).Distinct(), d => d, Playthrough.ResultSlot);
        if (_results.Length == 0) { Say(NothingToFuse); return true; }
        (_page, _row, _top) = (Page.Results, 0, 0);
        _count = null;
        return true;
    }

    /// <summary>Gli argomenti di Mido, "Details" (0x00203554): dieci righe col pallino, quella scelta più alta, e NEW su ciò che non si è ancora ascoltato.</summary>
    private void DrawTopics()
    {
        Group(SkillPage);
        Part(466, Vector2.Zero);
        Rail(_plain.Length, ResultsShown, _top, 31);
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < ResultsShown && _top + i < _plain.Length; i++)
            {
                bool lit = _top + i == _row;
                if (lit != (pass == 1)) continue;
                var line = _plain[_top + i];
                Tappable(Touchable.Line, _top + i, _union.Place(46 + i));
                var at = Spot((lit ? 63 : 46) + i, Vector2.Zero);
                if (lit) { foreach (int k in new[] { 56, 57, 58, 59, 60 }) Part(k, at); _union.DrawShine(this, 62, 60, at, Fluent.Of(Beats.Shine, Clock, 60)); }
                Part(lit ? 470 : 467, at);
                (lit ? _text : _small).Draw(this, line.Name, Spot(lit ? 472 : 469, at), lit ? Colors.White : Ink);
                if (!Story.Now.Heard.Contains(line.Topic)) Fresh(Spot(lit ? 471 : 468, at));
            }
    }
}
