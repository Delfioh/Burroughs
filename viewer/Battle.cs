using Burroughs.Play;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Events;
using Burroughs.Battle;
using Burroughs.Formats;
using Label = Godot.Label;

namespace Burroughs.Viewer;

/// <summary>
/// First piece of battle: the game's enemy groups, each on the backdrop of the area where it is met.
/// They are fought in turns, with the menus, the AI and the rules read in the game.
/// On its own, or called from the map: then what was touched is fought, and once the battle is over it is back to walking.
///   -- --battaglia=folder        where to look for fondali/, nemici/ and tabelle/ (default: ../uscita/battaglia)
///   -- --tasti=accept,down       presses keys in the menu, waiting for its turn; a number is a pause in seconds, "ancora"
///                                starts another battle with the same party as soon as this one ends, "torna" goes back to the map
///   -- --livello=12              the level to bring the whole party to before starting
///   -- --difficolta=0            which row of the difficulty multipliers to use
///   -- --seme=1                  the random number seed: same seed and same choices, same battle
///   -- --gruppo=121              which group of EncountData to put on the field
///   -- --evento=8                a story encounter (EventEncountData): 8 is the Minotaur
///   -- --senza=nebbia,cieli      turns off a piece of the backdrop: nebbia (fog), bagliore (glow), aloni (halos), cieli (skies) or the name of a material
///   -- --fotogramma=300          freezes there what scrolls in the backdrop, to compare two photos
///   -- --fondale=b002_02         fights in a place other than its own
///   -- --ospite=4                who fights alongside: 3 Yonatan, 4 Walter, 5 Isabeau
///   -- --caduto                  Flynn starts on the ground
///   -- --demoni=0                how many demons the test party has (default and at most three)
///   -- --vesti=61,420            what Flynn wears, with ItemTable numbers; with a gun and bullets one can shoot
/// </summary>
public partial class Battle : Node3D
{
    /// <summary>
    /// How it ends. <c>Bereft</c>: the one brought along has fallen, and the quest decides the rest (0x001FB418). <c>Failed</c>: a training battle lost or abandoned, where
    /// one does not die (flag 24, 0x001B66C4).
    /// </summary>
    public enum Ending { Won, Fled, Lost, Bereft, Failed }

    /// <summary>A battle asked for by the map: against which group, where, who goes first, and whom to tell at the end.</summary>
    public sealed record Challenge(int Group, string Backdrop, Opening First, Action<Ending> Done, bool Event = false)
    {
        /// <summary>The current area, from which reinforcements can come.</summary>
        public EncounterArea Area { get; init; }
    }

    private const int Naraku = 10, FirstOfNaraku = 121;

    /// <summary>Null if the scene runs on its own.</summary>
    private Challenge _call;
    private readonly List<CanvasLayer> _layers = new();
    private Ending _ending;

    private readonly List<string> _backdrops = new();
    private readonly List<Formation> _formations = new();
    private readonly List<Stander> _field = new();
    private int _wounds;

    /// <summary>A figure on the field. A horde has many for a single enemy: <paramref name="Of"/> says how many, <paramref name="Leaves"/> in what order they go.</summary>
    private sealed record Stander(EnemySprite Sprite, Vector3 At, Fighter Who, int Of = 0, int Leaves = 0, HordeFigure Look = default)
    {
        /// <summary>It has thinned out: those who left do not come back.</summary>
        public bool Left;
        public float There = 1;
    }
    private readonly Node2D _stage = new();
    private EncounterArea[] _areas = Array.Empty<EncounterArea>();
    private DemonName[] _names = Array.Empty<DemonName>();
    private TblTable _demons;
    private string _enemyFolder, _placeFolder;
    private string _mindFolder;
    private string[] _scripts = Array.Empty<string>();
    private Skill[] _skills = Array.Empty<Skill>();
    private EnemySheet[] _sheets = Array.Empty<EnemySheet>();
    private BattleNumbers _numbers = BattleNumbers.Guess;
    private Battlefield _battle;
    private BattleRules _rules;
    private Rounds _rounds;
    private IReadOnlyList<Reply> _replies = Array.Empty<Reply>();
    private IReadOnlyDictionary<int, Passive> _passives = new Dictionary<int, Passive>();
    private TurnIcons _icons;
    private bool _over;
    /// <summary>The battle script, if it is a story battle and has one.</summary>
    private BattleTale _tale;
    private string _all;
    private bool Told => _tale != null && _formations[_group].Script != null;
    private Label _choices;
    private BattleBanner _banner;
    /// <summary>The caption of a battle that the enemies start; null if the extracted folder is from before.</summary>
    private string _beaten;
    private IReadOnlyCollection<Fighter> _spot = Array.Empty<Fighter>(); // the enemy that is acting, or those we are hitting: the others stay in half light
    private bool _dimmed;
    private float _aside;
    private BattleMenu _menu;
    private readonly List<Fighter> _foes = new();
    private ParleySheet[] _talkers = Array.Empty<ParleySheet>();
    private string[] _races = Array.Empty<string>();
    private Fighter[] _party = Array.Empty<Fighter>();
    private Growth _growth;
    private static int _fought;
    private Fighter _guest;
    private TbcrFile _guests;
    private string _guestScript;
    private IReadOnlyDictionary<int, Item> _items = new Dictionary<int, Item>();
    private IReadOnlyDictionary<int, Gear> _gear = new Dictionary<int, Gear>();
    private readonly Dictionary<Item, int> _bag = new();
    private int[] _pictures = Array.Empty<int>();
    private string[] _hordes = Array.Empty<string>();
    private Node3D _backdrop;
    private readonly StageGlow _glow = new();
    private StageLook[] _looks = Array.Empty<StageLook>();
    private StageSky[] _skies = Array.Empty<StageSky>();
    /// <summary>The light on the figures in the place of the fight: the glow adds some, and the game keeps them low on purpose.</summary>
    private float _dim = 1;
    private Camera3D _camera;
    private readonly bool _empty = (Viewer.Argument("senza") ?? "").Split(',').Contains("figure");
    private Label _label;
    private int _place, _group, _view;
    /// <summary>By how much the encounter moves the camera, at the opening and later: a tall boss is looked at from higher up.</summary>
    private Vector3 _opening, _shift;
    private double _since;
    /// <summary>How long it takes to slide from one to the other, in seconds: at constant speed.</summary>
    private double _slides = 4;

    public override void _Ready()
    {
        if (_call == null && !Idle) AddChild(new WorldEnvironment { Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black,
        } });
        AddChild(_camera = new Camera3D { Near = 0.5f, Far = 26000 });
        ShowView(0);
        var layer = new CanvasLayer { Layer = 2 };
        AddChild(layer);
        var speaker = new CanvasLayer { Layer = 1 }; // whoever steps forward to speak does not get the glow
        AddChild(speaker);
        var field = new CanvasLayer { Layer = 0 }; // the field under its glow, and the menu above both
        AddChild(field);
        _layers.AddRange(new[] { layer, field, speaker });
        field.AddChild(_stage);
        // Godot copies the screen once per layer, at the first that asks: without doing it again the glow would redraw the field as it was before the veils and the negative effects
        field.AddChild(new BackBufferCopy { CopyMode = BackBufferCopy.CopyModeEnum.Viewport, ZIndex = _glow.ZIndex });
        field.AddChild(_glow);
        layer.AddChild(_label = new Label { Position = new Vector2(16, 12), ZIndex = 1000 });
        layer.AddChild(_choices = new Label { Position = new Vector2(16, 92), ZIndex = 1000 });
        foreach (var l in new[] { _label, _choices }) { l.AddThemeColorOverride("font_outline_color", Colors.Black); l.AddThemeConstantOverride("outline_size", 5); l.AddThemeFontSizeOverride("font_size", 13); }

