using System;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>
/// Un terminale: la sala, il viaggio e l'arrivo ripresi dalle tre telecamere del gioco, e l'elenco dei luoghi. Lo stato è in <see cref="Terminal"/>.
/// Ci si arriva dalla città (è lo zero) o da un punto di tipo 8 di una mappa; uscendo si rientra dove porta l'ultimo raggiunto (0x001DAE78).
/// Argomenti: --terminale=N, --visti=1,4, --bandiere=, --tasti= (g giù, s su, a conferma, b indietro, x salta, un punto per cinque passi), --passo=, --foto=.
/// </summary>
public partial class TerminalScene : Node3D
{
    private const double Tick = 1 / 30.0;
    private const int Choice = 0x16C, Confirm = 0x16D, Leaves = BattleMenu.Leaves, Theme = 0x1000058;
    /// <summary>Flynn, in piedi sulla pedana: è all'origine della sala, vestito com'è (0x001D9A3C).</summary>
    private Node3D _flynn;
    private AnimationPlayer _body;

    private Terminal _terminal;
    private Director _director;
    private FilmedScene[] _halls;
    private Camera3D _camera;
    private TerminalView _view;
    private double _time;
    private int _steps, _since;
    /// <summary>La sala e la ripresa a schermo: insieme alla telecamera cambia anche l'animazione della sala.</summary>
    private (FilmedScene, int) _shown;

    private (FilmedScene, float) _lit;

    public static string Folder => Where.Part("terminali");

    /// <summary>Ci si va, se la sonda l'ha preparato.</summary>
    public static bool Open(Node from, int number)
    {
        if (!GameFiles.Exists(Path.Combine(Folder, "terminali.txt"))) { GD.PrintErr("The terminals are missing: run the probe with --solo terminali."); return false; }
        Story.Terminal = number;
        from.GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Terminal.tscn");
        return true;
    }

