using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>
/// The city of Mikado: the town model seen from the chosen place, the list on the left as in the original on a single screen, the rooms with their people, and
/// the events that start from here. Arguments: --citta=N, --bandiere=a,b, --evento=, --tasti= (g down, s up, a confirm, b back, d R, x sort, y what is worn, p right, m field menu, a dot
/// for five steps), --passo=, --foto=, --taverna=1 (starts in the tavern of K), --negozio=9o (in the shop of B; 8 is the shop of Q), --borsa=891x3,892x3, --incarichi=101,102.
/// </summary>
public partial class City : Node3D
{
    private const double Tick = 1 / 30.0;
    /// <summary>The menu sounds, the same as on the title.</summary>
    private const int Choice = 0x16C, Confirm = 0x16D, Leaves = BattleMenu.Leaves;
    /// <summary>The music: in the city, in Aquila's square, and the one for when things go badly (flag 0x18C).</summary>
    private const int Streets = 0x1000052, Plaza = 0x1000063, Trouble = 0x1000057, Dismay = 0x18C;
    /// <summary>The scene is shifted by this much to make room for the list (`place scene 20` in config/hud_layouts.txt).</summary>
    private const float Over = 20;

    private Director _director;
    private Town _town;
    private CityMenu _menu;
    private CampMenu _camp;
    private Camera3D _camera;
    /// <summary>How wide the view can be, in heights, before the town model ends.</summary>
    private const float Widest = 2.04f;
    private string _folder;
    private double _time;
    private int _steps;
    private bool _gone;
    private readonly Dictionary<string, FilmedScene> _models = new();
    private FilmedScene _model;
    private Vector3[] _spots = Array.Empty<Vector3>();
    private (Vector3 From, Vector3 To) _eye, _leaves;
    private Vector3 _mark, _markLeaves;

