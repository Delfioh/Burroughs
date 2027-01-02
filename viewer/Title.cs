using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>
/// L'avvio del gioco: l'avviso e il marchio (una scena sola, con la telecamera che gira), il lampo con cui nasce il titolo, poi il titolo
/// che gira in tondo coi personaggi, e il menu. Su uno schermo solo, il menu sta nel nero sotto il titolo, come in Pocky.
/// Tempi e scelte letti in 0x001E989C e 0x003BCBF8: A durante l'avviso sfuma in 10 passi e porta al lampo; il menu sale in 10 passi con
/// il lampo e risponde subito; una partita nuova sfuma nel bianco in 12, e porta all'evento e001_01.
/// La difficoltà non si sceglie qui: una partita nuova azzera tutto, quindi 0 (Prentice). 1 è Fellow, 2 Master, dalle impostazioni.
///   -- --passo=600               salta a quel passo (un trentesimo) dall'inizio
///   -- --titolo=cartella         dove la sonda ha scritto le scene (predefinita ../uscita/titolo)
///   -- --foto=file.png           salva un'immagine e chiude
///   -- --importa-salvataggio=f   "Import 3DS Save" takes this file instead of asking for one
///   -- --avvia                   preme A da solo finché comincia la partita, e la foto la fa la scena dopo
/// </summary>
public partial class Title : Node3D
{
    private const double Tick = 1 / 30.0;

    private FilmedScene[] _scenes;
    private int _scene = -1;
    private double _time;
    private Camera3D _camera;
    private const int Rise = 10, Skip = 10, Leave = 12;
    /// <summary>Il brano e i due suoni del menu, letti in 0x001E989C.</summary>
    private const int Theme = 0x001, Choice = 0x16C, Confirm = 0x16D;
    private TitleMenu _menu;
    private ColorRect _dark;
    private Control _sides;
    private LiveMist _mist;
    private Sounds _sounds;
    private CampMenu _camp;
    private bool _alone, _leaves;
    private double _fading, _fade, _shown;
    private Action _after;