    public override void _Ready()
    {
        AddChild(_camera = new Camera3D { KeepAspect = Camera3D.KeepAspectEnum.Height });
        AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black } });
        try
        {
            Story.Skip();
            if (int.TryParse(Viewer.Argument("terminale"), out int asked) && !Story.Playing) Story.Terminal = asked;
            foreach (string seen in (Viewer.Argument("visti") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)) Story.Terminals.Add(int.Parse(seen));
            AddChild(_director = new Director(Where.Data));
            TerminalSpot[] all;
            using (var table = new StreamReader(GameFiles.At(Path.Combine(Folder, "terminali.txt")))) all = TerminalSpot.Load(table);
            if (Story.TerminalName is { Length: > 0 } called) all = all.Select(t => t.Number == TerminalSpot.Named ? t with { Name = called } : t).ToArray();
            _halls = new[] { "terminal", "terminal2" }.Select(n => new FilmedScene(this, Folder, n, "ripresa_0", "ripresa_1", "ripresa_2")).ToArray();
            _terminal = new Terminal(Story.Terminal, all, Story.Terminals, Story.Flags.Contains) { Talks = () => _director.Running, Sound = _director.Play, Missing = Unbuilt };
            AddChild(_flashes = new Flashes(Path.Combine(Folder, "lampi")));
            _terminal.Strikes = _flashes.Strike;
            _director.Onward = true;
            _terminal.Play = n => _director.StartInTerminal(Folder, n, _terminal.Here.Name);
            var over = new CanvasLayer { Layer = 19 }; // sotto ai messaggi, che ci scrivono sopra
            AddChild(over);
            over.AddChild(_view = new TerminalView(_terminal, Where.Part("interfaccia")));
            _view.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            Stand();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException or IndexOutOfRangeException)
        {
            GD.PrintErr($"Terminal not found: {e.Message}\nRun the probe first: dotnet run --project Burroughs.Probe -- <smt4-extract folder> --solo terminali");
            SetProcess(false);
            return;
        }
        Story.Now.Deeds.Add(Deed.Facilities); // 0x001DB11C
        _director.Stage.Leave();
        _director.Stage.Cover(false);
        _director.Stage.Tune(Theme);
        _director.Listen();
        GD.Print($"terminale {_terminal.Here.Number} {_terminal.Here.Name}, si va a: {string.Join(", ", _terminal.Ways.Select(w => w.Name))}");
        if (int.TryParse(Viewer.Argument("passo"), out int step)) Skip(step);
        Show();
        if (Viewer.Argument("foto") is { } photo) { SetProcess(false); TakePhoto(photo); }
    }

    /// <summary>Un luogo che la sonda non ha ancora estratto: meglio dirlo prima di partire.</summary>
    private static bool Unbuilt(TerminalSpot to) => to.Town == null && !GameFiles.Exists(Path.Combine(Where.Part("luoghi"), $"m{to.Map:000}_{to.Part:00}.glb"));

    private void Stand()
    {
        string places = Where.Part("luoghi"), lights = Path.Combine(Folder, "luci.json");
        if (!GameFiles.Exists(lights) || !GameFiles.Exists(Path.Combine(places, "vesti.txt"))) { GD.PrintErr("Flynn is missing in the terminal: run the probe again with --solo terminali."); return; }
        AddChild(_flynn = Hero.Bare(places));
        var bones = GlbScene.Skeletons(_flynn).First();
        foreach (string piece in Hero.Pieces(places, Party.Hero?.Worn.Select(g => g.Id).ToArray() ?? Hero.Uniform)) Hero.Put(places, piece, bones);
        GlbScene.Shine(Json.ParseString(GameFiles.ReadAllText(lights)).AsGodotDictionary(), _flynn);
        _body = GlbScene.Player(_flynn);
        _body.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        _body.GetAnimation(Hero.Clip(Terminal.Rests)).LoopMode = Animation.LoopModeEnum.Linear;
        _terminal.Lasts = n => (int)Math.Round(_body.GetAnimation(Hero.Clip(n)).Length * 30);
        _terminal.Act = (n, from, blend) => { _body.Play(Hero.Clip(n), blend * Tick); if (from > 0 || blend == 0) _body.Seek(from * Tick, true); };
        _body.Play(Hero.Clip(Terminal.Rests));
        _body.Advance(0);
    }

    private Flashes _flashes;

    private void Skip(int steps)
    {
        string keys = Viewer.Argument("tasti") ?? "";
        _director.Silent = true;
        for (int k = 0; _steps < steps && _terminal.Phase != Terminal.Phases.Gone; k++)
        {
            char key = k < keys.Length ? keys[k] : '.';
            if (key == 'g') Move(1); else if (key == 's') Move(-1); else if (key == 'a') Accept(); else if (key == 'b') Back(); else if (key == 'x') _terminal.Hurry();
            for (int i = 0; i < (key == '.' ? 5 : 1) && _steps < steps; i++) { Step(); Show(); } // la telecamera si muove anche qui: certe figure ci si voltano
        }
        _director.Silent = false;
    }

    public override void _Process(double delta)
    {
        _time += Pace.Lived(delta);
        while (_time >= Tick && _terminal.Phase != Terminal.Phases.Gone) { _time -= Tick; Step(); }
        if (_terminal.Phase == Terminal.Phases.Gone) Depart(); else Show();
    }

    private void Step()
    {
        _steps++;
        var before = _terminal.Phase;
        _director.Step();
        _body?.Advance(Tick);
        _terminal.Step();
        _flashes.Step(_camera.GlobalPosition);
        if (before == Terminal.Phases.Activating && _terminal.Phase == Terminal.Phases.Travelling) Story.Now.Deeds.Add(Deed.Terminals); // 0x001DAB10
        if (before == Terminal.Phases.Travelling && _terminal.Phase == Terminal.Phases.Dimming && _terminal.Ways[_terminal.Chosen] is { Town: null } bound) Field.Expect(bound.Map, bound.Part);
        if (before == Terminal.Phases.Dimming && _terminal.Phase == Terminal.Phases.Arriving) GD.Print($"terminale {_terminal.Here.Number} {_terminal.Here.Name}, si va a: {string.Join(", ", _terminal.Ways.Select(w => w.Name))}");
    }

    private void Depart()
    {
        SetProcess(false);
        var here = _terminal.Here;
        if (here.Town is { } town) { Story.Town = town; GetTree().ChangeSceneToFile("res://City.tscn"); return; }
        (Story.Town, Story.Travel, Story.OnArrival, Story.Stepped, Story.Reopened) = (null, (here.Map, here.Part, here.Spot), null, true, false);
        GetTree().ChangeSceneToFile("res://Field.tscn");
    }

    private new void Show()
    {
        var hall = _halls[_terminal.Here.Other ? 1 : 0];
        foreach (var h in _halls) h.Model.Visible = h == hall;
        int shot = _terminal.Shot;
        if (_flynn != null) _flynn.Visible = _terminal.Seen;
        if (_shown != (hall, shot)) { hall.Turn(shot); (_shown, _since) = ((hall, shot), _steps); }
        // Sala ferma: gira in ciclo. Viaggio e arrivo si fermano in fondo.
        double now = shot == Terminal.Still ? (_steps - _since + _time / Tick) % hall.StepsOf(shot) : Math.Min(_terminal.Reel + _time / Tick, hall.StepsOf(shot) - 1);
        hall.At(now, _camera, shot);
        _flashes.Draw(_camera);
        if (_lit == (hall, _terminal.Light)) return;
        _lit = (hall, _terminal.Light);
        GlbScene.Set(hall.Model, "fill_diffuse", Vector3.One * _terminal.Light);
    }

    private void Move(int by)
    {
        int was = _terminal.Chosen;
        _terminal.Move(by);
        if (_terminal.Chosen != was) _director.Play(Choice);
    }

    private void Accept() { if (_director.Running) _director.Press(); else if (_terminal.Press() && _terminal.Phase != Terminal.Phases.Dimming) _director.Play(Confirm); }
    /// <summary>Qui, e solo qui, B manda avanti anche chi parla (0x001D9F24 lo accende entrando, 0x001DAE64 lo spegne uscendo).</summary>
    private void Back()
    {
        _terminal.Hurry();
        if (!_director.Running) { if (_terminal.Back()) _director.Play(Leaves); }
        else if (_director.Tells) _director.Press();
        else _director.Cancel(); // davanti a una scelta è il B di sempre
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (_terminal.Phase == Terminal.Phases.Travelling && (e.IsActionPressed("ui_down") || e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.X } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.X })) _terminal.Hurry();
        else if (Fingers.Way(e, "ui_down")) Move(1);
        else if (Fingers.Way(e, "ui_up")) Move(-1);
        else if (e.IsActionPressed("ui_accept")) Accept();
        else if (e.IsActionPressed("ui_cancel")) Back();
        else return;
        GetViewport().SetInputAsHandled();
    }

    private async void TakePhoto(string file)
    {
        await Viewer.Drawn(this);
        GetViewport().GetTexture().GetImage().SavePng(file);
        GD.Print($"terminale {_terminal.Here.Name}, {_terminal.Phase}, ripresa a {_terminal.Reel}, passo {_steps}; {_director.At}");
        Viewer.Close(GetTree());
    }

    private bool _gone;

    /// <summary>Il pilota: "viaggia N" ci va e scende; ogni altra riga fa uscire.</summary>
    private DialoguePage _told;
    private bool _backs;
    internal void Drive(Pilot pilot)
    {
        // Una frase con A e una con B: qui valgono tutti e due.
        if (_director.Stage.Message?.Page is { } page && page != _told) { (_told, _backs) = (page, !_backs); GD.Print($"[pilota] al terminale una frase con {(_backs ? "B" : "A")}"); }
        if (pilot.Talk(_director, _backs && _director.Tells ? Back : null) || !pilot.Beat()) return;
        if (!_terminal.Ready) return;
        if (pilot.Verb != "viaggia") { Back(); return; }
        if (_terminal.Here.Number == pilot.Number) { pilot.Done(); Back(); return; }
        int at = _terminal.Ways.ToList().FindIndex(w => w.Number == pilot.Number);
        if (at < 0 || _gone) { pilot.Fail($"non ci si va: {string.Join(", ", _terminal.Ways.Select(w => $"{w.Number} {w.Name}"))}"); return; }
        if (at != _terminal.Chosen) { Move(1); return; }
        _gone = _terminal.Blocked(_terminal.Ways[at]); // chiuso: si sente la frase, poi ci si ferma
        Accept();
    }
}