    public override void _Ready()
    {
        AddChild(_camera = new Camera3D { KeepAspect = Camera3D.KeepAspectEnum.Height });
        AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black } });
        string all = Where.Data;
        _folder = Path.Combine(all, "citta");
        try
        {
            Story.Skip();
            AddChild(_director = new Director(all));
            var rooms = new CityRooms(File.ReadAllBytes(Path.Combine(_folder, "NpcRoomTable.tbb")));
            _town = new Town(new CityTable(File.ReadAllBytes(Path.Combine(_folder, "MikadoTable.tbb"))), rooms, Story.Flags, _director.Passes)
            {
                Play = _director.StartInTown,
                Talks = () => _director.Running,
                Halts = Halt,
                Knows = _director.KnowsInTown,
                Reply = () => _director.Stage.Reply ?? 0,
                Show = Furnish,
                Ask = whom => { if (whom != null) _director.Stage.Ask(_director.TownLine("npcmsg", 0), whom); else _director.Stage.Dismiss(); },
            };
            GameText Font(string name) => new(Path.Combine(all, "interfaccia", "caratteri", name + ".bcfnt"));
            var over = new CanvasLayer { Layer = 21 };
            AddChild(over);
            over.AddChild(_menu = new CityMenu(_town, _director.TownLine("talk", 0), Path.Combine(all, "interfaccia"), Font("rodin_16_16"), Font("rodin_14_14")));
            _menu.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            // Under the messages, which write over it.
            var under = new CanvasLayer { Layer = 19 };
            AddChild(under);
            under.AddChild(_board = new BoardView(Path.Combine(all, "interfaccia", "blackboard"), Font("rodin_16_16"), Font("rodin_14_14"), Font("rodin_12_12")));
            _board.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            // The field menu opens from here too, while choosing where to go (seen in the original).
            if (CampMenu.Fits(all)) over.AddChild(_camp = new CampMenu(all, sound => _director.Play(sound))
            {
                Storable = () => Chooses && Story.Playing, Keeper = name => Story.Save(new(_town.Map.Number), name), Opener = Reopen, Naming = new PlaceTitles(Path.Combine(all, "luoghi")).Of,
                Board = _director.Stage, Papers = _director.Papers, Teller = _director, Voices = (_director.Utter, _director.Hush),
            });
            string shared = Path.Combine(all, "interfaccia");
            if (Remarks.Fits(shared)) over.AddChild(_murmur = new Remarks(shared, _director.Utter, _director.Hush));
            _director.Slip(_mirror = new MirrorView(all, _shop = new ShopView(all) { Stage = _director.Stage }), above: false);
            _director.Slip(_shop, above: true);
            _shop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _mirror.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            if (Story.Annex is { } annex) Attend(annex);
            else if (Viewer.Argument("evento") is { } first) { _director.Stage.Cover(true); _director.Start(first); }
            else if (Viewer.Argument("negozio") is { } desk) Shop(int.Parse(desk.TrimEnd('o')), desk.EndsWith('o'));
            else if (int.TryParse(Viewer.Argument("taverna"), out int hall)) Visit(hall, back: Story.Flags.Contains(36));
            else Arrive(Story.Town ?? (int.TryParse(Viewer.Argument("citta"), out int map) ? map : 0));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException)
        {
            GD.PrintErr($"Non trovo la città: {e.Message}\nPrima serve la sonda: dotnet run --project Burroughs.Probe -- <cartella di smt4-extract>");
            SetProcess(false);
            return;
        }
        if (int.TryParse(Viewer.Argument("scheda"), out int sheet)) _director.Stage.Show(sheet);
        if (int.TryParse(Viewer.Argument("passo"), out int step)) Skip(step);
        Show();
        if (Viewer.Argument("foto") is { } photo) { SetProcess(Viewer.Argument("tastiera") != null); TakePhoto(photo); }
    }

    private void Skip(int steps)
    {
        string keys = Viewer.Argument("tasti") ?? "";
        bool always = Viewer.Argument("premi") == "sempre";
        _director.Silent = true;
        for (int k = 0; _steps < steps && !_gone; k++)
        {
            char key = k < keys.Length ? keys[k] : always && k % 3 == 0 && (_director.Running || _tavern is { Phase: Tavern.Phases.Paying }) ? 'a' : '.';
            if (key == 'g') Move(1); else if (key == 's') Move(-1); else if (key == 'a') Accept(); else if (key == 'b') Back(); else if (key == 'd') Leaf(1); else if (key == 'x') Arrange(); else if (key == 'y') Compare(); else if (key == 'p') Page(1); else if (key == 'm') Camp();
            for (int i = 0; i < (key == '.' ? 5 : 1) && _steps < steps && !_gone; i++) Step();
        }
        _director.Silent = false;
        _director.Listen();
    }

    /// <summary>One came in through a door on the map: when done, one goes back in front of it.</summary>
    private Annex _annex;

    private void Attend(Annex annex)
    {
        (_annex, Story.Annex) = (annex, null);
        GD.Print($"dalla mappa: {annex.Kind} {annex.Number}");
        switch (annex.Kind)
        {
            case DoorwayKind.Goods or DoorwayKind.Armoury: Shop(annex.Number, annex.Kind == DoorwayKind.Goods); break;
            case DoorwayKind.Bar: Visit(annex.Number, back: false); break;
            default: Tell(_town.Call(annex.Number)); break;
        }
    }

    private void Tell(TownExit exit)
    {
        if (exit?.Event is not { } next) return;
        _director.Stage.Cover(true);
        _director.Start(next);
    }

    /// <summary>A screen of the city, or the previous one.</summary>
    private void Arrive(int? map)
    {
        if (_annex != null)
        {
            (Story.Place, Story.Stepped, Story.Reopened) = (_annex.Back, true, false);
            _gone = true;
            SetProcess(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Field.tscn");
            return;
        }
        _director.Stage.Leave();
        _director.Stage.Cover(false);
        _town.Enter(map);
        Settle();
    }

    /// <summary>The screen has changed: music, town model and camera at once.</summary>
    private void Settle()
    {
        Story.Town = _town.Map.Number;
        _director.Home = Story.Flags.Contains(Dismay) ? Trouble : _town.Map.Number is 3 or 4 ? Plaza : Streets;
        _director.Stage.Tune(Story.Flags.Contains(Dismay) ? Trouble : _town.Map.Number is 3 or 4 ? Plaza : Streets);
        if (!_director.Silent) _director.Listen();
        _model = Model(_town.Model);
        _spots = Spots(_model.Model);
        GD.Print($"città: schermata {_town.Map.Number} {_town.Map.Name}, posti: {string.Join(", ", _town.Places.Select(p => p.Name))}");
        if (_town.Place is not { } place) return;
        _eye = _leaves = Still(place);
        _mark = _markLeaves = Spot(place);
    }

    /// <summary>The points of the square the marker rests on: the Dum_ bones of the town model, one per camera (0x002350F4).</summary>
    private static Vector3[] Spots(Node3D model) => model.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().SelectMany(s =>
        Enumerable.Range(0, s.GetBoneCount()).Where(b => s.GetBoneName(b).ToString().Contains("Dum_")).Select(b => s.GetBoneGlobalRest(b).Origin)).ToArray();

    private Vector3 Spot(CityPlace place) => place.Shot >= 0 && place.Shot < _spots.Length ? _spots[place.Shot] : Vector3.Zero;

    private (Vector3, Vector3) Still(CityPlace place)
    {
        var (from, to, _) = _model.Eye(0, Math.Clamp(place.Shot, 0, _model.Shots - 1));
        return (from, to);
    }

    private FilmedScene Model(string name)
    {
        if (_models.TryGetValue(name, out var known)) return known;
        var shots = Enumerable.Range(0, 32).Select(i => $"{name}_{i}").TakeWhile(s => File.Exists(Path.Combine(_folder, s + ".telecamera.json"))).ToArray();
        // The ruined square uses the camera shots of the intact one.
        if (shots.Length == 0 && name == "akyura_park_break") shots = Enumerable.Range(0, 7).Select(i => $"akyura_park_{i}").ToArray();
        return _models[name] = new FilmedScene(this, _folder, name, shots);
    }

    private void Furnish(CityRoom room, IReadOnlyList<CityPerson[]> people, int chosen)
    {
        var stage = _director.Stage;
        stage.Furnish(room?.Backdrop, people, people.Count > 1 ? chosen : -1);
        if (room == null) stage.Settle();
    }

    public override void _Process(double delta)
    {
        _ = Story.Sales;
        _time += Pace.Lived(delta);
        if (Fights) { _time = 0; return; }
        while (_time >= Tick && !_gone && !Fights) { _time -= Tick; Step(); }
        if (!_gone && !Fights) Show();
    }

    private void Step()
    {
        _steps++;
        bool ran = _director.Running;
        _director.Step();
        var stage = _director.Stage;
        if (_tavern != null) { StepTavern(); return; }
        if (_counter != null) { StepShop(); return; }
        if (ran && !_director.Running && _town.Phase == Town.Phases.Gone)
        {
            if (stage.Over) { _gone = true; Finale.Open(this); return; }
            if (stage.Hall is { } hall) { stage.Hall = null; Visit(hall.Hall, hall.Back); return; }
            if (stage.Market is { } market) { stage.Market = null; Shop(market.Number, market.Goods); return; }
            if (stage.TakeTerminal() is { } ways && (_gone = TerminalScene.Open(this, ways))) { SetProcess(false); return; }
            if (stage.TakeTravel() is { } away) { (Field.Hushed, stage.Unsung) = (stage.Unsung, false); Go(away, stage.TakeArrival()?.Procedure); return; }
            Arrive(stage.TakeTown()?.Map ?? (_town.Map == null ? 0 : null));
            return;
        }
        if (_town.Phase == Town.Phases.Gone) return;
        var before = (_town.Map, _town.Phase);
        _menu.Before();
        var exit = _town.Step();
        if (_town.Phase == Town.Phases.Choosing && before.Phase != Town.Phases.Choosing) Story.Save(new(_town.Map.Number), Story.Auto);
        if (stage.Camps && _town.Phase == Town.Phases.Choosing && !_director.Running) { stage.Camps = false; Camp(); return; } // Burroughs teaches (0C5): here it is like the button (0x003B8BE8)
        if (_town.Phase == Town.Phases.Rising && before.Phase != Town.Phases.Rising) Settle();
        if (Chooses && !Camps && Story.Quests.Tried(stage.Quests) is { } tried) { Drill(tried); return; }
        Remark();
        if (_murmur is { Speaking: true }) _town.Strip.Drown(); // there is only one strip (0x0011B1BC): whoever speaks next takes the place of the question
        if (exit?.Hall is { } inn) Visit(inn, back: false);
        else if (exit?.Market is { } market) Shop(market.Number, market.Goods);
        else if (exit?.Terminal is { } terminal) { if (_gone = TerminalScene.Open(this, terminal)) SetProcess(false); else Arrive(null); }
        else if (exit?.Travel is { } to) Go(to, null);
        else if (exit?.Event != null) Tell(exit);
        else if (_annex != null && _town.Phase == Town.Phases.Gone && !_director.Running) Arrive(null);
    }

    private void Go((int, int, int) place, string arrival)
    {
        (Story.Travel, Story.OnArrival) = (place, arrival);
        _gone = true;
        SetProcess(false);
        if (Viewer.Argument("foto") != null) { GD.Print($"parte per {place}, {arrival}"); return; }
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Field.tscn");
    }

    private new void Show()
    {
        _menu.Visible = !Camps;
        _menu.Part = (float)Math.Clamp(_time / Tick, 0, 1);
        bool drinks = ShowTavern(), open = !drinks && _counter == null && _town.Phase != Town.Phases.Gone && _town.Room == null && _town.Place != null;
        string sign = open && _town.Point is { } point && File.Exists(Path.Combine(_folder, point + ".glb")) ? point : null;
        bool arrow = open && _spots.Length > 0 && _town.Place.Shot is 0 or 6, gate = arrow && _town.Leaving != null;
        if (open && _spots.Length > 0) sign = arrow ? "yaji" : "point";
        if (sign != null) Model(sign);
        if (gate) Model("akyura_park_gate");
        foreach (var (name, model) in _models) model.Model.Visible = open && (model == _model || name == sign || gate && name == "akyura_park_gate");
        if (!open) return;

        double now = _steps + _time / Tick;
        _model.Pose(now % _model.Steps);
        // It slides from where it was; while leaving, the shot moves closer, or backs away under the falling shutter.
        double leaving = _town.Leaving is { } l ? l + _time / Tick : 0;
        var place = _town.Place;
        var still = Still(place);
        float share = Math.Min(1, (_town.Looking + (float)(_time / Tick)) / Town.Slides);
        _eye = (_leaves.From.Lerp(still.Item1, share), _leaves.To.Lerp(still.Item2, share));
        _mark = _markLeaves.Lerp(Spot(place), share);
        if (_town.Leaving != null) { var (from, to, _) = _model.Eye(leaving, Math.Clamp(place.Shot, 0, _model.Shots - 1)); _eye = (from, to); }
        if (sign != null)
        {
            _models[sign].Pose(now % _models[sign].Steps);
            if (sign == "point") _models[sign].Model.Position = _mark;
        }
        if (gate) _models["akyura_park_gate"].Pose(Math.Min(leaving, _models["akyura_park_gate"].Steps - 1));

        var (fov, near, far) = _model.Lens(Math.Clamp(place.Shot, 0, _model.Shots - 1));
        // The view frustum is shifted, not the camera: this way the whole scene moves equally.
        float high = 2 * near * MathF.Tan(fov / 2);
        // The town model is as big as the 3DS needed: on a screen wider than this its edge would show, so the view moves closer.
        var screen = GetViewport().GetVisibleRect().Size;
        high *= MathF.Min(1, Widest * screen.Y / screen.X);
        _camera.SetFrustum(high, new Vector2(-Over / 240 * high, 0), near, far);
        _camera.LookAtFromPosition(_eye.From, _eye.To, Vector3.Up);
    }

    /// <summary>Choosing where to go: it is the only moment in which the field menu opens.</summary>
    private bool Chooses => _town is { Phase: Town.Phases.Choosing, Map: not null } && _tavern == null && _counter == null && !_gone && _director is not { Running: true };
    /// <summary>One is in Mikado, not in someone's room: the screen is the same.</summary>
    internal bool AtHome => _town is { Map: not null, Room: null };
    internal bool Camps => _camp is { Opened: true };
    private void Camp() { if (Chooses && _camp != null && CampMenu.Wakes) { _murmur?.Cut(); _camp.Open(); } }

    private Remarks _murmur;
    private bool _anew = true;
    /// <summary>Back on the screen, Burroughs says if there is a new App (0x001D596C).</summary>
    private void Remark()
    {
        if (!Chooses || Camps) { if (!_anew) { _anew = true; _murmur?.Cut(); } return; }
        if (!_anew || _murmur == null || !Story.Underway) return;
        _anew = false;
        if (Story.Now.Notice(CampMenu.Sold) && Story.Flags.Contains(0x408)) _murmur.Offer();
    }

    private void Reopen(SavedGame saved)
    {
        _gone = true;
        SetProcess(false);
        SetProcessUnhandledInput(false);
        Story.Resume(saved);
        GetTree().ChangeSceneToFile(Story.SceneOf(saved));
    }

    private void Move(int by)
    {
        if (Camps) { _camp.Move(0, by); return; }
        if (_counter != null) { if (_shop.Walk(by) ?? _counter.Move(by)) _director.Play(Choice); return; }
        if (_director.Running || _tavern != null) { _director.Choose(by); return; }
        var from = _eye;
        var mark = _mark;
        if (!_town.Move(by)) return;
        (_leaves, _markLeaves) = (from, mark);
        _director.Play(Choice);
    }

    /// <summary>The story stands still while a quest is in progress, in the city too (0x003B9200).</summary>
    private bool Halt()
    {
        if (Story.Quests.Active == 0) return false;
        GD.Print($"storia ferma per l'incarico {Story.Quests.Active}: {_town.Place?.Name}");
        _director.StartOnMap(System.IO.Path.Combine(_folder, "..", "luoghi"), "scr_sq_mq_hajiki");
        _director.Yield();
        return true;
    }

    private void Accept()
    {
        if (Camps) { _camp.Accept(); return; }
        if (_director.Running) { _director.Press(); return; }
        if (_counter != null) { if (_counter.Press()) _director.Play(Confirm); return; }
        if (_tavern != null) { if (_tavern.Phase == Tavern.Phases.Paying) _director.Press(); else if (_tavern.Press()) _director.Play(Confirm); return; }
        if (_town.Phase == Town.Phases.Choosing && _town.Place is { Kind: PlaceKind.Dungeon } bound) Field.Expect(bound.To, bound.Part);
        if (_town.Press()) _director.Play(Confirm);
    }

    private void Back()
    {
        if (Camps) { _camp.Back(); return; }
        if (_director.Running) { _director.Cancel(); return; }
        if (_counter != null) { if (_counter.Back()) _director.Play(Leaves); return; }
        if (_tavern != null) { if (_tavern.Back()) _director.Play(Leaves); return; } // heard in the original
        if (_town.Back()) _director.Play(Leaves); // from the list of people (heard in the original)
    }

    /// <summary>A Tokyo establishment is entered from the street, and there is no square to go back to: there one cannot save.</summary>
    internal bool CanKeep => _town != null;

    internal void Keep() { Story.Save(new(_town.Map.Number), Story.Kept); _director.Play(Confirm); }

    /// <summary>A place, or whom to talk to, is being chosen: the list is on the left.</summary>
    internal bool Picks => _town != null && _tavern == null && _counter == null && _director is not { Running: true };

    /// <summary>One is in front of a counter.</summary>
    internal bool Trades => _counter != null;

    public override void _UnhandledInput(InputEvent e)
    {
        if (_town == null || _director.Naming || Fights) return;
        if (_camp?.Handle(e) == true) return;
        if (Chooses && Fingers.Camps(e)) { Camp(); return; }
        if (Picks && _menu?.Taps.Hear(e, GetViewport().GetVisibleRect().Size.Y / 240, (_, which) => { if (which != _town.Chosen) Move(which - _town.Chosen); }, (_, _) => Accept()) == true) return;
        if (_counter != null && _shop.Touches(e, PointShop, TapShop)) return;
        if (!_director.Running && _director.Touched(e, Move, Accept)) return;
        if (Fingers.Saves(e) && Chooses) Keep();
        if (Fingers.Eases(e) && Story.Ease()) _director.Play(Confirm);
        if (e.IsActionPressed("ui_accept")) Accept();
        else if (e.IsActionPressed("ui_cancel")) Back();
        else if (Fingers.Starts(e)) _mirror?.Strike();
        else if (Fingers.Way(e, "ui_down")) Move(1);
        else if (Fingers.Way(e, "ui_up")) Move(-1);
        else if (Fingers.Way(e, "ui_right")) Page(1);
        else if (Fingers.Way(e, "ui_left")) Page(-1);
        else if (Fingers.Leafs(e) is not 0 and var by) Leaf(by);
        else if (Fingers.Sorts(e)) Arrange();
        else if (Fingers.Compares(e)) Compare();
    }

    private async void TakePhoto(string file)
    {
        int wait = int.TryParse(Viewer.Argument("fotogrammi"), out int frames) ? frames : 4;
        for (int i = 0; i < wait; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(file);
        GD.Print($"città {_town.Map?.Number}, {_town.Phase}, voce {_town.Chosen} {_town.Place?.Name}{(_tavern == null ? "" : $", taverna {_tavern.Phase}")}, incarichi {Known()}, borsa {string.Join(' ', Story.Bag.Where(b => b.Value > 0).Select(b => $"{b.Key}x{b.Value}"))}; {_director.At}; passo {_steps}; ignoti {string.Join(",", _director.Stage.Unknown.Distinct().Select(c => c.ToString("X3")))}");
        Viewer.Close(GetTree());
    }
}

/// <summary>
/// What is in front of the town model: the name of the place, the places to go, what the chosen one looks like, and the question that scrolls at the bottom.
/// The positions are those of `place` in config/hud_layouts.txt, the lower screen shrunk and moved to the left.
/// </summary>
public partial class CityMenu : Control
{
    private static readonly Color Lively = new(0x5fe61eff);
    private readonly Town _town;
    private readonly string _question, _pictures;
    private readonly WindowBits _bits;
    private readonly GameText _large, _small;
    private readonly Dictionary<int, Texture2D> _loaded = new();

    public CityMenu() { }
    public CityMenu(Town town, string question, string folder, GameText large, GameText small) =>
        (_town, _question, _pictures, _bits, _large, _small, MouseFilter) =
        (town, question, Path.Combine(folder, "mikadomenu"), new WindowBits(folder), large, small, MouseFilterEnum.Ignore);

    public override void _Process(double delta) => QueueRedraw();

    internal Taps Taps { get; } = new();

    /// <summary>The part of the step already past, from whoever counts the steps.</summary>
    internal float Part { get; set; }
    private float _dropped, _shifted;
    internal void Before() => (_dropped, _shifted) = (_town.Strip.Drop, _town.Strip.Shift);
    private float Late(float was, float now) => Options.Fluid && Math.Abs(now - was) < 60 ? Mathf.Lerp(was, now, Part) : now;

    public override void _Draw()
    {
        Taps.Clear();
        if (_town == null || _town.Phase == Town.Phases.Gone) return;
        var size = GetViewportRect().Size;
        float zoom = size.Y / 240, wide = size.X / zoom;
        if (_town.Room == null && _town.Map is { } map)
        {
            DrawSetTransform(Vector2.Zero, 0, new Vector2(zoom, zoom));
            TitleStrip.Draw(this, _small, map.Name, _town.Title);
            if (_town.Lists) Places(zoom);
            if (_town.Strip.Open) Info(zoom, wide);
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        if (_town.Dark > 0) DrawRect(new Rect2(Vector2.Zero, size), new Color(0, 0, 0, _town.Dark));
    }

    /// <summary>A solid strip that fades to the right.</summary>
    internal static void Faded(CanvasItem on, float x, float y, float solid, float end, float high, Color color)
    {
        on.DrawRect(new Rect2(x, y, solid - x, high), color);
        var clear = color with { A = 0 };
        on.DrawPolygon(new[] { new Vector2(solid, y), new Vector2(end, y), new Vector2(end, y + high), new Vector2(solid, y + high) }, new[] { color, clear, clear, color });
    }

    private void Places(float zoom)
    {
        const float list = 0.75f, picture = 0.66f, words = 0.7f;
        DrawSetTransform(new Vector2(0, 20 - 10 * list) * zoom, 0, new Vector2(zoom, zoom) * list);
        double came = _town.Came + Part;
        float y = 14;
        for (int i = 0; i < _town.Places.Count; i++)
        {
            bool chosen = i == _town.Chosen, mine = chosen && _town.Points;
            float shown = Fluent.Of(k => Town.Row(i, k), came);
            string name = _town.Places[i].Name;
            if (_town.Phase == Town.Phases.Choosing) Taps.Put(new Transform2D(0, new Vector2(zoom, zoom) * list, 0, new Vector2(0, 20 - 10 * list) * zoom), new Rect2(0, y, 188, chosen ? 22 : 16), 0, i);
            if (mine)
            {
                Faded(this, 0, y, 168, 206, 22, Colors.Black);
                DrawPolygon(new[] { new Vector2(6, y + 6), new Vector2(12, y + 11), new Vector2(6, y + 16) }, new[] { Lively, Lively, Lively });
                _large.Draw(this, name, new Vector2(17, y + 3), _town.Phase == Town.Phases.Shutting ? Lively : Colors.White); // green only after the press
            }
            else
            {
                float at = chosen ? y + 6 : y;
                Faded(this, 0, at, 150, 188, 15, new Color(0.8f, 0.8f, 0.8f, 0.9f * shown));
                _small.Draw(this, name, new Vector2(13, at), new Color(0.18f, 0.18f, 0.18f, shown));
            }
            y += chosen ? 22 : 16;
        }
        if (_town.Place is not { } place) return;
        // In the game it comes in from the right; here it is on the left, and comes in from there.
        DrawSetTransform(new Vector2(5 - Fluent.Of(Town.Aside, came), 125) * zoom, 0, new Vector2(zoom, zoom) * picture);
        DrawRect(new Rect2(5, 5, 160, 97), new Color(0, 0, 0, 0.6f));
        DrawRect(new Rect2(0, 0, 162, 98), Colors.White);
        if (Picture(place.Picture) is { } view)
        {
            // The picture is 160 wide in a 128 texture: the missing column is in three small squares below.
            DrawTextureRectRegion(view, new Rect2(1, 1, 128, 96), new Rect2(0, 0, 128, 96));
            for (int i = 0; i < 3; i++) DrawTextureRectRegion(view, new Rect2(129, 1 + 32 * i, 32, 32), new Rect2(32 * i, 96, 32, 32));
        }
        DrawSetTransform(new Vector2(4, 195) * zoom, 0, new Vector2(zoom, zoom) * words);
        float tall = 30 * Fluent.Of(Town.Tall, came);
        DrawRect(new Rect2(0, 15 - tall / 2, 312, tall), new Color(0.9f, 0.89f, 0.9f, 0.94f));
        int row = 0;
        if (_town.Explains)
        foreach (string line in place.About.Split('\n')) _small.Draw(this, line, new Vector2(10, 1 + 14 * row++), new Color(0.18f, 0.18f, 0.18f));
        DrawSetTransform(Vector2.Zero, 0, new Vector2(zoom, zoom));
    }

    /// <summary>The question: the strip rises from below, and the text comes in from the right slowing down (the same as in battles and on the map, measured in the original here too).</summary>
    private void Info(float zoom, float wide)
    {
        DrawSetTransform(new Vector2(0, Late(_dropped, _town.Strip.Drop) * zoom), 0, new Vector2(zoom, zoom));
        _bits.Strip(this, wide);
        _small.Draw(this, _question, new Vector2(68 + Late(_shifted, _town.Strip.Shift) * wide / 400, 221), Colors.White);
    }

    private Texture2D Picture(int number)
    {
        if (_loaded.TryGetValue(number, out var known)) return known;
        string file = Path.Combine(_pictures, $"mikadoplace_{number:00}.png");
        return _loaded[number] = File.Exists(file) ? ImageTexture.CreateFromImage(Image.LoadFromFile(file)) : null;
    }
}
