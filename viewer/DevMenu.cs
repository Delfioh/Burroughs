#if DEVELOPER
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Burroughs.Formats;
using Burroughs.Play;
using FileAccess = Godot.FileAccess;
using Label = Godot.Label;

namespace Burroughs.Viewer;

/// <summary>
/// The developer menu: ready-made saves, battles, places and scenes to open at once, and a few helps. It exists only in builds made with Developer=1, never in normal ones.
/// What is played from here saves in a folder of its own (user://dev/saves): the player's saves are not touched.
/// It opens with F8, or with the DEV button, which is on the title screen, next to the frame counter (Start and Select together) and in whatever was started from here.
///   -- --dev=save:3, battle:120, story:8, place:10/2 or scene:e001_01       opens it at once, for automatic tests
/// </summary>
public partial class DevMenu : CanvasLayer
{
    private const int Shown = 40;
    /// <summary>The ready-made saves. They are not in the repository: whoever makes a test build puts them there.</summary>
    private const string Ready_ = "res://developer";

    private Button _tab;
    private Control _page;
    private Label _title;
    private VBoxContainer _list;
    private ScrollContainer _scroll;
    private bool _session, _mine;
    /// <summary>The menu that is running, and the game as it was before a test battle: a battle won, lost or left does not change it.</summary>
    private static DevMenu _now;
    private SavedGame _before;
    private string _fight;
    internal static bool Testing => _now is { _session: true };
    /// <summary>The battle is fought by the party of the game that was open.</summary>
    internal static bool Brings => Testing && _now._mine && Story.Playing;
    private int _level = 30;
    private bool _calm;
    private Action _back;
    private PlaceTitles _names;

    private static string Saves => Path.Combine(OS.GetUserDataDir(), "dev", "saves");