    public override void _Ready()
    {
        AddChild(_camera = new Camera3D { KeepAspect = Camera3D.KeepAspectEnum.Height });
        AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black } });
        string folder = Where.Part("titolo");
        if (Importer.Needed) { AddChild(new Importer()); SetProcess(false); SetProcessUnhandledInput(false); return; }
        if (Where.Missing) { Trouble.Say(Where.Plea); SetProcess(false); SetProcessUnhandledInput(false); return; }
        try
        {
            _scenes = new[] { new FilmedScene(this, folder, "title_1", "title_1"), new FilmedScene(this, folder, "title_top1", "title_top"), new FilmedScene(this, folder, "title_top2", "title_top") };
            _sounds = Sounds.Of(this, Path.Combine(folder, "..", "suoni"));
            var over = new CanvasLayer();
            AddChild(over);
            over.AddChild(_menu = new TitleMenu(new GameText(Path.Combine(folder, "..", "interfaccia", "caratteri", "rodin_12_12.bcfnt")), TitleItem.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(folder, "TitleTable.tbb")))).ToArray()));
            _menu.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            // Il quadro del titolo è una lastra: oltre 16:9 se ne vede la fine.
            over.AddChild(_sides = new Control { MouseFilter = Control.MouseFilterEnum.Ignore });
            _sides.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            over.MoveChild(_sides, 0);
            AddChild(_mist = new LiveMist());
            _sides.Draw += () => Wings.Around(_sides, _sides.GetViewportRect().Size, _mist.GetTexture(), Wings.Juts);
            string all = Path.Combine(folder, "..");
            // Load e Audio Settings sono pagine del menu del campo, qui da sole.
            if (CampMenu.Fits(all)) over.AddChild(_camp = new CampMenu(all, sound => _sounds.Play(sound))
            {
                Opener = Enter, Imported = () => _menu.Resumes(), Darkens = Quiet, Tuned = () => Story.Tuned = true, Voiced = n => _sounds.Say(n), Naming = Directory.Exists(Path.Combine(all, "luoghi")) ? new PlaceTitles(Path.Combine(all, "luoghi")).Of : _ => "",
            });
            _menu.Tunes = _camp is { HasTones: true };
            _menu.Imports = _camp is { HasShelf: true } && !OS.HasFeature("android"); // there a chosen file is not a path that can be read
            over.AddChild(_dark = new ColorRect { Modulate = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore });
            _dark.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            GD.PrintErr($"Title not found: {e.Message}\nRun the probe first: dotnet run --project Burroughs.Probe -- <smt4-extract folder>");
            SetProcess(false);
            return;
        }
        if (Story.Saves().Count > 0) _menu.Resumes(); // 0x001E989C: con una partita salvata si comincia da lì
        if (OS.GetCmdlineUserArgs().Contains("--avvia")) _menu.Move(-_menu.Chosen);
        Turn(0);
        if (int.TryParse(Viewer.Argument("passo"), out int step)) Advance(step * Tick);
        Show();
        _alone = OS.GetCmdlineUserArgs().Contains("--avvia");
        if (!_alone && Viewer.Argument("foto") is { } photo) { SetProcess(false); TakePhoto(photo); }
    }

    private void Turn(int scene)
    {
        if (_scene >= 0) _scenes[_scene].Model.Visible = false;
        (_scene, _time) = (scene, 0);
        _scenes[scene].Model.Visible = true;
        if (scene > 0) _sounds.Music(Theme);
    }

    public override void _Process(double delta)
    {
        delta = Pace.Lived(delta);
        Advance(delta);
        if (_alone && _after == null) Accept();
        if (_after != null && (_fading += delta) >= _fade)
        {
            var next = _after;
            _after = null;
            _dark.Modulate = Colors.Transparent;
            next();
            if (!IsInsideTree()) return;
        }
        Show();
    }

    private void Advance(double seconds)
    {
        _time += seconds;
        _shown = _scene == 0 ? 0 : Math.Min(_shown + seconds, Rise * Tick);
        while (_time >= _scenes[_scene].Steps * Tick)
        {
            double left = _time - _scenes[_scene].Steps * Tick;
            if (_scene < _scenes.Length - 1) Turn(_scene + 1); // l'ultima gira in tondo
            _time = left;
            if (_scene == 1) _shown = Math.Min(left, Rise * Tick);
            else if (_scene == 2) _shown = Rise * Tick;
        }
    }

    private new void Show()
    {
        _sides.Visible = _scene > 0;
        // I colori delle quinte sono quelli del quadro com'era un fotogramma fa, senza le quinte stesse.
        var size = _sides.GetViewportRect().Size;
        float drawn = Math.Min(1, (400 + Wings.Juts * 2) * size.Y / 240 / size.X);
        _mist.Take(GetViewport().GetTexture(), new Rect2((1 - drawn) / 2, 0, drawn, 1));
        _menu.Visible = _scene > 0 && !_leaves && _camp is not { Opened: true };
        _menu.Modulate = new Color(1, 1, 1, (float)(_shown / (Rise * Tick)));
        if (_after != null) _dark.Modulate = new Color(1, 1, 1, (float)(_fading / _fade));
        _scenes[_scene].At(_time / Tick, _camera);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (_after != null || _scenes == null) return;
        if (_camp is { Opened: true }) { _camp.Handle(e); return; }
        if (_scene == 0 && Fingers.Point(e) is (_, Fingers.Touching.Down)) { Accept(); return; } // l'avviso: si tocca dovunque
        if (_menu.Visible && _menu.Taps.Hear(e, GetViewport().GetVisibleRect().Size.Y / 240, (_, which) => { if (which != _menu.Chosen) Move(which - _menu.Chosen); }, (_, _) => Accept())) return;
        if (e.IsActionPressed("ui_accept")) Accept();
        else if (_menu.Tweaks && e.IsActionPressed("ui_cancel")) { _sounds.Play(Choice); _menu.Tweaks = false; }
        else if (_menu.Visible && e.IsActionPressed("ui_down")) Move(1);
        else if (_menu.Visible && e.IsActionPressed("ui_up")) Move(-1);
    }

    private void Move(int by) { _menu.Move(by); _sounds.Play(Choice); }

    private void Accept()
    {
        if (_scene == 0) { Fade(Skip, Colors.Black, () => Turn(1)); return; }
        if (_menu.Tweaks)
        {
            if (!Options.Works(_menu.Chosen)) return;
            _sounds.Play(Confirm);
            if (Options.Turn(_menu.Chosen)) _menu.QueueRedraw(); else _menu.Tweaks = false;
            return;
        }
        if (!_menu.Works(_menu.Chosen)) return; // senza niente di salvato il gioco non apre Load, e non suona
        _sounds.Play(Confirm);
        if (_menu.Chosen == 0) Hushed(Colors.White, () => { Story.Begin(); GetTree().ChangeSceneToFile("res://Event.tscn"); });
        else if (_menu.Chosen == TitleMenu.Load) { if (_camp is { HasShelf: true }) _camp.Reclaim(); else Open(Story.Saves()[0].Game); }
        else if (_menu.Chosen == TitleMenu.Audio) _camp.Tune();
        else if (_menu.Chosen == _menu.Import) PickSave();
        else if (_menu.Chosen == _menu.Extras) _menu.Tweaks = true;
        else if (_menu.Chosen == _menu.Exit) Fade(Leave, Colors.Black, () => Viewer.Close(GetTree()));
    }

    private FileDialog _picker;

    /// <summary>Which save of the original to import: the system's own window where there is one. The file is only read.</summary>
    private void PickSave()
    {
        if (Viewer.Argument("importa-salvataggio") is { } given) { Receive(given); return; }
        if (_picker == null)
        {
            AddChild(_picker = new FileDialog { Access = FileDialog.AccessEnum.Filesystem, FileMode = FileDialog.FileModeEnum.OpenFile, UseNativeDialog = true, Title = "Choose a decrypted save (sdds4game1.sav)", Filters = new[] { "*.sav,*.bin;Saves", "*;All files" } });
            _picker.FileSelected += Receive;
        }
        _picker.PopupCentered(new Vector2I(700, 450));
    }

    private void Receive(string file)
    {
        if (_camp.Opened || _after != null) return;
        _camp.Receive(file);
    }

    /// <summary>Si comincia a giocare: la musica del titolo se ne va col buio.</summary>
    private void Hushed(Color to, Action then) { Quiet(); Fade(Leave, to, then); }
    private void Quiet() => _sounds.Music(0, 0, Burroughs.Events.EventStage.MusicEnds);

    private void Open(SavedGame saved)
    {
        _leaves = true;
        Hushed(Colors.Black, () => Enter(saved));
    }

    /// <summary>Il menu ha già spento lo schermo.</summary>
    private void Enter(SavedGame saved)
    {
        (_leaves, _dark.Color, _dark.Modulate) = (true, Colors.Black, Colors.White);
        Story.Resume(saved);
        GetTree().ChangeSceneToFile(Story.SceneOf(saved));
    }

    /// <summary>"load agb" e "audio rfa" nei copioni: le due pagine del titolo, coi tasti di "menu".</summary>
    internal bool Browse(Pilot pilot, bool audio)
    {
        if (_after != null || _scenes == null || _camp == null) return false;
        if (_scene == 0) { Accept(); return false; }
        return pilot.Keys(_camp, audio ? _camp.Tune : _camp.Reclaim);
    }

    /// <summary>"import aaa" in the scripts: the file is that of --importa-salvataggio.</summary>
    internal bool Brings(Pilot pilot)
    {
        if (_after != null || _scenes == null || _camp == null) return false;
        if (_scene == 0) { Accept(); return false; }
        return pilot.Keys(_camp, PickSave);
    }

    private int _browsed;

    /// <summary>Chi gioca da solo comincia da capo, o riapre il salvataggio più recente.</summary>
    /// <returns>Se ha scelto.</returns>
    internal bool Drive(bool resumes)
    {
        if (_after != null || _scenes == null || Pilot.Filmed && (_scene == 0 || _time < 7)) return false;
        if (_camp is { Opened: true })
        {
            if (!_camp.Listens) return false;
            if (_camp.Towards(Story.Saves()[0].Name) is not 0 and var by) _camp.Move(0, Math.Sign(by));
            else if (!Fingers.Tap(Touch.PadPart.A)) _camp.Accept();
            return _after != null;
        }
        // Prima di cominciare una persona scorre le voci, almeno una volta.
        if (Pilot.Human && _menu.Visible && _browsed < 2) { Move(_browsed++ == 0 ? 1 : -1); return false; }
        if (_menu.Visible && _menu.Chosen != (resumes ? TitleMenu.Load : 0)) { if (!Fingers.Tap(1)) _menu.Move(1); return false; }
        if (!Fingers.Tap(Touch.PadPart.A)) Accept();
        return _after != null && _scene > 0;
    }

    private void Fade(int steps, Color to, Action then)
    {
        _dark.Color = to;
        (_fading, _fade, _after) = (0, steps * Tick, then);
    }

    private async void TakePhoto(string file)
    {
        for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(file);
        GD.Print($"scena {_scene}, passo {_time / Tick:0}");
        Viewer.Close(GetTree());
    }
}

