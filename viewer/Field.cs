using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Field;
using Burroughs.Formats;
using Burroughs.Play;
using Label = Godot.Label;

namespace Burroughs.Viewer;

/// <summary>
/// Naraku a piedi: si cammina con le frecce, WASD o la levetta, Q ed E (o L e R) girano la telecamera, spazio (o Y) dà un colpo di
/// spada. Una porta e un forziere si aprono con Invio (o A), e così si prende un cristallo; davanti a un cunicolo o a un salto F (croce giù), davanti a un bordo R (croce su), poi
/// Invio per passare o Esc (B) per rinunciare. Toccare un nemico, o colpirlo, apre la battaglia; finita quella si torna qui, dove si era.
///   godot --path viewer Field.tscn
///   -- --zona=2                  quale, da 1 a 10
///   -- --da=x,y,z --verso=202    da dove si parte, e girati dove
///   -- --camera=156              dove guarda la telecamera
///   -- --vesti=420,540,660       che cosa porta addosso, con i numeri degli oggetti
///   -- --percorso=@3250;750:90  va dritto a quel punto (x;z), al massimo in 90 passi, e si ferma se comincia un evento
///   -- --percorso=su:30,dx:12    cammina da solo prima della foto, in passi da un trentesimo; anche su+dx, l, r, fermo, spada, caccia,
///                                a, b, csu e cgiu (la croce); leggi: sfoglia i messaggi finché l'evento non finisce
///   -- --mappa=36                quale mappa: 10 è Naraku, 36 il sogno
///   -- --arrivo=0                parte da un punto d'arrivo della tabella invece che da --da
///   -- --evento=e002_03          comincia con questo evento
///   -- --bandiere=22,23 --demoni=3   a che punto della storia si è, e quanti demoni ci seguono
///   -- --tasti=accept,torna      che cosa fare in battaglia se se ne incontra una: vedi Battle
///   -- --estoma=1                con Estoma Sword attiva: la spada caccia i nemici più deboli di Flynn
///   -- --premi=30:csu,50:a       preme quel tasto a quel passo, mentre gira davvero (su*20: venti passi); sempre: va avanti da solo negli eventi
///   -- --giri=2                  tornato dalla battaglia rifà il percorso, e può incontrarne un'altra
///   -- --nemici=5:4:13:275,-12,1251:126   sagoma, posa, passo della posa, dove, verso: fermi lì, per le foto. Senza, girano da soli
///   -- --seme=1                  i loro numeri casuali
///   -- --senza=nebbia,bagliore   per i confronti; anche tesori, filtro, figura, nemici, ombra, ambiente, diffusa, vaganti (restano le guardie)
///   -- --foto=file.png           salva un'immagine e chiude
/// </summary>
public partial class Field : Node3D
{
    private const double Tick = 1 / 30.0;

    private readonly StageGlow _glow = new();
    private Camera3D _camera, _boardCamera, _signCamera;
    private SubViewport _raised, _alone;
    private TextureRect _sheet;
    private Label _label;
    private Node3D _place;
    private Hero _figure;
    private Shade _shade;
    private bool _shades;
    private Herd _herd;
    private Prowlers _prowlers;
    private Ground _ground;
    private Walker _walker;
    private FieldCamera _eye;
    private int _map, _zone;
    private Maze[] _mazes = Array.Empty<Maze>();
    /// <summary>Il labirinto in cui si è, se la zona è un Dominio.</summary>
    private Maze _maze;
    private Barrier[] _barriers = Array.Empty<Barrier>();
    private ArrivalScene[] _arrivals = Array.Empty<ArrivalScene>();
    private Omen[] _omens = Array.Empty<Omen>();
    /// <summary>Il varco davanti a cui Burroughs sta chiedendo se passare.</summary>
    private Doorway _asked;
    /// <summary>Da quanti passi non ci si muove.</summary>
    private int _still;
    private Remarks _murmur;
    /// <summary>Si è appena tornati a camminare: Burroughs guarda se ha un'App da annunciare (0x001BB388).</summary>
    private bool _anew = true;
    /// <summary>La terza luce delle figure è finita sul pavimento: solo nel deserto del sogno.</summary>
    private bool _lent, _hidden;
    private double _passed;
    private bool _slash;
    private Press _press;
    private string _folder;
    private Doorways _doors;
    private Doorway[] _allDoors = Array.Empty<Doorway>();
    private Landing[] _landings = Array.Empty<Landing>();
    private PlaceTitles _titles;
    private Passage _passage;
    private Signs _signs;
    private Hoard _hoard;
    private Finding _finding;
    /// <summary>L'uscita per cui si sta andando, e da quanti passi. Il buio cresce come nei passaggi, e a buio pieno si va.</summary>
    private Doorway _leaving;
    private int _left;
    private const int Darkens = 17, DarkensSoon = 10;
    /// <summary>Il buio che c'è adesso: la luce torna un poco per passo, anche se il passaggio è finito.</summary>
    private float _dusk;
    private const float Reopens = 0.125f;
    private float _wakes = 0.1f;
    /// <summary>La seconda luce del gioco, quella che le porte delle botteghe spengono in dieci passi (0x0029C660) e che si riaccende in altrettanti (0x001B8FD4). Le due si moltiplicano: misurato in Pocky uscendo da un terminale.</summary>
    private float _second;
    private Trove _trove;
    private Fixtures _things;
    private Fixture[] _fixtures = Array.Empty<Fixture>();
    private Board[] _boards = Array.Empty<Board>();
    private Murmur[] _murmurs = Array.Empty<Murmur>();
    private LootPanel _loot;
    private PlaceTitle _title;
    private CampMenu _camp;
    private ColorRect _dark;
    private int _laps = int.TryParse(Viewer.Argument("giri"), out int laps) ? laps : 1;
    private Battle _battle;
    private Director _director;
    private Crowd _crowd;
    private MapPerson[] _people = Array.Empty<MapPerson>();
    private TbcrFile _routes;
    private DoorwayRule[] _rules = Array.Empty<DoorwayRule>();
    private Dictionary<uint, string> _lifts = new();
    private Peril[] _perils = Array.Empty<Peril>();
    /// <summary>La porta che si sta aprendo: fra quanti passi si sente, e che suono fa (0x00273530).</summary>
    private (int Left, int Sound) _swing;
    private Doorway _ridden;
    /// <summary>Quante bandiere c'erano l'ultima volta che si è guardato chi c'è e che cosa si può toccare.</summary>
    private int _flags;
    /// <summary>Cambia quando cambia ciò da cui dipendono i punti: le bandiere, e l'incarico in corso, che ferma la storia.</summary>
    private static int Stamp => Story.Flags.Version * 1000 + Story.Quests.Active;
    private CanvasLayer _stand;
    private readonly Dictionary<StageFigure, EnemySprite> _standing = new();
    private (float[] Fovs, float[][] Frames)? _film;
    private int _filmed;
    /// <summary>Il Guanto che esamina il posto: la ripresa, e il cartello con la griglia e la scheda, che è un modello solo.</summary>
    private (ScanShot Shot, FilmedScene Model)? _scan;
    private EncounterArea _area;
    /// <summary>Di che livello sono i nemici, in media, zona per zona: al pilota serve per sapere dove si cresce.</summary>
    private Func<Dictionary<int, double>> _strengths;
    private Func<Prowlers> _populate;
    private Sentry[] _guards = Array.Empty<Sentry>();
    /// <summary>Le guardie della storia, ognuna dov'è adesso.</summary>
    private IEnumerable<Sentry> _sentries => _guards.Select(Story.Now.Patrols.Placed);
    /// <summary>Chi si è appena toccato: la mappa è ferma finché la battaglia non è finita.</summary>
    private (Prowler Enemy, Opening First)? _met;
    private readonly List<Node> _asleep = new();
    /// <summary>Com'era tutto al passo prima: il gioco ne fa trenta al secondo, in mezzo si sfuma.</summary>
    private (Vector3 At, float Facing, Vector3 Eye, Vector3 Look) _before;