/// <summary>Il nome del luogo in alto e, sotto, la finestra con l'elenco di dove si può andare.</summary>
public partial class TerminalView : Control
{
    /// <summary>La finestra è dello schermo basso, dove sta in mezzo: da noi a sinistra, sotto alla barra del nome, per non coprire Flynn. Il posto è nostro.</summary>
    private const float Below = 12, Aside = -86, LowScreen = 320;
    private readonly Terminal _terminal;
    private readonly GameText _small;
    private readonly SortPanel _list;
    private readonly SpriteSheet _keys;

    public TerminalView() { }
    public TerminalView(Terminal terminal, string interfaces)
    {
        (_terminal, MouseFilter) = (terminal, MouseFilterEnum.Ignore);
        GameText Font(string name) => new(Path.Combine(interfaces, "caratteri", name + ".bcfnt"));
        (_small, _list) = (Font("rodin_14_14"), new SortPanel(interfaces, Font("rodin_14_14"), Font("rodin_12_12")));
        _keys = new SpriteSheet(Path.Combine(interfaces, "buttonhelp"));
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        if (_terminal == null) return;
        var size = GetViewportRect().Size;
        float zoom = size.Y / 240;
        DrawSetTransform(Vector2.Zero, 0, new Vector2(zoom, zoom));
        TitleStrip.Draw(this, _small, $"{_terminal.Here.Name} Terminal", _terminal.Title);
        // Il buio in cui comincia il viaggio è dello schermo di sopra: l'elenco resta.
        bool apart = _terminal.Phase == Terminal.Phases.Travelling;
        if (apart) Shade(size);
        if (_terminal.Listed)
        {
            DrawSetTransform(new Vector2(Aside, Below) * zoom, 0, new Vector2(zoom, zoom));
            _list.Draw(this, _terminal);
            if (!_terminal.Picked || apart || _terminal.Phase == Terminal.Phases.Dimming) // mentre Burroughs parla lì sotto c'è la sua finestra
            {
                var low = new Vector2((size.X / zoom - LowScreen) / 2, 0) * zoom;
                DrawSetTransform(low, 0, new Vector2(zoom, zoom));
                _keys.Draw(this, 0, new Rect2(4, 190, 312, 30));
                _keys.Draw(this, 1, Vector2.Zero);
                if (_terminal.Ready || _terminal.Picked) _small.Draw(this, _list.HelpOf(_terminal.Ways[_terminal.Chosen].Label), _keys.Place(29).Position, new Color(0x161111FF));
                if (apart) { if (_terminal.Skippable) Key(3, 13, SkipWord); }
                else if (_terminal.Phase == Terminal.Phases.Choosing) { Key(4, 12, ExitWord); Key(5, 11, OkWord); }
            }
        }
        if (!apart) Shade(size);
    }

    private const int ExitWord = 136, OkWord = 23, SkipWord = 68;
    /// <summary>Un tasto in fondo, nel suo posto da L ad A: Exit e OK scegliendo, Skip in viaggio (righe 0xA6 e 0x57 di ButtonHelpTable, 0x001DA25C e 0x001DAB34).</summary>
    private void Key(int place, int letter, int word)
    {
        var at = _keys.Place(17 + place).Position;
        var box = new Rect2(at, _keys.Laid(3).Size);
        foreach (int id in new[] { 2, 3 }) _keys.Draw(this, id, box);
        foreach (int id in new[] { 5, letter, word }) _keys.Draw(this, id, at);
    }

    private void Shade(Vector2 size)
    {
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        if (_terminal.Dark > 0) DrawRect(new Rect2(Vector2.Zero, size), new Color(0, 0, 0, _terminal.Dark));
    }
}
