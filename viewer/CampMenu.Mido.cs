using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;
using Godot;

namespace Burroughs.Viewer;

/// <summary>Mido's pages made of rows only: what to ask, the search conditions, and the list one of them is picked from (unite/SearchTable.tbb).</summary>
public partial class CampMenu
{
    private const int TalkCommand = 47, TooMany = 22, NotEnoughMacca = 21, Yields = 11, RunWord = 77, ResetWord = 71, SkipWord = 68, ChangeWord = 128, CancelWord = 76, FusionWord = 75, SummonWord = 50, OldWord = 65, NewWord = 64, AllWord = 66;

    /// <summary>The skill groups, in InheritTable order, with the game's names (0x00403390), and after them those of the resistances (0x004033E4).</summary>
    private static readonly string[] SkillTypes =
    {
        "Phys", "Gun", "Fire", "Ice", "Elec", "Force", "Almighty", "Light", "Dark", "Healing", "Special", "Status Ailment", "Strengthen", "Weaken", "Other",
        "Affinity", "Pleroma", "Auto-Life Aid", "Auto-Mana Aid", "Auto-Item", "Auto-Other",
    };
    private static readonly string[] AffinityNames = { "Phys", "Gun", "Fire", "Ice", "Elec", "Force", "Light", "Dark" };

    /// <param name="On">For a yes-or-no condition, whether it is on.</param>
    /// <param name="Open">For a row that hides others, whether it is open.</param>
    /// <param name="Now">In the drop-down, the choice already in effect.</param>
    private sealed record Plain(string Name, string Value, string Help, Action Do, bool? On = null, bool? Open = null, bool Now = false, int Topic = -1);

    private SearchLine[] _conditions = Array.Empty<SearchLine>();
    private MidoTopic[] _topics = Array.Empty<MidoTopic>();
    private string _midoScript;
    /// <summary>The guides for choosing a fusion, at the end of SearchTable.tbb; and the compendium lines, bible.mbm.</summary>
    private string[] _guides = Array.Empty<string>();
    private byte[] _bible;
    private Plain[] _plain = Array.Empty<Plain>();
    private FusionSearch _wanted = new();
    private readonly HashSet<SearchKind> _unfolded = new();
    private int _asked, _askedTop;
    private string _yields;
    /// <summary>How many demons and in how many ways, as said by Mido; whether the current conditions have already been counted, and what came out.</summary>
    private string _count;
    private Union[] _found;
    private readonly Dictionary<int, string> _races = new();
    /// <summary>Mido is talking: the menu gets out of the way and passes input to the narrator.</summary>
    private bool _lectures;
    public bool Lectures => _lectures;
    private int _shelf;

    private void ReadMido(string folder)
    {
        string table = Path.Combine(folder, "SearchTable.tbb"), script = Path.Combine(folder, "unite");
        if (!GameFiles.Exists(table)) return;
        var read = TbcrFile.Parse(GameFiles.ReadAllBytes(table));
        _conditions = SearchLine.ReadAll(read);
        _topics = MidoTopic.ReadAll(read);
        if (read.Tables.Count > 2 && read.Tables[2] is var guides) _guides = Enumerable.Range(0, guides.RowCount).Select(i => GameTables.TextOf(guides.Row(i)[1..])).ToArray();
        string bible = Path.Combine(folder, "bible.mbm");
        if (GameFiles.Exists(bible)) _bible = GameFiles.ReadAllBytes(bible);
        if (GameFiles.Exists(script + ".bf")) _midoScript = script;
    }

    private bool CanTalk => _midoScript != null && Teller != null && HasCathedral;

    private void Show(Page page, IEnumerable<Plain> rows, int row = 0)
    {
        _plain = rows.ToArray();
        (_page, _row) = (page, Math.Clamp(row, 0, Math.Max(0, _plain.Length - 1)));
        _top = Math.Clamp(_top, Math.Max(0, _row - (page == Page.Topics ? ResultsShown : LinesShown) + 1), _row);
    }

    // ---- the questions

    private void OpenTopics(int row = 0) => Show(Page.Topics, _topics.Where(t => t.Flag == 0 || !Story.Underway || Story.Flags.Contains(t.Flag))
        .Select(t => new Plain(t.Title, "", Menu(CampCommand.Mido)[_mido].Help, () => { Story.Now.Heard.Add(t.Id); Lecture(t.Procedure); }, Topic: t.Id)), row);

    /// <summary>A procedure of unite.bf, by position. In the city the narrator is under the menu: while it talks they swap places.</summary>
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

    /// <summary>The narrator advances by itself (in the city) or with our steps (on the map, which stands still while the menu is open).</summary>
    public bool Paces { get; init; }

    /// <summary>On entering: the first time Mido does the introductions and, if wanted, gives a lesson; then says who can be made again, if anyone.</summary>
    private void Greet()
    {
        if (CanTalk && Story.Underway) Lecture(0);
    }

    // ---- the conditions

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
                if (!open) break; // each group sits inside the previous one (measured in the original)
            }
            else rows.Add(new(line.Name, Chosen(line.Kind), line.Help, () => { if (line.Toggles) { Flip(line.Kind); OpenSearch(_row); Tally(); } else Offer(line); }, On: line.Toggles ? Set(line.Kind) : null));
        }
        Show(Page.Search, rows, row);
        return true;
    }

    /// <summary>On opening, the list scrolls to the bottom, if the chosen row also fits (measured in the original).</summary>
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

    /// <summary>The drop-down to choose from. At the top, "Don't specify". Demons and races are those that can be made and have already been owned (0x002A043C); skills, those already seen.</summary>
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
            // Two at most: the third takes the place of the first.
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
        // It opens on the first row; in green the one already in effect.
        string chosen = Chosen(line.Kind);
        _top = 0;
        Show(Page.Pick, rows.Select((r, i) => r with { Now = chosen == "" ? i == 0 : i > 0 && chosen.Split(", ").Contains(r.Name) }));

        Plain Choice(string name, FusionSearch then, string help = null) => new(name, "", help ?? line.Help, () => { _wanted = then; Settle(); Tally(); });
        static int[] Two(int[] had, int one) => had.Contains(one) ? had : had.Append(one).TakeLast(2).ToArray();
    }

    /// <summary>With the drop-down closed, the conditions are where they were left.</summary>
    private void Settle()
    {
        _top = _askedTop;
        OpenSearch(_asked);
    }

    /// <summary>X: no conditions. It sounds like going back.</summary>
    private void Unask()
    {
        _wanted = new();
        OpenSearch(_row);
        Tally();
        _heard(BattleMenu.Leaves);
    }

    /// <summary>How much there is: Mido says it every time a condition changes, and on the first Y if none has changed (measured in the original; the count is 0x001DE238). Here it is in the help line, until the cursor moves.</summary>
    private void Tally()
    {
        var rules = Party.Cathedral;
        IReadOnlyList<Burroughs.Battle.Fighter> from = Arrived;
        // With the compendium the game looks only at the entries close to the level that can be made (0x001DEA48).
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

    /// <summary>Y: the pairs that fit, and the demons born from them. If nothing has been counted yet, it counts and nothing else.</summary>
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

    /// <summary>Mido's topics, "Details" (0x00203554): ten rows with a bullet, the chosen one taller, and NEW on what has not been heard yet.</summary>
    private void DrawTopics()
    {
        Group(SkillPage);
        Part(466, Vector2.Zero);
        SideRail(_plain.Length, ResultsShown, _top, 31);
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
