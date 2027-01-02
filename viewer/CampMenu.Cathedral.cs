using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>The Cathedral of Shadows and the Apps: buying, searching, choosing the pair and the skills, fusing.</summary>
/// <remarks>The game's functions: 0x0017FE9C the menu (states 0x0B-0x13 for fusion), 0x001DE238 the search and the suggestions, 0x00329404 the Apps. The places are given by the clips.</remarks>
public partial class CampMenu
{
    // Commands, by number
    private const int MidoCommand = 7, AppCommand = 26, FuseCommand = 33, SearchCommand = 42, PartyCommand = 48;
    private const int FusionLook = 208;
    /// <summary>The Apps that do something in this engine: the others are not sold, so as not to take points in exchange for nothing.</summary>
    private static readonly HashSet<int> Working = new[] { (1, 3), (5, 16), (GauntletApp.Fusion, GauntletApp.Fusion), (27, 27), (33, 72), (73, 88), (100, 107), (118, 127) }.SelectMany(r => Enumerable.Range(r.Item1, r.Item2 - r.Item1 + 1)).ToHashSet();
    /// <summary>Those that are sold.</summary>
    public static IEnumerable<GauntletApp> Sold => Party.Apps.Where(a => Working.Contains(a.Id));
    private const int RecommendWord = 74, NextWord = 73; // the X and Y captions in the button sheet
    // Texts of unite.mbm
    private const int TooStrong = 17, AlreadyThere = 18, NothingToFuse = 20, NoSkills = 23, ComeAgain = 7;
    // Groups and clips of "fusion"
    private const int ResultPage = 2, PairPage = 3, SkillPage = 6, Progress = 24;
    private const int ResultsShown = 10, PairsShown = 5, HeirsShown = 8, SlotsShown = 8;
    private const int Arrow = 365, White = 369, Black = 370, Green = 371, Missing = 553;
    private static readonly Color Warm = new(0xF59900FF);

    private SpriteSheet _union;
    private readonly Dictionary<int, int[]> _unionGroups = new();
    private Dictionary<int, string> _midoSays = new();
    private Dictionary<int, DialoguePage[]> _midoLines = new();
    private GauntletApp[] _apps = Array.Empty<GauntletApp>();
    private Dictionary<int, string> _appHelps = new();
    private byte[] _appAsks;

    private int _mido, _fuse, _advice, _result, _pair;
    private Union[] _advised = Array.Empty<Union>(), _unions = Array.Empty<Union>(), _pairs = Array.Empty<Union>();
    private int[] _results = Array.Empty<int>(), _pool = Array.Empty<int>();
    private readonly List<int> _heirs = new();
    private int _child;
    private Fighter[] _parents = Array.Empty<Fighter>();
    private Fighter _draft;
    private Birth _birth;
    private double _began;
    private Page _before;
    /// <summary>The Status page was opened from Mido, and goes back there.</summary>
    private bool _visiting;