    public override void _Ready()
    {
        TreeExiting += () => Relief.Marked = false;
        Story.Now.Afoot(); // qui si arriva solo da un'altra schermata: fra una zona e l'altra si resta in questa
        AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black } });
        AddChild(_camera = new Camera3D { Near = FieldLook.Near, Far = FieldLook.Far, Fov = FieldCamera.FieldOfView });
        var under = new CanvasLayer { Layer = 0 };
        AddChild(under);
        under.AddChild(_glow);
        SubViewport Apart(int layer, out Camera3D camera)
        {
            var view = new SubViewport { TransparentBg = true, Size = (Vector2I)GetViewport().GetVisibleRect().Size, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            AddChild(view);
            view.AddChild(camera = new Camera3D
            {
                Near = FieldLook.Near, Far = FieldLook.Far, Fov = FieldCamera.FieldOfView, CullMask = 1u << layer - 1,
                Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.ClearColor },
            });
            // La finestra resta per tutta la partita: se non ci si stacca, tiene con sé ogni mappa visitata.
            var window = GetViewport();
            Action fit = () => view.Size = (Vector2I)window.GetVisibleRect().Size;
            window.SizeChanged += fit;
            view.TreeExiting += () => window.SizeChanged -= fit;
            return view;
        }
        var boards = _raised = Apart(Signs.Layer, out _boardCamera);
        _glow.Spare((_alone = Apart(Signs.Alone, out _signCamera)).GetTexture());
        _camera.CullMask &= ~_boardCamera.CullMask;
        var sheet = _sheet = new TextureRect { Texture = boards.GetTexture(), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = Control.MouseFilterEnum.Ignore };
        sheet.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var middle = new CanvasLayer { Layer = 1 };
        AddChild(middle);
        middle.AddChild(sheet);
        var over = new CanvasLayer { Layer = 2 };
        AddChild(over);
        over.AddChild(_dark = new ColorRect { Color = new Color(0, 0, 0, 0), MouseFilter = Control.MouseFilterEnum.Ignore });
        _dark.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        over.AddChild(_label = new Label { Position = new Vector2(16, 12) });
        _label.AddThemeColorOverride("font_outline_color", Colors.Black);
        _label.AddThemeConstantOverride("outline_size", 5);

        _map = int.TryParse(Viewer.Argument("mappa"), out int map) ? map : 10;
        _zone = int.TryParse(Viewer.Argument("zona"), out int z) ? z : _map == 10 ? 2 : 1;
        string folder = Where.Part("luoghi");
        if (Story.Travel is { } bound) Expect(bound.Map, bound.Part); // mentre qui sotto si leggono le tabelle
        else if (Story.Place is { } back) Expect(back.Map, back.Part);
        try
        {
            Story.Skip();
            Learn(folder);
            string shared = Path.Combine(folder, "..", "interfaccia"), font = Path.Combine(shared, "caratteri", "rodin_12_12.bcfnt");
            if (GameFiles.Exists(font))
            {
                Unfold(folder, shared, over);
                over.AddChild(_title = new PlaceTitle(new GameText(Path.Combine(shared, "caratteri", "rodin_14_14.bcfnt"))));
                _title.SetAnchorsPreset(Control.LayoutPreset.FullRect);
                over.AddChild(_loot = new LootPanel(shared, Thing.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(folder, "ItemTable.tbb"))))));
                _loot.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            }
            string all = Path.Combine(folder, "..");
            if (CampMenu.Fits(all)) over.AddChild(_camp = new CampMenu(all, sound => _director?.Play(sound)) 
            {
                Paces = true,
                Changed = () => Clothe(folder), Storable = () => CanKeep, Keeper = Store, Opener = Reopen,
                Naming = _titles.Of,
            });
            if (GameFiles.Exists(Path.Combine(all, "eventi", "comandi.txt")))
            {
                AddChild(_director = new Director(all));
                if (_camp != null) (_camp.Board, _camp.Papers, _camp.Teller, _camp.Voices) = (_director.Stage, _director.Papers, _director, (_director.Utter, _director.Hush));
                if (Remarks.Fits(shared)) over.AddChild(_murmur = new Remarks(shared, _director.Utter, _director.Hush));
                if (_murmur != null && _camp != null) over.MoveChild(_murmur, _camp.GetIndex()); // il menu le sta davanti: nel gioco sono su due schermi
                Hearken(all);
                Lend(_director.Stage);
                _director.Stage.Place = (map, part, place) => { if (Spot(map, part, place) is { } spot) Settle(spot); };
                _director.Stage.Filming = () => _film is { } film && _filmed < film.Frames.Length;
                AddChild(_stand = new CanvasLayer { Layer = -1 }); // sopra il mondo, sotto bagliore e filtro
                var bar = new CanvasLayer { Layer = 1 }; // davanti anche a bagliore e filtro, che sono del luogo in cui si cammina
                AddChild(bar);
                bar.AddChild(new Barroom(all, _director.Stage));
            }
            if (Story.Travel is { } to) (_map, _zone) = (to.Map, to.Part);
            if (Story.Place is { } kept) (_map, _zone) = (kept.Map, kept.Part);
            Unearth();
            Enter(folder);
            if ((Story.Travel?.Place ?? (int.TryParse(Viewer.Argument("arrivo"), out int entry) ? entry : null)) is { } at && Spot(_map, _zone, at) is { } spot) Settle(spot);
            if (Story.Place is { At: { } saved } was) { Settle(new(saved[0], saved[1], saved[2]), was.Facing); _storey = was.Floor; _eye = new FieldCamera(_ground, _walker, was.Eye, Story.Now.Zoom); }
            if (Story.Place == null && Numbers("posto") is { Length: 4 } put) Settle(new(put[0], put[1], put[2]), put[3]); // --posto=x,y,z,giro
            bool back = Story.Place != null;
            Story.Place = null;
            string script = Story.OnArrival ?? Viewer.Argument("evento");
            bool came = Story.Travel != null, stepped = Story.Stepped;
            bool loaded = Story.Reopened;
            Story.Stepped = Story.Reopened = false;
            (Story.Travel, Story.OnArrival) = (null, null);
            if (script == Burroughs.Viewer.City.Settles && _director != null) _director.StartOnMap(_folder, script); // si torna da una sfida presa in un'associazione
            else if (script != null && _director?.Knows(script) == true) Launch(script);
            else if (!Study() && !Summon() && (came || back))
            {
                // La mappa si riaccende a passi. Il nome lo dice solo a chi arriva da un'altra parte, come da un terminale (0x001B8544, 0x001B8DEC); chi torna al punto di prima salta quella riga (0x001B836C), e in Pocky uscendo da bar e botteghe non esce.
                // Caricata una partita (misurato in Pocky, dal titolo): il nome è già al suo posto, e la seconda luce sale di un ottavo a passo, due passi dopo la prima.
                (_dusk, _second, _wakes) = loaded ? (1, 1 + 2 * Reopens, Reopens) : (1, stepped ? 1 : 0, 0.1f);
                if (came || loaded) Greet(loaded ? -1 : 0, there: loaded);
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            _label.Text = $"Place not found: {e.Message}\nRun the probe first: dotnet run --project Burroughs.Probe -- <smt4-extract folder>";
            GD.PrintErr(_label.Text);
            SetProcess(false);
            return;
        }
        if (Tours(Viewer.Argument("giro-luoghi")) || Cues(Viewer.Argument("giro-inneschi"))) return;
        Remember();
        Wander();
        Draw(1);
        if (_met != null) { Fight(); if (Viewer.Argument("tasti") != null) return; }
        if (Viewer.Argument("foto") is { } photo) { SetProcess(false); TakePhoto(photo); }
    }

    /// <summary>La passeggiata chiesta con --percorso.</summary>
    private void Wander()
    {
        if (Viewer.Argument("estoma") != null) { Party.Gather(); Story.Now.Brandish(); }
        foreach (string step in (Viewer.Argument("percorso") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = step.Split(':');
            var keys = parts[0].Split('+');
            int turn = (keys.Contains("r") ? 1 : 0) - (keys.Contains("l") ? 1 : 0);
            var stick = new System.Numerics.Vector2((keys.Contains("dx") ? 1 : 0) - (keys.Contains("sx") ? 1 : 0), (keys.Contains("su") ? 1 : 0) - (keys.Contains("giu") ? 1 : 0));
            _slash = keys.Contains("spada");
            _press = (keys.Contains("a") ? Press.Act : 0) | (keys.Contains("b") ? Press.Back : 0) | (keys.Contains("csu") ? Press.Up : 0) | (keys.Contains("cgiu") ? Press.Down : 0) | (keys.Contains("csx") ? Press.Left : 0) | (keys.Contains("cdx") ? Press.Right : 0);
            _grip = keys.Contains("r") && keys.Contains("l");
            for (int i = 0; i < int.Parse(parts[1], CultureInfo.InvariantCulture) && _met == null; i++)
            {
                if (keys.Contains("caccia")) stick = Hunt();
                if (parts[0].StartsWith('@'))
                {
                    var to = parts[0][1..].Split(';').Select(n => float.Parse(n, CultureInfo.InvariantCulture)).ToArray();
                    var way = new System.Numerics.Vector2(to[0] - _walker.Body.X, to[1] - _walker.Body.Z);
                    if (way.Length() < 25 || _director is { Running: true }) break;
                    float angle = Mathf.DegToRad(_eye.Angle) - MathF.Atan2(way.X, way.Y);
                    stick = new(MathF.Sin(angle), MathF.Cos(angle));
                }
                if (keys.Contains("leggi"))
                {
                    if (_director is not { Running: true }) break;
                    _press = (_director.Stage.Message != null || _director.Stage.Sheet != null || _director.Stage.Ended != null) && i % 12 == 0 ? Press.Act : 0;
                }
                Story.Elapse(Tick);
                Step(stick, turn);
                Animate(Tick);
            }
        }
    }

    /// <summary>
    /// Dalla mappa alla battaglia l'ultima immagine si scioglie sul campo (<see cref="Melt"/>). Al ritorno la zona ricomincia:
    /// Flynn e la telecamera dov'erano, i nemici tutti nuovi e per due secondi ciechi. Misurato in Pocky, vinta o fuggita è uguale.
    /// </summary>
    private void Fight() => Trouble.Watch(FightNow());
    private async System.Threading.Tasks.Task FightNow()
    {
        var (enemy, first) = _met!.Value;
        if (!_dared) _sounds?.Play(Caught); // chi si tocca, guardie comprese (0x001BB460); uno scontro voluto da uno script comincia zitto
        bool woven = _above != null;
        if (!woven) { await Viewer.Drawn(this); Weave(); }
        var above = _above;
        _above = null;
        foreach (var child in GetChildren())
        {
            if (child == above || child == _battle) continue;
            if (child is Node3D { Visible: true } a) { a.Visible = false; _asleep.Add(a); }
            else if (child is CanvasLayer { Visible: true } b) { b.Visible = false; _asleep.Add(b); }
            else if (child is SubViewport c) c.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled; // se no segni e ombre della mappa si ridisegnano per tutta la battaglia
        }
        // Un nemico della storia ha già il suo incontro; quello prenotato aspetta il prossimo qualunque.
        bool booked = !enemy.Staged && Story.Ambush > 0;
        var call = new Battle.Challenge(booked ? Story.Ambush : enemy.Encounter, enemy.Post is { Stops.Count: > 0 } tours ? Story.Now.Patrols.Current(tours).Backdrop : Stage(), first, Return, Event: booked || enemy.Staged) { Area = _area };
        // Uno scontro voluto da uno script riparte da prima dello script: 045 va dritto alla battaglia (0x0026FBD0).
        if (!_dared || _kept == null) Snap();
        _dared = false;
        if (booked) Story.Ambush = 0;
        GD.Print($"battaglia: gruppo {call.Group}{(call.Event ? " della storia" : "")}, comincia {first}, fondale {call.Backdrop}, Flynn a {_walker.Shown}");
        if (_battle == null)
        {
            _battle = new Battle();
            _battle.Begin(call);
            AddChild(_battle);
        }
        else _battle.Begin(call);
        for (int i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); // il tempo di caricare non conta
        Memory.Tidy();
        if (woven) above.Yield(_battle.ReadyAt); else above.Go(_battle.ReadyAt);
    }

    /// <summary>L'immagine ferma che si scioglierà nella battaglia: la mette chi tocca un nemico, o lo script della scena (030).</summary>
    private Melt _above;

    /// <summary>Lo script ha lasciato lo schermo chiuso: la mappa non torna, e la battaglia si schiarisce da lì (<see cref="Melt(Color)"/>). Se l'immagine l'ha già fermata lui, si scioglie quella.</summary>
    private void Shut(EventStage stage)
    {
        if (stage.Curtain >= 1 && _above == null) AddChild(_above = new Melt(stage.White ? Colors.White : Colors.Black));
        stage.Cover(false);
    }

    /// <summary>Lo chiede uno script (030, 275), un passo dopo aver cominciato. Se vuole la mappa sola, la scena si fa da parte per il fotogramma della foto.</summary>
    private async System.Threading.Tasks.Task Weave(bool whole)
    {
        if (whole || Viewer.Blind) { Weave(); _above.Go(int.MaxValue, Melt.Scripted); return; }
        _above?.QueueFree();
        var above = _above = new Melt((Texture2D)null, Path.Combine(_folder, "..", "interfaccia", "common"));
        AddChild(above);
        above.Go(int.MaxValue, Melt.Scripted);
        _director.Bare(true);
        await Viewer.Drawn(this);
        above.Freeze(ImageTexture.CreateFromImage(GetViewport().GetTexture().GetImage()));
        _director.Bare(false);
    }

    private void Weave()
    {
        _above?.QueueFree();
        var still = Viewer.Blind ? null : ImageTexture.CreateFromImage(GetViewport().GetTexture().GetImage());
        AddChild(_above = new Melt(still, Path.Combine(_folder, "..", "interfaccia", "common")));
    }

    private void Return(Battle.Ending ending) => Return(ending, false);

    private void Return(Battle.Ending ending, bool revived)
    {
        if (ending == Battle.Ending.Lost && Lose()) return;
        foreach (var node in _asleep) { if (node is Node3D a) a.Visible = true; else if (node is CanvasLayer b) b.Visible = true; }
        _asleep.Clear();
        if (ending == Battle.Ending.Lost) Arrive(); // senza Caronte: si ricomincia dal centro
        _unsaved = true;
        Story.Now.Beaten.UnionWith(Story.Fallen);
        if (_director != null) foreach (int demon in Story.Fallen) Story.Quests.Slay(demon, _director.Stage.Quests.Values);
        Story.Fallen.Clear();
        if (ending == Battle.Ending.Won && _slain > 0) Story.Flags.Add(_slain);
        _slain = 0;
        if (_outside is { } door && door.Map == _map && door.Part == _zone && (_always || ending != Battle.Ending.Won)) { Withdraw(door); GD.Print($"davanti a {door.Id:x8}: {_figure.Position}, verso {_figure.RotationDegrees.Y:0}"); }
        _outside = null;
        Populate();
        _camera.MakeCurrent();
        _figure.Walk(false);
        (_met, _passed, _slash, _press) = (null, 0, false, Press.None);
        Remember();
        Draw(1);
        if (Pilot.Now is { Lifted: true }) Party.Rest();
        Story.Now.Afoot();
        GD.Print($"di nuovo sulla mappa, Flynn a {_walker.Shown}, telecamera {_eye.Angle}");
        if (Story.Blanched) { Story.Blanched = false; _director?.Stage.Blanch(); }
        var (sequel, lord) = (ending == Battle.Ending.Won ? Story.Sequel : null, _lordly);
        _lordly = false;
        Story.Sequel = null;
        if (_director != null && Story.Quests.Tried(_director.Stage.Quests) is { } tried)
        {
            Story.AfterBattle = null;
            Story.Quests.Passed = ending == Battle.Ending.Won;
            GD.Print($"sfida {tried.Number} {tried.Name}: {(Story.Quests.Passed ? "riuscita" : "fallita")}");
            _director.StartOnMap(_folder, "scr_sbq_sysbtl");
        }
        else if (ending == Battle.Ending.Bereft)
        {
            // Lo script dice com'è andata e rimette le cose a posto; senza, l'incarico si lascia e basta.
            Story.AfterBattle = null;
            if (_director?.Stage.Quests.GetValueOrDefault(Story.Quests.Active)?.Mourns is { } mourns && _director.Knows(mourns)) { Story.Quests.Escorted = null; _director.Start(mourns); }
            else Story.Quests.Abandon();
        }
        else if (lord && ending == Battle.Ending.Won && _den != null) Claim();
        else if (sequel != null && _director != null) _director.Start(sequel);
        else if (Story.AfterBattle is { } next && _director?.Knows(next) == true) { Story.AfterBattle = null; _director.Start(next); }
        else if (_director != null && Story.Quests.Hunted(_director.Stage.Quests.Values) is { } hunt && GameFiles.Exists(Path.Combine(_folder, "mapsys_scr.bf")))
        {
            // Una caccia finita la chiude lo script della mappa, appena si torna.
            Story.Quests.Active = hunt.Number;
            _director.StartOnMap(_folder, "scr_sbq_hunt_clear");
            GD.Print($"caccia finita: {hunt.Number} {hunt.Name}");
        }
        else if (_director != null && revived && Charon.Collects(Story.Debt, Raised(Charon.Coins)) is { } asks && GameFiles.Exists(Path.Combine(_folder, "..", "battaglia", "risultati", "Result.bf")))
            _director.StartInBattle(Path.Combine(_folder, "..", "battaglia", "risultati", "Result"), asks);
        else Summon();
        if (--_laps <= 0) return;
        Wander();
        if (_met != null) Fight();
    }

    private bool _lost, _unsaved = true;
    /// <summary>Com'era tutto, e dov'era Flynn, l'ultima volta che ha toccato un nemico o fatto partire un evento.</summary>
    private SavedGame _kept;
    private bool _dared;

    /// <summary>La bandiera di chi si sta combattendo: si alza se si vince, e lui non torna più.</summary>
    private int _slain;
    /// <summary>Chi si è toccato, mentre parla lo script che viene prima della battaglia.</summary>
    private (Prowler Enemy, Opening First)? _waiting;

    /// <summary>
    /// Toccato un nemico (0x002D2B2C). Chi è di guardia può avere uno script prima della battaglia e uno dopo; quello di prima può anche chiedere un'altra battaglia:
    /// chi conta le salme di Shinjuku, all'ultima, ne mette davanti una peggiore.
    /// </summary>
    private void Meet(Prowler enemy, Opening first)
    {
        Unharmed();
        _slain = enemy.Post?.Beaten ?? 0;
        if (enemy.Post is not { } post || _director == null) { _met = (enemy, first); return; }
        if (post.Afterwards is { } later && _director.Knows(later)) Story.Sequel = new(int.Parse(later[1..4]), Name: later);
        if (post.Ahead is not { } ahead || !_director.Knows(ahead)) { _met = (enemy, first); return; }
        GD.Print($"evento {ahead} prima della battaglia, Flynn a {_walker.Shown}");
        _figure.Walk(false);
        Launch(ahead);
        (_waiting, _dared) = ((enemy, first), true);
        _sounds?.Play(Caught);
    }

    /// <summary>La fotografia a cui si torna perdendo: prima di ogni incontro e di ogni evento (0x00276488, 0x002760BC).</summary>
    private void Snap()
    {
        if (!Story.Underway) return;
        Party.Gather();
        var at = _walker.Body;
        _kept = Story.Record(new(null, _map, _zone, new[] { at.X, at.Y, at.Z }, _walker.Facing, _eye.Angle, Storey));
    }

    private void Launch(string script)
    {
        Snap();
        _director.Start(script);
    }

    /// <summary>
    /// Persa: sul fiume c'è Caronte, o la seconda volta i due carcerieri, e il conto da pagare lo decide il loro script (0x00335B84). Chi torna
    /// indietro ritrova tutto com'era prima della battaglia.
    /// </summary>
    private bool Lose()
    {
        string scripts = Path.Combine(_folder, "..", "battaglia", "risultati"), script = Story.Defeats > 0 && !Raised(Charon.Warned) ? "level_event" : "gameover";
        if (_director == null || _kept == null || !GameFiles.Exists(Path.Combine(scripts, script + ".bf"))) return false;
        Story.Defeats++;
        Story.Rewind(_kept);
        (Story.Sequel, Story.AfterBattle, _lost, _passed, _press) = (null, null, true, 0, Press.None);
        Story.Fallen.Clear();
        _director.Ferry();
        _director.Stage.Verdict = script == "level_event" ? 1 : null;
        _director.StartInBattle(Path.Combine(scripts, script), script == "gameover" ? "initialize" : script);
        GD.Print($"sconfitta {Story.Defeats}: {script}");
        return true;
    }

    private void GoBack()
    {
        if (_kept.Place is not { At: { } at } was) return;
        if ((was.Map, was.Part) != (_map, _zone)) Move(was.Map, was.Part);
        Settle(new(at[0], at[1], at[2]), was.Facing);
        _storey = was.Floor;
        _eye = new FieldCamera(_ground, _walker, was.Eye, Story.Now.Zoom);
    }

    /// <summary>Un tempo della sconfitta: la mappa è spenta, si ascolta e si risponde.</summary>
    private void Beyond(double delta)
    {
        _passed = Math.Min(_passed + Pace.Lived(delta), Tick * 5);
        for (; _passed >= Tick; _passed -= Tick)
        {
            if (_press.HasFlag(Press.Act)) _director.Press();
            _press = Press.None;
            if (_director.Step()) continue;
            _lost = false;
            bool back = _director.Stage.Verdict == 1;
            _director.Stage.Verdict = null;
            _director.Ferry();
            GD.Print($"Caronte: {(back ? "si torna indietro" : "è finita")}, debito {Story.Debt}, soldi {Story.Macca}");
            if (back) { _director.Stage.Leave(); _director.Stage.Cover(false); GoBack(); Return(Battle.Ending.Fled, true); return; }
            Story.Leave();
            SetProcess(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Title.tscn");
            return;
        }
    }

    /// <summary>Salva, se si può: non durante un evento. Nei Dominii sì, e si riprende dallo stesso punto (provato in Pocky, anche in quelli a caso).</summary>
    internal void Keep(string name)
    {
        if (Store(name) && name == Story.Kept) _title?.Announce("Game saved.", 0, 60);
    }

    /// <summary>Si sta passando una porta, uscendo o frugando: lì il menu non si apre e non si salva (anche il gioco guarda se c'è altro in corso, 0x001BB304).</summary>
    private bool Crossing => _passage != null || _leaving != null || _due != null || _finding != null || _ordeal != null || _sight != null || Studying;
    internal bool CanKeep => !Crossing && _met == null && _director is not { Running: true } && Story.Playing;

    private bool Store(string name)
    {
        if (!CanKeep) return false;
        var at = _walker.Body;
        return Story.Save(new(null, _map, _zone, new[] { at.X, at.Y, at.Z }, _walker.Facing, _eye.Angle, Storey), name);
    }

    /// <summary>Si lascia questa partita per un'altra. Da qui in poi il mondo di prima non deve più muoversi: scriverebbe in quella nuova.</summary>
    private void Reopen(SavedGame saved)
    {
        SetProcess(false);
        SetProcessUnhandledInput(false);
        Story.Resume(saved);
        GetTree().ChangeSceneToFile(Story.SceneOf(saved));
    }

    private bool Hunting(int quest) => Story.Quests.Is(quest, 1) && !(_director?.Stage.Quests.TryGetValue(quest, out var q) == true && Story.Quests.Caught(q));

    /// <summary>Uno script vuole una battaglia: chi c'è davanti lo sa lui.</summary>
    private void Challenge()
    {
        // Lo script finisce spesso a sipario chiuso: sopra la battaglia non deve restare.
        _director.Stage.Leave();
        Shut(_director.Stage);
        _met = (new Prowler { Encounter = Story.Duel, Staged = true }, Opening.Drawn);
        Story.Duel = 0;
        _dared = true;
        bool fell = _caller?.Kind == DoorwayKind.Hole; // dopo un buco ci si ritrova sempre fuori (0x002706E8)
        (_outside, _always) = (_director.Stage.After == EventStage.Footing.Here && !fell ? null : _caller, fell || _director.Stage.After == EventStage.Footing.Outside);
        _caller = _trodden = null;
    }

    /// <summary>Il punto che ha fatto partire lo script di adesso, e quello davanti a cui ci si ritrova dopo il suo scontro (<see cref="EventStage.Footing"/>).</summary>
    private Doorway _caller, _outside;
    private bool _always;

    private void Withdraw(Doorway door) => Settle(door.At + Turn.Forward(door.Facing) * 250, door.Facing + 180);

    /// <summary>
    /// Entrando in una zona o tornando da una battaglia, chi ha raccolto tre demoni ha finito il secondo incarico, e Hope chiama (0x001B8EE8: bandiera 24
    /// accesa e 26 spenta, almeno tre in 0x002A8A1C, dove Flynn non si conta). Se non chiama nessuno, può esserci una scena che aspettava qualcuno proprio qui.
    /// </summary>
    private bool Summon()
    {
        if (_director == null || _sight != null || Studying) return false;
        string scene = Raised(24) && !Raised(26) && Party.Followers >= 3 ? "e014_01"
            : Story.Underway ? _arrivals.FirstOrDefault(a => a.Map == _map && a.Part == _zone && a.Holds(Raised))?.Script : null;
        if (scene == null || !_director.Knows(scene)) return Warn();
        Launch(scene);
        return true;
    }

    /// <summary>Se non c'è altro, Burroughs avverte di chi aspetta lì (0x001B9344, 0x001BF814).</summary>
    private bool Warn()
    {
        if (!Story.Underway || Wide) return false;
        bool guards = _prowlers?.All.Any(p => p.Post != null) == true;
        var omen = _omens.FirstOrDefault(o => (_maze != null ? o.Domain == _maze.Number : o.Domain == 0 && o.Map == _map && o.Part == _zone) && o.Holds(Raised, Taken, guards));
        int last = Story.Now.Warned;
        Story.Now.Warned = omen?.Row ?? -1;
        if (omen == null || omen.Row == last || !GameFiles.Exists(Path.Combine(_folder, "mapsys_scr.bf"))) return false;
        _figure.Walk(false);
        _director.StartOnMap(_folder, "scr_boss_warning");
        GD.Print($"avviso di Burroughs, riga {omen.Row}");
        return true;
    }

    private bool Taken(int quest) => Story.Quests.Is(quest, 1);

    /// <summary>La storia ferma i nemici di Naraku finché Burroughs non ha spiegato come si combatte (bandiera 23, 0x00208EC0).</summary>
    private bool Asleep => Story.Underway && _map == 10 && !Raised(23);

    private void Populate()
    {
        if (Asleep) return;
        _wanderers = _wander?.Invoke();
        if (Wide) { Show(); return; }
        _herd.Clear();
        _prowlers = _populate?.Invoke();
        if (_prowlers == null) return;
        _herd.Warm(_prowlers.All);
        _herd.Follow(_prowlers.All);
        Muster();
    }

    /// <summary>La battaglia si prepara adesso, che lo schermo è nero o si è appena tornati da un'altra, e non quando si tocca un nemico.</summary>
    private void Muster()
    {
        if (Stage() is not { } stage) return;
        if (_battle == null)
        {
            AddChild(_battle = new Battle { Idle = true });
            _camera.MakeCurrent();
        }
        _battle.Foresee(stage, _prowlers.All.Select(e => e.Encounter));
    }

    private void Arrive()
    {
        var from = Numbers("da");
        _walker = new Walker(from.Length == 3 ? new System.Numerics.Vector3(from[0], from[1], from[2]) : Middle(), Numbers("verso").FirstOrDefault(), Wide);
        _eye = new FieldCamera(_ground, _walker, Viewer.Argument("camera") == null && Wide ? 180 : Numbers("camera").FirstOrDefault(), Story.Now.Zoom);
    }

    /// <summary>Ciò che vale per tutte le zone: i passaggi, gli arrivi, i nomi.</summary>
    private void Learn(string folder)
    {
        _folder = folder;
        string doors = Path.Combine(folder, "MapHaichiTable.tbb");
        _titles = new PlaceTitles(folder);
        if (GameFiles.Exists(doors))
        {
            var table = TbcrFile.Parse(GameFiles.ReadAllBytes(doors));
            var rules = DoorwayRule.ReadAll(table).Concat(Maze.Rules).ToArray();
            (_allDoors, _rules) = (Doorway.ReadAll(table).ToArray(), rules);
            _landings = Landing.ReadAll(table).ToArray();
            _arrivals = ArrivalScene.ReadAll(table).ToArray();
            _omens = Omen.ReadAll(table).ToArray();
            _lifts = Lift.ReadAll(table);
            _perils = Peril.ReadAll(table).ToArray();
        }
        string things = Path.Combine(folder, "MapObjTable.tbb");
        if (GameFiles.Exists(things))
        {
            var table = TbcrFile.Parse(GameFiles.ReadAllBytes(things));
            _barricades = Barricade.ReadAll(table).ToArray();
            (_fixtures, _murmurs, _boards) = (Fixture.ReadAll(table).ToArray(), Murmur.ReadAll(table).ToArray(), Board.ReadAll(table).ToArray());
            var written = _boards.Where(b => b.Point != null).ToArray();
            (_allDoors, _rules) = (_allDoors.Concat(written.Select(b => b.Point)).ToArray(), _rules.Concat(written.Select(b => b.Rule)).ToArray());
        }
        string barriers = Path.Combine(folder, "ms_kekai_Table.tbb");
        if (GameFiles.Exists(barriers)) (_barriers, _dens) = (Barrier.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(barriers))).ToArray(), StrayMaze.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(barriers))));
        string domains = Path.Combine(folder, "domini.txt");
        if (GameFiles.Exists(domains)) using (var file = new StreamReader(GameFiles.At(domains))) _mazes = Maze.Load(file).ToArray();
        string people = Path.Combine(folder, "MapNpcTable.tbb");
        if (GameFiles.Exists(people)) _people = MapPerson.ReadAll(_routes = TbcrFile.Parse(GameFiles.ReadAllBytes(people))).ToArray();
        string sentries = Path.Combine(folder, "ms_k_enemy_Table.tbb");
        if (GameFiles.Exists(sentries)) _guards = Sentry.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(sentries))).ToArray();
        string treasures = Path.Combine(folder, "ms_takara_Table.tbb"), lots = Path.Combine(folder, "TakaraTable.tbb");
        if (!GameFiles.Exists(treasures) || !GameFiles.Exists(lots)) return;
        var random = new GameRandom(uint.TryParse(Viewer.Argument("seme"), out uint seed) ? seed : (uint)System.Environment.TickCount);
        _hoard = new Hoard(Treasure.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(treasures))), TreasureLot.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(lots))), random.UpTo,
            Story.Underway || Viewer.Argument("evento") != null ? Story.Flags : null, Story.Hoarded)
            { Bag = Story.Bag, Gives = Story.Give, SnaresOf = Snares(folder), Spots = Table("ms_search_Table") is { } spots ? RummageSpot.ReadAll(spots) : Array.Empty<RummageSpot>(),
                Yields = Table("SearchPointTable") is { } yields ? RummageYield.ReadAll(yields) : Array.Empty<RummageYield>(), Sacks = Table("ItemTable") is { } items ? Sack.ReadAll(items) : Array.Empty<Sack>() };

        TbcrFile Table(string name) => Path.Combine(folder, name + ".tbb") is var file && GameFiles.Exists(file) ? TbcrFile.Parse(GameFiles.ReadAllBytes(file)) : null;
    }

    /// <summary>Il posto in cui si vuole cercare, mentre qualcuno spiega che cosa sono le reliquie.</summary>
    private RummageSpot _lesson;
    private const int RelicsKnown = 99;
    private const string RelicsTold = "e071_01";

    /// <summary>Ci si china a cercare; la prima volta in assoluto prima lo si spiega (0x001E5524).</summary>
    private void Rummage(RummageSpot spot)
    {
        if (Story.Underway && _lesson == null && !Story.Flags.Contains(RelicsKnown) && _director?.Knows(RelicsTold) == true) { _lesson = spot; Launch(RelicsTold); return; }
        _lesson = null;
        Story.Now.Deeds.Add(Deed.Relics); // 0x001E5AB4
        Pilot.Combed++;
        var here = new Treasure(-1, _map, _zone, _walker.Shown, _walker.Facing, TreasureKind.Crystal, 0, 0, 0, 0, 0, "");
        var before = Story.Now.Bag.Keys.ToHashSet(); // NEW si decide prima di metterlo in borsa, e solo qui: di ciò che si raccoglie il gioco lo guarda dopo, e non lo mostra mai (0x001F8D04, 0x001E56B0)
        _finding = new Finding(here, _hoard.Rummage(spot), _walker, _eye) { Still = Wide, Name = spot.Name };
        _loot?.Show(_finding, _finding.Items.Select(i => !before.Contains(i.Item)).ToArray());
        GD.Print($"cercato: {spot.Name}, trovato {string.Join(' ', _finding.Items.Select(i => $"{i.Item}x{i.Many}"))}");
    }

    private static Func<int, IEnumerable<int>> Snares(string folder)
    {
        string floors = Path.Combine(folder, "MapYukaTable.tbb");
        if (!GameFiles.Exists(floors)) return _ => Array.Empty<int>();
        var table = TbcrFile.Parse(GameFiles.ReadAllBytes(floors));
        return map => FloorZones.Snares(table, map);
    }

    private Landing Behind(Doorway door) =>
        !Prepared(door.ToMap, door.ToPart) ? null
        : _landings.FirstOrDefault(l => l.Map == door.ToMap && l.Part == door.ToPart && l.Number == door.ToPlace);

    /// <summary>Dall'altra parte: se è un'altra zona la si carica, e Flynn si ritrova all'arrivo con la telecamera alle spalle.</summary>
    private void Cross(Passage passage)
    {
        var to = passage.To;
        Acquaint(passage.Door);
        if (!passage.Near)
        {
            Move(to.Map, to.Part);
            Greet();
        }
        if (passage.Door.Kind == DoorwayKind.Leap) { Settle(to.At, passage.Away); _storey = to.Floor; }
        else Settle(to);
        if (!passage.Near) { Populate(); Summon(); }
        GD.Print($"passato da {passage.Door.Id:x8} ({passage.Door.Kind}): zona {_zone}, Flynn a {_walker.Shown}");
    }

    private IEnumerable<Doorway> Gates()
    {
        if (_maze?.Gate(_maze.Back) is { } back)
            yield return new Doorway(0, 0, _map, _zone, DoorwayKind.MazeBack, _maze.Outside.Map, _maze.Outside.Part, _maze.Outside.Place, back.At, back.Facing, 10);
        if (_maze?.Gate(_maze.Onward) is { } onward)
            yield return new Doorway(_maze.Next, 0, _map, _zone, _maze.Beyond, 0, 0, 0, onward.At, onward.Facing, 0);
    }

    /// <summary>Si è risposto di sì: dentro il Dominio, fuori, o davanti a chi lo tiene su.</summary>
    private void Through(Doorway door)
    {
        GD.Print($"attraverso {door.Kind}, Flynn a {_walker.Shown}");
        if (_den == null || door.Kind != DoorwayKind.MazeOnward) _sounds?.Play(Veil);
        if (Den(door) is { } den) Dive(den);
        else if (_den != null && door.Kind == DoorwayKind.MazeBack) { Surface(); return; }
        else if (_den != null && door.Kind == DoorwayKind.MazeOnward)
        {
            (Story.Duel, _lordly) = (_den.Lord, true);
            _sounds?.Play(Caught); // 0x001BC714
            Challenge();
            return;
        }
        else if (door.Kind == DoorwayKind.MazeOnward)
        {
            if (_barriers.FirstOrDefault(b => b.Maze == _zone && b.Holds(Raised)) is { } guard && _director?.Knows(guard.Script) == true) Launch(guard.Script);
            return;
        }
        else if (door.Kind == DoorwayKind.Barrier)
        {
            if (_barriers.FirstOrDefault(b => b.Door == door.Id && b.Holds(Raised)) is not { } barrier || MazeOf(24, barrier.Maze) is not { } maze) return;
            Move(24, barrier.Maze);
            Settle(Maze.Middle(maze.Start.X, maze.Start.Z), maze.Facing);
        }
        else
        {
            if (Spot(door.ToMap, door.ToPart, door.ToPlace) is not { } spot || !Prepared(door.ToMap, door.ToPart)) return;
            Acquaint(door);
            Move(spot.Map, spot.Part);
            Settle(spot);
        }
        Greet();
        Populate();
    }

    private void Ask(Doorway door)
    {
        if (_director == null) { Through(door); return; }
        Learned(door);
        if (door.Kind == DoorwayKind.MazeBack && _maze?.Behind is { } scene && _director.Knows(scene)) { Launch(scene); return; }
        if (Den(door) is { } den)
        {
            // Disfatto da poco non c'è nessuno, disfatto per sempre nemmeno: lo dicono due frasi diverse (0x001BAFE0, 0x001D56B0).
            if (Story.Now.Spent(den.Row)) { _director.StartOnMap(_folder, "scr_fuusa_2"); return; }
            _mapper?.Knock(door);
            if (Story.Now.Dozes(den.Row)) { _director.StartOnMap(_folder, "scr_randmaze_notinn"); return; }
            _asked = door;
            if (Searches) _director.StartOnMap(_folder, Wide ? "scr_kekai_l" : "scr_kekai", search: true); else _director.StartOnMap(_folder, "scr_keekaimap_indoor");
            return;
        }
        // Oltre il fondo di un Dominio della storia c'è la storia: con un incarico in corso non si va (0x001BA7C8).
        if (door.Kind == DoorwayKind.MazeOnward && Story.Quests.Active > 0 && _den == null && _maze?.Number is not (null or 0 or 7 or 9 or 10)) { Halt(door, null); return; }
        _asked = door;
        _director.StartOnMap(_folder, door.Kind switch
        {
            DoorwayKind.MazeBack => "scr_randmaze_cansel", DoorwayKind.MazeOnward => "scr_boss_indoor", _ => "scr_keekaimap_indoor",
        });
    }

    private void Move(int map, int part)
    {
        foreach (Node old in new Node[] { _place, _figure, _herd, _shade, _signs, _smoke, _trove, _things, _crowd, _tokens }) { if (old == null) continue; RemoveChild(old); old.QueueFree(); }
        (_signs, _smoke) = (null, null);
        Unharmed();
        (_tokens, _wanderers, _wander) = (null, null, null);
        (_prowlers, _populate, _area, _ambushes, _unsaved) = (null, null, null, null, true);
        (_paths, _way, _aim) = (null, null, null);
        _trodden = null; // 0x002819F8
        (_map, _zone, _nearing) = (map, part, 0);
        Enter(_folder);
    }

    private Landing Spot(int map, int part, int place) => _landings.FirstOrDefault(l => l.Map == map && l.Part == part && l.Number == place);

    private static bool Raised(int flag) => Story.Flags.Contains(flag);

    /// <summary>Il fondale di uno scontro qui e adesso: sulla mappa del mondo dipende dal terreno.</summary>
    private string Stage() => _maze != null ? _maze.BackdropName : Wide && _terrain != null ? _terrain.Backdrop(_zone, _walker.Body) : _area?.BackdropName;

    private static IEnumerable<(System.Numerics.Vector3[] Foot, float Height)> Solid(IEnumerable<(System.Numerics.Vector3[], float)?> walls) => walls.Where(w => w != null).Select(w => w.Value);

    /// <summary>
    /// I muri che vengono e vanno con la storia. In due posti si aggiunge un file intero, aNNN_99.col (0x001B8CEC; nel gioco si rifà entrando e col comando 0F2,
    /// 0x002FB1F8; qui quando cambia una bandiera, come le cose posate).
    /// </summary>
    private void Lay()
    {
        if (_ground != null && _maze == null && !Wide) Lay(_ground, _zone);
    }

    private void Lay(Ground ground, int zone, IEnumerable<Barricade> heaps = null)
    {
        string more = Path.Combine(_folder, $"a{_map:000}_99.col");
        bool shut = (_map, zone) switch { (17, 1) => Raised(198) && !Raised(264), (5, 1) => !Raised(1817), _ => false };
        ground.Lay(Solid(_hoard?.In(zone).Select(t => t.Wall) ?? []).Concat(Solid(_fixtures.Where(f => f.Map == _map && f.Part == zone && f.Holds(Raised)).Select(f => f.Wall))).Concat((heaps ?? Standing(zone)).Select(b => b.Wall)), shut && GameFiles.Exists(more) ? Map4File.Parse(GameFiles.ReadAllBytes(more)) : null);
    }

    /// <summary>Chi c'è e che cosa si può toccare: dipende dalle bandiere.</summary>
    private void Refresh()
    {
        _flags = Stamp;
        if (_director != null) _director.Here = _map;
        _doors = new Doorways(_allDoors.Where(d => d.Map == _map && (d.Part == _zone || Wide) && Present(d)).Select(d => DoorwayRule.Now(d, _rules, Raised, Taken)).Concat(Gates()));
        _tokens?.Mark(_doors.All, Story.Now.Spotted, To(_walker.Shown));
        _crowd.Watch(Raised);
        _things.Watch(Raised);
        Lay();
        if (_mapper?.Floor != null || Wide) _navi?.Renew(Drawn.Map, Raised);
        if (_prowlers == null && _populate != null) Populate();
        Mark();
    }

    /// <summary>I segni sopra i punti della mappa. Il gioco li mette a tutti; qui non a quelli che da noi non fanno ancora niente.</summary>
    private void Mark()
    {
        if (_signs == null || Wide) return;
        var closed = _hoard?.In(_zone).Where(t => !(t.Once && _hoard.Opened(t))) ?? Array.Empty<Treasure>();
        _signs.Show(_doors.All.Where(Answers).Select(d => (d, BeaconLook.Of(d.Kind, _map))).Where(d => d.Item2 != null)
            .Concat(closed.Select(t => (t.Spot, BeaconLook.Of(t.Kind)))));
    }

    /// <summary>Se quel punto adesso c'è. Un posto di reliquie c'è sempre: le regole non lo nominano (0x0027BE3C).</summary>
    private bool Present(Doorway d) => Den(d) is { } den ? den.Holds(Raised, Taken) : d.Kind == DoorwayKind.Barrier ? _barriers.Any(b => b.Door == d.Id && b.Holds(Raised))
        : _hoard?.Spots.Any(s => s.Door == d.Id) == true || DoorwayRule.Present(d, _rules, Raised, Taken, Story.Quests.Active);

    private bool Answers(Doorway d) => d.Indoors || Den(d) != null || _hoard?.Untouched(d) != null || _hoard?.Emptied(d) == true || Behind(d) != null || Speaks(d) || d.Kind == DoorwayKind.Board && Script(d) is { } text && _director?.Knows(text) == true || d.Kind == DoorwayKind.Lift && _lifts.ContainsKey(d.Id)
        || d.Kind is DoorwayKind.Exit or DoorwayKind.Outside or DoorwayKind.Away or DoorwayKind.DoorOut or DoorwayKind.Terminal or DoorwayKind.MazeBack or DoorwayKind.MazeOnward or DoorwayKind.Barrier;

    /// <summary>Un passo di un evento: Flynn e la mappa fanno solo ciò che dice lo script.</summary>
    private void Play(Press press)
    {
        var stage = _director.Stage;
        if (press.HasFlag(Press.Act)) _director.Press();
        var (view, filmed) = (stage.View, stage.Filmed);
        bool running = _director.Step();
        Drift();
        if (_film != null) _filmed++;
        if (stage.Filmed is { } shot && shot != filmed)
        {
            _filmed = 0;
            string file = Path.Combine(_folder, $"cam{shot.Map:000}_{shot.Shot:00}.telecamera.json");
            _film = GameFiles.Exists(file) && Json.ParseString(GameFiles.ReadAllText(file)).AsGodotDictionary() is var read
                ? (read.TryGetValue("fovs", out var opening) ? opening.AsFloat32Array() : new[] { read["fov"].AsSingle() }, read["frames"].AsGodotArray().Select(r => r.AsFloat32Array()).ToArray()) : null;
        }
        else if (stage.Filmed == null) _film = null;
        Examine(stage.Scan);
        if (stage.Pose is { } pose) _figure.Take(pose.Number, pose.Blend); else _figure.Walk(false);
        if (Stamp != _flags) Refresh();
        bool cut = view != stage.View || filmed != stage.Filmed;
        if (!running)
        {
            if (_crowd.Speaker != null) { _crowd.Turn(null); _crowd.Watch(Raised); }
            if (stage.TakeTown() is { } town)
            {
                ToTown(town.Map);
                return;
            }
            if (stage.Over) { Finale.Open(this); return; }
            if (stage.Market is { } market) { stage.Market = null; Attend(market.Goods ? DoorwayKind.Goods : DoorwayKind.Armoury, market.Number); return; }
            if (stage.Hall is { } hall) { stage.Hall = null; Attend(DoorwayKind.Bar, hall.Hall); return; }
            if (stage.TakeTerminal() is { } terminal && TerminalScene.Open(this, terminal)) { SetProcess(false); return; }
            if (stage.TakeTravel() is { } to)
            {
                (Hushed, stage.Unsung) = (stage.Unsung, false);
                if (_ridden?.Creak is { } doors) _sounds?.Play(doors);
                _ridden = null;
                if (Prepared(to.Map, to.Part))
                {
                    Emerge(to.Map, to.Part, to.Place);
                }
                else GD.PrintErr($"Map {to.Map}, area {to.Part}, is not prepared yet.");
                cut = true;
            }
            else if (Story.Duel > 0 && Story.Sequel == null && stage.TakeArrival() is { } later) Story.Sequel = new(later.Event, Name: later.Procedure); // prima si combatte (0x001B8230)
            _director.Resume();
            if (Story.Duel > 0) { _waiting = null; Challenge(); return; }
            if (!_director.Running && _waiting is { } waits) { _waiting = null; stage.Leave(); Shut(stage); _met = waits; return; }
            if (!_director.Running && _asked is { } passed)
            {
                _asked = null;
                if (_director.Stage.Picked == 0) { if (Dreads(passed)) Call(passed); else Through(passed); cut = true; }
                else _eye.Hold(null);
            }
            if (!_director.Running && _above is { } vain) { vain.Yield(0); _above = null; } // nessuno scontro: la mappa affiora lo stesso
            if (!_director.Running && _halted != null) (_retreat, _halted, _left) = (_halted, null, 0);
            if (!_director.Running && stage.Camps) { stage.Camps = false; OpenCamp(); }
            if (!_director.Running && _retreat == null && _due == null && _sight == null && !Studying && !Camps && !Summon()) Trigger(_walker.Body);
            if (!_director.Running && _sight == null && !Studying) { stage.Leave(); (_film, _ridden) = (null, null); cut = true; Breathe(); }
        }
        Stand();
        if (cut) Remember();
    }

    /// <summary>La scheda del luogo (mNNN_fast) sta dove sta Flynn, girata come lui, e si muove coi passi del comando.</summary>
    private void Examine(StageScan scan)
    {
        if (scan == null)
        {
            if (_scan == null) return;
            _scan.Value.Model?.Model.QueueFree();
            _scan = null;
            Remember();
            return;
        }
        if (_scan == null)
        {
            string signs = Path.Combine(_folder, "segni"), name = $"m{_map:000}_fast";
            var sheet = GameFiles.Exists(Path.Combine(signs, name + ".glb")) ? new FilmedScene(this, signs, name) : null;
            if (sheet != null) GlbScene.Shine(_place, sheet.Model); // due dei suoi strati non hanno luce propria
            if (sheet != null) (sheet.Model.Position, sheet.Model.Rotation, sheet.Model.Visible) = (To(_walker.Shown), new Vector3(0, Mathf.DegToRad(_walker.Facing), 0), true);
            _scan = (new ScanShot(_walker.Shown, _walker.Facing, _eye.Eye, _eye.Look), sheet);
        }
        _scan.Value.Shot.Step();
        _scan.Value.Model?.Pose(scan.Age);
    }

    /// <summary>A su qualcuno che ha qualcosa da dire.</summary>
    private bool Listen()
    {
        if (_director == null || Passerby.Heard(_crowd.Here, _walker.Body, _walker.Heading, Wide) is not { Who.Talks: true } one) return false;
        GD.Print($"parla {one.Who.Script}, Flynn a {_walker.Shown}");
        Snap();
        _director.StartAt(_folder, _map, one.Who.Script);
        if (!_director.Running) return false;
        _caller = _trodden = null;
        Pilot.Now?.Heard.Add(one.Who.Script);
        if (!Wide) _director.Stage.Regard(one.Portrait(_ground, _walker.Body));
        _crowd.Turn(one);
        _crowd.Watch(Raised);
        _figure.Walk(false);
        Remember();
        return true;
    }

    /// <summary>Se si è toccato un punto che fa partire uno script, lo fa partire.</summary>
    private bool Trigger(System.Numerics.Vector3 before, Press press = Press.None)
    {
        if (_director == null || _doors.Touched(_walker.Body, before, _walker.Facing) is not { } door) return false;
        bool act = press.HasFlag(door.Kind == DoorwayKind.Hole ? Press.Down : Press.Act);
        if (act && door.Kind == DoorwayKind.Lift && _lifts.TryGetValue(door.Id, out string lift)) { Learned(door); _ridden = door; if (_aim?.Id == door.Id && _aim.ToMap != 0) Pilot.Now.Floor = Array.IndexOf(Floors(door), _aim); GD.Print($"ascensore {lift}"); _director.StartOnMap(_folder, lift); return true; }
        if (!door.Calls && !(door.Speaks && act)) return false;
        if (DoorwayRule.Bars(door, Story.Quests.Active, Raised)) { Halt(door, null); return true; }
        if (_rules.FirstOrDefault(r => r.Id == door.Id && r.Holds(Raised, Taken)) is not { } rule || !_director.Knows(rule.Script)) return false;
        if (rule.Halted(Story.Quests.Active)) { Halt(door, rule); return true; }
        Learned(door);
        GD.Print($"evento {rule.Script} da {door.Id:x8}, Flynn a {_walker.Shown}");
        if (door.Kind == DoorwayKind.Armoury) _director.Stage.Booth = door.ToMap;
        if (_aim?.Id == door.Id && _rides.Contains(_aim)) Knock(door);
        _caller = _trodden = door;
        if (door.Kind == DoorwayKind.Hole) { (_passage, _below) = (Passage.Begin(door, null, press, _walker, _eye, _ground), rule.Script); return true; }
        if (Dreads(door)) { _asked = door; _eye.Hold(FieldView.Shoulder); _figure.Walk(false); _director.StartOnMap(_folder, "scr_boss_indoor"); }
        else if (door.Darkens) Call(door);
        else Launch(rule.Script);
        return true;
    }

    private bool Dreads(Doorway door) => door.Kind is DoorwayKind.Inspect or DoorwayKind.Seal && _perils.Any(p => p.Id == door.Id && p.Holds(Raised, Taken));

    /// <summary>La scena che sta per cominciare, mentre si fa buio.</summary>
    private (string Script, Doorway Door)? _due;

    private void Call(Doorway door)
    {
        if (_rules.FirstOrDefault(r => r.Id == door.Id && r.Holds(Raised, Taken)) is not { } rule) return;
        _caller = _trodden = door;
        (_due, _left) = ((rule.Script, door), Wide ? -ShrinksFirst : 0);
        if (Wide) _token.Be(Token.Mood.Shrinking); else _figure.Walk(false);
    }

    /// <summary>Dieci passi verso il nero, e nel nero comincia (0x001BD2B4; sulla mappa del mondo prima la pedina si ritira, 0x001D8A54).</summary>
    private void Fall()
    {
        if (Wide) { _token.Step(); Show(); }
        _dusk = MathF.Max(_dusk, MathF.Min(1, ++_left / 10f));
        Dim();
        if (_left < 10) return;
        string script = _due!.Value.Script;
        _due = null;
        _eye.Hold(null);
        _director.Stage.Cover(true);
        Launch(script);
    }

    /// <summary>Lo script di chi si sta buttando in un buco: parte al buio.</summary>
    private string _below;

    /// <summary>La storia è ferma: Burroughs lo dice, e poi ci si ritrova un po' più in là (0x001BAE38, 0x001BCB6C). Il posto è davanti al punto, a 250, girati verso di lui.</summary>
    private void Halt(Doorway door, DoorwayRule rule)
    {
        GD.Print($"storia ferma per l'incarico {Story.Quests.Active}: {rule?.Script ?? "passaggio"} da {door.Id:x8}");
        _director.Yield(door.Id);
        _halted = rule == null || rule.Stance == 3 ? null : (door, rule);
        _director.StartOnMap(_folder, "scr_sq_mq_hajiki");
    }
    private (Doorway Door, DoorwayRule Rule)? _halted;

    private (Doorway Door, DoorwayRule Rule)? _retreat;

    /// <summary>Si fa buio, al buio lo si sposta, e dopo altri tre passi neri torna la luce (0x00273A98, 0x00276BA4; misurato in Pocky).</summary>
    private void Retreat((Doorway Door, DoorwayRule Rule) from)
    {
        _dusk = MathF.Min(1, ++_left * Passage.Dims);
        Dim();
        if (_dusk < 1) return;
        (_retreat, _left) = (null, 0);
        _dusk = 1 + 3 * Passage.Dims;
        if (from.Rule.Stance == 4) { Emerge(from.Rule.Exile.Map, from.Rule.Exile.Part, from.Rule.Exile.Place); return; }
        Withdraw(from.Door);
        Remember();
    }

    /// <summary>Le figure degli eventi: in piedi dove l'occhio guarda, a 500 (0x001A7898), dove un loro punto è un punto dello schermo.</summary>
    private void Stand()
    {
        if (_director == null) return;
        var here = _director.Stage.Shown.Where(f => f.Kind == FigureKind.InWorld).ToArray();
        foreach (var gone in _standing.Keys.Except(here).ToArray()) { _standing[gone]?.QueueFree(); _standing.Remove(gone); }
        var size = GetViewport().GetVisibleRect().Size;
        float zoom = size.Y / 240;
        foreach (var one in here)
        {
            if (!_standing.TryGetValue(one, out var sprite))
            {
                string file = Where.Figure(one);
                _standing[one] = sprite = GameFiles.Exists(file) ? EnemySprite.Load(file) : null;
                if (sprite != null) _stand.AddChild(sprite);
            }
            if (sprite == null) continue;
            sprite.Scale = new Vector2(zoom, zoom);
            float pixels = 120 / MathF.Tan(Mathf.DegToRad(EventFov) / 2) / (EventAway - one.Nearer); // quanti per ogni unità, là dove sta
            sprite.Position = new Vector2(size.X / 2 + one.Aside * 0.1f * EventAway * pixels * zoom, (120 + EventFloor * pixels) * zoom);
            float lit = one.Speaks ? 1 : 0.5f;
            sprite.Modulate = new Color(lit, lit, lit, one.Alpha);
        }
    }

    private const float EventFov = 40, EventAway = 500, EventFloor = 110;

    private void Settle(Landing spot) { Settle(spot.At, spot.Facing); _storey = spot.Floor; }
    private void Settle(System.Numerics.Vector3 at, float facing)
    {
        facing = Turn.Whole(facing);
        if (!Wide) at = _ground?.Rest(at) ?? at;
        _walker = new Walker(at, facing, Wide);
        Moor();
        _eye = new FieldCamera(_ground, _walker, Wide ? _eye.Angle : facing, Story.Now.Zoom);
        (_paths, _way, _aim) = (null, null, null);
    }

    /// <summary>I Dominii non hanno un modello loro: sono la mappa 24, e per porte ed eventi la zona è il numero del Dominio.</summary>
    private Maze MazeOf(int map, int part) => map == Domains && part == 0 ? _dug : map == Domains ? _mazes.FirstOrDefault(m => m.Number == part) : null;

    /// <summary>La zona per luci, nebbia e incontri: nei Dominii numerati è sempre la 2 (0x001B8718), sulla mappa del mondo la 1 (0x001D4954).</summary>
    private int Air() => int.TryParse(Viewer.Argument("aria"), out int air) ? air : _maze != null ? _maze.Air : Wide ? 1 : _zone;

    private bool Prepared(int map, int part) => MazeOf(map, part) != null || GameFiles.Exists(Path.Combine(_folder, $"m{map:000}_{part:00}.glb"));

    /// <summary>Il labirinto montato: ogni pezzo si carica una volta sola e si ripete.</summary>
    private static Node3D Build(string folder, Maze maze)
    {
        var whole = new Node3D();
        var stock = new Dictionary<int, Node3D>();
        void Put(int model, System.Numerics.Vector3 at, float facing)
        {
            if (!stock.TryGetValue(model, out var first))
            {
                string name = $"mr{maze.Air:00}_{model:00}.glb"; // i pezzi vanno con l'aria: mr01 a caso, mr02 numerati
                if (!GameFiles.Exists(Path.Combine(folder, name))) name = $"mr02_{model:00}.glb"; // la sonda è di prima
                stock[model] = first = GlbScene.Load(Path.Combine(folder, name), out var error) ?? throw new InvalidDataException($"{name}: {error}");
            }
            // Le copie dividono i materiali: li fa scorrere il primo, e lo script non va copiato.
            var piece = first.GetParent() == null ? first : GlbScene.Twin(first);
            (piece.Position, piece.RotationDegrees) = (To(at), new Vector3(0, facing, 0));
            whole.AddChild(piece);
        }
        foreach (var piece in maze.Pieces().Concat(maze.Doors())) Put(piece.Model, piece.At, piece.Facing);
        return whole;
    }

    private FieldLook _dressed;
    private FigureLights _lamps;
    private int _lit;

    /// <summary>Quanto è buio dove sta Flynn. Nella zona 1 della mappa 19, finché c'è qualcuno, non cambia niente (0x001E39E4).</summary>
    private int Gloom() => _zones == null || _walker == null || (_map, _zone) == (19, 1) && _crowd?.Here.Any() == true ? 0 : _zones.Shade(_walker.Shown);

    /// <summary>Le luci delle figure vanno verso quelle del punto in cui sta Flynn, un quinto per passo (0x002D52C8).</summary>
    private void Dim()
    {
        if (_dressed == null || _lamps == null) return;
        _lit = Gloom();
        var to = _dressed.Figures.Under(_lit);
        if (_lamps == to) return;
        _lamps = _lamps.Toward(to);
        if ((_lamps.Key.Diffuse - to.Key.Diffuse).Length() + (_lamps.Fill.Diffuse - to.Fill.Diffuse).Length() + (_lamps.Rim.Gloss - to.Rim.Gloss).Length() < 0.004f) _lamps = to;
        foreach (var one in _crowd.Models.Prepend(_figure)) Hero.Lamps(one, _lamps, !_lent);
    }

    /// <summary>Flynn con ciò che ha indosso, nella luce di questa zona. Si rifà quando si cambia dal menu.</summary>
    private void Clothe(string folder)
    {
        string[] without = (Viewer.Argument("senza") ?? "").Split(',');
        var (old, look) = (_figure, _dressed);
        AddChild(_figure = new Hero { Visible = !_hidden });
        var worn = Numbers("vesti").Select(x => (int)x).ToArray();
        _figure.Dress(folder, worn.Length > 0 ? worn : Party.Hero?.Worn.Select(g => g.Id).ToArray() ?? Hero.Uniform, look);
        Air(_figure, look, without);
        GlbScene.Set(_figure, "lamp_spot", Enumerable.Repeat(1f, 256).ToArray()); // se la zona non ha luci sue
        GlbScene.Shine(_place, _figure);
        if (_lent || _lamps != null) Hero.Lamps(_figure, _lamps ?? look.Figures, !_lent);
        if (_crowd is { Glows: true } && IsInstanceValid(_crowd)) Crowd.Shield(_figure);
        if (old == null || !IsInstanceValid(old) || old.IsQueuedForDeletion()) return;
        (_figure.Position, _figure.Rotation) = (old.Position, old.Rotation);
        RemoveChild(old);
        _shade.Leave(old);
        old.QueueFree();
        if (_shades && _figure.Visible) _shade.Join(_figure);
    }

    private void Enter(string folder)
    {
        _tremor.Stop();
        string name = $"m{_map:000}_{_zone:00}";
        _maze = MazeOf(_map, _zone);
        _titles.Reach(_map, _maze?.Number ?? 0);
        _hoard?.Enter(_map, _titles.Minutes(_map));
        foreach (var given in Given.Where(g => g.Map == _map)) Acquaint(given.Id);
        Settled(folder);
        _ground = new Ground(_maze?.Collisions() ?? Map4File.Parse(GameFiles.ReadAllBytes(Path.Combine(folder, $"a{name[1..]}.col"))));
        if (_zones != null) _ground.Slant(_zones.Slants, _zones.Lifts);
        if (_maze == null) _ground.Frame = PlaceView.Of(_map, _zone);
        if (_maze == null) foreach (var (foot, height) in Solid(_boards.Where(b => b.Map == _map && b.Part == _zone).Select(b => b.Wall))) _ground.AddBox(foot, height);
        Error error = Error.Ok;
        _place = _maze != null ? Build(folder, _maze) : GlbScene.Load(Path.Combine(folder, name + ".glb"), out error) ?? throw new InvalidDataException($"{name}.glb: {error}");
        AddChild(_place);
        string[] without = (Viewer.Argument("senza") ?? "").Split(',');
        byte[] air = GameFiles.ReadAllBytes(Path.Combine(folder, $"sky{_map:000}.tbl"));
        var look = FieldLook.Of(air, Air(), _aired = FieldLook.Instead(_map, _zone, Raised));
        Air(_place, look, without);
        if (FieldLook.Sky(air, Air()) is > 0 and var above && !without.Contains("cielo") && GlbScene.Load(Path.Combine(folder, $"sky_{above:00}.glb"), out _) is { } sky)
        {
            Air(sky, look, without);
            _place.AddChild(sky);
        }
        if (without.Contains("ambiente")) GlbScene.Set(_place, "sun_ambient", Vector3.Zero);
        if (without.Contains("diffusa")) GlbScene.Set(_place, "sun_diffuse", Vector3.Zero);
        GlbScene.Hide(_place, without);
        Strain(folder, look, without);

        (_camera.Near, _camera.Far) = (_boardCamera.Near, _boardCamera.Far) = (_signCamera.Near, _signCamera.Far) = Wide ? (FieldLook.WorldNear, FieldLook.WorldFar) : (FieldLook.Near, FieldLook.Far);
        Raise(folder, model => Air(model, look, without), without);
        Arrive();
        _hidden = without.Contains("figura") || Wide;
        _lent = GlbScene.Lent(_place) != null;
        _dressed = look;
        _lamps = look.Figures.Under(_lit = Gloom());
        Clothe(folder);
        if (GlbScene.Lent(_place) is { } own)
        {
            GlbScene.Set(_place, "ambient", own);
            GlbScene.Set(_place, "fill_diffuse", To(FieldLook.Fill.Diffuse));
        }
        AddChild(_herd = new Herd { Visible = !without.Contains("nemici") });
        Roam(folder, model => Air(model, look, without), without);
        AddChild(_shade = new Shade());
        _shade.From(look);
        // Nel sogno il gioco non monta le ombre se all'arrivo lo aspetta una scena (0C7): è scritto così, mappa 36 e basta (0x001B8608).
        _shades = !without.Contains("ombra") && !(_map == 36 && Story.OnArrival != null) && !Wide;
        void Shaded(Node3D model) { if (_shades) _shade.Join(model); }
        Shaded(_place);
        if (_shades && _figure.Visible) _shade.Join(_figure);
        Shade.Hide(_camera);
        AddChild(_crowd = new Crowd());
        _greeted = null;
        var ways = _routes == null ? Array.Empty<System.Numerics.Vector3[]>() : MapPerson.Routes(_routes, _map, _zone).ToArray();
        _crowd.Put(folder, _people.Where(p => p.Map == _map && p.Part == _zone).Select(p => new Passerby(p, ways)), model =>
        {
            Air(model, look, without);
            GlbScene.Set(model, "lamp_spot", Enumerable.Repeat(1f, 256).ToArray());
            GlbScene.Shine(_place, model);
            Hero.Lamps(model, _lamps, !_lent);
            Shaded(model);
        });
        if (_crowd.Glows) Crowd.Shield(_figure);
        Relief.Marked = _crowd.Glows;
        AddChild(_things = new Fixtures());
        Hush();
        _ambience = new Ambience(_murmurs.Where(m => m.Map == _map && m.Part == _zone));
        _things.Stand(folder, _boards.Where(b => b.Drawn && b.Map == _map && b.Part == _zone && _maze == null), model => { Air(model, look, without); GlbScene.Shine(_place, model); Shaded(model); });
        _things.Put(folder, _fixtures.Where(f => f.Map == _map && f.Part == _zone), model => { Air(model, look, without); GlbScene.Shine(_place, model); Shaded(model); });
        Heap(folder, model => { Air(model, look, without); GlbScene.Shine(_place, model); });
        Prime(folder);
        Float(folder, model => { Air(model, look, without); GlbScene.Shine(_place, model); });
        Smoulder(folder);
        Refresh();
        AddChild(_smoke = new Smoke { Visible = !without.Contains("fumo") });
        _smoke.Put(folder);
        _dust.Clear();
        AddChild(_signs = new Signs { Visible = !without.Contains("segni"), Walled = (a, b) => _ground?.Blocked(new(a.X, a.Y, a.Z), new(b.X, b.Y, b.Z)) == true });
        _signs.Put(folder, Story.Now.Spotted, model => GlbScene.Shine(_place, model));
        Mark();
        AddChild(_trove = new Trove { Visible = !without.Contains("tesori") });
        if (_hoard != null) _trove.Put(folder, _hoard, _zone, model =>
        {
            Air(model, look, without);
            GlbScene.Shine(_place, model);
        });
        Watch();
        _uncharted = true; // Flynn al suo posto ci va dopo (Settle)
        _label.Text = "";
        if (Stage() is { } stage) GlbAhead.Begin(Where.Part("battaglia") + $"/fondali/{stage}.glb");
    }

    /// <summary>Quanto prima della porta si comincia a leggere la zona di là: a passo di corsa è più di un secondo.</summary>
    private const float Nearing = 1200;
    private uint _nearing;

    /// <summary>Si sa già dove si va, e lo schermo si sta ancora spegnendo: il luogo si comincia a leggere adesso.</summary>
    public static void Expect(int map, int part) => GlbAhead.Begin(Path.Combine(Where.Part("luoghi"), $"m{map:000}_{part:00}.glb"));

    /// <summary>La zona dietro la porta più vicina si legge mentre ci si avvicina. È nostra: il gioco la legge a schermo nero.</summary>
    private void Foresee()
    {
        if (_maze != null || _doors.All.Where(d => d.ToMap == _map && d.ToPart != _zone && d.ToPart > 0).MinBy(d => (d.At - _walker.Body).LengthSquared()) is not { } door) return;
        if (door.Id == _nearing || (door.At - _walker.Body).Length() > Nearing) return;
        _nearing = door.Id;
        GlbAhead.Begin(Path.Combine(_folder, $"m{door.ToMap:000}_{door.ToPart:00}.glb"));
    }

    /// <summary>I nemici della zona, oppure quelli messi in posa a mano.</summary>
    private void Roam(string folder, Action<Node3D> dress, string[] without)
    {
        TbcrFile Table(string name) => TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(folder, name)));
        string sheet = Path.Combine(folder, "sagome.txt");
        if (without.Contains("nemici") || !GameFiles.Exists(sheet)) return;
        ProwlerKinds kinds;
        using (var file = new StreamReader(GameFiles.At(sheet))) kinds = ProwlerKinds.Load(file);
        _herd.Prepare(folder, kinds.All, dress);
        if (!Wide && Viewer.Argument("nemici") is { } posed)
        {
            foreach (string one in posed.Split(';'))
            {
                var p = one.Split(':');
                var at = p[3].Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
                _herd.Follow(new[] { new Prowler { Kind = int.Parse(p[0]), Pose = (ProwlerPose)int.Parse(p[1]), Mood = ProwlerMood.Watching, OnScreen = true, At = new(at[0], at[1], at[2]), Facing = float.Parse(p[4], CultureInfo.InvariantCulture) } });
                _herd.AdvanceLast(int.Parse(p[2]) * Tick);
            }
            return;
        }
        var encounters = Table("EncountData.tbb");
        if (Wide)
        {
            RoamWorld(encounters, ProwlerZone.Places(Table("MapEnemyTable.tbb"), _map, _zone).ToArray(), kinds, GameTables.Enemies(Table("NKMBaseTable.tbb")));
            Populate();
            return;
        }
        var enemies = GameTables.Enemies(Table("NKMBaseTable.tbb"));
        var (map, part) = _maze != null && _barriers.FirstOrDefault(b => b.Maze == _maze.Number) is { } barrier ? barrier.Area : _maze?.Grounds ?? (_map, _zone);
        var areas = EncounterArea.ReadAll(encounters);
        EncounterArea Here() => _area = EncounterArea.Choose(areas, map, part, Raised) ?? _area; // la storia può averla cambiata restando qui
        if (Here() == null) return;
        _levelOf = group => enemies.ElementAtOrDefault(ProwlerKinds.Head(Formation.Read(group, encounters.Tables[2].Row(group)), enemies))?.Level ?? int.MaxValue;
        _strengths = () => areas.Where(a => a.Map == map).Select(a => a.Part).Distinct().Select(p => (p, EncounterArea.Choose(areas, map, p, Raised)))
            .Where(a => a.Item2 is { Groups.Length: > 0 }).ToDictionary(a => a.p, a => a.Item2.Groups.Average(g => (double)_levelOf(g.Group)));
        (int, int) Pick(GameRandom random)
        {
            int group = int.TryParse(Viewer.Argument("gruppo"), out int posed) ? posed : Prowlers.Draw(Here(), random); // "--gruppo=31": tutti gli incontri sono quello, per i confronti
            // Prima della battaglia guidata si vedono tutti con la stessa sagoma (bandiera 1322, 0x0021C2C0).
            if (Story.Underway && !Raised(1322)) return (group, 1);
            return (group, kinds.Of(Formation.Read(group, encounters.Tables[2].Row(group)), enemies));
        }
        var chance = new GameRandom(uint.TryParse(Viewer.Argument("seme"), out uint seed) ? seed : (uint)System.Environment.TickCount);
        var zone = ProwlerZone.Of(Table("MapSystemTable.tbb"), _map, Air());
        var nests = Table("MapEnemyTable.tbb");
        var places = _maze?.Lairs(chance.UpTo) ?? ProwlerZone.Places(nests, _map, _zone).ToArray();
        _ambushes = _maze == null ? new Ambushes(Ambush.ReadAll(nests), _map, _zone, Raised, chance) : null;
        _populate = () =>
        {
            bool Here(Stop stop) => stop.Map == _map && stop.Part == _zone;
            foreach (var s in _guards.Where(s => s.Stops.Count > 0 && s.Holds(Raised, Hunting))) Story.Now.Patrols.Turn(s, Story.Seconds);
            var all = new Prowlers(_ground, kinds.All, zone, chance, Pick);
            all.Cries += Cry;
            all.Weak = Slight;
            all.Cut += (who, gone) => { Hit(who.At, gone); if (!gone) Burst(who.At); };
            if (Story.Underway) foreach (var s in _sentries.Where(s => s.Map == _map && s.Part == _zone && s.Holds(Raised, Hunting))) all.Post(s, _walker.Shown);
            if (Story.Underway)
                foreach (var s in _guards.Where(s => s.Stops.Any(Here) && !Here(Story.Now.Patrols.Current(s)) && s.Holds(Raised, Hunting))) all.Post(s, _walker.Shown, away: true);
            all.Lands += Lands;
            if (!without.Contains("vaganti") && (_maze != null || !Ambush.Deserted(nests, _map, _zone, Raised))) all.Fill(places, _walker.Shown);
            all.See(_eye.Eye, _eye.Look);
            return all;
        };
        Populate();
    }

    private int? _aired;

    /// <summary>L'aria può cambiare a zona già montata: il gioco la riguarda finita una scena (0x001BF338) e tornando da uno scontro o dal menu (0x001BB6B4).</summary>
    private void Breathe()
    {
        if (_place == null || _dressed == null || FieldLook.Instead(_map, _zone, Raised) is var row && row == _aired) return;
        string[] without = (Viewer.Argument("senza") ?? "").Split(',');
        var look = _dressed = FieldLook.Of(GameFiles.ReadAllBytes(Path.Combine(_folder, $"sky{_map:000}.tbl")), Air(), _aired = row);
        Air(this, look, without);
        Strain(_folder, look, without);
        _shade?.From(look);
        _lamps = look.Figures.Under(_lit = Gloom());
        foreach (var one in _crowd.Models.Prepend(_figure)) Hero.Lamps(one, _lamps, !_lent);
    }

    /// <summary>Il filtro della zona e il suo bagliore, su tutto lo schermo.</summary>
    private void Strain(string folder, FieldLook look, string[] without)
    {
        string filter = Path.Combine(folder, $"filtro_{look.Filter:000}.png");
        var veil = without.Contains("filtro") || look.Filter == 0 || !GameFiles.Exists(filter) ? null : HdPack.Load(filter);
        _glow.Show(look, veil, !without.Contains("bagliore"));
    }

    private void Air(Node3D model, FieldLook look, string[] without)
    {
        GlbScene.Set(model, "fog_color", new Vector3(look.FogColor.X, look.FogColor.Y, look.FogColor.Z));
        GlbScene.Set(model, "fog_strength", without.Contains("nebbia") ? 0 : 1);
        GlbScene.Set(model, "fog_curve", new Vector2(look.Fog, look.FogDensity));
        GlbScene.Set(model, "fog_range", new Vector4(look.FogStart, look.FogEnd, Wide ? FieldLook.WorldNear : FieldLook.Near, Wide ? FieldLook.WorldFar : FieldLook.Far));
    }

    /// <summary>Il pavimento più vicino al centro della zona: dove si entra davvero lo dirà lo script della mappa.</summary>
    private System.Numerics.Vector3 Middle()
    {
        if (_maze != null) return Maze.Middle(_maze.Start.X, _maze.Start.Z);
        var centers = _ground.Floors.Select(f => f.Corners.Aggregate((a, b) => a + b) / f.Corners.Count).ToArray();
        var middle = centers.Aggregate((a, b) => a + b) / centers.Length;
        return centers.MinBy(c => (c - middle).LengthSquared());
    }

    private static float[] Numbers(string argument) =>
        (Viewer.Argument(argument) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();

    public override void _Process(double delta)
    {
        if (_legs != null) { Tour(); return; }
        if (_cues != null) { Cue(); return; }
        if (_met != null) { Rumble(); if (_lost) Beyond(delta); return; }
        if (_camp is { Opened: true }) { _passed = 0; Rumble(); if (_navi != null) _navi.Visible = false; return; } // il mondo aspetta, e il menu prende lo schermo della mappina: sotto le sue caselle trasparenti si vedrebbe
        _ = Story.Sales;
        _passed = Math.Min(_passed + Pace.Lived(delta), Tick * 5); // dopo un intoppo non si recupera correndo
        while (_passed >= Tick && _met == null)
        {
            _passed -= Tick;
            bool right = Input.IsKeyPressed(Key.E) || Input.IsJoyButtonPressed(0, JoyButton.RightShoulder), left = Input.IsKeyPressed(Key.Q) || Input.IsJoyButtonPressed(0, JoyButton.LeftShoulder);
            _grip = left && right;
            Step(_steer ?? Stick(), _gaze + (right ? 1 : 0) - (left ? 1 : 0));
        }
        Animate(Pace.Lived(delta));
        Draw((float)(_passed / Tick));
        Rumble();
        if (_met != null) Fight();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (_met != null && !_lost) return;
        if (_director is { Naming: true }) return;
        if (_camp?.Handle(e) == true) return;
        if (Strolls && Fingers.Camps(e)) { OpenCamp(); return; }
        if (Charted && e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Tab } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.LeftStick }) { _navi.Toggle(); return; }
        if (Charted && _navi.Big && (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.R } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadUp } ? 1
            : e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadDown } ? -1 : 0) is not 0 and var floor && _navi.Turn(floor)) return;
        // Davanti a una domanda le frecce scelgono; durante un filmato Indietro lo salta.
        if (_director is { Running: true } && (e.IsActionPressed("ui_up") || e.IsActionPressed("ui_down"))) _director.Choose(e.IsActionPressed("ui_up") ? -1 : 1);
        if (_director is { Running: true } && e.IsActionPressed("ui_cancel")) _director.Cancel();
        if (Fingers.Saves(e)) Keep(Story.Kept);
        if (Fingers.Eases(e) && Story.Ease()) _director.Play(0x16D);
        if (e is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.Space) _slash = true;
            _press |= key.Keycode switch { Key.Enter or Key.KpEnter => Press.Act, Key.Escape or Key.Backspace => Press.Back, Key.R => Press.Up, Key.F => Press.Down, Key.Pageup => Press.Left, Key.Pagedown => Press.Right, _ => Press.None };
        }
        else if (e is InputEventJoypadButton { Pressed: true } button)
        {
            if (button.ButtonIndex == JoyButton.Y) _slash = true;
            _press |= button.ButtonIndex switch { JoyButton.A => Press.Act, JoyButton.B => Press.Back, JoyButton.DpadUp => Press.Up, JoyButton.DpadDown => Press.Down, JoyButton.DpadLeft => Press.Left, JoyButton.DpadRight => Press.Right, _ => Press.None };
        }
    }

    /// <summary>Il menu del campo: tasto Y del 3DS, cioè quello a sinistra del joypad, o M.</summary>
    private void OpenCamp() { if (Strolls && _map != Quiet && !_listens && !Crossing && _camp != null && CampMenu.Wakes) { _press = Press.None; Beckon(); _anew = true; Story.Now.Idle.Stir(); _camp.Deep = _map == Domains; _camp.Open(); } }

    private void Heedless() { _anew = true; Story.Now.Idle.Stir(); _murmur?.Cut(); }

    /// <summary>Nei sogni il menu non si apre (0x001BB32C), la spada non si alza (0x001FA988), il veleno non morde (0x001FAE88) e Burroughs non annuncia App (0x002DFF4C).</summary>
    private const int Quiet = 0x24;
    private const int AppsShown = 0x408;
    private System.Numerics.Vector3 _paused;
    private bool _listens;
    /// <summary>Che cosa dice Burroughs mentre si cammina, o si sta fermi: un'App nuova, una volta, appena si torna sulla mappa; quanto manca a un incarico; o una frase. Il menu non la interrompe (visto in Pocky).</summary>
    private void Remark()
    {
        if (_murmur == null || !Story.Underway) return;
        bool moved = _walker.Body != _paused;
        _paused = _walker.Body;
        if (_anew)
        {
            _anew = false;
            if (Story.Now.Notice(CampMenu.Sold) && _map != Quiet && Raised(AppsShown)) _murmur.Offer();
        }
        if (Story.Quests.Count(i => Story.Bag.GetValueOrDefault(i), Raised, _director?.Stage.Follows) is { } tally)
        {
            _murmur.Count(tally, d => Party.Roster?.NameOf(d) ?? "", i => _director?.ThingName(i) ?? "");
            _listens = tally.Holds;
        }
        if (Story.Now.Idle.Step(moved) && Raised(IdleTalk.Awake) && !_murmur.Busy) _murmur.Idle(Story.Now.Chat());
    }

    private static System.Numerics.Vector2 Stick()
    {
        static float Pressed(Key a, Key b) => Input.IsKeyPressed(a) || Input.IsKeyPressed(b) ? 1 : 0;
        var keys = new System.Numerics.Vector2(Pressed(Key.Right, Key.D) - Pressed(Key.Left, Key.A), Pressed(Key.Up, Key.W) - Pressed(Key.Down, Key.S));
        return keys != System.Numerics.Vector2.Zero ? keys : new(Input.GetJoyAxis(0, JoyAxis.LeftX), -Input.GetJoyAxis(0, JoyAxis.LeftY));
    }

    private bool _grip;
    private static readonly Random Unrest = new();
    private readonly Tremor _tremor = new(Unrest.NextSingle);
    /// <summary>Con --premi=sempre negli eventi si va avanti da soli, un A ogni venti passi: serve a filmarli.</summary>
    private readonly bool _presses = Viewer.Argument("premi") == "sempre";
    private int _beats;
    /// <summary>--premi=30:csu,50:a,80:su*20: che cosa si preme, e per quanti passi, contando dal primo. Con un filmato è il modo di confrontare un gesto con Pocky.</summary>
    private readonly (int From, int Until, string Key)[] _strokes = (Viewer.Argument("premi") is { } p && p.Contains(':') ? p : "").Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(s => s.Split(':', '*')).Select(s => (int.Parse(s[0]), int.Parse(s[0]) + (s.Length > 2 ? int.Parse(s[2]) : 1), s[1])).ToArray();
    private int _stroked;

    private void Step(System.Numerics.Vector2 stick, int turn)
    {
        Remember();
        foreach (var (_, _, key) in _strokes.Where(s => _stroked >= s.From && _stroked < s.Until))
            if (key is "su" or "giu") stick.Y = key == "su" ? 1 : -1; else if (key is "dx" or "sx") stick.X = key == "dx" ? 1 : -1;
            else _press |= key switch { "a" => Press.Act, "b" => Press.Back, "csu" => Press.Up, "cgiu" => Press.Down, "csx" => Press.Left, "cdx" => Press.Right, _ => Press.None };
        _stroked++;
        var press = _press;
        _press = Press.None;
        if (_presses && _director is { Running: true } && ++_beats % 20 == 0) press |= Press.Act;
        _dust.Step();
        _tremor.Step();
        if (_ails != 0 && Party.Hero != null) Party.Hero.Ailments |= _ails;
        _signs?.Ail(Party.Hero?.Has((int)Ailment.Poison) ?? (_ails >> (int)Ailment.Poison & 1) != 0, _eye.Angle, _eye.Zoom == 2, Wide, _tremor);
        Gnaw();
        (_dusk, _second) = (MathF.Max(0, _dusk - Passage.Dims), MathF.Max(0, _second - _wakes));
        if (_retreat is { } back) { Retreat(back); return; }
        Dim();
        if (_eye.Held) _eye.Place(_ground, _walker);
        if (_swing.Left > 0 && --_swing.Left == 0) _sounds?.Play(_swing.Sound);
        if (_sight != null) { Unfold(); return; }
        if (Studying) { Research(); return; }
        if (_director is { Running: true } || _passage != null || _leaving != null || _due != null) Heedless();
        if (_director is { Running: true }) { Hushed = false; Play(press); return; }
        _director?.Step(); // il sipario si riapre anche quando nessuno comanda
        if (_passage != null) { Pass(press); return; }
        if (_finding != null) { Gather(press); return; }
        if (_lesson is { } spot) { Rummage(spot); return; }
        if (_leaving != null) { Leave(); return; }
        if (_due != null) { Fall(); return; }
        if (Wide && _token?.Now == Token.Mood.Shrinking) Grow(); // la scena è finita dov'era cominciata
        if (Stamp != _flags) Refresh(); // le bandiere le cambiano anche battaglie, trattative e menu, non solo gli eventi
        if (_director != null && Story.Now.EstomaOver && GameFiles.Exists(Path.Combine(_folder, "mapsys_scr.bf")) && Story.Now.TakeEstomaOver()) { _figure.Walk(false); _director.StartOnMap(_folder, "scr_estma_off"); return; } // 0x001BB394
        if (_unsaved && CanKeep) { _unsaved = false; Keep(Story.Auto); } // se adesso non si può, appena si può
        if (_director != null && Story.Quests.Tried(_director.Stage.Quests) is { } tried) Story.Duel = tried.Trial; // 0x001D8F44, 0x001C00C4
        if (_director != null && Story.Duel > 0) { _figure.Walk(false); Challenge(); return; }
        if (Story.Now.Upset is { } quits) { Story.Now.Upset = null; if (_director?.Knows(quits) == true) { _director.Start(quits); return; } }
        Hum();
        Remark();
        if (_listens) { if (_listens = _murmur is { Speaks: true }) { _figure.Walk(false); return; } }
        if (Wide) { Travel(stick, turn, press); return; }
        if (_prowlers?.Touch(_walker.Shown, _walker.Facing) is { } met) { Meet(met.Item1, met.Item2); return; }
        var (leans, mashed, held) = (stick, press != Press.None, _ordeal != null);
        if (held) (stick, press, _slash) = (System.Numerics.Vector2.Zero, Press.None, false);
        _eye.Glide = _steer == null ? Options.Glide() : default;
        _eye.Rotate(_ground, _walker, turn, _grip, press.HasFlag(Press.Back));
        _eye.Closer((press.HasFlag(Press.Right) ? 1 : 0) - (press.HasFlag(Press.Left) ? 1 : 0));
        Story.Now.Zoom = _eye.Zoom;
        var body = _walker.Body;
        _walker.Crowd = _crowd.Here;
        _walker.Arm = _figure.Arm;
        _walker.Step(_ground, stick, _eye.Angle, _slash && _map != Quiet);
        Topple();
        Scatter();
        Bob();
        Smoke();
        _slash = false;
        Throb((_walker.Body - body).Length());
        Story.Now.Stroll((_walker.Body - body).Length());
        Story.Now.Deeds.Walk((_walker.Body - body).Length());
        if (_walker.Body != body) _still = 0; else if (++_still % 30 == 0) Story.Now.Deeds.Add(Deed.Idle);
        if (_walker.Slash == 1) Story.Now.Deeds.Add(Deed.Swings);
        Chart();
        _eye.Place(_ground, _walker);
        if (_eye.Jumped) Remember();
        if (held) Suffer(leans, mashed);
        else if (_walker.Slash > 2) _figure.Slash(_walker.Slash == 3); else if (_walker.Slash < 0 || !_figure.Slashing) _figure.Walk(_walker.Moving);
        Tread();
        _signs.Follow(To(_walker.Shown), To(_eye.Eye), To(_eye.Look), null,
            _doors.Touched(_walker.Body, body, _walker.Facing) ?? _hoard?.At(_zone, _walker.Shown, _walker.Facing)?.Spot, Ring);
        _signs.Warn(_doors.Warned(_walker.Body), Ring);
        _crowd.Step();
        if (!held && _walker.Slash < 0) { Beware((_walker.Body - body).Length()); Startle(body); }
        if (!held && _ordeal != null) _walker.Halt();
        if (held || _ordeal != null) { Prowl(); return; }
        if (press.HasFlag(Press.Act) && _walker.Slash < 0 && _passage == null && _leaving == null && Listen()) return;
        if (_walker.Slash < 0 && Trigger(body, press)) { _figure.Walk(false); Remember(); return; }
        if (_walker.Slash < 0 && _doors.Touched(_walker.Body, body, _walker.Facing) is { } door)
            if (door.Kind is DoorwayKind.MazeBack or DoorwayKind.MazeOnward or DoorwayKind.Barrier || Den(door) != null)
            {
                if (press.HasFlag(Press.Act)) { _figure.Walk(false); Ask(door); Remember(); return; }
            }
            else if (door.Kind == DoorwayKind.Storey) { _storey = door.ToMap; Learned(door); Chart(); GD.Print($"rampa: piano {_mapper?.Floor?.Id}"); }
            else if (door.Kind == DoorwayKind.Recalled) { if (door.Recall is { } call) { _director?.Utter(call); GD.Print($"richiamo {call:D6}"); } }
            else if (door.Indoors) { if (press.HasFlag(Press.Act)) { Learned(door); (_leaving, _left) = (door, 0); } }
            else if (_hoard?.Emptied(door) == true) { if (press.HasFlag(Press.Act) && Barren()) return; }
            else if (_hoard?.Untouched(door) is { } ruin) { if (press.HasFlag(Press.Act)) { Learned(door); Rummage(ruin); return; } }
            else if (door.Kind == DoorwayKind.Terminal) { if (press.HasFlag(Press.Act)) { Learned(door); (_leaving, _left) = (door, 0); } }
            else if (door.Kind is DoorwayKind.Outside or DoorwayKind.Away || door.Kind == DoorwayKind.DoorOut && press.HasFlag(Press.Act)) Depart(door);
            else if (door.Kind == DoorwayKind.Exit) { if (press.HasFlag(Press.Act)) { Learned(door); (_leaving, _left) = (door, 0); } }
            else if ((_passage = Passage.Begin(door, Behind(door), press, _walker, _eye, _ground, Ladder.Of(_boards, _map, _zone))) != null) Learned(door);
        Watch();
        if (_passage == null && press.HasFlag(Press.Act) && _walker.Slash < 0 && _hoard?.At(_zone, _walker.Shown, _walker.Facing) is { } treasure)
        {
            Take(treasure);
            return;
        }
        Prowl();
    }

    private void Take(Treasure treasure)
    {
        _sounds?.Play(Takes);
        _finding = new Finding(treasure, _hoard.Take(treasure), _walker, _eye) { Still = Wide };
        _loot?.Show(_finding, Array.Empty<bool>());
        if (treasure.Kind is TreasureKind.Crystal or TreasureKind.CrystalDeep or TreasureKind.Keepsake) Story.Now.Deeds.Add(Deed.Relics); // 0x00270CF8
        else Story.Now.Deeds.Add(treasure.Kind == TreasureKind.Body ? Deed.Bodies : Deed.Chests);
        if (treasure.Kind == TreasureKind.Body) Story.Now.Deeds.Add(Deed.Chests);
        GD.Print($"raccolto: riga {treasure.Row} ({treasure.Kind}), oggetto {_finding.Item}, in borsa {string.Join(' ', _hoard.Bag.Select(b => $"{b.Key}x{b.Value}"))}");
    }

    private void Prowl()
    {
        if (_prowlers == null) return;
        Foresee();
        foreach (var s in _guards)
            if (s.Stops.Count > 0 && s.Holds(Raised, Hunting) && Story.Now.Patrols.Turn(s, Story.Seconds))
            {
                var stop = Story.Now.Patrols.Current(s);
                GD.Print($"guardia {s.Slot} dell'incarico {s.Mission}: va alla mappa {stop.Map}, zona {stop.Part}, {stop.At}");
                _prowlers.Send(s.Slot, stop.Map == _map && stop.Part == _zone ? (stop.At, stop.Facing) : null);
            }
        _prowlers.Eye = _eye.Angle;
        _prowlers.Advance(new Quarry(_walker.Shown, _walker.Body, _walker.Heading, _signs.Curious, _walker.Cut, _walker.Moving ? Walker.Speed : 0));
        _prowlers.See(_eye.Eye, _eye.Look);
        _herd.Follow(_prowlers.All);
    }

    /// <summary>I segni sui tesori: dove sono, e chi è a portata.</summary>
    /// <summary>Il portone di Naraku: si fa buio, e se la storia ha qualcosa da dire lo dice prima della città (0x001BA090).</summary>
    private void Leave()
    {
        if (Wide) { _token.Step(); Show(); }
        // un banco, un locale, una stanza, un terminale: dieci passi (stati 0x3A e 0x3C, 0x001BD228); chi esce, il buio dei passaggi (stato 0x52, 0x001BEAA8)
        bool soon = _leaving.Indoors || _leaving.Kind == DoorwayKind.Terminal;
        _dusk = MathF.Max(_dusk, MathF.Min(1, ++_left * (soon ? 0.1f : Passage.Dims)));
        if (_left < (soon ? DarkensSoon : Darkens)) return;
        var door = _leaving;
        _leaving = null;
        Acquaint(door);
        if (door.Kind == DoorwayKind.Away && _floors?.LeaveAt(_walker.Shown) is > 0 and var leaves) _sounds?.Play(leaves); // 0x001BA124
        if (door.ToMap < City && door.Kind is DoorwayKind.Outside or DoorwayKind.Away or DoorwayKind.DoorOut or DoorwayKind.Place && door.ToMap < City) { Emerge(door.ToMap, door.ToPart, door.ToPlace); Summon(); Remember(); return; }
        if (door.Indoors) { Attend(door.Kind, door.ToMap, door); return; }
        if (door.Kind == DoorwayKind.Terminal) { if (TerminalScene.Open(this, door.ToMap)) SetProcess(false); return; }
        if (_director != null && _rules.FirstOrDefault(r => r.Id == door.Id && r.Holds(Raised, Taken)) is { } rule && _director.Knows(rule.Script))
        {
            _director.Stage.Cover(true);
            Launch(rule.Script);
            return;
        }
        ToTown(door.ToMap - City);
    }

    /// <summary>Un banco, un locale o una stanza: li mostra la città, e poi si torna qui, girati verso la mappa.</summary>
    /// <remarks>Chi è entrato da una porta si ritrova a 250 davanti, le spalle alla porta e la telecamera dietro (misurato in Pocky al bar di Shinjuku e in una bottega; la funzione non è stata trovata). Chi ci è stato mandato da una scena, dov'era.</remarks>
    private void Attend(DoorwayKind kind, int number, Doorway door = null)
    {
        if (door != null) Withdraw(door);
        var at = _walker.Body;
        float away = Turn.Whole(_walker.Facing + 180);
        Story.Annex = new(kind, number, new SavedPlace(null, _map, _zone, new[] { at.X, at.Y, at.Z }, away, door != null ? away : _walker.Facing, Storey));
        SetProcess(false);
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://City.tscn");
    }

    private void ToTown(int? town)
    {
        Story.Town = town ?? Story.Town;
        SetProcess(false);
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://City.tscn"); // anche da dentro _Ready
    }

    private void Watch() => _trove.Follow(_finding);

    /// <summary>Un passo di chi raccoglie. Il resto della mappa è fermo; alla fine la telecamera torna di colpo dov'era.</summary>
    private void Gather(Press press)
    {
        _finding.Step(press);
        if (_finding.Bends && !Wide) Swish(1); // 0x002718B4
        if (_finding.Unlocks) _sounds?.Play(Lid);
        if (_finding.Announces) Ring(Finding.Found, To(_finding.At) + Vector3.Up * 30);
        if (!Wide)
        {
            _figure.Act(_finding.Gesture);
            Watch();
            _signs.Follow(To(_walker.Shown), Now().Eye, Now().Look, null, null, Ring, busy: true);
        }
        _loot?.Show(_finding);
        if (!_finding.Over) return;
        if (Wide) { _finding = null; _loot?.Show(null); _trove.Retire(); Remember(); return; }
        float angle = _eye.Angle;
        Settle(_finding.At, _finding.Facing);
        _eye = new FieldCamera(_ground, _walker, angle, Story.Now.Zoom);
        string script = _finding.Treasure.Script;
        int spilled = _hoard.Spilled && _finding.Treasure.Kind is not (TreasureKind.Crystal or TreasureKind.CrystalDeep or TreasureKind.Keepsake) ? _finding.Item : 0; // 0x00270AA0
        _finding = null;
        _loot?.Show(null);
        _trove.Retire();
        Mark();
        Watch();
        Remember();
        if (script.Length > 0 && _director?.Knows(script) == true) Launch(script);
        else if (spilled != 0) _director?.StartOnMap(_folder, "scr_takara_over", _director.ThingName(spilled)); // 0x001BC190
    }

    /// <summary>Un passo di chi sta passando. Intanto il resto della mappa è fermo, nemici compresi.</summary>
    private void Pass(Press press)
    {
        _passage.Step(press);
        if (_passage.Crossing && _passage.Door.Kind == DoorwayKind.Hole)
        {
            _passage = null;
            _director.Stage.Cover(true);
            Launch(_below);
            Remember();
            return;
        }
        if (_passage.Door.Kind == DoorwayKind.Leap) { _walker.Carry(_passage.At, _passage.Facing); _eye.Trail(_ground, _walker, _passage.Away); }
        if (_passage.Crossing && _passage.Door.Kind is (DoorwayKind.Along or DoorwayKind.Up or DoorwayKind.Down) && _floors?.LeaveAt(_passage.At) is > 0 and var leaves) _sounds?.Play(leaves);
        if (_passage.Crossing) Cross(_passage);
        else if (_passage.Over && !_passage.Through) { float angle = _eye.Angle; Settle(_passage.At, _passage.Facing); _eye = new FieldCamera(_ground, _walker, angle, Story.Now.Zoom); }
        Heed(_passage);
        _figure.Act(_passage.Gesture);
        _signs.Follow(To(_passage.At), Now().Eye, Now().Look, _passage, null, Ring);
        _signs.Warn(_doors.Warned(_passage.At), (_, _) => { });
        bool jump = _passage.Crossing || _passage.Cuts;
        if (_passage.Door.Kind == DoorwayKind.Leap) Bob(); // sotto chi salta da un blocco all'altro spuntano quelli dove arriva
        _dusk = MathF.Max(_dusk, _passage.Dark);
        if (_passage.Over) _passage = null;
        if (jump) Remember(); // si è altrove: niente sfumatura fra un posto e l'altro
    }

    private void Animate(double seconds)
    {
        _figure.Advance(seconds);
        _crowd.Advance(seconds, Footfall);
        if (_passage == null && _finding == null && _director is not { Running: true }) _herd.Advance(seconds);
        _trove.Advance(seconds);
        Topple(seconds);
        Bob(seconds);
        Billow();
        _tokens?.Advance(seconds);
        _title?.Advance(seconds / Tick, _dusk < 1);
    }

    /// <summary>Per le prove: dritto verso il nemico più vicino, e la spada quando ci arriva.</summary>
    private System.Numerics.Vector2 Hunt()
    {
        if (_prowlers?.All.Where(p => p.Visible).MinBy(p => (p.At - _walker.Shown).LengthSquared()) is not { } prey) return default;
        var way = prey.At - _walker.Shown;
        float angle = Mathf.DegToRad(_eye.Angle) - MathF.Atan2(way.X, way.Z);
        _slash = way.Length() < 200;
        return new(MathF.Sin(angle), MathF.Cos(angle));
    }

    private void Remember() => _before = Now();

    /// <summary>La terra che trema sposta ciò che si guarda, e con la mappa chi ci sta in piedi (visto in Pocky: messaggi e primi piani no).</summary>
    private void Quiver(Vector3 eye, ref Vector3 look)
    {
        var by = To(_tremor.Offset);
        if (_stand != null) _stand.Offset = Vector2.Zero;
        if (by == Vector3.Zero) return;
        if (_stand != null)
        {
            var ahead = look - eye;
            float pixels = GetViewport().GetVisibleRect().Size.Y / 2 / Mathf.Tan(Mathf.DegToRad(_camera.Fov) / 2) / ahead.Length();
            _stand.Offset = new Vector2(-by.Dot(ahead.Normalized().Cross(Vector3.Up)), by.Y) * pixels;
        }
        look += by;
    }

    private (Vector3 At, float Facing, Vector3 Eye, Vector3 Look) Now() =>
        _director is { Running: true, Stage.View: { } fixed_ } ? (To(_walker.Shown), _walker.Facing, To(fixed_.From), To(fixed_.From + Turn.Forward(fixed_.Facing) * EventAway))
        : _film is { } film && film.Frames[Math.Min(_filmed, film.Frames.Length - 1)] is var f0 ? (To(_walker.Shown), _walker.Facing, new Vector3(f0[0], f0[1], f0[2]), new Vector3(f0[3], f0[4], f0[5]))
        : _scan is { Shot: var shot } ? (To(_walker.Shown), _walker.Facing, To(shot.Eye), To(shot.Look))
        : _passage is { Framed: true } p ? (To(p.At), p.Facing, To(p.Eye), To(p.Look))
        : _finding is { } f ? (To(f.At), f.Facing, To(f.Eye), To(f.Look)) : (To(_walker.Shown), _walker.Facing, To(_eye.Eye), To(_eye.Look));

    private Ambience _ambience;
    private readonly Dictionary<int, Sounds.Source> _sources = new();

    /// <summary>I versi in corso: restano dove sono nati, un metro sopra i piedi (0x00253AA0).</summary>
    private readonly List<(Sounds.Source Source, Vector3 At)> _cries = new();

    private void Hush()
    {
        foreach (var source in _sources.Values.Concat(_cries.Select(c => c.Source))) source.QueueFree();
        _sources.Clear();
        _cries.Clear();
    }

    private void Cry(Prowler who, int which) => Cry(who.Kind, which, who.At);

    private void Cry(int kind, int which, System.Numerics.Vector3 at)
    {
        Ring(Prowlers.CryOf(kind, which), To(at) + Vector3.Up * 100);
    }

    /// <summary>Chi ascolta sta dove la telecamera e guarda dove guarda lei, ma sempre in piano (0x00119B48).</summary>
    private static void Hear(Sounds.Source source, Vector3 to, Vector3 right) =>
        source.Place(Ambience.Loudness(to.Length()), Ambience.Side(to.Dot(right), to.Y, to.Dot(Vector3.Up.Cross(right))));

    /// <summary>
    /// I rumori della zona, sentiti dalla telecamera. Tacciono se lo dice uno script (0F3), col menu aperto (0x001BB5B8, 0x002EECEC), alla fine di un incarico (0x002CDEEC) e in battaglia, dove il gioco
    /// smonta la mappa (0x001BFDD8): non restano sospesi, si fermano, e dopo ricominciano da capo (0x00275A8C, 0x00275984).
    /// </summary>
    private void Rumble()
    {
        if (_ambience == null || _sounds == null) return;
        Vector3 ear = _camera.Position, right = _camera.Basis.X;
        foreach (var (which, starts) in _ambience.Step(new System.Numerics.Vector3(ear.X, ear.Y, ear.Z), _met != null || _camp is { Opened: true } || _director is { Running: true, Stage: { Hushed: true } or { Ended: not null } }, i => _sources.TryGetValue(i, out var s) && s.Sounding))
        {
            if (_sources.Remove(which, out var old)) old.QueueFree();
            if (starts && _sounds.At(_ambience[which].Sound) is { } source) { _sources[which] = source; AddChild(source); }
        }
        float near = Nearness;
        foreach (var (which, source) in _sources) Hear(source, (To(_ambience[which].At) - ear) * near, right);
        foreach (var (source, _) in _cries.Where(c => !c.Source.Sounding)) source.QueueFree();
        _cries.RemoveAll(c => !c.Source.Sounding);
        foreach (var (source, at) in _cries) Hear(source, (at - ear) * near, right);
    }

    /// <summary>On the world map the game divides distances by three (0x002671D8).</summary>
    private float Nearness => Wide ? 1 / 3f : 1;

    private static Vector3 To(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

    private void Draw(float share)
    {
        var now = Now();
        _figure.Position = _before.At.Lerp(now.At, share);
        _figure.Rotation = new Vector3(0, Mathf.LerpAngle(Mathf.DegToRad(_before.Facing), Mathf.DegToRad(now.Facing), share), 0);
        _signs?.Carry(_figure.Position, _figure.Rotation);
        _signs?.Beside(_figure.Position, now.Eye, share, Wide);
        _smoke?.Show(_dust, _camera.GlobalPosition);
        Vector3 eye = _before.Eye.Lerp(now.Eye, share), look = _before.Look.Lerp(now.Look, share);
        Quiver(eye, ref look);
        _dark.Color = new Color(0, 0, 0, 1 - (1 - _dusk) * (1 - MathF.Min(1, _second)));
        bool playing = _director is { Running: true };
        _camera.Fov = _boardCamera.Fov = _signCamera.Fov = !playing ? _eye.Opening : _director.Stage.View != null ? EventFov : _film is { } shot ? Mathf.RadToDeg(shot.Fovs[Math.Min(_filmed, shot.Fovs.Length - 1)]) : _eye.Opening;
        _figure.Visible = !(playing && _director.Stage.View != null) && !_hidden;
        _signs.Visible = _trove.Visible = !playing && _retreat == null && _due == null;
        var up = _passage is { Roll: > 0 } p ? To(p.Overhead) : Vector3.Up;
        _camera.LookAtFromPosition(eye, look, up);
        _boardCamera.LookAtFromPosition(eye, look, up);
        _signCamera.LookAtFromPosition(eye, look, up);
        _herd.Draw(share, eye);
        _tokens?.Draw(share, playing);
        ShowNavi((_figure.Position, now.Facing, eye, look));
        var fill = _figure.Light(eye, look, _crowd.Models);
        if (_lent) GlbScene.Set(_place, "fill_at", fill);
        _crowd.See(playing && _director.Stage.View != null, Wide, _walker.Shown, eye, look);
        var stands = _crowd.InView.Select(p => p.At);
        var (middle, away) = ShadeLight.Of(new(_figure.Position.X, _figure.Position.Y, _figure.Position.Z), eye.DistanceTo(look), stands);
        _shade.Follow(middle, away);
        bool signs = !playing && _retreat == null && _due == null;
        _sheet.Visible = Runs(_raised, signs && _signs.Raised);
        _glow.Spares(Runs(_alone, Wide || signs && _signs.Lone));
        Runs(_shade, _shades);
    }

    /// <summary>I fogli a parte si disegnano solo quando c'è qualcosa sopra: ognuno costa un giro di tutta la scena e uno schermo intero da pulire.</summary>
    private static bool Runs(SubViewport view, bool needed)
    {
        var mode = needed ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        if (view.RenderTargetUpdateMode != mode) view.RenderTargetUpdateMode = mode;
        return needed;
    }

    private async void TakePhoto(string file)
    {
        for (int i = 0; i < 12; i++) { if (!IsInsideTree()) return; await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        if (!IsInsideTree()) return; // intanto si è passati in città, che la foto se la fa da sola
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(file);
        GD.Print($"{(_director is { Running: true } ? _director.At + "; " : "")}passi fatti, Flynn a {_walker.Shown}, telecamera {_eye.Angle} da {_eye.Eye:0.0} a {_eye.Look:0.0}, luce {_lit}; nemici in giro {_prowlers?.Active ?? 0}, a caccia {_prowlers?.Hunters ?? 0}");
        Viewer.Close(GetTree());
    }
}