/// <summary>
/// Le voci in colonna nel nero sotto il titolo: chiare, verde quella scelta. L'ultima, per chiudere, non è del gioco: la aggiunge anche Pocky.
/// Spenta quella che qui non fa niente (contenuti aggiuntivi), e "Load Game" se non c'è niente da riaprire: il grigio è una scelta nostra.
/// </summary>
public partial class TitleMenu : Control
{
    private readonly GameText _text;
    private readonly TitleItem[] _items;
    internal Taps Taps { get; } = new();
    public int Chosen { get; private set; }
    public int Exit => _items.Length - 1;
    /// <summary>Anche questa è nostra (<see cref="Options"/>): apre un secondo elenco al posto del primo.</summary>
    public int Extras => _items.Length - 2;
    /// <summary>A save of the original to bring here: ours too.</summary>
    public int Import => _items.Length - 3;
    public bool Imports { get; set; }
    private bool _tweaks;
    public bool Tweaks { get => _tweaks; set { (_tweaks, Chosen) = (value, value ? 0 : Extras); QueueRedraw(); } }
    private string[] Lines => _tweaks ? Options.Lines : _items.Select(item => item.Name).ToArray();
    /// <summary>La seconda voce, "Load Game", e la terza.</summary>
    public const int Load = 1, Audio = 2;
    private bool _saved;
    /// <summary>Se dietro "Audio Settings" c'è la pagina.</summary>
    public bool Tunes { get; set; }
    public void Resumes() => (_saved, Chosen) = (true, Load);