    public override void _Ready()
    {
        _now = this;
        (Layer, ProcessMode) = (125, ProcessModeEnum.Always);
        AddChild(_tab = new Button { Text = "DEV", Modulate = new Color(1, 1, 1, 0.6f), FocusMode = Control.FocusModeEnum.None });
        _tab.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        _tab.Position += new Vector2(-40, 4);
        _tab.CustomMinimumSize = new Vector2(80, 36);
        _tab.Pressed += Open;
        AddChild(_page = new Panel { Visible = false });
        _page.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _page.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.04f, 0.05f, 0.08f, 0.95f) });
        var column = new VBoxContainer();
        _page.AddChild(column);
        column.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, Control.LayoutPresetMode.Minsize, 24);
        var top = new HBoxContainer();
        column.AddChild(top);
        top.AddChild(Key("< Back", () => _back()));
        top.AddChild(_title = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, HorizontalAlignment = HorizontalAlignment.Center });
        _title.AddThemeFontSizeOverride("font_size", 26);
        top.AddChild(Key("Close", Close));
        column.AddChild(_scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true });
        _scroll.AddChild(_list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        if (Viewer.Argument("dev") is { } asked) CallDeferred(MethodName.Jump, asked);
    }

    private static Button Key(string text, Action act)
    {
        var key = new Button { Text = text, CustomMinimumSize = new Vector2(150, 52), SizeFlagsHorizontal = Control.SizeFlags.Fill, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, MouseFilter = Control.MouseFilterEnum.Pass };
        key.AddThemeFontSizeOverride("font_size", 22);
        key.Pressed += () => { try { act(); } catch (Exception e) { Trouble.Tell(e); } };
        return key;
    }

    public override void _Process(double delta) =>
        _tab.Visible = !_page.Visible && (_session || GetTree().CurrentScene is Title || GetNodeOrNull<CanvasLayer>("/root/Meter") is { Visible: true });

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Godot.Key.F8 }) { if (_page.Visible) Close(); else Open(); GetViewport().SetInputAsHandled(); }
        else if (_page.Visible && e.IsActionPressed("ui_cancel")) { _back(); GetViewport().SetInputAsHandled(); }
    }

    private void Open()
    {
        if (_page.Visible) return;
        (_page.Visible, GetTree().Paused) = (true, true);
        if (Touch.TouchPad.Now is { } pad) { pad.Visible = false; pad.SetProcessInput(false); }
        Home();
    }

    private void Close()
    {
        (_page.Visible, GetTree().Paused) = (false, false);
        if (Touch.TouchPad.Now is { } pad && DisplayServer.IsTouchscreenAvailable()) { pad.SetProcessInput(true); pad.Visible = true; }
    }

    /// <summary>A page: a title and its entries, so many at a time.</summary>
    private void List(string title, IReadOnlyList<(string Text, Action Act)> all, Action back, int from = 0)
    {
        (_title.Text, _back) = (title, back);
        foreach (var old in _list.GetChildren()) { _list.RemoveChild(old); old.QueueFree(); }
        if (from > 0) _list.AddChild(Key($"... {from - Shown + 1}-{from}", () => List(title, all, back, from - Shown)));
        foreach (var (text, act) in all.Skip(from).Take(Shown)) _list.AddChild(Key(text, act));
        if (from + Shown < all.Count) _list.AddChild(Key($"More ({from + Shown + 1}-{Math.Min(from + 2 * Shown, all.Count)} of {all.Count})", () => List(title, all, back, from + Shown)));
        if (all.Count == 0) _list.AddChild(new Label { Text = "Nothing here." });
        _scroll.ScrollVertical = 0;
        if (_list.GetChildCount() > 0 && _list.GetChild(0) is Button first) first.GrabFocus();
    }

    private void Home() => List($"Developer menu - Burroughs {Options.Version}", new (string, Action)[]
    {
        ("Story points (ready-made saves)", Points),
        ("Battles by place", Zones),
        ("Story battles", Stories),
        ("Places", Maps),
        ("Scenes", Files),
        ("Party, money and flags", Helps),
        ($"Battles use: {(_mine && Story.Playing ? "the current party" : $"a test party, level {_level}")}", Sides),
        ($"Enemies on maps: {(_calm ? "off" : "on")}   (from the next area)", () => { _calm = !_calm; Ask(); Home(); }),
        (_session ? "End the test and go back to the title" : "Go back to the title", Leave),
    }, Close);

    private void Sides() => List("Who fights", new[] { 3, 10, 20, 30, 50, 70, 99 }.Select(l => ($"Test party, level {l}", (Action)(() => { (_level, _mine) = (l, false); Home(); })))
        .Append(("The current party (load a story point first)", () => { _mine = true; Home(); })).ToArray(), Home);

    // ---- starting something ----

    private void Ask(params string[] more)
    {
        var all = new List<string>(more);
        if (_session) all.Add("--salvataggi=" + Saves);
        if (_calm) all.Add("--senza=vaganti");
        Where.Ask(all);
    }

    private async void Go(string scene, params string[] more)
    {
        try
        {
            _session = true;
            Directory.CreateDirectory(Saves);
            Ask(more);
            Close();
            GetTree().ChangeSceneToFile(scene);
            for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Ask(more.Where(a => a.StartsWith("--livello=")).ToArray()); // the scene has read what it had to: a map must not start the same event again
        }
        catch (Exception e) { Trouble.Tell(e); }
    }

    private void Leave()
    {
        (_session, _mine, _before) = (false, false, null);
        Ask();
        Story.Leave();
        Close();
        GetTree().ChangeSceneToFile("res://Title.tscn");
    }

    // ---- saves ----

    private static string[] Kept() => (DirAccess.GetFilesAt(Ready_) ?? Array.Empty<string>()).Where(f => f.EndsWith(".json")).OrderBy(f => f, StringComparer.Ordinal).ToArray();

    private static SavedGame Read(string name)
    {
        string file = Path.Combine(OS.GetUserDataDir(), "dev", "opened.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, FileAccess.GetFileAsString($"{Ready_}/{name}"));
        return SavedGame.Read(file);
    }

    private void Points()
    {
        _names ??= new PlaceTitles(Where.Part("luoghi"));
        List("Story points", Kept().Select(name =>
        {
            string told;
            try { var game = Read(name); told = $"{_names.Of(game)}, level {game.Squad.FirstOrDefault(f => f.Hero)?.Level}, {game.Squad.Length} in the party, {game.Flags.Length} flags"; }
            catch (Exception e) when (e is IOException or System.Text.Json.JsonException) { told = e.Message; }
            return ($"{name[..^5]}:  {told}", (Action)(() => Point(name)));
        }).ToArray(), Home);
    }

    private void Point(string name)
    {
        var game = Read(name);
        _before = null;
        Story.Resume(game);
        Go(Story.SceneOf(game));
    }

    // ---- battles ----

    private static string Tables => Path.Combine(Where.Part("battaglia"), "tabelle");

    private static string Told(Formation one) => string.Join(", ", one.Demons.GroupBy(d => d).Select(d => d.Count() > 1 ? $"{Party.NameOf(d.Key)} x{d.Count()}" : Party.NameOf(d.Key)));

    private void Fight(string what)
    {
        Restore();
        _fight = what;
        if (Story.Playing) _before = Story.Record(Story.Place);
        if (!_mine || !Story.Playing) Story.Blank();
        if (Brings) Go("res://Battle.tscn", what); else Go("res://Battle.tscn", what, $"--livello={_level}");
    }

    private void Restore()
    {
        if (_before != null) Story.Resume(_before);
        _before = null;
    }

    /// <summary>A test battle is over: the same again, or back here.</summary>
    internal static void Again() { GD.Print("developer menu: again"); _now.Fight(_now._fight); }
    internal static void Return() { GD.Print("developer menu: back"); _now.Open(); }

    private void Zones()
    {
        _names ??= new PlaceTitles(Where.Part("luoghi"));
        var table = TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(Tables, "EncountData.tbb")));
        string First(EncounterArea a) => Told(Formation.Read(a.Groups[0].Group, table.Tables[2].Row(a.Groups[0].Group)));
        List("Battles by place", EncounterArea.ReadAll(table).Where(a => a.Groups.Length > 0).Select(a => ($"{a.Map}/{a.Part}  {(_names.Of(a.Map, a.Part) is { Length: > 0 } name ? name : $"(no name) {First(a)}")}{(a.After > 0 ? $"  (after flag {a.After})" : "")}", (Action)(() =>
            List(_names.Of(a.Map, a.Part), a.Groups.Select(g => g.Group).Distinct().Select(g => Formation.Read(g, table.Tables[2].Row(g))).Where(f => f.Demons.Length > 0)
                .Select(f => ($"{f.Id}  {Told(f)}", (Action)(() => Fight($"--gruppo={f.Id}")))).ToArray(), Zones)))).ToArray(), Home);
    }

    private void Stories()
    {
        var table = TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(Tables, "EventEncountData.tbb"))).Tables[0];
        List("Story battles", Enumerable.Range(0, table.RowCount).Select(i => Formation.ReadEvent(i, table.Row(i))).Where(f => f.Demons.Length > 0)
            .Select(f => ($"{f.Id}  {Told(f)}", (Action)(() => Fight($"--evento={f.Id}")))).ToArray(), Home);
    }

    // ---- places and scenes ----

    private void Maps()
    {
        _names ??= new PlaceTitles(Where.Part("luoghi"));
        var all = Landing.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(Where.Part("luoghi"), "MapHaichiTable.tbb")))).Where(l => GameFiles.Exists(Path.Combine(Where.Part("luoghi"), $"m{l.Map:000}_{l.Part:00}.glb")))
            .GroupBy(l => (l.Map, l.Part)).OrderBy(g => g.Key).ToArray();
        List(Story.Playing ? "Places" : "Places (load a story point first, or they are as at the start of a new game)", all.Select(g => ($"{g.Key.Map}/{g.Key.Part}  {_names.Of(g.Key.Map, g.Key.Part)}", (Action)(() =>
            List($"{_names.Of(g.Key.Map, g.Key.Part)}: where to arrive", g.OrderBy(l => l.Number).Select(l => ($"Arrival {l.Number}  ({l.At.X:0}, {l.At.Y:0}, {l.At.Z:0})", (Action)(() => Arrive(l.Map, l.Part, l.Number)))).ToArray(), Maps)))).ToArray(), Home);
    }

    private void Arrive(int map, int part, int place)
    {
        Restore();
        if (!Story.Playing) Story.Begin();
        (Story.Place, Story.Travel) = (null, (map, part, place));
        Go("res://Field.tscn");
    }

    private void Files()
    {
        List("Scenes", GameFiles.List(Where.Part("eventi"), "*.bf").Select(Path.GetFileNameWithoutExtension).Where(n => !n.StartsWith("e9")).OrderBy(n => n, StringComparer.Ordinal).Select(n => (n, (Action)(() =>
            List(n, Flw0File.Parse(GameFiles.ReadAllBytes(Path.Combine(Where.Part("eventi"), n + ".bf"))).Procedures.Select(p => (p.Name, (Action)(() => Act(p.Name)))).ToArray(), Files)))).ToArray(), Home);
    }

    private void Act(string scene)
    {
        Restore();
        if (!Story.Playing) Story.Begin();
        Go("res://Event.tscn", $"--evento={scene}");
    }

    // ---- helps ----

    private void Helps()
    {
        var all = new List<(string, Action)>();
        void Add(string text, Action act) => all.Add((text, () => { act(); Helps(); }));
        if (Seek<Battle>(GetTree().Root) is { Visible: true } battle)
        {
            Add("Battle: leave the enemies with 1 HP", battle.Weaken);
            Add("Battle: heal the party", battle.Mend);
            Add($"Battle: heal the party all the time: {(Battle.Firm ? "on" : "off")}", () => { Battle.Firm = !Battle.Firm; if (Battle.Firm) battle.Steel(); });
        }
        if (Story.Playing)
        {
            Add("Heal the party", Party.Rest);
            foreach (int level in new[] { 10, 30, 50, 70, 99 }) Add($"Everyone at least at level {level}", () => { Story.Now.Rise(level); Party.Rest(); });
            Add($"100,000 Macca more (now {Story.Macca:N0})", () => Story.Macca += 100_000);
            Add($"50 App points more (now {Story.AppPoints})", () => Story.AppPoints += 50);
            all.Add(($"Flags: {Story.Flags.Count} raised", Flags));
        }
        List(Story.Playing ? "Party, money and flags" : "Party, money and flags (no game is open)", all, Home);
    }

    private void Flags()
    {
        List("Flags", Array.Empty<(string, Action)>(), Helps);
        foreach (var old in _list.GetChildren()) { _list.RemoveChild(old); old.QueueFree(); }
        var (number, told) = (new SpinBox { MinValue = 1, MaxValue = 8191, CustomMinimumSize = new Vector2(0, 52) }, new Label());
        void Say() => told.Text = $"Flag {(int)number.Value} is {(Story.Flags.Contains((int)number.Value) ? "raised" : "down")}.";
        number.ValueChanged += _ => Say();
        _list.AddChild(number);
        _list.AddChild(told);
        _list.AddChild(Key("Raise", () => { Story.Flags.Add((int)number.Value); Say(); }));
        _list.AddChild(Key("Lower", () => { Story.Flags.Remove((int)number.Value); Say(); }));
        Say();
    }

    private static T Seek<T>(Node from) where T : Node
    {
        foreach (var child in from.GetChildren()) if ((child as T ?? Seek<T>(child)) is { } found) return found;
        return null;
    }

    /// <summary>For automatic tests.</summary>
    private void Jump(string to)
    {
        string what = to[(to.IndexOf(':') + 1)..];
        switch (to.Split(':')[0])
        {
            case "save": Point(Kept()[int.Parse(what) - 1]); break;
            case "battle": Fight($"--gruppo={what}"); break;
            case "story": Fight($"--evento={what}"); break;
            case "place": { var p = what.Split('/').Select(int.Parse).ToArray(); Arrive(p[0], p[1], p.Length > 2 ? p[2] : 0); break; }
            case "scene": Act(what); break;
            case "helps": Point(Kept()[int.Parse(what) - 1]); GetTree().CreateTimer(1.5).Timeout += () => { Open(); Helps(); }; break;
            case "figure": // an enemy by itself on a plain color: where its pieces come apart shows at once. figure:name or number of the drawing/scale/x/y
            {
                var q = what.Split('/');
                if (!int.TryParse(q[0], out int picture)) picture = Party.PictureOf(Enumerable.Range(1, 2000).First(d => string.Equals(Party.NameOf(d), q[0], StringComparison.OrdinalIgnoreCase)));
                var one = EnemySprite.Load(Path.Combine(Where.Part("battaglia"), "nemici", $"en{picture:000}.bin"));
                GD.Print($"{q[0]}: {one.Name}, {one.Frame}");
                float Read(int i) => float.Parse(q[i], System.Globalization.CultureInfo.InvariantCulture); // the point, whatever the language of the system
                float by = Read(1);
                (one.Scale, one.Position) = (new Vector2(by, by), new Vector2(Read(2), Read(3)));
                var (sheet, back) = (new CanvasLayer { Layer = 120 }, new ColorRect { Color = new Color(1, 0, 1) });
                back.SetAnchorsPreset(Control.LayoutPreset.FullRect);
                AddChild(sheet); sheet.AddChild(back); sheet.AddChild(one);
                break;
            }
            case "who": // the battles where someone is
                foreach (var (kind, table, n) in new[] { ("story", TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(Tables, "EventEncountData.tbb"))).Tables[0], 0), ("battle", TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(Tables, "EncountData.tbb"))).Tables[2], 1) })
                    GD.Print($"{what}, {kind}: " + string.Join("; ", Enumerable.Range(0, table.RowCount).Select(i => n == 0 ? Formation.ReadEvent(i, table.Row(i)) : Formation.Read(i, table.Row(i))).Where(f => Told(f).Contains(what, StringComparison.OrdinalIgnoreCase)).Select(f => $"{f.Id} {Told(f)}")));
                break;
            case "weak": Fight(what); GetTree().CreateTimer(4).Timeout += () => { Open(); Helps(); ((Button)_list.GetChild(0)).EmitSignal(BaseButton.SignalName.Pressed); GD.Print("foes: ", string.Join(" ", Seek<Battle>(GetTree().Root).Foes())); Close(); }; break;
            case "mine":
                Point(Kept()[int.Parse(what) - 1]);
                GetTree().CreateTimer(2).Timeout += () => { Say("before"); _mine = true; Fight("--gruppo=20"); };
                GetTree().CreateTimer(5).Timeout += () => { Say("battle"); Party.Squad = Array.Empty<Burroughs.Battle.Fighter>(); Again(); };
                GetTree().CreateTimer(8).Timeout += () => { Say("again"); Party.Squad = Array.Empty<Burroughs.Battle.Fighter>(); Arrive(10, 2, 1); };
                GetTree().CreateTimer(11).Timeout += () => Say("map");
                void Say(string when) => GD.Print($"{when}: {string.Join(", ", Party.Squad.Select(f => $"{f.Name} {f.Level} {f.Hp}"))} flags {Story.Flags.Count} {GetTree().CurrentScene?.Name}");
                break;
            case "page":
                Open();
                new Dictionary<string, Action> { ["saves"] = Points, ["zones"] = Zones, ["stories"] = Stories, ["maps"] = Maps, ["scenes"] = Files, ["helps"] = Helps, ["sides"] = Sides }.GetValueOrDefault(what, Home)();
                break;
        }
    }
}