        string folder = Where.Part("battaglia");
        _all = Path.Combine(folder, "..");
        _enemyFolder = Path.Combine(folder, "nemici");
        _placeFolder = Path.Combine(folder, "posizioni");
        _mindFolder = Path.Combine(folder, "ia");
        string backdrops = Path.Combine(folder, "fondali");
        if (Directory.Exists(backdrops)) _backdrops.AddRange(GameFiles.List(backdrops, "*.glb").OrderBy(f => f, StringComparer.Ordinal));
        try { LoadTables(Path.Combine(folder, "tabelle")); }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            _label.Text = $"Battle data not found: {e.Message}\nConvert the game files first: dotnet run --project Burroughs.Probe -- <smt4-extract folder>";
            GD.PrintErr(_label.Text);
            return;
        }
        OpenMenu(layer, Path.Combine(folder, "..", "interfaccia"));
        PrepareEffects(layer);
        if (Idle) { Sleep(); return; }
        if (_call != null) { Begin(_call); PressKeys(); return; }
        ShowBackdrop(0);
        int wanted = int.TryParse(Viewer.Argument("gruppo"), out int g) ? g : FirstOfNaraku;
        int story = int.TryParse(Viewer.Argument("evento"), out int e8) ? e8 : -1;
        _tours = story >= 0;
        ShowGroup(Math.Max(0, _formations.FindIndex(f => story >= 0 ? f.Event && f.Id == story : !f.Event && f.Id == wanted)));
        if (_prelude is { } later) { _prelude = null; Trouble.Watch(Preface(later)); }
        else Overture(); // without a map behind it the battle music starts at once
        PressKeys();
    }

    /// <summary>
    /// Created before it is needed, while the map is still dark: tables, menu and effects are a quarter of a second on a PC and more than one on a phone, and at the first enemy touched
    /// it showed. It sleeps until it is called.
    /// </summary>
    public bool Idle { get; set; }

    private void Sleep()
    {
        Visible = false;
        foreach (var l in _layers) l.Visible = false;
        _tale?.Uncover();
        ProcessMode = ProcessModeEnum.Disabled;
    }

    /// <summary>The backdrop of this area, and the drawings of those who roam it: those too in advance.</summary>
    /// <param name="groups">The encounters that can happen here.</param>
    public void Foresee(string stage, IEnumerable<int> groups)
    {
        if (Visible) return;
        int home = stage == null ? -1 : _backdrops.FindIndex(b => Path.GetFileNameWithoutExtension(b) == stage);
        if (home >= 0 && (home != _place || _backdrop == null)) ShowBackdrop(home);
        foreach (int demon in groups.Distinct().SelectMany(g => _formations.FirstOrDefault(f => !f.Event && f.Id == g)?.Demons ?? Array.Empty<int>()).Distinct())
            if (HordeOf(demon) == null) EnemySprite.Begin(ArtOf(demon));
        foreach (int sound in new[] { Encounters, Victory, Opens, Stands, FoeFalls, FoeComes }) _sounds?.Begin(sound);
    }

    /// <summary>Fight: the party is the one from last time. It must also be called before putting the scene in the tree.</summary>
    public void Begin(Challenge call)
    {
        _call = call;
        if (!IsNodeReady() && !IsInsideTree()) return;
        ProcessMode = ProcessModeEnum.Inherit;
        Visible = true;
        if (Idle) { Idle = false; CallDeferred(MethodName.PressKeys); }
        foreach (var l in _layers) l.Visible = true;
        _camera.MakeCurrent();
        int group = _formations.FindIndex(f => f.Event == call.Event && f.Id == call.Group);
        if (group < 0) { GD.PrintErr($"gruppo {call.Group}: manca qualche disegno"); _ending = Ending.Fled; Leave(); return; }
        _restore = Story.Underway && _formations[group].Ranked ? Story.Now.Rehearse() : null;
        _drill = _restore != null && _drills != null ? DrillSheet.Read(_drills, _formations[group].Drill) : null;
        if (_drill != null)
        {
            Story.Now.Borrow(_drill);
            GD.Print($"squadra prestata: {string.Join(", ", Party.Squad.Select(f => $"{f.Name} {f.Level} {f.MaxHp}/{f.MaxMp}"))}; la mano può passare {_drill.Limit - 2} volte");
        }
        (_prelude, _acted) = (null, null);
        ShowGroup(group);
        Story.Now.Deeds.Add(Deed.Encounters);
        if (call.First == Opening.Ambush) Story.Now.Deeds.Add(Deed.Preemptive);
        if (_prelude is { } later) Trouble.Watch(Preface(later)); else Overture();
        // There is only one bag: in battle only usable items are needed, the others stay where they are.
        if (!Story.Underway) return;
        _bag.Clear();
        foreach (var (id, item) in _items) if (Story.Bag.GetValueOrDefault(id) is > 0 and var many) _bag[item] = many;
    }

    /// <summary>Back to the map. The scene stays there, switched off, with the party and the bag.</summary>
    private void Leave()
    {
        Sleep();
        Story.AfterBattle = _ending == Ending.Won && Told ? _tale.Then() : null;
        if (_guest is { Ward: not null } ward) { Story.Quests.Escorted = (ward.Demon, ward.Hp); _party.First(f => f.Hero).Sheltered = false; }
        if (Story.Underway) foreach (var (item, many) in _bag)
            {
                int had = Story.Bag.GetValueOrDefault(item.Id);
                if (many > had) Story.Quests.Found(item.Id, had, many - had);
                Story.Bag[item.Id] = many;
            }
        if (_restore is { } restore)
        {
            _restore = null;
            restore();
            if (_ending is Ending.Lost or Ending.Fled) _ending = Ending.Failed;
        }
        _call.Done(_ending);
    }

    /// <summary>In a training battle, how to put the party and the bag back: see <see cref="Burroughs.Play.Playthrough.Rehearse"/>.</summary>
    private Action _restore;
    private TbcrFile _drills;
    /// <summary>With whom one fights and how much time there is, if it is a training session.</summary>
    private DrillSheet _drill;

    /// <summary>
    /// In a training session time is limited: pass the hand once too many with the enemies standing and it is lost, and the script has its say as at the end (outcome 13, 0x001FD358).
    /// </summary>
    private async System.Threading.Tasks.Task<bool> Expires()
    {
        if (_drill is not { Limit: > 0 } drill || _sides < drill.Limit - 1 || !_battle.Side(true).Any()) return false;
        var battle = _battle;
        (_over, _ending) = (true, Ending.Failed);
        GD.Print($"tempo scaduto al turno {_battle.Turn}: {string.Join(", ", _battle.Side(true).Select(f => $"{f.Name} {f.Hp}/{f.MaxHp}"))}");
        await Tell(BattleMoment.Won);
        if (battle == _battle && IsInsideTree() && Visible) Leave();
        return true;
    }

    private int _shots;

    private void PressKeys() => Trouble.Watch(PressKeysNow());
    private async System.Threading.Tasks.Task PressKeysNow()
    {
        if (Viewer.Argument("tasti") != null || Viewer.Argument("foto") != null) await Frames(20);
        foreach (string press in (Viewer.Argument("tasti") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (press.Length == 2 && press[0] == 'k' && char.IsDigit(press[1])) { Decide(press[1] - '0'); continue; } // k1: key 1
            if (double.TryParse(press, System.Globalization.CultureInfo.InvariantCulture, out double pause)) { await Wait(pause); continue; }
            if (press[0] == 'x' && press[1..].Split('/') is { Length: <= 2 } film && int.TryParse(film[0], out int many)) // x40: forty photos in a row, one frame yes and one no; x40/4: one every four
            {
                for (int i = 0; i < many; i++, _shots++)
                {
                    await Frames(film.Length == 2 ? int.Parse(film[1]) : 2);
                    Traced.Note($"foto {_shots}");
                    GetViewport().GetTexture().GetImage().SavePng($"{Viewer.Argument("foto")?.Replace(".png", "")}-{_shots:000}.png");
                }
                continue;
            }
            if (press.StartsWith("vinci")) // always the first command, for as long as it lasts; vinci20: for twenty seconds at most
            {
                for (double left = double.TryParse(press[5..], out double most) ? most : double.MaxValue; !_over && left > 0; left -= 0.2)
                {
                    if (_tale is { Running: true }) _tale.Hear("ui_accept");
                    else if (_menu is { Now: not BattleMenu.Page.Quiet }) _menu.Handle(new InputEventAction { Action = "ui_accept", Pressed = true });
                    await Wait(0.2);
                }
                continue;
            }
            if (press.StartsWith("noi:") || press.StartsWith("fa:") || press.StartsWith("loro:")) // fa:127: like noi:127, but counts as the turn of whoever is up. loro:Zan: an enemy casts Zan, whoever it is; also by number, loro:138
            {
                bool theirs = press[0] == 'l';
                var (who, skill) = (_battle.Side(theirs).First(), _skills.FirstOrDefault(s => s != null && press[(press.IndexOf(':') + 1)..].Replace('_', ' ') is var asked && (s.Name == asked || _menu.TitleOf(null, s, null) == asked || asked == $"{s.Id}")));
                if (skill == null) { GD.PrintErr($"abilità {press}: non c'è"); continue; }
                _menu.Open(BattleMenu.Page.Quiet);
                var on = _rounds.Anyone(who, skill, _battle);
                if (on.Count == 1 && on[0].Enemy == theirs) on = new[] { _battle.Team(theirs).Where(f => f.Standing).MinBy(f => (float)f.Hp / f.MaxHp) }; // a heal goes to the most wounded
                if (press[0] == 'f') Act(_menu.Actor, new BattleMenu.Order(skill), on);
                else Trouble.Watch(Resolve(who, skill, on));
                continue;
            }
            if (press is "fuga0" or "fuga1") { _menu.Open(BattleMenu.Page.Quiet); Trouble.Watch(Try(press == "fuga1")); continue; } // failed, successful
            if (press == "regge") { await Hold(); return; }
            if (press.StartsWith("giro:")) { await Tour(press[5..]); return; } // giro:0-99, one encounter after the other
            if (press.StartsWith("abilita:")) { await Showcase(press[8..]); return; } // abilita:1-99, one after the other, by us and by them
            if (press == "torna")
            {
                await Closed();
                if (Visible) Leave(); // after the results it has already left
                continue;
            }
            if (press == "ancora")
            {
                await Closed();
                ShowGroup(_group);
                continue;
            }
            bool Speaks() => _tale is { Running: true } && Viewer.Argument("legge") == null;
            if (_bench is { Opened: true } && press is ("l" or "r" or "x" or "y")) { if (press == "x") _bench.Arrange(); else if (press == "y") _bench.Second(); else _bench.Leaf(press == "l" ? -1 : 1); continue; }
            if (_bench is { Opened: true }) { _bench.Handle(new InputEventAction { Action = "ui_" + press, Pressed = true }); continue; }
            if (press == "basta") { Automates(new InputEventAction { Action = "ui_cancel", Pressed = true }); continue; } // B during auto-battle
            while (_menu is { Ready: false } && !_over && !Speaks()) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (Speaks()) { _tale.Hear("ui_" + press); continue; }
            if (_result is { Open: true }) { _result.Hear("ui_" + press); continue; }
            if (press is "auto" or "punta") { Automate(press == "auto" ? AutoMode.Plain : AutoMode.Pinpoint); continue; }
            if (press is "schede" or "nemici") { Study(press == "nemici"); continue; }
            if (press == "ghigni") { var turn = _rounds.Current(_battle.Side(false)); foreach (var f in _party.Where(f => f != null)) { (f.Smirking, f.Hp) = (f != turn, f != turn ? 10 : 1); if (f != turn) _menu.Smirks(f); } continue; } // all except whoever is up
            if (press == "ghigno") { foreach (var f in new[] { _party[1], _foes[0] }) { f.Smirking = true; _menu.Smirks(f); } continue; }
            if (press == "flynn") { while (_menu.Actor is { Hero: false }) { Act(_menu.Actor, null, Array.Empty<Fighter>()); await Wait(1.5); } continue; } // the others pass until it is his turn
            if (press == "fragili") { foreach (var f in _party.Where(f => !f.Hero)) f.Hp = 1; _party[0].Hp = _party[0].MaxHp = 999; continue; } // the first hit makes them fall
            if (press.StartsWith("cade:")) { _party[int.Parse(press[5..])].Hp = 0; Bury(); _menu.Open(_menu.Now); continue; }
            if (press == "malconci") // two companions at a third of their HP, and everyone knows Diarama and Media
            {
                foreach (var f in _party) f.Skills = f.Skills.Concat(new[] { 82, 84 }).Distinct().ToArray();
                foreach (var f in _party.Skip(1).Take(2)) f.Hp = f.MaxHp / 3;
                _menu.Open(_menu.Now);
                continue;
            }
            if (press == "scudi") { foreach (var f in _foes) f.Tetrakarn = f.Makarakarn = true; continue; }
            if (press.StartsWith("resiste:")) { foreach (var f in _foes) f.Resistances = Enumerable.Repeat(new Resistance(int.Parse(press[8..]), 100), Resistance.Count).ToArray(); continue; } // 1 they block, 3 they reflect, 4 they drain
            if (press == "deboli") { foreach (var f in _foes) f.Hp = 1; continue; } // the next hit brings them down
            if (press.StartsWith("pv") && int.TryParse(press[2..], out int pv)) { _wounds = pv; continue; } // the enemies' HP, just before the next hit
            if (press == "effetti") { Reveal(); continue; }
            if (press == "analisi") { _status?.Open(); continue; }
            if (_worn is { Visible: true } || _status is { Visible: true }) { Studies(new InputEventAction { Action = "ui_" + press, Pressed = true }); continue; }
            _menu?.Handle(new InputEventAction { Action = "ui_" + press, Pressed = true });
        }
        if (Viewer.Argument("foto") is not { } photo) return;
        await Frames(4);
        GetViewport().GetTexture().GetImage().SavePng(photo);
        Viewer.Close(GetTree());
    }

    /// <summary>For the tests: waits for the end and closes the results by always pressing the same key.</summary>
    private async System.Threading.Tasks.Task Closed()
    {
        while (!_over || _celebrates)
        {
            if (_celebrates && _tale is { Running: true }) _tale.Hear("ui_accept");
            else if (_celebrates && _result is { Open: true }) _result.Hear(_result.Guess());
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private async System.Threading.Tasks.Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await Viewer.Drawn(this);
    }

    private void OpenMenu(CanvasLayer layer, string folder)
    {
        string layout = Where.Layout;
        try { _menu = new BattleMenu(folder, layout) { FlashAt = (hue, step) => _book?.FlashAt(hue, step) ?? default, Known = f => f.Demon < _sheets.Length && Story.Now.Knows(_sheets[f.Demon]), RaceOf = f => f.Race >= 0 && f.Race < _races.Length ? _races[f.Race] : "" }; }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            // Without it nobody would ever choose anything and the battle would wait forever: better to say so and close.
            GD.PrintErr($"La battaglia non può cominciare, manca il menu ({layout}, {folder}): {e.Message}");
            GetTree().Quit(1);
            return;
        }
        layer.AddChild(_menu);
        _menu.Heard = n => _sounds?.Play(n);
        layer.AddChild(_banner = new BattleBanner(folder) { Heard = n => _sounds?.Play(n) });
        _notices = BattleNotices.Open(folder);
        string beaten = Path.Combine(folder, "comincia_nemico.txt");
        _beaten = GameFiles.Exists(beaten) ? GameFiles.ReadAllText(beaten) : null;
        if (Rewards.Ready(_all)) layer.AddChild(_result = new BattleResult(folder) { Heard = n => _sounds?.Play(n), Hums = n => _sounds?.Music(n, falls: n == 0 ? Burroughs.Events.EventStage.MusicEnds : Burroughs.Events.EventStage.MusicYields), Rings = n => _sounds?.Ring(n) ?? 0, Silences = n => _sounds?.Silence(n) });
        _menu.Skills = _skills;
        _menu.PortraitOf = f => f.Hero ? "st_bu_pc001" : $"st_bu_en{_pictures[f.Demon]:000}";
        _menu.NumbersOf = (f, still) => Chest(f, false) is { } at
            ? _camera.UnprojectPosition(still ? at : at + new Vector3(-1.7f, 2, 0)) : Vector2.Zero; // 0x0023CE64, 0x00493560
        _menu.Said += text => _choices.Text = text;
        _menu.Chosen += Act;
        _menu.Swaps = Swap;
        _menu.Struck = at => _field.Where(o => o.Sprite.Visible && o.There > 0.5f && o.Who.Standing).Select(o => (o.Who, Box: o.Sprite.GetGlobalTransform() * new Rect2(o.Sprite.Frame.Position - o.Sprite.Ground, o.Sprite.Frame.Size)))
            .Where(o => o.Box.HasPoint(at)).OrderBy(o => ((at - o.Box.GetCenter()) / o.Box.Size).LengthSquared()).Select(o => o.Who).FirstOrDefault(); // of two that overlap, the one where the finger is nearer the middle
        _menu.Reaches = Summons;
        _menu.Fills = Fills;
        _menu.Reserve = () => Party.Squad.Where(f => !f.Hero && !_party.Contains(f)).ToArray();
        _menu.Tactics = (who, bag) => new Tactician(_rules, SkillOf).Weigh(who, _rounds.Waiting, _icons, _battle, bag);
        if (Directory.Exists(Path.Combine(folder, "faceiconall"))) layer.AddChild(_worn = new EffectsPanel(folder) { PictureOf = Party.PictureOf, Crowd = f => f.Enemy && f.Demon >= 0 && f.Demon < _hordes.Length && _hordes[f.Demon] != null });
        _menu.Hears = sound => _sounds?.Play(sound);
        _menu.Aside = () => _worn?.Aside ?? 0;
        if (GameFiles.Exists(Path.Combine(folder, "SortMenuTable.tbb")) && Directory.Exists(Path.Combine(folder, "sortmenu"))) layer.AddChild(_status = new StatusChoice(folder));
        _menu.Fuses = Party.Cathedral != null ? Fuse : null;
        if (CampMenu.Fits(_all)) layer.AddChild(_bench = new CampMenu(_all, n => _sounds?.Play(n)));
        _menu.Talks = CanTalk;
        _menu.Rooted = _formations[_group].Ranked;
        _menu.Bought = Party.Active;
        _menu.Raised = flag => !Story.Underway || Story.Flags.Contains(flag);
        _menu.Odds = () => new Odds(_formations[_group] is { CanFlee: true, Ranked: false }, Party.Squad.Any(f => !f.Hero && f.Standing && !f.Astray && !Party.Posts.Contains(f)), _icons.Total, Party.Squad.Count(f => !f.Hero && !f.Guest));
        _menu.PostOf = f => f.Hero ? 0 : Party.Posts.ToList().IndexOf(f) is >= 0 and var post ? post + 1 : -1;
        _menu.FleeChance = () => _formations[_group].CanFlee ? _rules.FleeChance(_battle) : null;
    }

    /// <summary>The one acting has chosen.</summary>
    private void Act(Fighter who, BattleMenu.Order order, IReadOnlyList<Fighter> targets) => Trouble.Watch(ActNow(who, order, targets));
    private async System.Threading.Tasks.Task ActNow(Fighter who, BattleMenu.Order order, IReadOnlyList<Fighter> targets)
    {
        var battle = _battle;
        _menu.Open(BattleMenu.Page.Quiet);
        if (order?.Flee == true)
        {
            bool barred = !_formations[_group].CanFlee;
            if (barred && !_formations[_group].Ranked) { await Barred(); return; }
            bool away = _rules.Flee(_battle) && !barred;
            if (!await Flee(away)) return;
            _rules.Acted(who);
            if (away) { if (await Tell(BattleMoment.Fled)) Away(); return; }
            _choices.Text = "Escape failed: the enemies act";
        }
        else if (order?.Swap == true) who = await Changes(who);
        else if (order?.Fuse == true) who = await Merges(who);
        else if (targets.Count == 0) { Spend(Outcome.Passed); _rules.Acted(who); _choices.Text = $"{who.Name} passes"; }
        else if (order.Talk is { } kind) await Bargain(who, targets[0], kind);
        else
        {
            await Resolve(who, order.Skill, targets, order);
            if (battle != _battle || !IsInsideTree()) return;
            if (order.Skill?.Escapes == true) { if (await Flee(true)) Away(); return; }
            if (order.Skill?.Recalls == true) who = Recall(who);
        }
        if (battle != _battle || !IsInsideTree() || await Closes()) return;
        if (_again) { _again = false; _menu.Begin(false); return; }
        await After(who);
        if (battle == _battle && IsInsideTree() && !await Closes()) NextOfMine();
    }


    /// <summary>The action according to the rules, with the numbers that appear and the icons that go away.</summary>
    private async System.Threading.Tasks.Task Resolve(Fighter who, Skill skill, IReadOnlyList<Fighter> targets, BattleMenu.Order order = null, bool panics = false)
    {
        var item = order?.Item;
        if (item is { Lasting: false }) _bag[item]--;
        var battle = _battle;
        bool theirs = _battle.Side(true).Contains(who);
        bool brief = _auto != AutoMode.Off;
        // the normal encounters' theme: one step after the target is confirmed (0x003CC89C), or when the action of one who does not go through the menu starts (0x003D3DB8)
        if (brief || theirs) March(); else Later(1, March);
        if (!brief && !theirs) await Wait(Banners.WeWait / 30.0);
        if (battle != _battle || !IsInsideTree()) return;
        var spot = theirs ? new[] { who } : targets.Where(_battle.Side(true).Contains).ToArray();
        var (paid, struck) = (0, false); // MP go down when the label appears, not at the hit (measured in the original): here they are taken in advance, and whoever does the sums gets them back
        if (!brief) Later(Banners.LabelComes, () =>
        {
            if (!struck && item == null && skill != null) who.Mp -= paid = Math.Min(who.Mp, who.CostOf(skill));
            _banner.Label(_menu.TitleOf(who, skill, order), _menu.SignOf(who, skill, order), who: who, skill: order?.Item == null ? skill?.Id ?? 0 : 0);
            if (spot.Length > 0) (_spot, _dimmed) = (spot, true);
        });
        var staging = StagingOf(who, skill, order, targets.Count > 0 ? !targets[0].Enemy : theirs); // it depends on whom it falls, not on who does it (0x003CF124)
        bool wasted = panics && skill?.Vain == true;
        var line = brief || wasted ? targets.Select(t => new Queued(t, false)).ToArray() : _rules.Line(who, item, skill, targets, _battle, order?.Gun ?? false);
        double strikes = staging.Hit / 30.0, lingers = System.Math.Max(0, (Banners.LabelComes + Banners.LabelStays) / 30.0 - strikes);
        if (brief) (strikes, lingers) = (theirs ? (Banners.BriefTheirs - 0.5) / 30 : 0, 0);
        else
        {
            Sing(staging, 0, line);
            Show(staging, 0, who, targets, line);
        }
        if (!brief && staging.Lights is { } lit) Later(Math.Max(Banners.LabelComes, lit), () => _dimmed = false);
        var answers = skill?.Summons == true && !theirs && !panics ? Answers(who, targets) : null; // counted from the label, not from the hit
        var stood = (skill?.Dies == true ? targets.Append(who).Distinct() : targets).Where(t => t.Standing).ToArray(); // with Recarmdra the one who uses it falls
        var field = _field.Where(e => e.Who.Standing).ToArray(); // also the figures a horde has already lost: in the game they stay in the list
        Traced.Note($"azione {who.Name} {skill?.Name ?? "attacco"} n{skill?.Id ?? 0} di {(who.Enemy ? who.Demon : 0)}");
        if (strikes > 0) await Wait(strikes);
        if (battle != _battle || !IsInsideTree()) return;
        Traced.Note("colpo");
        Reinforce();
        var grinned = _battle.Fighters.Where(f => f.Smirking && f != who).ToArray();
        var here = _party.Where(f => f is { Astray: false }).ToArray();
        if (_wounds > 0) { foreach (var f in _foes) f.Hp = _wounds; _wounds = 0; }
        bool vain = wasted;
        int robbed = 0;
        (who.Mp, struck) = (who.Mp + paid, true);
        var result = vain ? BattleRules.Waste(who, skill, targets) : item != null ? _rules.Use(who, item, skill, targets, _battle) : _rules.Perform(who, skill, targets, _battle, order?.Gun ?? false);
        if (item == null && skill?.Robs > 0 && result.Hits.Any(h => h.Outcome is Outcome.Normal or Outcome.Weak or Outcome.Critical)) // 0x003D43BC
        {
            int gone = robbed = BattleRules.Robbed(Story.Macca, skill.Robs);
            Story.Macca -= gone;
            if (gone == 0) result = result with { Hits = result.Hits.Select(h => h with { Full = true }).ToArray() };
        }
        // Part of what Flynn takes is also felt by the one brought along (0x003CE230).
        if (_guest is { Ward.Shares: > 0 and var share, Standing: true } felt) {
            int part = result.Hits.Where(h => h.On.Hero && h.Hp < 0).Sum(h => -h.Hp * share / 100);
            Hurt(felt, part);
            if (part > 0) Murmur(felt, w => w.Hurt);
        }
        bool horde = field.Any(e => e.Of > 0);
        int[] waits = brief ? new int[field.Length] : staging.Fall(horde).Waits(field.Select(e => e.At.X).ToArray(), horde, _tremor); // all those on the field count, not only those hit
        int WaitOf(Fighter f) => Array.FindIndex(field, e => e.Who == f) is var k && k >= 0 ? waits[k] : 0;
        // how many places and hits each one has ahead of it, and how many steps after the first its own arrives
        var places = brief ? new int[result.Hits.Count] : BattleRules.Places(line, result.Hits, item == null && BattleRules.Scatters(who, skill, order?.Gun ?? false));
        var after = result.Hits.Select((h, i) => brief || h.Back ? 0 : staging.NumberWaits(horde, WaitOf(h.On), places[i])).ToArray();
        int Last(Fighter f, int[] of) => result.Hits.Select((h, i) => h.On == f && !h.Back ? of[i] : 0).DefaultIfEmpty(0).Max();
        int pays = brief ? 0 : Math.Max(0, staging.Pays - staging.Hit);
        Mourn(late: f => result.Paid?.On == f && f == who ? pays + Beats.CrossSoon - Beats.CrossComes : Last(f, after)); // one who sacrifices themselves falls 25 steps after paying (0x003D5548)
        foreach (var hit in result.Hits) Story.Now.Deeds.Add(_party.Contains(hit.On) || Party.Squad.Contains(hit.On) ? Deed.Sustained : Deed.Dealt, -hit.Hp); // 0x00255FE4
        Traced.Note("colpiti " + string.Join(", ", result.Hits.Select(h => $"{h.On.Name} {h.Hp} ({h.On.Hp})")));
        if (brief) LandsBriefly(result, stood); else Lands(staging, result, stood, after);
        _replies = result.Replies;
        if (vain) { Holds(); Notice(BattleNotices.InVain); } else if (robbed == 0 || brief) Notices(who, skill, result, grinned, here); // otherwise, when the macca panel goes away
        who.LastSkill = skill?.Id ?? 0;
        if (brief)
        {
            if (robbed > 0) _banner.Robbed(Story.Macca + robbed, robbed, 0);
            Bury(staging, skill, stood.Where(t => t.Enemy).ToArray(), field, new int[field.Length], true);
        }
        var had = _icons;
        if (!who.Guest && skill?.Escapes != true) SetIcons(_icons.After(result.Outcome, _battle.Dearer), false);
        if (skill?.Icons > 0 && !vain) SetIcons(_icons.Plus(skill.Icons), false);
        var left = _icons;
        Soon(after.DefaultIfEmpty(0).Max(), () => // they leave with the last hit of the row (measured in the original with Maragion on four)
        {
            if (_menu != null) _menu.Icons = left;
            _menu?.Spent(had);
            if (!brief && !who.Guest) Pays(result.Outcome);
        });
        bool last = _icons.Total == 0;
        if (_call == null) _choices.Text = $"{who.Name}: {item?.Name ?? skill?.Name ?? (order?.Gun == true ? "gun" : "attack")} on {string.Join(", ", targets.Select(t => t.Name))}. {Said(result)}";
        var foes = stood.Where(t => t.Enemy).ToArray();
        var fallen = foes.Where(f => !f.Standing && f.Hp <= 0).ToArray();
        if (brief)
        {
            foreach (var f in result.Smirks) _menu.SmirksQuietly(f); // no caption and no sound: seen and heard in the original
            await Steps((theirs ? Banners.BriefTheirEnd : who.Guest ? Banners.BriefGuestEnds : Banners.BriefEnds) + result.Hits.Select(h => Banners.BriefMore(h.Outcome, who.Guest)).DefaultIfEmpty(0).Max());
            await Rests(battle);
            if (battle != _battle || !IsInsideTree()) return;
            Settle(who);
            foreach (var hit in result.Hits.Where(h => h.Sent)) Send(hit.On);
            Bury();
            Traced.Note("finita");
            if (last) _menu.Retires(0);
            return;
        }
        Bury(staging, skill, foes, field, waits.Select((w, i) => w + staging.FallWaits(horde, Last(field[i].Who, places))).ToArray());
        if (fallen.Length > 0) foreach (var veil in staging.Filters.Where(v => !v.Always)) Later(Math.Max(0, veil.Step - staging.Hit), () => Veil(veil));
        if (fallen.Length > 0) Open(staging.Spills, -staging.Hit, who, fallen.Select(f => new Queued(f, false)).ToArray(), OverGlow, 0);
        double told = _menu.Tell(result, staging.Flash is { } flash ? flash with { Step = flash.Step - staging.Hit } : null,
            after, staging.Words - staging.Hit, pays);
        if (robbed > 0)
        {
            int ahead = after.DefaultIfEmpty(0).Min();
            _banner.Robbed(Story.Macca + robbed, robbed, ahead);
            Later(ahead + BattleBanner.PurseTold, () => Notices(who, skill, result, grinned, here));
            told = Math.Max(told, (ahead + BattleBanner.PurseLasts) / 30.0);
        }
        if (last) _menu.Retires(told - Beats.RibbonLeaves / 30.0);
        _banner.Calm();
        if (lingers > 0) await Wait(lingers);
        if (battle != _battle || !IsInsideTree()) return;
        _banner.Unlabel();
        if (answers != null) await answers;
        if (battle != _battle || !IsInsideTree()) return;
        // the camera stays on who falls until they have disappeared, and on who is hit for as long as the number is being read
        double falls = await Rests(battle);
        if (battle != _battle || !IsInsideTree()) return;
        bool owed = Owes(who);
        foreach (var hit in result.Hits.Where(h => h.Sent)) Send(hit.On);
        Bury();
        double rest = Math.Max(0.2, told - lingers - falls) - (Follows() ? WaveHastens / 30.0 : 0);
        if (owed) _rest = rest; else await Wait(rest); // the script speaks in the step in which the numbers disappear (encounter 31 in the original): the breather comes after
        if (skill?.Chatter is 1 or 2 && battle == _battle && IsInsideTree()) await Chatter((HordeWord)skill.Chatter, who);
        Traced.Note("finita");
        _dimmed = false;
    }

    private async System.Threading.Tasks.Task<double> Rests(Battlefield battle)
    {
        double falls = 0;
        for (; falls < 4 && (_doomed.Count > 0 || _falling.Count > 0 || _menu.NumbersLeft > 0); falls += 1 / 30.0)
        {
            await Wait(1 / 30.0);
            if (battle != _battle || !IsInsideTree()) break;
        }
        return falls;
    }

    /// <summary>The notices of an action: who does not fall (0x003C0460), the effect of the skill, who smirks and who has been carried off (0x003CB610).</summary>
    private void Notices(Fighter who, Skill skill, ActionResult result, Fighter[] grinned, Fighter[] here)
    {
        if (_notices == null) return;
        Holds();
        foreach (int wall in result.Hits.Select(h => h.Wall).Where(w => w != 0).Distinct()) Notice(wall);
        if (skill?.Shifts == true && result.Hits.Any(h => h.Pierced)) Notice(BattleNotices.Pierces);
        foreach (var _ in result.Hits.Where(h => h.Slain)) Notice(BattleNotices.Slays);
        _banner.Info(_notices.After(skill, result, result.Hits.FirstOrDefault()?.On.Name ?? who.Name, BattleNotices.AllOf(_party))); // the name is the receiver's (+0x18, 0x00345AF0)
        if (_battle.Side(!who.Enemy).Any())
            foreach (var (notice, whose) in BattleNotices.Grins(result.Smirks.Except(grinned).Except(result.Granted), _party)) Notice(notice, whose);
        foreach (var f in here) if (f.Astray) Notice(BattleNotices.BlownAway, f);
    }

    private void Holds()
    {
        foreach (var f in _battle.Fighters.Where(f => f.Held != 0)) { Notice(f.Held == 2 ? BattleNotices.Revives : BattleNotices.Endures, f); f.Held = 0; }
    }

    private BattleNotices _notices;
    private void Notice(int which, Fighter who = null) => _banner?.Info(_notices?.Of(which, who?.Name ?? ""));

    private static string Said(ActionResult r) => string.Join(", ", r.Hits.Select(h => h.Outcome switch
    {
        Outcome.Missed => "missed", Outcome.Blocked => "blocked", Outcome.Reflected => $"repelled, {-h.Hp} to {h.On.Name}", Outcome.Absorbed => $"drained, {h.Hp} to {h.On.Name}", Outcome.Nothing => "no effect",
        Outcome.Weak => $"{-h.Hp}, weak point", Outcome.Critical => $"{-h.Hp}, critical", _ => h.Hp < 0 ? $"{-h.Hp}" : h.Hp > 0 ? $"+{h.Hp}" : "done",
    })) + string.Concat(r.Smirks.Select(f => $". Smirk di {f.Name}"));

    /// <summary>Two icons lost, or all, can be heard (0x0026C120).</summary>
    private void Pays(Outcome outcome) { if (outcome is Outcome.Missed or Outcome.Blocked or Outcome.Reflected or Outcome.Absorbed) Later(Banners.CostlyWaits, Costly); }

    private void Spend(Outcome outcome)
    {
        var had = _icons;
        SetIcons(_icons.After(outcome, _battle.Dearer));
        _menu?.Spent(had);
        Pays(outcome);
        if (_icons.Total == 0) _menu?.Retires(0);
    }

    /// <summary>A side's turn begins: its icons, and the strip with the name.</summary>
    private void Takes(bool theirs)
    {
        _menu.EnemyTurn = theirs;
        SetIcons(_dealt = BattleRules.IconsOf(theirs ? _battle.Side(true) : _party));
        _menu.Enters(theirs);
    }

    /// <summary>The icons the turn started with: a script can put them back (Xi Wangmu, when the barrier falls).</summary>
    private TurnIcons _dealt;

    private void SetIcons(TurnIcons now, bool seen = true)
    {
        _icons = now;
        (_battle.Icons, _battle.OtherIcons) = (now.Whole, now.Total);
        if (seen && _menu != null) _menu.Icons = now;
    }

    /// <summary>Exact steps: a timer notices it on the following frame.</summary>
    private async System.Threading.Tasks.Task Steps(int steps) { if (steps > 0) await Wait((steps - 0.5) / 30); }
    private async System.Threading.Tasks.Task Wait(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    /// <summary>It is the turn of the next of mine, in the game's order. One who is asleep, bound or panicked may not be able to choose.</summary>
    private bool _chose;
    private void NextOfMine() => Trouble.Watch(NextOfMineNow());
    private async System.Threading.Tasks.Task NextOfMineNow()
    {
        var battle = _battle;
        while (_icons.Total > 0)
        {
            var who = _rounds.Current(_battle.Side(false));
            _menu.Active = Array.IndexOf(_party, who);
            Beside(_menu.Active);
            if (!await Helpless(who))
            {
                if (_auto == AutoMode.Off) { _menu.Begin(!_chose); _chose = true; } else Trouble.Watch(ActAlone(who));
                return;
            }
            if (battle != _battle || !IsInsideTree() || await Closes()) return;
            await After(who);
            if (battle != _battle || !IsInsideTree() || await Closes()) return;
        }
        Beside(-1);
        _chose = false; // on our next turn the strip comes back in from the right
        _rounds.Finish(_battle.Side(false));
        if (_rounds.Guest(_battle) is { } guest)
        {
            _menu.Open(BattleMenu.Page.Quiet);
            if (!_sounds.Speaking) Company(GuestVoices.Acts); // 0x003091D8
            if (_auto == AutoMode.Off)
            {
                _menu.Hushes(guest.Ward == null ? $"st_bu_en{_menu.GuestFace:000}" : null); // the bust has the number of the small face (0x00262288)
                await Wait(GuestWaits / 30.0);
                if (battle != _battle || !IsInsideTree()) return;
            }
            else
            {
                _menu.GuestActs = true;
                await Steps(Banners.BriefGuestWaits);
                if (battle != _battle || !IsInsideTree()) return;
            }
            try { if (!await Helpless(guest)) await TheirAction(guest); }
            finally { _menu.GuestActs = false; }
            if (battle != _battle || !IsInsideTree() || await Closes()) return;
            await After(guest);
            if (battle != _battle || !IsInsideTree() || await Closes()) return;
            if (_icons.Total > 0) { NextOfMine(); return; } // the script has given the turn back to the party
            _rounds.Finish(_battle.Side(false));
        }
        // A lit candle burns away by itself, one turn after the other (0x003CBCB0).
        if (_guest is { Ward: { Burns: > 0 } rule, Standing: true } burning && ++_guestTurns >= Math.Max(1, rule.Every))
        {
            _guestTurns = 0;
            _menu.Hushes();
            Later(BurnTold, () => Murmur(burning, w => w.Burns));
            await Wait(BurnBites / 30.0);
            if (battle != _battle || !IsInsideTree()) return;
            Hurt(burning, rule.Burns);
            _menu.Lights(burning, SickHue);
            _sounds.Play(BurnSound);
            await Wait(BurnsFor / 30.0);
            if (battle != _battle || !IsInsideTree() || await Closes()) return;
        }
        TheirTurn();
    }

    private int _guestTurns;
    /// <summary>The candle: after how many steps it says so and after how many it burns (measured in the original), how long one stays watching (0x003CBD60), the color of the flash and the sound, the same as poison's (0x003D0624).</summary>
    private const int BurnTold = 8, BurnBites = 23, BurnsFor = 30, SickHue = 11, BurnSound = 0x185;
    /// <summary>The partner starts a few steps after one of us: their label appears on the eighteenth (measured in the original).</summary>
    private const int GuestWaits = 5;

    /// <summary>In the "info" strip, what happens to the one to be brought along safe and sound.</summary>
    private void Murmur(Fighter ward, Func<(int Idle, int Hurt, int Burns), int> which)
    {
        string file = Path.Combine(_all, "eventi", "SubQuestGuest.mbm");
        if (ward.Ward == null || _murmurs == null && !GameFiles.Exists(file)) return;
        _murmurs ??= BattleNotices.Company(GameFiles.ReadAllBytes(file));
        if (_murmurs(which(ward.Ward.Says), ward.Name) is { Length: > 0 } said) _banner?.Info(said);
    }
    private Func<int, string, string> _murmurs;

    /// <summary>A hit on the one brought along, and how many HP are left for the next battle.</summary>
    private void Hurt(Fighter ward, int by)
    {
        if (by <= 0) return;
        ward.Hp = Math.Max(0, ward.Hp - by);
        GD.Print($"{ward.Name}: {-by} PV, ne restano {ward.Hp} su {ward.MaxHp}");
    }

    /// <summary>True if their ailment has decided for them: they lost the turn, or in a panic they cast a random skill.</summary>
    private async System.Threading.Tasks.Task<bool> Helpless(Fighter who)
    {
        var chat = (who.Distracted, who.Chatting);
        var will = _rounds.Wakes(who);
        var skill = will == Will.Whim ? _rounds.Whim(who, SkillOf) : null;
        if (BattleNotices.Turn(who, will, skill != null, chat, _party.Any(f => f is { Hero: true, Hp: <= 0 })) is { } said) Notice(said, who);
        if (will == Will.Acts) return false;
        _menu.Open(BattleMenu.Page.Quiet);
        if (skill != null) { await Resolve(who, skill, _rounds.Anyone(who, skill, _battle), panics: true); return true; }
        _choices.Text = $"{who.Name} loses the turn";
        if (!who.Guest) Spend(Outcome.Nothing);
        await Wait(0.8);
        return true;
    }

    /// <summary>Between one action and the next: the queue moves on, poison and contagion do their part, then the counterattacks come.</summary>
    private async System.Threading.Tasks.Task After(Fighter who)
    {
        var (battle, replies) = (_battle, _replies);
        _replies = Array.Empty<Reply>();
        await Compose();
        if (battle != _battle || !IsInsideTree()) return;
        var well = _party.Where(f => f is { Standing: true } && !f.Has((int)Ailment.Sick)).ToArray();
        int lost = _rounds.Done(who, _battle);
        foreach (var f in well) if (f.Has((int)Ailment.Sick)) Notice(BattleNotices.FallsIll, f);
        Holds();
        if (lost != 0)
        {
            _choices.Text = $"Poison takes {lost} HP from {who.Name}";
            await Wait(0.6);
        }
        foreach (var reply in replies)
        {
            if (battle != _battle || !IsInsideTree()) return;
            if (_rules.Answer(reply, who) is not { } result) continue;
            _choices.Text = $"{reply.Who.Name} strikes back at {who.Name}. {Said(result)}";
            Mourn();
            await Wait(_menu.Tell(result));
        }
        Bury();
        _acted = who;
        double rest = _rest;
        _rest = 0;
        await Tell(BattleMoment.AfterAction, who.Enemy ? who.Demon : -1);
        if (rest <= 0 || battle != _battle || !IsInsideTree()) return;
        if (!_staged) { await Wait(rest); return; }
        // once the scene is closed (0x003C7988) the breather starts over; with no icons left the strip comes back only to leave
        if (_icons.Total == 0) _menu.Retires(Beats.SceneRibbon / 30.0);
        await Steps(_icons.Total == 0 ? Beats.SceneTurns : Beats.SceneReturns);
    }

    private double _rest;

    /// <summary>In the last script someone spoke, and the turn strip was away.</summary>
    private bool _staged;

    /// <summary>Who acted last: it is them the script means when it asks about "itself" (0x0027EB98).</summary>
    private Fighter _acted;

    /// <summary>Whether for these four Smirks the recomposure has already happened.</summary>
    private bool _composed;

    /// <summary>
    /// "Everyone has gained their composure!" (0x003CA558): after the action, once the Smirk notice is gone, the effect passes from one portrait to the next five
    /// steps apart, and five steps later each one sees their number.
    /// </summary>
    private async System.Threading.Tasks.Task Compose()
    {
        var was = _party.Select(f => (f?.Hp ?? 0, f?.Mp ?? 0)).ToArray();
        var hits = BattleRules.Compose(_party, ref _composed);
        if (hits.Count == 0) return;
        var battle = _battle;
        // the bars go up one at a time: measured in the original, six steps after the sound and then every five
        var gains = hits.Select((h, i) => (Hp: h.On.Hp - was[i].Item1, Mp: h.On.Mp - was[i].Item2)).ToArray(); // how much the HP really changed, which the displayed number does not tell
        void Gives(int i, int way) { hits[i].On.Hp += way * gains[i].Hp; hits[i].On.Mp += way * gains[i].Mp; }
        for (int i = 0; i < hits.Count; i++) Gives(i, -1);
        while (_banner.Speaks) { await Wait(1 / 30.0); if (battle != _battle || !IsInsideTree()) return; }
        await Wait(ComposureWaits / 30.0);
        if (battle != _battle || !IsInsideTree()) return;
        Notice(BattleNotices.Composed);
        _sounds.Play(Composes);
        for (int i = 0; i < hits.Count; i++)
        {
            var (hit, nth) = (hits[i], i);
            Later(i * 5, () => StartOn("ef_d_niyari", hit.On, false));
            Later(i * 5 + 6, () => Gives(nth, 1));
        }
        await Wait(_menu.Tell(new ActionResult(Outcome.Normal, hits, Array.Empty<Fighter>()), null, hits.Select(h => 5 * Array.IndexOf(_party, h.On) + 5 - Banners.NumberComes).ToArray()));
    }
    /// <summary>The sound of the numbers (0x0027E468): it plays only once.</summary>
    private const int Composes = 0x1C1;
    /// <summary>Measured in the original, from the end of the previous notice.</summary>
    private const int ComposureWaits = 12;

    /// <summary>A story script is speaking.</summary>
    private bool _scripted;

    private Skill SkillOf(int id) => id > 0 && id < _skills.Length ? _skills[id] : null;

    /// <summary>Lets the script speak. False if in the meantime we have moved on to something else.</summary>
    private async System.Threading.Tasks.Task<bool> Tell(BattleMoment when, int? fallen = null)
    {
        _staged = false;
        if (!Told) return true;
        string last = when == BattleMoment.AfterAction && _tale.Cues.AtTheEnd is { } end && _foes.Any(f => f.Demon == end.Demon && f.Spared && f.Hp <= 1) ? _tale.Cues.TakeTheEnd() : null;
        if (last == null && !_tale.Has(when, fallen)) return true;
        var battle = _battle;
        if (when == BattleMoment.AfterAction && !battle.Side(true).Any()) return true;
        var page = _menu?.Now;
        _menu?.Open(BattleMenu.Page.Quiet);
        _scripted = true;
        if (when is not (BattleMoment.OurTurn or BattleMoment.TheirTurn or BattleMoment.AfterAction)) Beside(-1); // the other moments are scenes from the start (0x0027E7F8); these only if the script says so
        if (last != null) await _tale.Play(last);
        if (_tale.Cues.Closed != true) await _tale.Play(when, fallen);
        _menu?.Unmark(false);
        _scripted = false;
        if (battle != _battle || !IsInsideTree()) return false;
        if (_battle.Side(true).Any()) _tale.Cues.Resume(); // once the battle is won it does not come back: seen in the original in encounter 57, with three icons left
        if (!_tale.Cues.Closed) return true;
        // The script has closed it: no rewards, and the story goes on as if it had been won.
        (_over, _ending) = (true, Ending.Won);
        GD.Print($"chiusa dallo script al turno {_battle.Turn}");
        if (_call != null) Leave(); else _choices.Text = Ends("Ended by the script.\nEnter: again with the same party.");
        return false;
    }

    /// <param name="opens">At the opening there is no banner: the battle just starts.</param>
    private void MyTurn(bool opens = false) => Trouble.Watch(MyTurnNow(opens));
    private async System.Threading.Tasks.Task MyTurnNow(bool opens)
    {
        if (_menu == null) return;
        var battle = _battle;
        Traced.Note("turno nostro");
        if (!opens || !_early) Takes(false);
        if (!opens) _sides++;
        if (await Expires()) return;
        _rounds.Begin(_battle.Side(false));
        if (!opens && _auto != AutoMode.Off) { await Steps(Banners.BriefReturns); _banner.Turn(false); await Steps(Banners.BriefBegins); }
        else if (!opens) await Wait(_banner.Turn(false));
        if (battle != _battle || !IsInsideTree()) return;
        if (!await Tell(BattleMoment.OurTurn)) return;
        if (opens && !_early) { await Steps(Beats.OpeningMenu); if (battle != _battle || !IsInsideTree()) return; }
        NextOfMine();
    }

    /// <summary>The enemies act one after the other, in the game's order, as long as they have icons.</summary>
    private void TheirTurn(bool opens = false) => Trouble.Watch(TheirTurnNow(opens));
    private async System.Threading.Tasks.Task TheirTurnNow(bool opens)
    {
        var battle = _battle;
        if (!opens) Takes(true); // at the opening they came in with the caption
        Beside(-1);
        Traced.Note("turno loro");
        if (!opens) _sides++;
        if (await Expires()) return;
        _rounds.Begin(_battle.Side(true));
        if (!opens && _auto != AutoMode.Off) { await Steps(Banners.BriefTurns); _banner.Turn(true); await Steps(Banners.BriefDecides); }
        else if (!opens) await Wait(_banner.Turn(true)); // the enemies do not wait for the banner to leave
        if (battle != _battle || !await Tell(BattleMoment.TheirTurn)) return;
        for (bool first = true; _icons.Total > 0 && _tale?.Cues.TakeRefusal() != true; first = false)
        {
            if (!first) await Wait(Banners.TheyFollow / 30.0);
            if (battle != _battle || !IsInsideTree()) return;
            var self = _rounds.Current(_battle.Side(true));
            if (!await Helpless(self)) await TheirAction(self);
            if (battle != _battle || !IsInsideTree() || await Closes()) return;
            await After(self);
            if (battle != _battle || !IsInsideTree() || await Closes()) return;
        }
        _rounds.Finish(_battle.Side(true));
        _battle.Turn++;
        MyTurn();
    }

    private async System.Threading.Tasks.Task TheirAction(Fighter self)
    {
        Decision d;
        try { d = Decide(self); }
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException) { (_choices.Text, d) = (e.Message, new Decision(ActionKind.DoNothing, 0, Array.Empty<Fighter>())); }
        var skill = d.Kind == ActionKind.Skill ? _skills[d.Value] : null;
        if (d.Targets.Count == 0 || d.Kind is not (ActionKind.Attack or ActionKind.Skill))
        {
            _choices.Text = $"{self.Name} does nothing";
            if (!self.Guest) Spend(Outcome.Nothing); else Murmur(self, w => w.Idle);
            _rules.Acted(self);
            await Wait(0.8);
            return;
        }
        _called = d.Calls;
        await Resolve(self, skill, d.Targets);
        _called = 0;
    }

    /// <summary>Before closing, the script has its say about every fallen enemy and then about the victory.</summary>
    private async System.Threading.Tasks.Task<bool> Closes()
    {
        Bury();
        if (Told)
        {
            var battle = _battle;
            foreach (var foe in _foes.Where(f => !f.Standing && !_mourned.Contains(f)).ToArray())
            {
                _mourned.Add(foe);
                if (!await Tell(BattleMoment.Fallen, foe.Demon)) return true;
                if (!_formations[_group].Lingers && await Falls(foe) && (battle != _battle || !IsInsideTree())) return true;
            }
            if (battle == _battle && Advances()) return true;
            if (!_battle.Side(true).Any() && !await Tell(BattleMoment.Won) || battle != _battle) return true;
        }
        else if (Advances()) return true;
        return Finished();
    }

    private readonly HashSet<Fighter> _mourned = new();

    private bool Finished()
    {
        bool won = !_battle.Side(true).Any();
        if (_guest is { Ward: not null } ward)
        {
            if (ward.Hp <= 0)
            {
                (_over, _ending) = (true, Ending.Bereft);
                GD.Print($"{ward.Name} non ce l'ha fatta, al turno {_battle.Turn}");
                if (_call != null) { Fall(); return true; }
                Ask();
                return true;
            }
        }
        if (!won && _battle.Team(false).Any()) return false;
        (_over, _ending) = (true, won ? Ending.Won : Ending.Lost);
        if (won) Pilot.Won++;
        GD.Print($"{(won ? "vittoria" : "sconfitta")} al turno {_battle.Turn}: {string.Join(", ", _party.Select(p => $"{p.Name} {p.Hp}/{p.MaxHp}"))}");
        var before = Rewards.Standing();
        _booty = null;
        string news = won ? Reward() : "";
        if (!won && _call != null) { Fall(); return true; }
        if (!won) Party.Squad = Array.Empty<Fighter>();
        _news = (won ? "Victory. " : "Defeat. ") + news + (_call != null ? "\nEnter: back to the map." : (won ? "\nEnter: again with the same party. N: new party." : "\nEnter to start again with a new party.")
            + " Pag giù: un altro gruppo.");
        if (won && _result != null && _booty != null) Celebrate(before);
        else if (won && _call != null && _formations[_group].Unpaid) Leave();
        else Ask();
        return true;
    }

    /// <summary>Lost: 65 steps go by from the last hit, 36 of them already counted, then the screen closes in another 41. Measured in the original.</summary>
    private const int DarkensAfter = 29, DarkensFor = 41;
    /// <summary>Lost: we let it be seen how it ended, then the map takes care of it.</summary>
    private void Fall() => Trouble.Watch(FallNow());
    private async System.Threading.Tasks.Task FallNow()
    {
        var battle = _battle;
        await Wait(DarkensAfter / 30.0);
        if (battle != _battle || !IsInsideTree() || !Visible) return;
        Start(Defeat, Vector3.Zero, 1);
        _sounds.Music(0, falls: Burroughs.Events.EventStage.MusicEnds); // 0x001FD528: on the second pass the script does not put another one on
        await Wait(DarkensFor / 30.0);
        if (battle == _battle && IsInsideTree() && Visible) Leave();
    }

    private string _news = "";
    /// <summary>What is written at the end of a battle opened by itself; the developer menu has its own way out.</summary>
    private static string Ends(string told)
    {
#if DEVELOPER
        if (DevMenu.Testing) return told.Split('\n')[0] + "\nA: again.   B: developer menu.";
#endif
        return told;
    }
    private static readonly string[] StatNames = { "Strength", "Dexterity", "Magic", "Agility", "Luck" };

    /// <summary>Who is waiting for a decision, after the victory: first the protagonist with their points, then the demons with no room for a skill.</summary>
    private Fighter Asking => !_over || _celebrates ? null : Party.Squad.FirstOrDefault(f => f.Hero && f.Points > 0) ?? Party.Squad.FirstOrDefault(f => f.Waiting.Count > 0);

    private void Ask()
    {
        string question = Asking switch
        {
            null => "",
            { Hero: true } h => $"\n{h.Name} has {h.Points} points. " + string.Join("  ", StatNames.Select((s, i) => $"{Lit(i + 1)}: {s} {h.Stats[i]}")),
            var d => $"\n{d.Name} wants to learn {SkillOf(d.Waiting[0])?.Name}. Instead of: " + string.Join("  ", d.Skills.Select((s, i) => $"{Lit(i + 1)}: {SkillOf(s)?.Name ?? $"skill {s}"}")) + $"  {Lit(0)}: give up",
        };
#if DEVELOPER
        if (DevMenu.Testing) (question, _told) = ("", Time.GetTicksMsec()); // nobody keeps this party
#endif
        _choices.Text = Ends(_news) + question;
        string Lit(int i) => i == _answer ? $"►{i}" : $"{i}";
    }

    /// <summary>The answer we are on: for those who have no number keys, that is gamepad and fingers. Right and left move it, A confirms it.</summary>
    private int _answer = 1;

    private bool Weigh(InputEvent e)
    {
        if (Asking is not { } who) return false;
        int last = who.Hero ? 5 : who.Skills.Length, first = who.Hero ? 1 : 0;
        int step = Fingers.Way(e, "ui_right") || Fingers.Way(e, "ui_down") ? 1 : Fingers.Way(e, "ui_left") || Fingers.Way(e, "ui_up") ? -1 : 0;
        if (step != 0) { _answer = first + Mathf.PosMod(_answer - first + step, last - first + 1); Ask(); }
        else if (e.IsActionPressed("ui_accept")) Decide(Math.Clamp(_answer, first, last));
        else return false;
        return true;
    }

    private void Decide(int digit)
    {
        if (Asking is not { } who) return;
        if (who.Hero) { if (digit is >= 1 and <= 5) who.Spend(digit - 1); }
        else if (digit <= who.Skills.Length) who.Learn(who.Waiting[0], digit - 1);
        Ask();
    }

    /// <summary>
    /// We leave, running away or through a truce. What is on the tally is taken (0x001F81EC): defeated enemies enter it as soon as they fall (0x003BE9F8), and so does
    /// the experience gained by talking (measured in the original). If there is nothing the results screen is all zeros, with the victory music.
    /// </summary>
    private void Away(bool truce = false)
    {
        (_over, _ending) = (true, Ending.Fled);
        var before = Rewards.Standing();
        GD.Print($"{(truce ? "tregua" : "fuga")} al turno {_battle.Turn}: {string.Join(", ", _party.Select(p => $"{p.Name} {p.Hp}/{p.MaxHp}"))}");
        _booty = null;
        _news = (truce ? "Truce. " : "Escaped. ") + Reward(left: true) + (_call != null ? "\nEnter: back to the map." : "\nEnter: again with the same party. N: new party. PgDn: another group.");
        _choices.Text = _news;
        if (_result != null && _booty != null) Celebrate(before); else Ask();
    }

    /// <summary>Experience, levels and items. The party leaves the battle as it is: HP, MP and poison carry over to the next one.</summary>
    /// <param name="left">It is we who left: the skills that heal once a battle is won do not apply (0x003389D0).</param>
    private string Reward(bool left = false)
    {
        if (_formations[_group].Unpaid)
        {
            if (!left) Camp.Respite(_party.Union(Party.Squad));
            foreach (var f in _party) f.Leave();
            foreach (var fallen in _earlier.Concat(_foes).Where(f => f.Hp <= 0)) Story.Fell(fallen.Demon);
            return "";
        }
        var spoils = Spoils.Of(_earlier.Concat(_foes).Where(f => f.Hp <= 0).Select(f => _sheets[f.Demon]), _battle.Random, _waves == 0 ? int.MaxValue : _earlier.Take(_first).Count(f => f.Hp <= 0)) with { Talk = _pot, TalkLevel = _wits };
        spoils = spoils.Returning(_earlier.Concat(_foes).Where(f => f.Hp <= 0));
        Story.Macca = Math.Min(MostMacca, Story.Macca + spoils.Macca);
        if (!left) Camp.Respite(_party.Union(Party.Squad));
        var gains = _growth?.Reward(spoils, _party, Party.Squad.Except(_party).ToArray(), _battle.Random, Story.Now.TakeGifts()) ?? Array.Empty<Gain>();
        if (_growth == null) foreach (var f in _party) f.Leave();
        _booty = (spoils, gains);
        foreach (var fallen in _earlier.Concat(_foes).Where(f => f.Hp <= 0)) Story.Fell(fallen.Demon);
        var lines = gains.Select(g => $"{g.Who.Name} +{g.Experience}" + (g.Levels > 0 ? $", level {g.Who.Level}" : "") + string.Concat(g.Learned.Select(s => $", learns {SkillOf(s)?.Name ?? $"skill {s}"}"))).ToList();
        _fresh = spoils.Items.Keys.Where(Story.Now.Fresh).ToHashSet();
        foreach (var (id, many) in spoils.Items)
            if (_items.TryGetValue(id, out var item))
            {
                _bag[item] = Math.Min(item.Most, _bag.GetValueOrDefault(item) + many);
                lines.Add($"{item.Name} x{many}");
            }
            else { Story.Give(id, many); lines.Add($"{NameOf(id)} x{many}"); } // relics and things to be delivered: they are not used here
        string news = string.Join("; ", lines);
        GD.Print($"dopo: {news} | {string.Join(", ", Party.Squad.Select(p => $"{p.Name} liv {p.Level} {p.Hp}/{p.MaxHp} {p.Mp}/{p.MaxMp} stati {p.Ailments:X} esp {p.Experience}"))}");
        return news;
    }

    private IReadOnlyDictionary<int, Thing> _things = new Dictionary<int, Thing>();
    private string NameOf(int item) => _things.TryGetValue(item, out var thing) ? thing.Name : $"{item}";

    private void LoadTables(string folder)
    {
        var index = TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(folder, "NKMSortIndex.tbb")));
        (_names, _races) = (GameTables.Names(index), GameTables.Races(index));
        var demons = TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(folder, "NKMBaseTable.tbb")));
        _demons = demons.Tables[0];
        _pictures = GameTables.Pictures(demons);
        _hordes = Horde.Files(demons);
        _scripts = GameTables.Scripts(demons);
        _sheets = GameTables.Enemies(demons);
        _talkers = ParleySheet.ReadAll(demons);
        Hearken(folder);
        string numbers = Path.Combine(folder, "numeri.txt");
        if (GameFiles.Exists(numbers)) using (var file = new StreamReader(GameFiles.At(numbers))) _numbers = BattleNumbers.Load(file);
        var skills = TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(folder, "SkillData.tbb")));
        (_skills, _passives) = (GameTables.Skills(skills), Passive.ReadAll(skills));
        var encounters = TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(folder, "EncountData.tbb")));
        _areas = EncounterArea.ReadAll(encounters).OrderBy(a => a.Map == Naraku ? 0 : 1).ToArray();
        // It is asked for every demon of every group: listing the folder costs as much as a single query.
        var drawn = Directory.Exists(_enemyFolder) ? GameFiles.List(_enemyFolder).Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase) : new HashSet<string>();
        bool Seen(int d) => d < _names.Length && (drawn.Contains(Path.GetFileName(ArtOf(d))) || HordeOf(d) != null); // for a horde it is the figures that count: 703–722 have no drawing of their own
        var groups = encounters.Tables[2];
        for (int i = 0; i < groups.RowCount; i++)
        {
            var one = Formation.Read(i, groups.Row(i));
            if (one.Demons.Length > 0 && one.Demons.All(Seen)) _formations.Add(one);
        }
        TbcrFile Extra(string name) => GameFiles.Exists(Path.Combine(folder, name)) ? TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(folder, name))) : null;
        if (Extra("EventEncountData.tbb") is { } events)
            for (int i = 0; i < events.Tables[0].RowCount; i++)
            {
                var one = Formation.ReadEvent(i, events.Tables[0].Row(i));
                if (one.Demons.Length > 0 && one.Demons.All(Seen)) _formations.Add(one);
            }
        if (Extra("ItemTable.tbb") is { } things) (_items, _gear, _things) = (Item.ReadAll(things), Gear.ReadAll(things), Thing.ReadAll(things));
        _guests = Extra("GuestParamData.tbb");
        _drills = Extra("Systematic.tbb");
        if (Extra("PlayerGrow.tbb") is { } grow) _growth = Growth.Read(grow);
        string air = Path.Combine(folder, "BTLSTAGEFOG.TBL");
        if (GameFiles.Exists(air)) _looks = StageLook.ReadAll(GameFiles.ReadAllBytes(air));
        if (Extra("MapAccessory.tbb") is { } skies) _skies = StageSky.ReadAll(skies);
        if (_formations.Count == 0) throw new InvalidDataException("no complete enemy group.");
    }

    private string ArtOf(int demon) => Path.Combine(_enemyFolder, $"en{_pictures[demon]:000}.bin");

    private void ShowView(int index)
    {
        _view = Mathf.PosMod(index, BattleCamera.Presets.Length);
        Look();
    }

    private void ShowBackdrop(int index)
    {
        if (_backdrops.Count == 0) return;
        _place = Mathf.PosMod(index, _backdrops.Count);
        _backdrop?.QueueFree();
        _backdrop = GlbScene.Load(_backdrops[_place], out _);
        if (_backdrop != null) Dress(Path.GetFileNameWithoutExtension(_backdrops[_place]));
        Describe();
    }

    /// <summary>The sky, the lights, the fog and the glow of the place.</summary>
    private void Dress(string name)
    {
        AddChild(_backdrop);
        // --senza=figure,nebbia,bagliore,aloni,cieli,sun_ambient,sun_diffuse,fill_diffuse: to compare one piece at a time with the photos of the game
        string[] without = (Viewer.Argument("senza") ?? "").Split(',');
        var look = _looks.FirstOrDefault(l => l.Backdrop == name);
        var parts = new List<Node3D> { _backdrop };
        foreach (var (sky, at) in _skies.FirstOrDefault(s => s.Backdrop == name)?.Models ?? Array.Empty<(string, System.Numerics.Vector3)>())
        {
            string file = _backdrops.FirstOrDefault(b => Path.GetFileNameWithoutExtension(b) == sky);
            if (file == null || without.Contains("cieli") || GlbScene.Copy(file, out _) is not { } model) continue;
            model.Position = new Vector3(at.X, at.Y, at.Z);
            _backdrop.AddChild(model);
            GlbScene.Shine(_backdrop, model);
            parts.Add(model);
        }
        foreach (var part in parts)
        {
            GlbScene.Set(part, "fog_strength", without.Contains("nebbia") ? 0 : look?.FogStrength ?? 0);
            if (look != null) GlbScene.Set(part, "fog_color", new Vector3(look.FogColor.X, look.FogColor.Y, look.FogColor.Z));
        }
        GlbScene.Set(_backdrop, "fog_strength", 0, AfterTheFoes.Clear(name));
        GlbScene.Set(_backdrop, "ambient", Vector3.One, _litByFoes = AfterTheFoes.Lit(name));
        _tinted = SceneTint.Still;
        GlbScene.ShowBacks(_backdrop, AfterTheFoes.OneSided(name));
        foreach (string light in without.Where(w => w is "sun_ambient" or "sun_diffuse" or "fill_diffuse"))
            foreach (var part in parts) GlbScene.Set(part, light, Vector3.Zero);
        _glow.Show(without.Contains("bagliore") ? null : look);
        foreach (var part in parts) GlbScene.Hide(part, without);
        _dim = look?.Figures ?? 1;
    }

    private void ShowGroup(int index)
    {
        _follower = null;
        _group = Mathf.PosMod(index, _formations.Count);
        _chose = _composed = false;
        foreach (var e in _field) e.Sprite.QueueFree();
        _field.Clear();
        ForgetEffects();
        _dimmed = false;
        _banner?.Clear();
        _menu?.Unturned();
        if (_call != null && !_carries) _menu?.Seats(false);
        string scene = _formations[_group].Backdrop ?? _call?.Backdrop ?? AreaOf(_formations[_group])?.BackdropName;
        int home = scene != null ? _backdrops.FindIndex(b => b.EndsWith(scene + ".glb")) : -1;
        if (Viewer.Argument("fondale") is { } asked) home = _backdrops.FindIndex(b => Path.GetFileNameWithoutExtension(b) == asked);
        if (home >= 0 && (home != _place || _backdrop == null)) ShowBackdrop(home);
        int[] demons = _formations[_group].Demons;
        var places = PlacesOf(_formations[_group]);
        if (int.TryParse(Viewer.Argument("smarrito"), out int missed) && _fought == 0 && _call == null) // to try it: the first demon has been missing for many battles
        {
            (Party.Squad, _over) = (Recruit(), true);
            var lost = Party.Squad.First(f => !f.Hero);
            (lost.Ailments, lost.Missed, _fought) = (1 << (int)Ailment.Lost, missed, 1);
        }
        uint luck = uint.TryParse(Viewer.Argument("seme"), out uint sown) ? sown + 7919 * (uint)_fought : (uint)Time.GetTicksMsec();
        _strayed = _carries || !CanTalk ? null : Straying.Next(Party.Squad.Where(f => !f.Hero && !f.Guest), !_formations[_group].Event, new GameRandom(luck));
        if (_strayed != null) (demons, places) = (new[] { _strayed.Demon }, new float?[1]);
        ShowView(_view);
        Gather(demons);
        var fighters = _battle.Side(true).ToArray();
        // next to a horde the companions go further forward, if it stands in everyone's row (0x003C0D50)
        int row = demons.Any(d => _hordes[d] is { } h && (h.StartsWith("01") || h.StartsWith("03"))) ? 1 : 0;
        var alone = Enumerable.Range(0, demons.Length).Where(i => HordeOf(demons[i]) == null).ToArray();
        var shapes = alone.ToDictionary(i => i, i => EnemySprite.Load(ArtOf(demons[i])));
        var posts = Arrangement.Abreast(alone.Select(i => ((int)shapes[i].Frame.Size.X, BattleCamera.UnitsPerPixel(row == 1 ? 15 : 0))).ToArray(), row);
        for (int i = 0; i < demons.Length; i++)
        {
            if (HordeOf(demons[i]) is { } horde)
            {
                int[] leaving = Horde.Leaving(horde);
                for (int k = 0; k < horde.Length; k++)
                {
                    var one = EnemySprite.Load(Path.Combine(_enemyFolder, $"en{horde[k].Art:000}.bin"));
                    _stage.AddChild(one);
                    _field.Add(new Stander(one, new Vector3(horde[k].At.X, horde[k].At.Y, horde[k].At.Z), fighters[i], horde.Length, Array.IndexOf(leaving, k), horde[k]));
                }
                continue;
            }
            _stage.AddChild(shapes[i]);
            var post = posts[Array.IndexOf(alone, i)];
            _field.Add(new Stander(shapes[i], new Vector3(places[i] ?? post.X, post.Y, post.Z), fighters[i]));
            GD.Print($"posto {i}: {fighters[i].Name} {_field[^1].At.X:0.000}");
        }
        Describe();
        Listen(_strayed == null ? _formations[_group].Script : "");
        if (_menu == null) return;
        var first = _formations[_group].First;
        if (first == Opening.Drawn && _call != null) first = _call.First;
        first = Viewer.Argument("comincia") switch { "noi" => Opening.Party, "nemici" => Opening.Enemies, "spada" => Opening.Ambush, _ => first };
        _menu.Active = 0;
        _beside = -1;
        _menu.Open(BattleMenu.Page.Quiet);
        if (_strayed != null) Trouble.Watch(Welcome());
        else if ((_call != null || _tours) && !_carries && Told && Tale().Has(BattleMoment.Prelude)) _prelude = first;
        else
        {
            if (_carries && _call != null) Relieve();
            Open(first);
        }
    }

    /// <summary>Once the opening scene is over the game loads the enemies: this many steps in the original.</summary>
    private const int FoesLoad = 6;
    /// <summary>Who will go first, once the opening scene is over; nothing if there is none.</summary>
    private Opening? _prelude;

    /// <summary>Some story encounters open with a scene, before anyone arrives: once the map has faded they talk in front of the empty backdrop (moment 9, 0x00334C58).</summary>
    private async System.Threading.Tasks.Task Preface(Opening first)
    {
        var battle = _battle;
        _sounds.Pause();
        foreach (var one in _field) _arrivals[Comer(one)] = float.MinValue;
        await Wait(ReadyAt / 30.0);
        if (battle != _battle || !IsInsideTree() || !await Tell(BattleMoment.Prelude)) return;
        await Wait(FoesLoad / 30.0);
        if (battle != _battle || !IsInsideTree()) return;
        Overture(true);
        Open(first, true);
    }

    /// <summary>Prepares the battle script, and tells it where to look.</summary>
    private void Listen(string script)
    {
        _tale?.Cues.Forget();
        _mourned.Clear();
        if (BattleTale.Known(_all, script)) Tale().Open(script);
    }

    private BattleTale Tale()
    {
        if (_tale == null)
        {
            AddChild(_tale = new BattleTale(_all) { PictureOf = d => _pictures[d] });
            _tale.Behind(_layers[2]);
            _tale.Cues.Turn = () => _battle.Turn;
            _tale.Cues.Standing = () => _field.FirstOrDefault(e => e.Of > 0) is { } all ? Horde.Left(all.Of, all.Who.Hp, all.Who.MaxHp) * 100 / all.Of : 100;
            _tale.Cues.Joins = () => Invite();
            _tale.Cues.Unmarks = () => _menu.Unmark();
            _tale.Cues.Icons = () => _icons.Total;
            _tale.Cues.SeatOf = id => _battle.Fighters.FindIndex(f => f.Enemy && f.Standing && f.Demon == id);
            _tale.Cues.Asks = (command, argument) => (_acted ?? _battle.Fighters.FirstOrDefault(f => f.Enemy)) is { } self ? new EnemyMind(_battle, self, SkillOf).Answer(command, argument) : null;
            _tale.Cues.Arena = new Arena(this);
            _tale.Cues.Deathbed = new Deathbed(this);
            _tale.Cues.Grants = by => SetIcons(new TurnIcons(Math.Min(_icons.Whole, Math.Max(0, _icons.Total + by)), Math.Max(0, _icons.Total + by)));
            _tale.Cues.Wards = up => _rules.Warded = up;
            _tale.Cues.Renews = () => { SetIcons(_dealt); _rounds.Line(_battle.Side(_menu.EnemyTurn)); };
            _tale.Cues.Enters = Enter;
            _tale.Cues.Fronts = () => { Beside(-1); if (_owed != null) Settle(); _owed = null; };
            _tale.Cues.Bursts = name => Start(name, InView + Drift, OnFoes, InScene, true); // in front of the camera, place 6 (0x002CFC10, 0x003DDA68)
            _tale.Cues.Health = id => _battle.Side(true).FirstOrDefault(f => f.Demon == id) is { } f ? (f.Hp, f.MaxHp) : null;
        }
        return _tale;
    }

    /// <summary>The cry of whoever goes first: one step before the sound of the enemies already on the field, three before the map dissolves (measured in the original).</summary>
    private const int SpeaksAfter = TuneAfter + OpensAfter - 1;

    /// <summary>Our icons come in before the turn, with the enemies that are arriving.</summary>
    private bool _early;

    private void Open(Opening first, bool staged = false) => Trouble.Watch(OpenNow(first, _carries, staged));
    private async System.Threading.Tasks.Task OpenNow(Opening first, bool wave, bool staged)
    {
        Trouble.Provoke("battaglia");
        var battle = _battle;
        bool theirs = _rules.EnemiesBegin(_battle, first, wave);
        bool announced = wave && !_formations[_group].Hushed;
        Tale().Cues.Herald = theirs ? 0 : _formations[_group].Herald;
        // If they go first, the first one up makes itself heard just before the map dissolves (0x0023F65C; two frames before in the original).
        if (theirs && !_formations[_group].Mute && _rounds.Order(_battle.Side(true)).FirstOrDefault() is { } eager) Later(_call != null && !staged ? SpeaksAfter : 0, () => Tale().Cry(eager.Demon, DemonVoices.Glad));
        // If we go first the panels come in with the enemies, before anyone speaks; if they go first, only with the alarm. If there is nothing to say the icons follow the panels by two steps, and the menu
        // by twenty-four: one or five enemies, already on the field or not, it is the same (measured in the original, encounter 2 with 1, 2, 3 and 5 enemies).
        _early = _call != null && !wave && !theirs && !Tale().Has(BattleMoment.Start) && !_field.Any(e => e.Of > 0 && Speaks(e.Who.Demon)); // a silent horde does like the others (original, 681 and 703)
        if (_call != null && !wave && !theirs) Later(staged ? 0 : SeatsCome, () => { if (battle == _battle) _menu.Seats(true); });
        int comes = wave && _call != null ? WaveLoads + ComesAfter - OpensAfter : wave || staged ? ComesAfter - OpensAfter : TuneAfter + ComesAfter;
        if (announced) Notice(BattleNotices.Reinforced); // at once, before the hole opens (0x001B638C; measured in the original)
        if (_early) Later(SeatsCome + 2, () => { if (battle == _battle) Takes(false); });
        // The map is still fading, then they arrive. A starting scene does not wait for them: it starts with the panels (measured in the original, encounters 5, 13 and 20).
        if (_call != null) await Wait((!wave && !theirs && Tale().Has(BattleMoment.Start) ? (staged ? 0 : SeatsCome) : !wave && Posed && (theirs || staged) ? (staged ? 0 : ReadyAt + 4) : _early && !staged ? SeatsCome + AsksAfter : comes + Queue() + ReadyAfter) / 30.0);
        if (battle != _battle || !IsInsideTree()) return;
        if (!theirs) await Chatter(first == Opening.Ambush ? HordeWord.Struck : HordeWord.Arrives); // if they go first it does not speak (0x001B5A28)
        if (battle != _battle || !IsInsideTree() || !await Tell(BattleMoment.Start)) return;
        if (_rules.Ambush(_battle) is { Hits.Count: > 0 } wounds)
        {
            Notice(BattleNotices.FirstHit);
            await Wait(_menu.Tell(wounds));
            if (battle != _battle || !IsInsideTree()) return;
        }
        if (theirs)
        {
            if (_call != null && !wave) _menu.Seats(true);
            Takes(true);
            _banner.Alarm();
            if (_beaten != null) _banner.Label(_beaten, lasts: Banners.BeatenStays);
            Later(Banners.TuneWarns, March); // their first hit brings the theme, and brings it before its label (0x003D3DB8)
            await Wait((Banners.Warns - 2) / 30.0); // two steps go by before the hit is seen: sixteen in all, as in the original
            if (battle != _battle || !IsInsideTree()) return;
            TheirTurn(true);
        }
        else MyTurn(true);
    }

    /// <summary>Which side one is on: Flynn from how far he leans, all the others from the demon's sheet (+5; 0x0023EE94, 0x00337500, 0x00338180).</summary>
    private int SideOf(Fighter f) => f.Hero ? BattleRules.SideOf(Story.Leaning) : f.Demon > 0 && f.Demon < _demons.RowCount ? BattleRules.SideFrom(_demons.Row(f.Demon)[5]) : 0;

    /// <summary>Puts on the field the group's enemies and the party: the one from the previous battle, or a new one.</summary>
    private void Gather(int[] demons)
    {
        _battle = new Battlefield(uint.TryParse(Viewer.Argument("seme"), out uint seed) ? seed + (uint)_fought++ : (uint)Time.GetTicksMsec());
        _rules = new BattleRules(_battle.Random, _numbers, int.TryParse(Viewer.Argument("difficolta"), out int level) ? level : Story.Difficulty) { Steady = _formations[_group].Steady, Tilt = _formations[_group].Tilt, Rooted = _formations[_group].Ranked, Side = SideOf };
        _rounds = new Rounds(_battle.Random) { Ranked = _formations[_group].Ranked };
        Story.Now.TakeGifts(); // nothing is left of a lost or abandoned battle
#if DEVELOPER
        if (!DevMenu.Brings)
#endif
        if (_call == null && !_over) Party.Squad = Array.Empty<Fighter>(); // left halfway: start over
        _over = false;
        if (!_carries) { _earlier.Clear(); (_waves, _wits) = (0, 0); _menu?.Anew(); }
        _sides = 0;
        _foes.Clear();
        _foes.AddRange(demons.Select(d => Fighter.From(_sheets[d], _names[d].Name).Knowing(_passives)));
        _battle.Join(_foes);
        (_pot, _again, _flight, _quits) = (0, false, null, false);
        _parley?.Forget();
        if (Party.Squad.Length == 0)
        {
            (Party.Squad, _fought) = (Recruit(), 1);
            // to test Swap: who is in the stock, with --riserva=78,245
            Party.Squad = Party.Squad.Concat((Viewer.Argument("riserva") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(d => Party.Follower(int.Parse(d)))).ToArray();
            foreach (var app in (Viewer.Argument("app") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)) Story.Now.Apps.Add(int.Parse(app));
        }
        _auto = AutoMode.Off;
        if (_menu != null) _menu.Auto = _auto;
        _party = Party.Into(_carries, _party);
        var hero = _party.First(f => f.Hero);
        _battle.Join(_party);
        if (_call == null && !_carries && Viewer.Argument("caduto") != null) hero.Hp = 0;
        if (int.TryParse(Viewer.Argument("stati"), out int ails)) foreach (var f in _battle.Fighters) f.Ailments |= ails; // for the photos
        if (_carries && _guest is { Hp: > 0 }) _battle.Join(new[] { _guest });
        else { _guest = null; Invite(int.TryParse(Viewer.Argument("ospite"), out int asked) ? asked : null); }
        if (_menu != null) (_menu.Party, _menu.AllEnemies, _menu.Guest, _menu.Bag) = (_party, _battle.Side(true).ToArray(), _guest, _bag);
        _choices.Text = "";
    }

    /// <summary>A random companion among those who follow Flynn: someone always comes (0x003C88E4).</summary>
    private void Invite(int? asked = null)
    {
        if (Viewer.Argument("scorta") != null) // the standalone battle, for testing: the rules of the one brought along are read by the field
        {
            Story.Skip();
            string rules = Path.Combine(_all, "eventi", "SubQuestData.tbb");
            if (Story.Now.Escorts.Count == 0 && GameFiles.Exists(rules)) Story.Now.Escorts = Escort.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(rules)));
        }
        if (_guest == null && asked == null && Story.Now.Ward() is { } ward)
        {
            (_guest, _guestTurns) = (ward, 0);
            _guestScript = _scripts[ward.Demon] ?? "TMP";
            _battle.Join(new[] { ward });
            if (_menu != null) (_menu.Guest, _menu.GuestFace) = (ward, 0);
            _party.First(f => f.Hero).Sheltered = ward.Ward.Shields;
            return;
        }
        if (_guest != null || _guests == null || (asked ?? (Story.Beside.Count > 0 ? Story.Beside.OrderBy(b => b).ElementAt(_battle.Random.UpTo(Story.Beside.Count - 1)) : 0)) is not (> 0 and var who)) return;
        if (GuestSheet.Find(_guests, who, _party.First(f => f.Hero).Level) is not { } sheet) return;
        _guest = Fighter.From(sheet, who switch { 3 => "Jonathan", 4 => "Walter", 5 => "Isabeau", GuestSheet.Merkabah => "Merkabah", GuestSheet.Lucifer => "Lucifer", _ => "Ospite" });
        (_guestScript, _guestNumber) = (sheet.Script, who);
        _battle.Join(new[] { _guest });
        if (_menu != null) (_menu.Guest, _menu.GuestFace) = (_guest, sheet.Face);
    }

    private bool _carries;
    private readonly List<Fighter> _earlier = new();
    /// <summary>The waves already arrived after the first, how many there were in the first, how many times the hand has passed in this one, and the highest level among those talked to.</summary>
    private int _waves, _first, _sides, _wits;
    /// <summary>They all left through talking: nobody else arrives (manager +0x44A0, 0x00400000).</summary>
    private bool _quits;
    /// <summary>--rinforzi=100: the probability, to test them.</summary>
    private readonly int? _relief = int.TryParse(Viewer.Argument("rinforzi"), out int relief) ? relief : null;

    /// <summary>Which group comes after this one, 0 if none: it is drawn only once, as soon as the last one falls.</summary>
    private int? _follower;
    /// <summary>Once this group is beaten another arrives. Its notice does not wait for the turn strip to be gone: five steps before any other ending (measured in the original, encounters 2 and 3).</summary>
    private bool Follows()
    {
        if (_battle.Side(true).Any() || !_battle.Team(false).Any()) return false;
        return (_follower ??= Follower(_formations[_group])) != 0;
    }
    private const int WaveHastens = 5;

    private int Follower(Formation beat)
    {
        int next = beat.Next;
        if (next == 0 && !beat.Event && !_quits && _waves < Reinforcements.Most && (_call?.Area ?? AreaOf(beat)) is { } area && Reinforcements.Come(_relief ?? beat.Relief, _sides, _waves, _battle.Random))
            next = Reinforcements.Draw(area, g => _formations.FirstOrDefault(f => !f.Event && f.Id == g)?.Demons.Any(d => _hordes[d] != null) == true, _battle.Random);
        return next;
    }

    /// <summary>Once an encounter with another behind it is won, the new enemies come in and it goes on: same party, same conditions.</summary>
    private bool Advances()
    {
        if (!Follows()) return false;
        var beat = _formations[_group];
        int next = _follower.Value;
        _follower = null;
        int at = _formations.FindIndex(f => f.Event == beat.Event && f.Id == next);
        if (at < 0) { GD.PrintErr($"incontro {next}: manca qualche disegno"); return false; }
        GD.Print($"dopo {(beat.Event ? "l'incontro" : "il gruppo")} {beat.Id} arriva il {next}");
        if (_waves++ == 0) _first = _foes.Count;
        var beaten = _foes.ToArray();
        int pot = _pot;
        _carries = _over = true;
        ShowGroup(at);
        _carries = false;
        _earlier.AddRange(beaten);
        _pot = pot;
        return true;
    }

    /// <summary>A test party: the protagonist and three Naraku demons. Its skills, stats and bag are made up.</summary>
    private Fighter[] Recruit()
    {
        if (!Story.Underway && Story.Macca == 0) Story.Macca = 500; // to try negotiations
        if (_lift == null && Story.Underway || Viewer.Argument("solo-flynn") != null) { _bag.Clear(); Party.Gather(); return Party.Squad; }
        const int level = 3;
        var (hp, mp) = _growth?.Hero(level) ?? (66, 40);
        var hero = new Fighter { Name = "Flynn", Hero = true, Doomed = 100, Level = level, Hp = hp, MaxHp = hp, Mp = mp, MaxMp = mp, Skills = new[] { 1, 19, 81 },
            Stats = new[] { 9, 9, 9, 9, 9 }, Strike = new Strike(0, 1, 1, 100, 100, 60) };
        // gradi=10:2,81:9 : the skills he has, and at what level
        if (Viewer.Argument("gradi") is { } said) hero.Hear(said.Split(',').Select(p => p.Split(':')).Select(p => (int.Parse(p[0]), int.Parse(p[1]))).ToArray());
        Clothe(hero);
        var all = new[] { hero }.Concat(new[] { 474, 249, 109 }.Take(int.TryParse(Viewer.Argument("demoni"), out int beside) ? beside : 3).Where(d => d < _names.Length).Select(d =>
        {
            var row = _demons.Row(d);
            return Fighter.From(Demon.Read(d, row), _names[d].Name).Knowing(_passives);
        })).ToArray();
        if (_growth != null && (_lift ?? (int.TryParse(Viewer.Argument("livello"), out int asks) ? asks : null)) is { } start) foreach (var f in all) f.Rise(start, _growth, _battle.Random);
        // sanno=124,125 : extra skills for the three demons, with the MP to use them
        if (Viewer.Argument("sanno") is { } known) foreach (var f in all.Skip(1)) { f.Skills = f.Skills.Concat(known.Split(',').Select(int.Parse)).ToArray(); f.Mp = f.MaxMp = 999; }
        _bag.Clear();
        foreach (var (id, many) in Viewer.Argument("borsa") is { } asked ? asked.Split(',').Select(p => p.Split('x')).Select(p => (int.Parse(p[0]), int.Parse(p[1]))).ToArray() : new[] { (1, 5), (2, 3), (5, 3), (13, 2), (18, 2) }) if (_items.TryGetValue(id, out var item)) _bag[item] = many;
        return all;
    }

    // the clothes are real, those the story starts with
    private void Clothe(Fighter hero)
    {
        var worn = (Viewer.Argument("vesti") ?? "61,420,540,660,661").Split(',').Select(v => int.TryParse(v, out int id) ? _gear.GetValueOrDefault(id) : null).Where(x => x != null).ToArray();
        if (worn.Length > 0) hero.Dress(worn, _passives);
    }

    /// <summary>What an enemy wants to do: its script says it.</summary>
    private Decision Decide(Fighter self)
    {
        string file = Path.Combine(_mindFolder, (self.Guest ? _guestScript : _scripts[self.Demon]).ToUpperInvariant() + ".bf");
        if (!GameFiles.Exists(file)) file = Path.Combine(_mindFolder, "TMP.bf");
        return new EnemyMind(_battle, self, SkillOf).Decide(Flw0File.Parse(GameFiles.ReadAllBytes(file)));
    }

    /// <summary>The first area where the group is met, starting from Naraku.</summary>
    private EncounterArea AreaOf(Formation group) => _areas.FirstOrDefault(a => !group.Event && a.Groups.Any(g => g.Group == group.Id));

    private readonly Dictionary<int, Vector3?> _middles = new();
    private Vector3? MiddleOf(int demon) => _middles.GetValueOrDefault(demon);

    /// <summary>The Horde makes itself heard: on arriving, when hit by surprise, or when it argues and quarrels instead of acting (0x001B5A04, 0x00346748).</summary>
    private async System.Threading.Tasks.Task Chatter(HordeWord word, Fighter who = null)
    {
        who ??= _field.Where(e => e.Of > 0 && e.Who.Standing).Select(e => e.Who).FirstOrDefault();
        string script = Path.Combine(_placeFolder, "..", "schiere", "LegionScr"), table = Path.Combine(_placeFolder, "..", "schiere", "LegionMsgTable.tbb");
        if (who == null || !_field.Any(e => e.Who == who && e.Of > 0) || !GameFiles.Exists(script + ".bf") || !GameFiles.Exists(table)) return;
        Tale().Cues.Horde = who.Demon;
        if (!Speaks(who.Demon, word)) return;
        _sounds?.Play(HordeTalk.Murmur);
        await Tale().Tell(script, HordeTalk.Procedures[(int)word], lines: Path.Combine(_placeFolder, "..", "schiere", "LegionMsg"));
        Tale().Hush();
    }

    /// <summary>Whether that horde has something to say.</summary>
    private bool Speaks(int demon, HordeWord word = HordeWord.Arrives)
    {
        string table = Path.Combine(_placeFolder, "..", "schiere", "LegionMsgTable.tbb");
        if (!GameFiles.Exists(table)) return false;
        return (Tale().Cues.Words ??= new HordeTalk(TbcrFile.Parse(GameFiles.ReadAllBytes(table)))).Line(demon, (int)word) > 0;
    }

    /// <summary>The figures of an enemy that is a horde, or null if it is a single one or a piece of it is missing.</summary>
    private HordeFigure[] HordeOf(int demon)
    {
        if (_hordes[demon] is not { } name) return null;
        string file = Path.Combine(_placeFolder, "..", "schiere", name);
        if (!GameFiles.Exists(file)) return null;
        float depth = name.StartsWith("00") ? 15 : name.StartsWith("02") ? -20 : 0; // 0x003344D4
        byte[] bytes = GameFiles.ReadAllBytes(file);
        var all = Horde.Parse(bytes, depth);
        _middles[demon] = Horde.Middle(bytes, depth) is { } m ? new Vector3(m.X, m.Y, m.Z + Closer) : null;
        return all.All(f => GameFiles.Exists(Path.Combine(_enemyFolder, $"en{f.Art:000}.bin"))) ? Horde.Lined(all) : null;
    }

    /// <summary>The positions written in the group's file, one per enemy: one that the file does not name, or names with another drawing, keeps the default one (0x0033A250).</summary>
    private float?[] PlacesOf(Formation group)
    {
        _opening = _shift = Vector3.Zero;
        _since = 0;
        string file = Path.Combine(_placeFolder, group.PlacesFile);
        var none = new float?[group.Demons.Length];
        if (!GameFiles.Exists(file)) return none;
        var one = Arrangement.Parse(GameFiles.ReadAllBytes(file));
        var places = one.Places;
        _opening = new Vector3(one.OpeningShift.X, one.OpeningShift.Y, one.OpeningShift.Z);
        if ((Viewer.Argument("senza") ?? "").Contains("spinta")) _opening = Vector3.Zero; // for the photos next to the save states, where the boss is written by hand
        _slides = one.Slides / 30.0;
        _shift = (Viewer.Argument("senza") ?? "").Contains("spinta") ? Vector3.Zero : new Vector3(one.CameraShift.X, one.CameraShift.Y, one.CameraShift.Z);
        // of the position the game takes only X: the other two serve the hordes
        return none.Select((_, i) => places.Where(p => p.Unit == i + 4 && p.Demon == group.Demons[i] && p.Art == _pictures[p.Demon]).Select(p => (float?)p.Position.X).FirstOrDefault()).ToArray();
    }

    private void Describe()
    {
        if (_formations.Count == 0) return;
        var group = _formations[_group];
        string place = _backdrops.Count > 0 ? Path.GetFileNameWithoutExtension(_backdrops[_place]) : "no backdrop";
        string home = AreaOf(group) is { } area ? $"map {area.Map} area {area.Part}, {area.BackdropName}" : "no area";
        _label.Text = $"{(group.Event ? "event" : "group")} {group.Id} ({home}): {string.Join(", ", group.Demons.Select(d => $"{_names[d].Name} L{Demon.Read(d, _demons.Row(d)).Level}"))}" +
            $"\n{place}   view {_view}" +
            "\narrows, Enter, Backspace: menu   PgUp/PgDn: group   Home/End: backdrop   C: view   F: wound   Esc: models" +
            (_numbers.Estimated ? "\nbuffs, Smirk and difficulty are estimates: numeri.txt is missing" : "");
    }

    public override void _Process(double delta)
    {
        _label.Visible = _call == null && !_celebrates && _menu?.Pointed == null && !_empty; // the chosen skill is up there
        _choices.Visible = _call == null || _result == null; // in a game the original writes nothing there: on a grayed-out entry it stays still and silent (seen in the original)
#if DEVELOPER
        if (DevMenu.Testing && _formations.Count > 0) 
        {
            (_label.Visible, _choices.Visible, _choices.Position) = (false, _over && !_celebrates, new Vector2(0, GetViewport().GetVisibleRect().Size.Y * 0.4f)); // as in a game
            (_choices.Size, _choices.HorizontalAlignment) = (new Vector2(GetViewport().GetVisibleRect().Size.X, 0), HorizontalAlignment.Center);
            _choices.AddThemeFontSizeOverride("font_size", 28);
        }
#endif
        if (_scripted && _tale is { Says: true }) _staged = true;
        if (_menu != null) (_menu.Told, _menu.Bare) = (_scripted && (_tale.Says || _menu.Told && !_tale.Cues.Panels), _tale is { Cues.Panels: false } && (_scripted || !_battle.Side(true).Any()));
        if (_menu != null && (_empty || _bench is { Opened: true })) _menu.Visible = false;
        else if (_menu != null && _covered) _menu.Visible = true;
        _covered = _bench is { Opened: true };
        if (_opening != _shift && _since < _slides) _since += delta;
        MoveEffects(delta);
        Fly(delta);
        // Enemies are flat figures in a 3D space: they shrink with distance, as in the game.
        float half = GetViewport().GetVisibleRect().Size.Y / 2 / Mathf.Tan(Mathf.DegToRad(_camera.Fov / 2));
        _aside = Mathf.MoveToward(_aside, _dimmed ? 1 : 0, (float)delta * 30 / Banners.AsideTakes);
        foreach (var one in _field)
        {
            var (sprite, at, who) = (one.Sprite, one.At, one.Who);
            float depth = -_camera.ToLocal(at).Z;
            sprite.Visible = depth > _camera.Near && !_empty && !_shattered.Contains(one);
            if (!sprite.Visible) continue;
            sprite.Position = _camera.UnprojectPosition(at);
            float scale = UnitOf(one) * half / depth;
            sprite.Scale = new Vector2(scale, scale);
            sprite.ZIndex = (int)(at.Z * 10);
            bool aimed = _menu?.Marks(who) == true || _bench?.Spied == who && who != null;
            sprite.Veil = aimed ? Fluent.Of(Beats.Aimed, Time.GetTicksMsec() * 0.03) : 0;
            float glow = aimed || _spot.Contains(who) ? 1 : Mathf.Lerp(1, Banners.Aside, _aside);
            float shown = _tale?.Cues.Enemies ?? 1;
            one.Left |= one.Of > 0 && who.Standing && one.Leaves < one.Of - Horde.Left(one.Of, who.Hp, who.MaxHp);
            bool stays = _doomed.Contains(one) || _awaits.Contains(who) || !one.Left && who.Standing;
            one.There = stays ? 1 : Mathf.MoveToward(one.There, 0, (float)delta * 30 / DiesIn);
            if (!stays && (who.Hp <= 0 || one.Left)) glow = 0; // black from when they fall; one who leaves or comes over to us just fades away
            if (_flight is { } flight) { glow *= Getaway.Light((float)flight.Step, flight.Away); one.There = Math.Min(one.There, Getaway.There((float)flight.Step, flight.Away)); }
            float Lit(float shade) => glow * (one.Of > 0 ? (_dim + shade) / 2 : _dim);
            sprite.Modulate = new Color(Lit(one.Look.Shade.X), Lit(one.Look.Shade.Y), Lit(one.Look.Shade.Z), one.There * shown * Arrived(one));
        }
        Front(half);
        DrawEffects();
    }

    private readonly Dictionary<StageFigure, (EnemySprite Sprite, Vector3 At, float Scale)> _front = new();
    // after the glow (111 against 107-109, 0x0030A214) and under the effects: in the original the Gaeans of encounter 31 have the colors written in their drawing
    private Node2D _ahead;

    /// <summary>
    /// Those the scripts put in front of the enemies (0x001A7898): on the ground, where the camera looks or 15 units nearer, and sized so that one of their pixels
    /// takes up one. The place is computed only once, when they appear. That the camera looks at a point at z -5 is measured.
    /// </summary>
    private void Front(float half)
    {
        const float Seen = -5;
        var here = _tale?.Front.ToArray() ?? Array.Empty<StageFigure>();
        foreach (var gone in _front.Keys.Except(here).ToArray()) { _front[gone].Sprite.QueueFree(); _front.Remove(gone); }
        foreach (var one in here)
        {
            if (!_front.TryGetValue(one, out var stands))
            {
                string file = Where.Figure(one);
                if (!GameFiles.Exists(file)) continue;
                Vector3 eye = _camera.GlobalPosition, ahead = -_camera.GlobalBasis.Z with { Y = 0 };
                ahead = ahead.Normalized();
                float far = (Seen - eye.Z) / ahead.Z;
                var at = eye + ahead * (far - one.Nearer) + new Vector3(-ahead.Z, 0, ahead.X) * (one.Aside * 0.1f * far);
                stands = _front[one] = (EnemySprite.Load(file), at with { Y = 0 }, (far - one.Nearer) * Mathf.Tan(Mathf.DegToRad(_camera.Fov / 2)) / 120);
                _ahead.AddChild(stands.Sprite);
                int nearest = 0; foreach (var each in _front.Values.OrderBy(f => f.At.Z)) _ahead.MoveChild(each.Sprite, nearest++);
            }
            float depth = -_camera.ToLocal(stands.At).Z;
            stands.Sprite.Visible = depth > _camera.Near;
            stands.Sprite.Position = _camera.UnprojectPosition(stands.At);
            stands.Sprite.Scale = Vector2.One * (stands.Scale * half / depth);
            float lit = one.Speaks ? 1 : 0.5f;
            stands.Sprite.Modulate = new Color(lit, lit, lit, one.Alpha);
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (_bench is { Opened: true }) { _bench.Handle(e); return; }
        if (_formations.Count > 0 && (Studies(e) || Automates(e))) return;
        if (_formations.Count > 0 && _menu?.Handle(e) == true) return;
        if (_call != null)
        {
            // Before leaving, the protagonist places their points and the demons choose what to forget.
            if (Weigh(e)) GetViewport().SetInputAsHandled();
            // one who has lost skips nothing: Fall takes care of it
            else if (_over && _ending is not (Ending.Lost or Ending.Bereft) && !_celebrates && Asking == null && e.IsActionPressed("ui_accept")) { GetViewport().SetInputAsHandled(); Leave(); }
            else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: >= Key.Key0 and <= Key.Key9 } digit) Decide((int)(digit.Keycode - Key.Key0));
            return;
        }
#if DEVELOPER
        if (DevMenu.Testing) { Tested(e); return; }
#endif
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { GetTree().ChangeSceneToFile("res://Viewer.tscn"); return; } // not B on a gamepad: this is for a PC, where the models are
        if (_formations.Count == 0 || e is not InputEventKey { Pressed: true, Echo: false } key) return;
        switch (key.Keycode)
        {
            case Key.End: ShowBackdrop(_place + 1); break;
            case Key.Home: ShowBackdrop(_place - 1); break;
            case Key.Pagedown: ShowGroup(_group + 1); break;
            case Key.Pageup: ShowGroup(_group - 1); break;
            case Key.C: ShowView(_view + 1); Describe(); break;
            case Key.Enter or Key.KpEnter: if (_over && !_celebrates) ShowGroup(_group); break;
            case Key.N: Party.Squad = Array.Empty<Fighter>(); ShowGroup(_group); break;
            case Key.F: Hurt(); break;
            case >= Key.Key0 and <= Key.Key9: Decide((int)(key.Keycode - Key.Key0)); break;
        }
    }

    /// <summary>To see who changes their mind when in bad shape: who heals, who gets enraged.</summary>
    private void Hurt()
    {
        var enemies = _battle.Side(true).ToArray();
        if (enemies.Length == 0) return;
        var one = enemies[GD.RandRange(0, enemies.Length - 1)];
        one.Hp = Math.Max(1, one.MaxHp / 5);
        _choices.Text = $"{one.Name} is at {one.HpPercent}% HP";
    }
}