    private void ReadCathedral(string folder)
    {
        string sheet = Path.Combine(folder, "fusion"), texts = Path.Combine(folder, "unite.mbm");
        if (GameFiles.Exists(Path.Combine(sheet, "ritagli.ttd")) && GameFiles.Exists(Path.Combine(sheet, "gruppi.tgd")) && GameFiles.Exists(texts))
        {
            foreach (var g in SpriteGroup.ReadAll(GameFiles.ReadAllBytes(Path.Combine(sheet, "gruppi.tgd")))) _unionGroups[g.Id] = g.Items.Select(i => i.Part).ToArray();
            _midoSays = MessageFile.Parse(GameFiles.ReadAllBytes(texts));
            _midoLines = Dialogue.Parse(GameFiles.ReadAllBytes(texts));
            _yields = MessageFile.Parse(GameFiles.ReadAllBytes(texts), (code, which) => code == 0x78 ? $"{{{which - 1}}}" : "").GetValueOrDefault(Yields);
            _union = new SpriteSheet(sheet);
            AddChild(_gleam = new Node2D { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } });
            AddChild(_above = new Node2D());
            _gleam.Draw += () => OnTiles(_gleam, _gleams);
            _above.Draw += () => OnTiles(_above, _overs);
        }
        string apps = Path.Combine(folder, "GauntletAppTable.tbb"), helps = Path.Combine(folder, "GauntletAppHelpMessage.tbb"), asks = Path.Combine(folder, "gauntletApp.mbm");
        if (!GameFiles.Exists(apps) || !GameFiles.Exists(helps) || !GameFiles.Exists(asks)) return;
        _appAsks = GameFiles.ReadAllBytes(asks);
        _apps = GauntletApp.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(apps))).Where(a => Working.Contains(a.Id)).ToArray();
        _appHelps = GauntletApp.Helps(TbcrFile.Parse(GameFiles.ReadAllBytes(helps)));
        AddChild(_bought = new Node2D { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } });
        _bought.Draw += DrawBought;
    }

    private bool HasCathedral => _union != null && Party.Cathedral != null;
    private bool HasApps => _apps.Length > 0;
    private static bool Bought(int app) => !Story.Underway || Story.Now.Apps.Contains(app);

    // ---- the Apps

    /// <summary>What is on display. During a lesson there is only the App it points at (0x00329404).</summary>
    private Line[] Shelf() => Shelving.Order(_apps.Where(a => Story.Now.Taught is not { } only || a.Id == only).Select(a => (App: a, State: a.StateFor(Party.Hero?.Level ?? 1, Story.Now.AppPoints, Story.Flags.Contains, Story.Now.Apps.Contains)))
        .Where(a => a.State != AppState.Hidden && (a.App.Id != GauntletApp.Fusion || HasCathedral)), a => a, Story.Now.Sorts)
        .Select(a => new Line(a.App.Name, -1, a.App.Cost, a.State != AppState.Ready, _appHelps.GetValueOrDefault(a.App.Id, ""), App: a.App)).ToArray();

    private const int FirstApp = 1041; // the category mark, in the "icon" sheet (0x002B6ECC)

    private void OpenApps() => Fill(Page.Apps, Shelf());

    private bool AcceptApp()
    {
        bool taught = Story.Now.Taught != null;
        if (Picked is not { Grey: false, App: { } app }) { if (Picked != null) _heard(BattleMenu.Leaves); return false; } // already bought: plays the refusal sound (measured in the original)
        const int Wants = 0, Answers = 1, Named = 0x72;
        var asks = Dialogue.Parse(_appAsks, (code, _) => code == Named ? app.Name : app.Cost.ToString());
        Ask(asks[Wants], asks[Answers][0].Text.Split('\n'), 0, answer =>
        {
            if (answer != 0 || !Story.Now.Buy(app)) return;
            GD.Print($"[menu] App {app.Id} {app.Name}, restano {Story.Now.AppPoints} punti");
            _heard(Buys);
            (_shone, _ends) = (0, taught);
            _command = Array.FindIndex(Menu(CampCommand.Main), c => c.Id == 8); // the Cathedral has slipped in before Burroughs
            if (taught) return; // the lesson's display stays as it is, with its App bought (seen in the original)
            int row = _row;
            int top = _top;
            OpenApps();
            _row = Math.Clamp(row, 0, Math.Max(0, _lines.Length - 1));
            _top = Math.Clamp(top, Math.Max(0, _row - RowsShown + 1), _row);
        }, waits: true); // measured in the original; in the compendium, instead, they open by themselves
        return true;
    }

    /// <summary>After the purchase a green light passes over the row: six steps to light up, twenty-six to fade out (0x002E2454, motions at 0x00402940). If it was a lesson, everything then closes.</summary>
    private const int Buys = 0x25C, Kindles = 5, Fades = 25, BoughtGlow = 724;
    private int _shone = -1;
    private bool _ends;
    private Node2D _bought;
    private bool Shines => _shone >= 0;

    private void StepShine()
    {
        if (_shone < 0 || ++_shone < Kindles + Fades + 2) return;
        _shone = -1;
        if (!_ends) return;
        Story.Now.Notice(_apps);
        _heard(BattleMenu.Leaves);
        Visible = false;
    }

    private void DrawBought()
    {
        if (_shone < 0 || _page != Page.Apps) return;
        float light = _shone <= Kindles ? _shone / (float)Kindles : Math.Max(0, 1 - (_shone - Kindles - 1) / (float)Fades);
        _bought.DrawSetTransform(_tilesAt.At, 0, new Vector2(_tilesAt.Scale, _tilesAt.Scale));
        var row = _menu.Place(Rows + 1 + _row - _top);
        var glow = _menu.Laid(BoughtGlow);
        _menu.Draw(_bought, BoughtGlow, new Rect2(new Vector2(160, row.Position.Y + row.Size.Y / 2) + glow.Position, glow.Size), new Color(1, 1, 1, light));
    }

    private static readonly Color Dear = new(0xE60012FF), Got = new(0x008400FF), GotLit = new(0x72E027FF), GreyLit = new(0x787878FF);

    /// <summary>
    /// The App page: points left; and for each one the category mark, the name, the cost or the tag of the ones already owned. Green if bought, gray with a red cost if it is
    /// too expensive (colors measured in the original). While the light passes no row is lit.
    /// </summary>
    private void DrawShop()
    {
        ListPaper();
        Headed(_lines.Length);
        foreach (int k in new[] { 685, 686, 687, 688, 689, 690, 691, 692 }) _menu.Draw(this, k, Vector2.Zero);
        Count(Story.Now.AppPoints, 693, 4, Vector2.Zero);
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < RowsShown && _top + i < _lines.Length; i++)
            {
                bool lit = _top + i == _row && !Shines && !_inquiry.Busy && _sorting == null; // while it is asking, the row is not lit (seen in the original)
                if (lit != (pass == 1)) continue;
                Tappable(Touchable.Line, _top + i, _menu.Place(Rows + 1 + i));
                var line = _lines[_top + i];
                bool mine = Story.Now.Apps.Contains(line.App.Id);
                var at = _menu.Place((lit ? LitRows : Rows) + 1 + i).Position;
                if (lit) { DrawLit(at); _menu.Draw(this, 715, at); }
                _icons.Draw(this, _icons.Numbered(FirstApp + line.App.Kind), at + _menu.Place(lit ? 717 : 708).Position);
                var ink = mine ? lit ? GotLit : Got : line.Grey ? lit ? GreyLit : Grey : lit ? Colors.White : Ink;
                (lit ? _text : _small).Draw(this, line.Name, at + _menu.Place(lit ? 718 : 709).Position, ink);
                if (mine) for (int part = 700; part <= 703; part++) _menu.Draw(this, part, at + _menu.Place(lit ? 723 : 714).Position);
                else
                {
                    if (!lit) for (int part = 704; part <= 706; part++) _menu.Draw(this, part, at);
                    Count(line.Number, lit ? 719 : 710, 4, at, line.Grey ? Dear : null);
                }
            }
    }

    // ---- the Cathedral

    private void OpenCathedral()
    {
        (_page, _mido, _advice, _fuse, _tome, _face, _leafed) = (Page.Cathedral, 0, -1, 0, 0, 0, All);
        _advised = Party.Cathedral.Recommended(Arrived, Story.Now.Progress);
        Furnish();
        if (_hall != null) _hall.Kept = true;
        Greet();
    }

    private Hall _hall;
    private bool InCathedral => Visible && !Merges && (OfCathedral(_page) || _visiting || _page is Page.Newborn or Page.Born);

    /// <summary>The hall is under the menu and covers the world; it goes away when Mido is left.</summary>
    private void Furnish()
    {
        if (_hall != null || Hall.Of(Path.Combine(_folder, "..")) is not { } hall) return;
        GetParent().AddChild(_hall = hall);
        hall.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        GetParent().MoveChild(hall, GetIndex());
    }

    /// <summary>A line from Mido, with the name, and what happens afterwards.</summary>
    private void Say(int text, Action then = null) => Ask(_midoLines.GetValueOrDefault(text) ?? Array.Empty<DialoguePage>(), Array.Empty<string>(), 0, _ => then?.Invoke());

    private bool AcceptResult()
    {
        _result = _row;
        _pairs = Story.Now.Paired(_unions.Where(u => u.Child == _results[_row]));
        (_page, _row, _top, _face) = (Page.Pairs, 0, 0, 0);
        return true;
    }

    /// <summary>The pair is chosen: here the game says whether the demon is too strong or already owned (0x00182EA0).</summary>
    private bool AcceptPair(Union union)
    {
        switch (Party.Cathedral.Judge(union.Child, Story.Now.Progress))
        {
            case Refusal.TooStrong: Say(TooStrong); return true;
            case Refusal.Owned: Say(AlreadyThere); return true;
            case not Refusal.None: return false;
        }
        if (Story.Now.PriceOf(union.First, union.Second) > Story.Macca) { Say(NotEnoughMacca); return true; }
        (_recipe, _pair) = (null, _page == Page.Pairs ? _row : 0);
        Inherit(union.Child, union.First, union.Second);
        // A suggestion arrives with the skills already chosen, on the card: X changes them (measured in the original; a strategy guide says it goes on to the confirmation).
        if (_before is Page.Cathedral or Page.Fuse or Page.Tome && _pool.Length > 0) { Fill(); _ready = GoOn(); }
        return true;
    }

    private void Inherit(int child, params Fighter[] parents)
    {
        (_before, _child, _parents) = (_page, child, parents);
        _pool = Story.Now.Offered(child, parents);
        Unready(false);
    }

    /// <summary>The card comes from a suggestion, with the skills already chosen.</summary>
    private bool _ready;

    /// <summary>The skill list, from scratch: the innate ones too are to be chosen.</summary>
    private void Unready(bool aloud = true)
    {
        _heirs.Clear();
        (_page, _row, _top, _ready) = (Page.Heirs, 0, 0, false);
        if (aloud) _heard(BattleMenu.Decides);
    }

    private IReadOnlyList<int> Native => Party.Cathedral.Native(_child);
    private static int SlotsNow => Cathedral.Slots(Story.Now.Progress.Bought);

    /// <summary>A puts the skill in the first free slot, or removes it if it is already there (states 0x10 and 0x11).</summary>
    private bool AcceptHeir()
    {
        if (_pool.Length == 0) return GoOn();
        int skill = _pool[_row];
        if (_heirs.Remove(skill)) return true;
        if (_heirs.Count >= SlotsNow) return false;
        _heirs.Add(skill);
        return true;
    }

    /// <summary>X fills the free slots in list order (0x00183774); Y moves on (0x00183878).</summary>
    private void Recommend()
    {
        Fill();
        _heard(BattleMenu.Decides);
    }

    private void Fill() => _heirs.AddRange(_pool.Except(_heirs).Take(Math.Max(0, SlotsNow - _heirs.Count)).ToArray());

    /// <summary>With at least one skill it moves on to the card (0x00183878).</summary>
    private bool GoOn()
    {
        if (_heirs.Count == 0) { Say(NoSkills); return true; }
        _draft = Story.Now.Draft(_child, _heirs.ToArray());
        (_page, _leafed, _line, _over) = (Page.Newborn, Lore, 0, 0);
        return true;
    }

    private string Names => string.Join(" + ", _parents.Select(p => p.Name));

    /// <summary>Mido announces the fusion, and it begins (measured in the original).</summary>
    private bool Perform()
    {
        Say(WillFuse, () => Commit());
        return true;
    }

    private bool Commit()
    {
        _birth = _recipe != null ? Story.Now.Fuse(_recipe, _heirs) : Story.Now.Fuse(_parents[0], _parents[1], _heirs);
        if (_birth == null) return false;
        if (Viewer.Argument("rito") == "storto") _birth = _birth with { Stray = true };
        GD.Print($"[menu] {Names} = {_birth.Child.Name} {_birth.Child.Level}{(_birth.Stray ? ", incidente" : "")}, abilità {string.Join(" ", _birth.Child.Skills)}, dono {_birth.Gift}");
        (_page, _began, _leafed) = (Page.Born, _time, All);
        _rite = Stage(false);
        if (_rite != null) Teller?.Tune(RiteCourse.Music, RiteCourse.Rises);
        return true;
    }

    private Rite _rite, _still;

    /// <summary>It covers the whole screen and sits under the bar, which is drawn from a sheet of its own. For tests, --rito=3, 4 or storto shows that one whatever the fusion is.</summary>
    private Rite Stage(bool after)
    {
        string asked = Viewer.Argument("rito");
        int[] given = _recipe?.From ?? _parents.Take(2).Select(p => p.Demon).ToArray();
        _offered = _recipe != null ? _parts.Select(p => p.Who).ToArray() : _parents.Take(2).ToArray();
        if (int.TryParse(asked, out int most)) _offered = Enumerable.Range(0, most).Select(i => _offered[i % _offered.Length]).ToArray();
        if (most > 0) given = Enumerable.Range(0, most).Select(i => given[i % given.Length]).ToArray();
        if (Rite.For(Path.Combine(_folder, ".."), given, _birth.Child.Demon, _birth.Stray, after,
            sound => Teller?.Ring(sound) ?? 0, ring => Teller?.Silence(ring)) is not { } rite) return null;
        GetParent().AddChild(rite);
        rite.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        GetParent().MoveChild(rite, GetIndex());
        return rite;
    }

    /// <summary>When the ritual is over, the newborn introduces itself.</summary>
    private void Unveil()
    {
        if (_rite != null) _still = Stage(true);
        _rite?.QueueFree();
        _rite = null;
        _began = _time - Fusing;
        if (_still != null) Trouble.Watch(Bear());
    }

    // The music of Mido's hall, and whether it is being heard.
    private int _hymn;

    /// <summary>Since when the player has been in the Cathedral, in game seconds; -1 outside. On leaving, they are added to those already spent there (0x00223DB8).</summary>
    private double _praying = -1;

    private void Sing()
    {
        if (InCathedral && _praying < 0) _praying = Story.Seconds;
        else if (!InCathedral && _praying >= 0) { Story.Now.Deeds.Add(Deed.InCathedral, (int)(Story.Seconds - _praying)); _praying = -1; }

        if (Teller == null) return;
        if (InCathedral) { if (_hymn == 0) Teller.Tune(_hymn = RiteCourse.Hall); }
        else if (_hymn != 0) { _hymn = 0; Teller.Tune(Teller.Home); }
    }

    /// <summary>How long the bar lasts before showing who was born, if the 3D ritual was not prepared: by eye.</summary>
    private const double Fusing = 1.6;
    private bool Fused => _rite == null && _time - _began >= Fusing;

    /// <summary>Whoever narrates how the newborn grows. While it is talking, the menu stays still and passes it the input.</summary>
    public Director Teller { get; set; }
    private bool _bears;

    private async System.Threading.Tasks.Task Bear()
    {
        if (Teller != null)
        {
            _bears = true;
            while (IsInsideTree() && _still is { Empty: false }) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!IsInsideTree()) return;
            // in the city the narrator is under the menu
            if (GetParent() is CanvasLayer shelf && shelf.Layer >= Director.Shelf) (_shelf, shelf.Layer) = (shelf.Layer, Director.Shelf - 2);
            var veil = new ColorRect { Color = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore };
            var above = new CanvasLayer { Layer = 100 };
            above.AddChild(veil);
            veil.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            AddChild(above);
            if (_still != null)
            {
                await Teller.Greet(_birth, () => Veil(veil, 1));
                if (!IsInsideTree()) return;
                _still?.QueueFree();
                _still = null;
                if (_hall != null) _hall.Kept = false;
                await Veil(veil, 0);
            }
            if (IsInsideTree()) await Teller.Raise(_birth);
            _bears = false;
            if (!IsInsideTree()) return;
            above.QueueFree();
            if (_shelf != 0 && GetParent() is CanvasLayer back) (back.Layer, _shelf) = (_shelf, 0);
            if (_hymn != 0) Teller.Tune(_hymn = RiteCourse.Next(_hymn));
        }
        if (IsInsideTree()) OpenCathedral();
    }

    /// <summary>Ten steps to get dark, and ten to clear up (measured in the original).</summary>
    private async System.Threading.Tasks.Task Veil(ColorRect veil, int to)
    {
        for (double from = _time, gone = 0; IsInsideTree() && gone < 1;)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            gone = Math.Min(1, (_time - from) * 3);
            veil.Color = new Color(0, 0, 0, (float)(to == 1 ? gone : 1 - gone));
        }
    }

    /// <returns>True if the page belongs to the Cathedral; <paramref name="done"/> says whether there was something to do.</returns>
    private bool AcceptCathedral(out bool done)
    {
        done = true;
        if (Paged && _page != Page.Newborn) { done = false; return true; } // on the cards A does nothing
        switch (_page)
        {
            case Page.Apps: done = AcceptApp(); break;
            case Page.Cathedral or Page.Fuse or Page.Tome when _advice >= 0: done = AcceptPair(_advised[_advice]); break;
            case Page.Cathedral:
                done = Menu(CampCommand.Mido)[_mido] is { Ready: true };
                if (done && Menu(CampCommand.Mido)[_mido].Id == PartyCommand) (_page, _seat, _visiting, _leafed) = (Page.Status, 0, true, 0);
                else if (done && Menu(CampCommand.Mido)[_mido].Id == CompendiumCommand) _page = Page.Tome;
                else if (done && Menu(CampCommand.Mido)[_mido].Id == TalkCommand) { _top = 0; OpenTopics(); }
                else if (done) _page = Page.Fuse;
                break;
            case Page.Fuse: done = Menu(CampCommand.Fusion)[_fuse].Ready && (Menu(CampCommand.Fusion)[_fuse].Id == SpecialCommand ? OpenSpecials() : OpenSearch()); break;
            case Page.Tome: OpenBook(Menu(CampCommand.Compendium)[_tome].Id == RegisterCommand); break;
            case Page.Book: done = AcceptEntry(); break;
            case Page.Study: done = false; break; // only for looking
            case Page.Specials: done = AcceptRecipe(); break;
            case Page.Parts: done = AcceptParts(); break;
            case Page.Topics or Page.Search or Page.Pick: if (_row < _plain.Length) _plain[_row].Do(); break;
            case Page.Results: done = AcceptResult(); break;
            case Page.Pairs: done = AcceptPair(_pairs[_row]); break;
            case Page.Heirs: done = AcceptHeir(); break;
            case Page.Newborn: done = Merges ? Lodge() : Perform(); break;
            case Page.Born when _rite != null: done = false; break; // only X, or down, skips the ritual
            case Page.Born: done = Fused; if (done) Trouble.Watch(Bear()); break;
            default: return false;
        }
        return true;
    }

    private bool BackCathedral()
    {
        // From the other cards it goes back to the list, or to the child's skills (measured in the original).
        if (Paged && (_page != Page.Newborn || _leafed != Lore)) { Shut(); return true; }
        if (_page == Page.Newborn) _leafed = All;
        switch (_page)
        {
            case Page.Apps: Story.Now.Notice(_apps); _page = Page.Burroughs; break; // seen, without saying so (0x002DFE88)
            case Page.Cathedral or Page.Fuse or Page.Tome when _advice >= 0: _advice = -1; break; // B first leaves the suggestion (seen in the original)
            case Page.Cathedral: Say(ComeAgain, () => _page = Page.Commands); break; // it says goodbye to whoever leaves too (measured in the original)
            case Page.Fuse or Page.Tome: _page = Page.Cathedral; break;
            case Page.Results when _conditions.Length > 0: OpenSearch(); break;
            case Page.Results or Page.Specials or Page.Search: _page = Page.Fuse; break;
            case Page.Topics: _page = Page.Cathedral; break;
            case Page.Pick: Settle(); break;
            case Page.Book: _page = Page.Tome; break;
            case Page.Parts: Return(Page.Specials, _recipeRow, Shown); break;
            case Page.Heirs when _heirs.Count == 0 && _before == Page.Parts: (_page, _face) = (Page.Parts, 0); break;
            case Page.Pairs: Return(Page.Results, _result, Shown); break;
            case Page.Heirs when _heirs.Count > 0: _heirs.RemoveAt(_heirs.Count - 1); break; // B removes the last one, then leaves (0x001838F8)
            case Page.Heirs when _before == Page.Pairs: Return(Page.Pairs, _pair, PairsShown); _face = 0; break;
            case Page.Heirs: _page = Home; break;
            case Page.Newborn when Merges: _page = Page.Summon; Unblend(); break;
            case Page.Newborn when _ready: _page = Home; break;
            case Page.Newborn: Unready(false); break; // the list starts again empty (measured)
            case Page.Born: if (Fused) OpenCathedral(); break;
            default: return false;
        }
        return true;

        void Return(Page page, int row, int shown)
        {
            _page = page; // from here on "shown" belongs to the new page
            if (page is Page.Results or Page.Specials) shown = Shown;
            (_row, _top) = (row, Math.Max(0, row - shown + 1));
        }
    }

    /// <summary>The strip the suggestion had been taken from.</summary>
    private Page Home => _before is Page.Fuse or Page.Tome ? _before : Page.Cathedral;
    private bool Strips => _page is Page.Cathedral or Page.Fuse or Page.Tome;

    private bool MoveCathedral(int across, int down)
    {
        switch (_page)
        {
            // Above the command row there are the three suggestions, with the Fusion and Book rows too (seen in the original).
            case Page.Cathedral or Page.Fuse or Page.Tome when down != 0 && _advised.Length > 0: _advice = Turn(_advice + 1, down, _advised.Length + 1) - 1; break;
            case Page.Cathedral when across != 0 && _advice < 0: _mido = Turn(_mido, across, Menu(CampCommand.Mido).Length); break;
            case Page.Cathedral or Page.Pairs or Page.Parts or Page.Fuse or Page.Tome when across != 0 && (_advice >= 0 || !Strips): _face = Turn(_face, across, Faces); break;
            case Page.Results or Page.Specials when Tiled && across == 0: return false; // the sprites are in a row
            case Page.Fuse when across != 0: _fuse = Turn(_fuse, across, Menu(CampCommand.Fusion).Length); break;
            case Page.Tome when across != 0: _tome = Turn(_tome, across, Menu(CampCommand.Compendium).Length); break;
            case Page.Results or Page.Pairs or Page.Heirs or Page.Book or Page.Specials or Page.Topics or Page.Search or Page.Pick or Page.Study:
                var (many, shown) = _page switch { Page.Results => (_results.Length, Shown), Page.Pairs => (_pairs.Length, PairsShown), Page.Topics => (_plain.Length, ResultsShown), Page.Search or Page.Pick => (_plain.Length, LinesShown), Page.Book => (_entries.Length, RowsShown), Page.Study => (_studied.Length, RowsShown), Page.Specials => (_recipes.Length, Shown), _ => (_pool.Length, HeirsShown) };
                if (many < 2) return false;
                if (down != 0 || Tiled)
                {
                    (_row, _top) = Rolling.Step(_row, _top, down + across, many, shown);
                }
                else if (_page == Page.Search) return false; // there are no pages here (tried in the original)
                else (_row, _top) = Leaf(_row, _top, across, many, shown);
                _count = null;
                break;
            default: return false;
        }
        return true;
    }

    /// <summary>The lists of Mido that X sorts.</summary>
    private bool Sortable => _page == Page.Book && !_registering || _page is Page.Study or Page.Results or Page.Pairs or Page.Specials;

    private static bool OfCathedral(Page page) => page is Page.Topics or Page.Search or Page.Pick or Page.Apps or Page.Cathedral or Page.Fuse or Page.Results or Page.Pairs or Page.Heirs or Page.Newborn or Page.Born or Page.Tome or Page.Book or Page.Specials or Page.Parts;

    private string CathedralHelp => _page switch
    {
        _ when _sorting != null && Sortable => _sort.HelpOf(_sorting),
        Page.Search when _count != null => _count,
        Page.Cathedral or Page.Fuse or Page.Tome when _advice >= 0 => FacedHelp,
        Page.Results or Page.Specials => _guides.ElementAtOrDefault(1) ?? "", Page.Parts => FacedHelp, Page.Book => _entries.Length > 0 ? SkillBook.StateOf(Leafed(_row)) : "",
        Page.Topics or Page.Search or Page.Pick => _row < _plain.Length ? _plain[_row].Help : "",
        Page.Pairs => FacedHelp,
        Page.Study => _studied.Length > 0 ? SkillBook.StateOf(_studied[_row]) : "",
        Page.Heirs => _pool.Length == 0 ? "" : SkillOf(_pool[_row]).Help,
        Page.Born => Fused ? SkillBook.StateOf(_birth.Child) : "",
        _ => null,
    };

    private (string Name, int Sign, int Cost, string Help) SkillOf(int id) => _book.Look(id, id < _skills.Length ? _skills[id] : null);

    // ---- drawing

    private void Part(int id, Vector2 at, Color? tint = null) => Part(this, id, at, tint);
    private void Part(CanvasItem on, int id, Vector2 at, Color? tint = null) => _union.Draw(on, id, new Rect2(at + _union.Laid(id).Position, _union.Laid(id).Size), tint);
    private void Group(int id) { foreach (int k in _unionGroups[id]) Part(k, Vector2.Zero); }
    private Vector2 Spot(int id, Vector2 at) => at + _union.Place(id).Position;

    private void Digits(int value, int place, int places, Vector2 at, Color? ink = null, int font = 0)
    {
        for (int k = 0; k < places && (k == 0 || value > 0); k++, value /= 10) _numbers.Draw(this, font + value % 10, Spot(place + k, at), ink);
    }

    /// <summary>"New": a demon that has never been with us.</summary>
    private void Fresh(Vector2 at, CanvasItem on = null) { foreach (int k in _unionGroups[7]) Part(on ?? this, k, at); }

    private void DrawCathedral()
    {
        switch (_page)
        {
            case Page.Apps: DrawShop(); break;
            case Page.Cathedral or Page.Fuse or Page.Tome: DrawAdvice(); break;
            case Page.Results: DrawResults(208, _results, d => Party.Cathedral.Judge(d, Story.Now.Progress) == Refusal.None, _ => true); break;
            // The title is the same, and a "???" is not gray: only whoever is too strong or already with us is (seen in the original)
            case Page.Specials: DrawResults(208, _recipes.Select(r => r.Child).ToArray(), d => Party.Cathedral.Judge(d, Story.Now.Progress, special: true) is not (Refusal.TooStrong or Refusal.Owned), d => Known(_recipes.First(r => r.Child == d))); break;
            case Page.Book: DrawBook(); break;
            case Page.Parts: DrawParts(); break;
            case Page.Topics: DrawTopics(); break;
            case Page.Search or Page.Pick: DrawConditions(); break;
            case Page.Pairs: DrawPairs(); break;
            case Page.Heirs: DrawHeirs(); break;
        }
        if (_page == Page.Apps && _sorting != null) _sort.Draw(this, _sorting, _keys.Place(0).Position.Y);
        if (_sorting == null || !Sortable) return;
        if (Tiled) _overs.Add(() => { if (_sorting != null) _sort.Draw(_above, _sorting, _keys.Place(0).Position.Y); });
        else _sort.Draw(this, _sorting, _keys.Place(0).Position.Y);
    }

    /// <summary>Mido's three suggestions, above the commands.</summary>
    private void DrawAdvice()
    {
        Group(0); // no white sheet: the common background shows (seen in the original, as in Conditions and Select Skill)
        Part(92, Vector2.Zero);
        foreach (int head in new[] { 93, 94, 95, 96, 97, 98 }) Part(head, Vector2.Zero);
        DrawLimit();
        for (int i = _advised.Length; i < 3; i++)
        {
            var at = Spot(115 + i, Vector2.Zero);
            Part(99, at);
            Part(100, at);
            var box = _union.Laid(NoOne);
            _small.Draw(this, Nobody, at + box.Position + new Vector2((int)(box.Size.X - _small.Width(Nobody)) / 2, 0), Ink);
        }
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < _advised.Length; i++)
            {
                bool lit = i == _advice;
                if (lit != (pass == 1)) continue;
                Tappable(Touchable.Advice, i, _union.Place(115 + i).GrowIndividual(0, 14, 0, 2)); // name and "New" stick out above the row
                var (u, at) = (_advised[i], Spot((lit ? 135 : 115) + i, Vector2.Zero));
                if (lit) foreach (int k in new[] { 118, 119, 120, 121, 122 }) Part(k, at);
                else { Part(99, at); Part(100, at); foreach (int k in new[] { 103, 104, 105 }) Part(k, at); }
                int faces = lit ? 127 : 106;
                DrawMember(u.First.Demon, Spot(faces, at), lit && _face == 1);
                DrawMember(u.Second.Demon, Spot(faces + 1, at), lit && _face == 2);
                DrawMember(u.Child, Spot(faces + 2, at), lit && _face == 0);
                Part(lit ? 125 : 101, at);
                Part(lit ? 126 : 102, at);
                var ink = lit ? Colors.White : Ink;
                Digits(Party.Cathedral.Sheet(u.Child)!.Level, lit ? 133 : 112, 2, at, ink);
                Middle(lit ? _text : _small, Party.RaceNamed(u.Child), lit ? 132 : 111, at, lit ? ink : Earth);
                (lit ? _text : _small).Draw(this, Party.NameOf(u.Child), Spot(lit ? 131 : 110, at), ink);
                if (!Story.Registered.Contains(u.Child)) Fresh(Spot(lit ? 130 : 109, at));
            }
    }

    /// <summary>What can be made: level, race and name. Grayed out whoever is too strong or already there.</summary>
    private void DrawResults(int title, int[] children, Func<int, bool> able, Func<int, bool> known)
    {
        if (Tiled) { DrawTiles(title, children, able, known); return; }
        Group(ResultPage);
        Part(title, Vector2.Zero);
        DrawLimit();
        foreach (int head in new[] { 240, 241, 242 }) Part(head, Vector2.Zero);
        SideRail(children.Length, ResultsShown, _top, 31);
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < ResultsShown && _top + i < children.Length; i++)
            {
                bool lit = _top + i == _row;
                if (lit != (pass == 1)) continue;
                int child = children[_top + i];
                Tappable(Touchable.Line, _top + i, _union.Place(46 + i));
                var at = Spot((lit ? 63 : 46) + i, Vector2.Zero);
                if (lit) { foreach (int k in new[] { 56, 57, 58, 59, 60 }) Part(k, at); _union.DrawShine(this, 62, 60, at, Fluent.Of(Beats.Shine, Clock, 60)); }
                var ink = !able(child) ? Grey : lit ? Colors.White : Ink;
                bool seen = known(child);
                DrawMember(child, Spot(lit ? 251 : 245, at), known: seen);
                int level = Party.Cathedral.Sheet(child)!.Level;
                Digits(level, lit ? 252 : 246, 2, at, level > Limit ? Warned : Colors.White);
                Middle(lit ? _text : _small, Party.RaceNamed(child), lit ? 255 : 249, at, lit ? Colors.White : Earth);
                (lit ? _text : _small).Draw(this, seen ? Party.NameOf(child) : "???", Spot(lit ? 254 : 248, at), ink);
                if (!Story.Registered.Contains(child)) Fresh(Spot(lit ? 256 : 250, at));
            }
    }

    /// <summary>Which two to do it with. At the top the resulting demon, which is also the first of the three the cursor can be on.</summary>
    private void DrawPairs()
    {
        Group(PairPage);
        Part(270, Vector2.Zero);
        foreach (int head in new[] { 271, 272, 273 }) Part(head, Vector2.Zero);
        if (_row < _pairs.Length) DrawChild(_pairs[_row].Child, _face == 0);
        SideRail(_pairs.Length, PairsShown, _top, 31);
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < PairsShown && _top + i < _pairs.Length; i++)
            {
                bool lit = _top + i == _row;
                if (lit != (pass == 1)) continue;
                var at = Spot((lit ? 326 : 293) + i, Vector2.Zero);
                Tappable(Touchable.Line, _top + i, _union.Place(293 + i));
                if (lit) { foreach (int k in new[] { 298, 299, 300, 301, 303 }) Part(k, at); _union.DrawShine(this, 305, 303, at, Fluent.Of(Beats.Shine, Clock, 60)); }
                Parent(_pairs[_top + i].First, Spot(lit ? 315 : 282, at), lit, _face == 1);
                Parent(_pairs[_top + i].Second, Spot(lit ? 316 : 283, at), lit, _face == 2);
                Digits(Story.Now.PriceOf(_pairs[_top + i].First, _pairs[_top + i].Second), lit ? 317 : 284, 7, at, lit ? Colors.White : Ink);
            }
    }

    private void Parent(Fighter who, Vector2 at, bool lit, bool chosen)
    {
        var ink = lit ? Colors.White : Ink;
        Part(lit ? 308 : 275, at);
        Part(lit ? 309 : 276, at);
        DrawMember(who.Demon, Spot(lit ? 310 : 277, at), lit && chosen);
        Digits(who.Level, lit ? 311 : 278, 2, at, ink);
        Middle(_small, Party.RaceOf(who), lit ? 314 : 281, at, lit ? Orange : Earth);
        if (lit) _small.Draw(this, who.Name, Spot(313, at), chosen ? Risen : ink);
        else Middle(_names, who.Name, 280, at, ink);
    }

    /// <summary>On the left the child's slots, on the right what the parents can pass on; below, what it will learn while growing.</summary>
    private void DrawHeirs()
    {
        Part(0, Vector2.Zero);
        Group(1);
        Part(355, Vector2.Zero);
        foreach (int k in new[] { 356, 357, 358, 359, 362, 363, 364 }) Part(k, Vector2.Zero);
        DrawChild(_child);
        _text.Draw(this, "Inheriting", Spot(360, Vector2.Zero), Ink);
        _text.Draw(this, "Parent Skills", Spot(361, Vector2.Zero), Ink);
        DrawFace(false, _child, true, Spot(493, Vector2.Zero));
        for (int i = 0; i < SlotsShown; i++)
        {
            var at = Spot(381 + i, Vector2.Zero);
            if (i < _heirs.Count) Box(_heirs[i], at, White);
            else if (i >= SlotsNow) Part(Missing, at);
            else
            {
                Part(i == _heirs.Count ? Green : White, at); // the next slot to fill is green
                _small.Draw(this, "- - -", Spot(376, at), Ink);
            }
        }
        Part(Arrow, Vector2.Zero);
        SideRail(_pool.Length, HeirsShown, _top, 38);
        for (int i = _pool.Length; i < HeirsShown; i++) foreach (int k in new[] { 367, 368, White }) Part(k, Spot(389 + i, Vector2.Zero));
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < HeirsShown && _top + i < _pool.Length; i++)
            {
                bool lit = _top + i == _row;
                if (lit != (pass == 1)) continue;
                int skill = _pool[_top + i];
                Tappable(Touchable.Line, _top + i, _union.Place(389 + i));
                if (!lit) { Box(skill, Spot(389 + i, Vector2.Zero), White, _heirs.Contains(skill)); continue; }
                var at = Spot(423 + i, Vector2.Zero);
                foreach (int k in new[] { 408, 409, 410, 411, 412 }) Part(k, at);
                _union.DrawShine(this, 414, 412, at, Fluent.Of(Beats.ShortShine, Clock, 60));
                var s = SkillOf(skill);
                Part(415, at);
                _icons.Draw(this, s.Sign, Spot(417, at));
                _text.Draw(this, s.Name, Spot(418, at), _heirs.Contains(skill) ? InForce : Colors.White);
                Digits(Fee(skill, s.Cost), 419, 3, at, font: Small);
                Part(416, at, Lively);
            }
        // Four skills that will come with levels: only the mark, as in the original.
        int n = 0;
        foreach (int skill in Party.LessonsOf(_child).Take(4))
        {
            var at = Spot(403 + n++, Vector2.Zero);
            foreach (int k in new[] { 398, 399, 400 }) Part(k, at);
            _icons.Draw(this, SkillOf(skill).Sign, Spot(402, at));
            Part(401, at);
        }
        if (n == 0) { foreach (int k in new[] { 367, 368, White }) Part(k, Spot(407, Vector2.Zero)); _small.Draw(this, "None", Spot(376, Spot(407, Vector2.Zero)), Ink); } // it learns nothing while growing (0x001F1164)
    }

    /// <summary>How much it will cost the child: less with the Skill Smoother Apps (seen in the original; 0x0029ABC0).</summary>
    private int Fee(int skill, int full) => _child != 0 && skill < _skills.Length && _skills[skill] is { } s ? Unborn(_child).CostOf(s) : full;

    /// <summary>In the middle of that part's place.</summary>
    private void Middle(GameText font, string text, int part, Vector2 at, Color ink)
    {
        var box = _union.Laid(part);
        font.Draw(this, text, at + box.Position + new Vector2((int)box.Size.X / 2 - (int)font.Width(text) / 2, 0), ink);
    }

    /// <summary>A skill in its box: mark, name and MP.</summary>
    private void Box(int skill, Vector2 at, int back, bool taken = false)
    {
        var s = SkillOf(skill);
        foreach (int k in new[] { 367, 368, back }) Part(k, at);
        _icons.Draw(this, s.Sign, Spot(375, at));
        _small.Draw(this, s.Name, Spot(376, at), taken ? InForce : Ink);
        Part(372, at);
        Part(373, at);
        Digits(Fee(skill, s.Cost), 377, 3, at, font: Small);
        Part(374, at, Lively);
    }

    /// <summary>The ritual, and who was born from it: in the game the card is on the upper screen.</summary>
    private void DrawNewborn(Vector2 view, float pixel)
    {
        float zoom = 0.88f * pixel;
        if (_rite != null)
        {
            // In the game it is on the lower screen: here at the bottom, so as not to cover Mido.
            DrawSetTransform(new Vector2(view.X / 2 - 160 * zoom, 47 * pixel), 0, new Vector2(zoom, zoom));
            DrawFusing();
            _tilesAt = (new Vector2(view.X - (79 * _offered.Length + 3) * pixel * 0.5f - 4 * pixel, 2 * pixel), pixel * 0.5f);
            DrawSetTransform(_tilesAt.At, 0, new Vector2(_tilesAt.Scale, _tilesAt.Scale));
            DrawScans((int)_rite.Step);
            DrawSetTransform(new Vector2(4, 221 - 221 * 0.7f) * pixel, 0, new Vector2(pixel, pixel) * 0.7f);
            foreach (int k in new[] { 2, 3 }) _keys.Draw(this, k, new Rect2(_keys.Place(20).Position, _keys.Laid(3).Size));
            foreach (int k in new[] { 5, 13, SkipWord }) _keys.Draw(this, k, _keys.Place(20).Position);
            return;
        }
        if (_page == Page.Born && (_still != null || _bears)) return; // the scene stays, with the newborn talking
        var who = Fused ? _birth.Child : null;
        if (who != null) _card.Draw(this, pixel, view.X / pixel, who, Party.RaceOf(who), Party.Lacks(who));
        else _card.Frame(this, pixel, view.X / pixel);
        DrawSetTransform(new Vector2(4, 84) * pixel, 0, new Vector2(pixel, pixel) * 0.7f);
        for (int i = 0; i < (who?.Skills.Length ?? 0); i++) Box(who.Skills[i], new Vector2(i / 4 * 155, i % 4 * 17), White);
        DrawSetTransform(new Vector2(4, 221 - 221 * 0.7f) * pixel, 0, new Vector2(pixel, pixel) * 0.7f);
        DrawHelp();
        _back.Draw(this, 0, new Rect2(0, 221, 320, 19), null, new Rect2(0, 221, 320, 19));
        DrawKeys();
        DrawSetTransform(new Vector2(view.X / 2 - 160 * zoom, -22 * pixel), 0, new Vector2(zoom, zoom));
        DrawFusing();
    }

    /// <summary>The fusion bar: "Fusing" while waiting, then how it went. In red if it is an accident.</summary>
    private void DrawFusing()
    {
        Group(Progress);
        Part(Fused ? _birth.Stray ? 543 : 542 : 541, Vector2.Zero, new Color(1, 1, 1, Fused ? 1 : Fluent.Of(Beats.Fusing, Clock)));
    }
}