    public bool Works(int i) => i == 0 || i == Exit || i == Extras || i == Import && Imports || i == Load && _saved || i == Audio && Tunes;

    /// <summary>Ours are more than the black under the title would hold: they start a little higher.</summary>
    private int Top => _tweaks ? 138 : 160;
    /// <summary>From one line to the next: seven have to fit between the title and the copyright.</summary>
    private int Apart => _tweaks ? 10 : 9;
    private double _since;

    /// <summary>While a pack is being read, its line changes by itself.</summary>
    public override void _Process(double delta)
    {
        if (!_tweaks || (_since += delta) < 0.25) return;
        _since = 0;
        QueueRedraw();
    }

    public TitleMenu() { }
    public TitleMenu(GameText text, TitleItem[] items) => (_text, _items, MouseFilter) = (text, items.Append(new TitleItem("Import 3DS Save", "")).Append(new TitleItem("Options", "")).Append(new TitleItem("Exit Game", "")).ToArray(), MouseFilterEnum.Ignore);

    public void Move(int by)
    {
        Chosen = Mathf.PosMod(Chosen + by, Lines.Length);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_items == null) return;
        float zoom = GetViewportRect().Size.Y / 240, middle = GetViewportRect().Size.X / zoom / 2;
        const float Small = 0.55f * 1.25f;
        var lines = Lines;
        Taps.Clear();
        if (_tweaks) DrawRect(new Rect2((middle - 105) * zoom, (Top - 4) * zoom, 210 * zoom, GetViewportRect().Size.Y), new Color(0, 0, 0, 0.85f)); // or the letters get lost in those of the title
        for (int i = 0; i < lines.Length; i++)
        {
            Taps.Put(Transform2D.Identity, new Rect2((middle - 70) * zoom, (Top + Apart * i) * zoom, 140 * zoom, Apart * zoom), 0, i);
            float dim = (_tweaks ? Options.Works(i) : Works(i)) ? 1 : 0.55f;
            DrawSetTransform(new Vector2((middle - _text.Width(lines[i]) * Small / 2) * zoom, (Top + Apart * i) * zoom), 0, new Vector2(zoom, zoom) * Small);
            _text.Draw(this, lines[i], Vector2.Zero, (i == Chosen ? new Color(0.36f, 0.95f, 0.12f) : new Color(0.9f, 0.9f, 0.9f)) * new Color(dim, dim, dim));
        }
        if (!_tweaks) return;
        // la versione, per sapere quale si sta provando
        string version = $"Burroughs {Options.Version}";
        DrawSetTransform(new Vector2((2 * middle - 6 - _text.Width(version) * Small * 0.8f) * zoom, 228 * zoom), 0, new Vector2(zoom, zoom) * Small * 0.8f);
        _text.Draw(this, version, Vector2.Zero, new Color(0.6f, 0.6f, 0.6f));
    }
}