public partial class Battle
{
    /// <summary>A battle opened from the developer menu: nothing takes it to the scenes of the test bench. At the end A plays it again and B goes back to the menu.</summary>
    private ulong _told;
    private void Tested(InputEvent e)
    {
        if (!_over || _celebrates || Time.GetTicksMsec() - _told < 700) return; // whoever was pressing A through the results gets to read first
        if (!e.IsActionPressed("ui_accept") && !e.IsActionPressed("ui_cancel")) return;
        GetViewport().SetInputAsHandled();
        if (e.IsActionPressed("ui_accept")) DevMenu.Again(); else DevMenu.Return();
    }

    /// <summary>The party is healed all the time, from the developer menu. A single blow can still kill.</summary>
    internal static bool Firm;
    internal void Weaken() { if (_battle != null && !_over) foreach (var f in _foes.Where(f => f.Hp > 1)) f.Hp = 1; }
    internal IEnumerable<string> Foes() => _foes.Select(f => $"{f.Hp}/{f.MaxHp}");
    internal void Mend() { if (_battle != null && !_over) foreach (var f in _party.Where(f => f.Hp > 0)) (f.Hp, f.Mp) = (f.MaxHp, f.MaxMp); }
    internal async void Steel() { for (var battle = _battle; Firm && battle == _battle && !_over && IsInsideTree(); await Wait(0.1)) Mend(); }
}
#endif
