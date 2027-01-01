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
/// Primo pezzo di battaglia: i gruppi di nemici del gioco, ognuno sul fondale della zona in cui si incontra.
/// Ci si affronta a turni, con i menu, l'IA e le regole lette nel gioco.
/// Da sola, o chiamata dalla mappa: allora si combatte ciò che si è toccato, e finita la battaglia si torna a camminare.
///   -- --battaglia=cartella    dove cercare fondali/, nemici/ e tabelle/ (predefinita: ../uscita/battaglia)
///   -- --tasti=accept,down      preme dei tasti nel menu, aspettando il proprio turno; un numero è una pausa in secondi, "ancora"
///                              comincia un'altra battaglia con la stessa squadra appena finisce questa, "torna" torna sulla mappa
///   -- --livello=12            il livello a cui portare tutta la squadra prima di cominciare
///   -- --difficolta=0           quale riga dei moltiplicatori di difficoltà usare
///   -- --seme=1                 il seme dei numeri casuali: stesso seme e stesse scelte, stessa battaglia
///   -- --gruppo=121            quale gruppo di EncountData mettere in campo
///   -- --evento=8              un incontro della storia (EventEncountData): 8 è il Minotaur
///   -- --senza=nebbia,cieli    spegne un pezzo del fondale: nebbia, bagliore, aloni, cieli o il nome di un materiale
///   -- --fotogramma=300        ferma lì ciò che scorre nel fondale, per confrontare due foto
///   -- --fondale=b002_02       combatte in un posto diverso dal suo
///   -- --ospite=4              chi combatte accanto: 3 Yonatan, 4 Walter, 5 Isabeau
///   -- --caduto                Flynn comincia a terra
///   -- --demoni=0              quanti demoni ha la squadra di prova (predefiniti e al più tre)
///   -- --vesti=61,420          che cosa indossa Flynn, con i numeri di ItemTable; con una pistola e i proiettili si può sparare
/// </summary>
public partial class Battle : Node3D
{
    /// <summary>Come finisce. L'ultima: è caduto chi si portava, e il resto lo decide l'incarico (0x001FB418).</summary>
    /// <summary>Come finisce. <c>Failed</c>: persa o abbandonata una battaglia d'allenamento, dove non si muore (bandiera 24, 0x001B66C4).</summary>
    public enum Ending { Won, Fled, Lost, Bereft, Failed }

    /// <summary>Una battaglia chiesta dalla mappa: contro quale gruppo, dove, chi comincia, e chi avvisare alla fine.</summary>
    public sealed record Challenge(int Group, string Backdrop, Opening First, Action<Ending> Done, bool Event = false)
    {
        /// <summary>La zona in cui si è, da cui possono arrivare i rinforzi.</summary>
        public EncounterArea Area { get; init; }
    }

    private const int Naraku = 10, FirstOfNaraku = 121;

    /// <summary>Null se la scena gira da sola.</summary>
    private Challenge _call;
    private readonly List<CanvasLayer> _layers = new();
    private Ending _ending;

    private readonly List<string> _backdrops = new();
    private readonly List<Formation> _formations = new();
    private readonly List<Stander> _field = new();
    private int _wounds;

    /// <summary>Una figura in campo. Una schiera ne ha tante per un nemico solo: <paramref name="Of"/> dice quante, <paramref name="Leaves"/> in che ordine se ne vanno.</summary>
    private sealed record Stander(EnemySprite Sprite, Vector3 At, Fighter Who, int Of = 0, int Leaves = 0, HordeFigure Look = default)
    {
        /// <summary>Si è assottigliata: chi se n'è andato non torna.</summary>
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
    /// <summary>Lo script della battaglia, se è della storia e ne ha uno.</summary>
    private BattleTale _tale;
    private string _all;
    private bool Told => _tale != null && _formations[_group].Script != null;
    private Label _choices;
    private BattleBanner _banner;
    /// <summary>La scritta della battaglia che cominciano i nemici; null se la cartella estratta è di prima.</summary>
    private string _beaten;
    private IReadOnlyCollection<Fighter> _spot = Array.Empty<Fighter>(); // il nemico che agisce, o quelli che stiamo colpendo: gli altri restano in penombra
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
    /// <summary>La luce sulle figure nel posto dove si combatte: il bagliore ne aggiunge, e il gioco le tiene basse apposta.</summary>
    private float _dim = 1;
    private Camera3D _camera;
    private readonly bool _empty = (Viewer.Argument("senza") ?? "").Split(',').Contains("figure");
    private Label _label;
    private int _place, _group, _view;
    /// <summary>Di quanto l'incontro sposta la telecamera, all'apertura e poi: un boss alto si guarda da più in su.</summary>
    private Vector3 _opening, _shift;
    private double _since;
    /// <summary>Quanto ci mette a scivolare da una all'altra, in secondi: a velocità costante.</summary>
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
        var speaker = new CanvasLayer { Layer = 1 }; // chi si fa avanti a parlare non prende il bagliore
        AddChild(speaker);
        var field = new CanvasLayer { Layer = 0 }; // il campo sotto il suo bagliore, e il menu sopra tutti e due
        AddChild(field);
        _layers.AddRange(new[] { layer, field, speaker });
        field.AddChild(_stage);
        // Godot copia lo schermo una volta per strato, al primo che lo chiede: senza rifarla il bagliore ridisegnerebbe il campo com'era prima dei veli e degli effetti in negativo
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
        if (Directory.Exists(backdrops)) _backdrops.AddRange(Directory.GetFiles(backdrops, "*.glb").OrderBy(f => f, StringComparer.Ordinal));
        try { LoadTables(Path.Combine(folder, "tabelle")); }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            _label.Text = $"Non trovo i dati della battaglia: {e.Message}\nPrima serve la sonda: dotnet run --project Burroughs.Probe -- <cartella di smt4-extract>";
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
        else Overture(); // senza una mappa dietro la musica della battaglia parte subito
        PressKeys();
    }

    /// <summary>
    /// Creata prima che serva, mentre la mappa è ancora al buio: tabelle, menu ed effetti sono un quarto di secondo su un PC e più di uno su un telefono, e al primo nemico toccato si
    /// vedeva. Dorme finché non la si chiama.
    /// </summary>
    public bool Idle { get; set; }

    private void Sleep()
    {
        Visible = false;
        foreach (var l in _layers) l.Visible = false;
        _tale?.Uncover();
        ProcessMode = ProcessModeEnum.Disabled;
    }

    /// <summary>Il fondale di questa zona, e i disegni di chi ci gira: anche loro prima.</summary>
    /// <param name="groups">Gli incontri che si possono fare qui.</param>
    public void Foresee(string stage, IEnumerable<int> groups)
    {
        if (Visible) return;
        int home = stage == null ? -1 : _backdrops.FindIndex(b => Path.GetFileNameWithoutExtension(b) == stage);
        if (home >= 0 && (home != _place || _backdrop == null)) ShowBackdrop(home);
        foreach (int demon in groups.Distinct().SelectMany(g => _formations.FirstOrDefault(f => !f.Event && f.Id == g)?.Demons ?? Array.Empty<int>()).Distinct())
            if (HordeOf(demon) == null) EnemySprite.Begin(ArtOf(demon));
        foreach (int sound in new[] { Encounters, Victory, Opens, Stands, FoeFalls, FoeComes }) _sounds?.Begin(sound);
    }

    /// <summary>Si combatte: la squadra è quella della volta prima. Va chiamata anche prima di mettere la scena nell'albero.</summary>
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
        // La borsa è una sola: in battaglia servono solo gli oggetti che si usano, gli altri restano dove sono.
        if (!Story.Underway) return;
        _bag.Clear();
        foreach (var (id, item) in _items) if (Story.Bag.GetValueOrDefault(id) is > 0 and var many) _bag[item] = many;
    }

    /// <summary>Si torna sulla mappa. La scena resta lì, spenta, con la squadra e la borsa.</summary>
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

    /// <summary>In una battaglia d'allenamento, come rimettere squadra e borsa: vedi <see cref="Burroughs.Play.Playthrough.Rehearse"/>.</summary>
    private Action _restore;
    private TbcrFile _drills;
    /// <summary>Con chi si combatte e quanto tempo c'è, se è un allenamento.</summary>
    private DrillSheet _drill;

    /// <summary>
    /// In un allenamento il tempo è contato: passata la mano una volta di troppo coi nemici in piedi è persa, e lo script dice la sua come alla fine (esito 13, 0x001FD358).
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
            if (press.Length == 2 && press[0] == 'k' && char.IsDigit(press[1])) { Decide(press[1] - '0'); continue; } // k1: il tasto 1
            if (double.TryParse(press, System.Globalization.CultureInfo.InvariantCulture, out double pause)) { await Wait(pause); continue; }
            if (press[0] == 'x' && press[1..].Split('/') is { Length: <= 2 } film && int.TryParse(film[0], out int many)) // x40: quaranta foto di fila, un fotogramma sì e uno no; x40/4: una ogni quattro
            {
                for (int i = 0; i < many; i++, _shots++)
                {
                    await Frames(film.Length == 2 ? int.Parse(film[1]) : 2);
                    Traced.Note($"foto {_shots}");
                    GetViewport().GetTexture().GetImage().SavePng($"{Viewer.Argument("foto")?.Replace(".png", "")}-{_shots:000}.png");
                }
                continue;
            }
            if (press.StartsWith("vinci")) // sempre il primo comando, finché dura; vinci20: al massimo per venti secondi
            {
                for (double left = double.TryParse(press[5..], out double most) ? most : double.MaxValue; !_over && left > 0; left -= 0.2)
                {
                    if (_tale is { Running: true }) _tale.Hear("ui_accept");
                    else if (_menu is { Now: not BattleMenu.Page.Quiet }) _menu.Handle(new InputEventAction { Action = "ui_accept", Pressed = true });
                    await Wait(0.2);
                }
                continue;
            }
            if (press.StartsWith("noi:") || press.StartsWith("fa:") || press.StartsWith("loro:")) // fa:127: come noi:127, ma vale come il turno di chi tocca. loro:Zan: un nemico lancia Zan, chiunque sia; anche col numero, loro:138
            {
                bool theirs = press[0] == 'l';
                var (who, skill) = (_battle.Side(theirs).First(), _skills.FirstOrDefault(s => s != null && press[(press.IndexOf(':') + 1)..].Replace('_', ' ') is var asked && (s.Name == asked || _menu.TitleOf(null, s, null) == asked || asked == $"{s.Id}")));
                if (skill == null) { GD.PrintErr($"abilità {press}: non c'è"); continue; }
                _menu.Open(BattleMenu.Page.Quiet);
                var on = _rounds.Anyone(who, skill, _battle);
                if (on.Count == 1 && on[0].Enemy == theirs) on = new[] { _battle.Team(theirs).Where(f => f.Standing).MinBy(f => (float)f.Hp / f.MaxHp) }; // una cura va al più ferito
                if (press[0] == 'f') Act(_menu.Actor, new BattleMenu.Order(skill), on);
                else Trouble.Watch(Resolve(who, skill, on));
                continue;
            }
            if (press is "fuga0" or "fuga1") { _menu.Open(BattleMenu.Page.Quiet); Trouble.Watch(Try(press == "fuga1")); continue; } // fallita, riuscita
            if (press == "regge") { await Hold(); return; }
            if (press.StartsWith("giro:")) { await Tour(press[5..]); return; } // giro:0-99, un incontro dopo l'altro
            if (press.StartsWith("abilita:")) { await Showcase(press[8..]); return; } // abilita:1-99, una dopo l'altra, da noi e da loro
            if (press == "torna")
            {
                await Closed();
                if (Visible) Leave(); // dopo i risultati se n'è già andata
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
            if (press == "basta") { Automates(new InputEventAction { Action = "ui_cancel", Pressed = true }); continue; } // B durante la battaglia automatica
            while (_menu is { Ready: false } && !_over && !Speaks()) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (Speaks()) { _tale.Hear("ui_" + press); continue; }
            if (_result is { Open: true }) { _result.Hear("ui_" + press); continue; }
            if (press is "auto" or "punta") { Automate(press == "auto" ? AutoMode.Plain : AutoMode.Pinpoint); continue; }
            if (press is "schede" or "nemici") { Study(press == "nemici"); continue; }
            if (press == "ghigni") { var turn = _rounds.Current(_battle.Side(false)); foreach (var f in _party.Where(f => f != null)) { (f.Smirking, f.Hp) = (f != turn, f != turn ? 10 : 1); if (f != turn) _menu.Smirks(f); } continue; } // tutti meno chi tocca
            if (press == "ghigno") { foreach (var f in new[] { _party[1], _foes[0] }) { f.Smirking = true; _menu.Smirks(f); } continue; }
            if (press == "flynn") { while (_menu.Actor is { Hero: false }) { Act(_menu.Actor, null, Array.Empty<Fighter>()); await Wait(1.5); } continue; } // gli altri passano finché tocca a lui
            if (press == "fragili") { foreach (var f in _party.Where(f => !f.Hero)) f.Hp = 1; _party[0].Hp = _party[0].MaxHp = 999; continue; } // il primo colpo li fa cadere
            if (press.StartsWith("cade:")) { _party[int.Parse(press[5..])].Hp = 0; Bury(); _menu.Open(_menu.Now); continue; }
            if (press == "malconci") // due compagni a un terzo dei PV, e chi c'è sa Diarama e Media
            {
                foreach (var f in _party) f.Skills = f.Skills.Concat(new[] { 82, 84 }).Distinct().ToArray();
                foreach (var f in _party.Skip(1).Take(2)) f.Hp = f.MaxHp / 3;
                _menu.Open(_menu.Now);
                continue;
            }
            if (press == "scudi") { foreach (var f in _foes) f.Tetrakarn = f.Makarakarn = true; continue; }
            if (press.StartsWith("resiste:")) { foreach (var f in _foes) f.Resistances = Enumerable.Repeat(new Resistance(int.Parse(press[8..]), 100), Resistance.Count).ToArray(); continue; } // 1 annullano, 3 riflettono, 4 assorbono
            if (press == "deboli") { foreach (var f in _foes) f.Hp = 1; continue; } // il prossimo colpo li abbatte
            if (press.StartsWith("pv") && int.TryParse(press[2..], out int pv)) { _wounds = pv; continue; } // i PV dei nemici, un attimo prima del prossimo colpo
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

    /// <summary>Per le prove: aspetta la fine e chiude i risultati premendo sempre lo stesso tasto.</summary>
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
            // Senza, nessuno sceglierebbe mai niente e la battaglia aspetterebbe per sempre: meglio dirlo e chiudere.
            GD.PrintErr($"La battaglia non può cominciare, manca il menu ({layout}, {folder}): {e.Message}");
            GetTree().Quit(1);
            return;
        }
        layer.AddChild(_menu);
        _menu.Heard = n => _sounds?.Play(n);
        layer.AddChild(_banner = new BattleBanner(folder) { Heard = n => _sounds?.Play(n) });
        _notices = BattleNotices.Open(folder);
        string beaten = Path.Combine(folder, "comincia_nemico.txt");
        _beaten = File.Exists(beaten) ? File.ReadAllText(beaten) : null;
        if (Rewards.Ready(_all)) layer.AddChild(_result = new BattleResult(folder) { Heard = n => _sounds?.Play(n), Hums = n => _sounds?.Music(n, falls: n == 0 ? Burroughs.Events.EventStage.MusicEnds : Burroughs.Events.EventStage.MusicYields), Rings = n => _sounds?.Ring(n) ?? 0, Silences = n => _sounds?.Silence(n) });
        _menu.Skills = _skills;
        _menu.PortraitOf = f => f.Hero ? "st_bu_pc001" : $"st_bu_en{_pictures[f.Demon]:000}";
        _menu.NumbersOf = (f, still) => Chest(f, false) is { } at
            ? _camera.UnprojectPosition(still ? at : at + new Vector3(-1.7f, 2, 0)) : Vector2.Zero; // 0x0023CE64, 0x00493560
        _menu.Said += text => _choices.Text = text;
        _menu.Chosen += Act;
        _menu.Swaps = Swap;
        _menu.Struck = at => _field.Where(o => o.Sprite.Visible && o.There > 0.5f && o.Who.Standing).Select(o => (o.Who, Box: o.Sprite.GetGlobalTransform() * new Rect2(o.Sprite.Frame.Position - o.Sprite.Ground, o.Sprite.Frame.Size)))
            .Where(o => o.Box.HasPoint(at)).OrderBy(o => ((at - o.Box.GetCenter()) / o.Box.Size).LengthSquared()).Select(o => o.Who).FirstOrDefault(); // di due che si coprono, quello che ha il dito più in mezzo
        _menu.Reaches = Summons;
        _menu.Fills = Fills;
        _menu.Reserve = () => Party.Squad.Where(f => !f.Hero && !_party.Contains(f)).ToArray();
        _menu.Tactics = (who, bag) => new Tactician(_rules, SkillOf).Weigh(who, _rounds.Waiting, _icons, _battle, bag);
        if (Directory.Exists(Path.Combine(folder, "faceiconall"))) layer.AddChild(_worn = new EffectsPanel(folder) { PictureOf = Party.PictureOf, Crowd = f => f.Enemy && f.Demon >= 0 && f.Demon < _hordes.Length && _hordes[f.Demon] != null });
        _menu.Hears = sound => _sounds?.Play(sound);
        _menu.Aside = () => _worn?.Aside ?? 0;
        if (File.Exists(Path.Combine(folder, "SortMenuTable.tbb")) && Directory.Exists(Path.Combine(folder, "sortmenu"))) layer.AddChild(_status = new StatusChoice(folder));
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

    /// <summary>Chi agisce ha scelto.</summary>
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
            if (away) { if (await Tell(BattleMoment.Fled)) Away(); return; }
            _choices.Text = "Fuga fallita: tocca ai nemici";
        }
        else if (order?.Swap == true) who = await Changes(who);
        else if (order?.Fuse == true) who = await Merges(who);
        else if (targets.Count == 0) { Spend(Outcome.Passed); _choices.Text = $"{who.Name} passa"; }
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


    /// <summary>L'azione secondo le regole, con i numeri che compaiono e le icone che se ne vanno.</summary>
    private async System.Threading.Tasks.Task Resolve(Fighter who, Skill skill, IReadOnlyList<Fighter> targets, BattleMenu.Order order = null, bool panics = false)
    {
        var item = order?.Item;
        if (item is { Lasting: false }) _bag[item]--;
        var battle = _battle;
        bool theirs = _battle.Side(true).Contains(who);
        bool brief = _auto != AutoMode.Off;
        // il tema degli incontri normali: un passo dopo la conferma del bersaglio (0x003CC89C), o quando comincia l'azione di chi non passa dal menu (0x003D3DB8)
        if (brief || theirs) March(); else Later(1, March);
        if (!brief && !theirs) await Wait(Banners.WeWait / 30.0);
        if (battle != _battle || !IsInsideTree()) return;
        var spot = theirs ? new[] { who } : targets.Where(_battle.Side(true).Contains).ToArray();
        var (paid, struck) = (0, false); // i PM scendono quando compare l'etichetta, non al colpo (misurato in Pocky): qui si anticipano, e chi fa i conti li ritrova
        if (!brief) Later(Banners.LabelComes, () =>
        {
            if (!struck && item == null && skill != null) who.Mp -= paid = Math.Min(who.Mp, who.CostOf(skill));
            _banner.Label(_menu.TitleOf(who, skill, order), _menu.SignOf(who, skill, order), who: who, skill: order?.Item == null ? skill?.Id ?? 0 : 0);
            if (spot.Length > 0) (_spot, _dimmed) = (spot, true);
        });
        var staging = StagingOf(who, skill, order, targets.Count > 0 ? !targets[0].Enemy : theirs); // conta su chi cade, non chi la fa (0x003CF124)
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
        var answers = skill?.Summons == true && !theirs && !panics ? Answers(who, targets) : null; // conta dall'etichetta, non dal colpo
        var stood = (skill?.Dies == true ? targets.Append(who).Distinct() : targets).Where(t => t.Standing).ToArray(); // con Recarmdra cade chi la usa
        var field = _field.Where(e => e.Who.Standing).ToArray(); // anche le figure che una schiera ha già perso: nel gioco restano in elenco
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
        // Quello che prende Flynn lo sente in parte anche chi si porta (0x003CE230).
        if (_guest is { Ward.Shares: > 0 and var share, Standing: true } felt) {
            int part = result.Hits.Where(h => h.On.Hero && h.Hp < 0).Sum(h => -h.Hp * share / 100);
            Hurt(felt, part);
            if (part > 0) Murmur(felt, w => w.Hurt);
        }
        bool horde = field.Any(e => e.Of > 0);
        int[] waits = brief ? new int[field.Length] : staging.Fall(horde).Waits(field.Select(e => e.At.X).ToArray(), horde, _tremor); // contano tutti quelli in campo, non solo i colpiti
        int WaitOf(Fighter f) => Array.FindIndex(field, e => e.Who == f) is var k && k >= 0 ? waits[k] : 0;
        // quanti posti e colpi ha davanti ognuno, e quanti passi dopo il primo gli arriva il suo
        var places = brief ? new int[result.Hits.Count] : BattleRules.Places(line, result.Hits, item == null && BattleRules.Scatters(who, skill, order?.Gun ?? false));
        var after = result.Hits.Select((h, i) => brief || h.Back ? 0 : staging.NumberWaits(horde, WaitOf(h.On), places[i])).ToArray();
        int Last(Fighter f, int[] of) => result.Hits.Select((h, i) => h.On == f && !h.Back ? of[i] : 0).DefaultIfEmpty(0).Max();
        int pays = brief ? 0 : Math.Max(0, staging.Pays - staging.Hit);
        Mourn(late: f => result.Paid?.On == f && f == who ? pays + Beats.CrossSoon - Beats.CrossComes : Last(f, after)); // chi si sacrifica cade 25 passi dopo aver pagato (0x003D5548)
        foreach (var hit in result.Hits) Story.Now.Deeds.Add(_party.Contains(hit.On) || Party.Squad.Contains(hit.On) ? Deed.Sustained : Deed.Dealt, -hit.Hp); // 0x00255FE4
        Traced.Note("colpiti " + string.Join(", ", result.Hits.Select(h => $"{h.On.Name} {h.Hp} ({h.On.Hp})")));
        if (brief) LandsBriefly(result, stood); else Lands(staging, result, stood, after);
        _replies = result.Replies;
        if (vain) { Holds(); Notice(BattleNotices.InVain); } else if (robbed == 0 || brief) Notices(who, skill, result, grinned, here); // se no, quando se ne va il riquadro della macca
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
        Soon(after.DefaultIfEmpty(0).Max(), () => // se ne vanno con l'ultimo colpo della fila (misurato in Pocky con Maragion su quattro)
        {
            if (_menu != null) _menu.Icons = left;
            _menu?.Spent(had);
            if (!brief && !who.Guest) Pays(result.Outcome);
        });
        bool last = _icons.Total == 0;
        if (_call == null) _choices.Text = $"{who.Name}: {item?.Name ?? skill?.Name ?? (order?.Gun == true ? "pistola" : "attacco")} su {string.Join(", ", targets.Select(t => t.Name))}. {Said(result)}";
        var foes = stood.Where(t => t.Enemy).ToArray();
        var fallen = foes.Where(f => !f.Standing && f.Hp <= 0).ToArray();
        if (brief)
        {
            foreach (var f in result.Smirks) _menu.SmirksQuietly(f); // niente scritta né suono: visto e sentito in Pocky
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
        // la telecamera resta su chi cade finché non è sparito, e su chi è colpito finché si legge il numero
        double falls = await Rests(battle);
        if (battle != _battle || !IsInsideTree()) return;
        bool owed = Owes(who);
        foreach (var hit in result.Hits.Where(h => h.Sent)) Send(hit.On);
        Bury();
        double rest = Math.Max(0.2, told - lingers - falls) - (Follows() ? WaveHastens / 30.0 : 0);
        if (owed) _rest = rest; else await Wait(rest); // lo script parla nel passo in cui spariscono i numeri (incontro 31 in Pocky): il respiro viene dopo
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

    /// <summary>Gli avvisi di un'azione: chi non cade (0x003C0460), l'effetto dell'abilità, chi sorride e chi è stato portato via (0x003CB610).</summary>
    private void Notices(Fighter who, Skill skill, ActionResult result, Fighter[] grinned, Fighter[] here)
    {
        if (_notices == null) return;
        Holds();
        foreach (int wall in result.Hits.Select(h => h.Wall).Where(w => w != 0).Distinct()) Notice(wall);
        if (skill?.Shifts == true && result.Hits.Any(h => h.Pierced)) Notice(BattleNotices.Pierces);
        foreach (var _ in result.Hits.Where(h => h.Slain)) Notice(BattleNotices.Slays);
        _banner.Info(_notices.After(skill, result, result.Hits.FirstOrDefault()?.On.Name ?? who.Name, BattleNotices.AllOf(_party))); // il nome è di chi riceve (+0x18, 0x00345AF0)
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
        Outcome.Missed => "mancato", Outcome.Blocked => "annullato", Outcome.Reflected => $"riflesso, {-h.Hp} a {h.On.Name}", Outcome.Absorbed => $"assorbito, {h.Hp} a {h.On.Name}", Outcome.Nothing => "nessun effetto",
        Outcome.Weak => $"{-h.Hp}, punto debole", Outcome.Critical => $"{-h.Hp}, critico", _ => h.Hp < 0 ? $"{-h.Hp}" : h.Hp > 0 ? $"+{h.Hp}" : "fatto",
    })) + string.Concat(r.Smirks.Select(f => $". Smirk di {f.Name}"));

    /// <summary>Due icone perse, o tutte, si sentono (0x0026C120).</summary>
    private void Pays(Outcome outcome) { if (outcome is Outcome.Missed or Outcome.Blocked or Outcome.Reflected or Outcome.Absorbed) Later(Banners.CostlyWaits, Costly); }

    private void Spend(Outcome outcome)
    {
        var had = _icons;
        SetIcons(_icons.After(outcome, _battle.Dearer));
        _menu?.Spent(had);
        Pays(outcome);
        if (_icons.Total == 0) _menu?.Retires(0);
    }

    /// <summary>Comincia il turno di una squadra: le sue icone, e la striscia col nome.</summary>
    private void Takes(bool theirs)
    {
        _menu.EnemyTurn = theirs;
        SetIcons(_dealt = BattleRules.IconsOf(theirs ? _battle.Side(true) : _party));
        _menu.Enters(theirs);
    }

    /// <summary>Le icone con cui è cominciato il turno: uno script può rimetterle (Xi Wangmu, quando cade la barriera).</summary>
    private TurnIcons _dealt;

    private void SetIcons(TurnIcons now, bool seen = true)
    {
        _icons = now;
        (_battle.Icons, _battle.OtherIcons) = (now.Whole, now.Total);
        if (seen && _menu != null) _menu.Icons = now;
    }

    /// <summary>Passi esatti: un orologio se ne accorge al fotogramma dopo.</summary>
    private async System.Threading.Tasks.Task Steps(int steps) { if (steps > 0) await Wait((steps - 0.5) / 30); }
    private async System.Threading.Tasks.Task Wait(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    /// <summary>Tocca al prossimo dei miei, nell'ordine del gioco. Chi dorme, è bloccato o nel panico può non poter scegliere.</summary>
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
        _chose = false; // il prossimo turno nostro la striscia rientra da destra
        _rounds.Finish(_battle.Side(false));
        if (_rounds.Guest(_battle) is { } guest)
        {
            _menu.Open(BattleMenu.Page.Quiet);
            if (!_sounds.Speaking) Company(GuestVoices.Acts); // 0x003091D8
            if (_auto == AutoMode.Off)
            {
                _menu.Hushes(guest.Ward == null ? $"st_bu_en{_menu.GuestFace:000}" : null); // il busto ha il numero della faccina (0x00262288)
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
            if (_icons.Total > 0) { NextOfMine(); return; } // lo script ha rimesso il turno alla squadra
            _rounds.Finish(_battle.Side(false));
        }
        // Una candela accesa si consuma da sola, un turno dopo l'altro (0x003CBCB0).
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
    /// <summary>La candela: dopo quanti passi lo dice e dopo quanti brucia (misurati in Pocky), quanto si resta a guardare (0x003CBD60), il colore del lampo e il suono, gli stessi del veleno (0x003D0624).</summary>
    private const int BurnTold = 8, BurnBites = 23, BurnsFor = 30, SickHue = 11, BurnSound = 0x185;
    /// <summary>L'ospite parte qualche passo dopo uno di noi: la sua etichetta compare al diciottesimo (misurato in Pocky).</summary>
    private const int GuestWaits = 5;

    /// <summary>Un colpo a chi si porta, e quanti PV gli restano per la prossima battaglia.</summary>
    /// <summary>Nella striscia "info", che cosa succede a chi si porta sano e salvo.</summary>
    private void Murmur(Fighter ward, Func<(int Idle, int Hurt, int Burns), int> which)
    {
        string file = Path.Combine(_all, "eventi", "SubQuestGuest.mbm");
        if (ward.Ward == null || _murmurs == null && !File.Exists(file)) return;
        _murmurs ??= BattleNotices.Company(File.ReadAllBytes(file));
        if (_murmurs(which(ward.Ward.Says), ward.Name) is { Length: > 0 } said) _banner?.Info(said);
    }
    private Func<int, string, string> _murmurs;

    private void Hurt(Fighter ward, int by)
    {
        if (by <= 0) return;
        ward.Hp = Math.Max(0, ward.Hp - by);
        GD.Print($"{ward.Name}: {-by} PV, ne restano {ward.Hp} su {ward.MaxHp}");
    }

    /// <summary>Vero se il suo stato ha deciso per lui: ha perso il turno, o nel panico ha lanciato un'abilità a caso.</summary>
    private async System.Threading.Tasks.Task<bool> Helpless(Fighter who)
    {
        var chat = (who.Distracted, who.Chatting);
        var will = _rounds.Wakes(who);
        var skill = will == Will.Whim ? _rounds.Whim(who, SkillOf) : null;
        if (BattleNotices.Turn(who, will, skill != null, chat, _party.Any(f => f is { Hero: true, Hp: <= 0 })) is { } said) Notice(said, who);
        if (will == Will.Acts) return false;
        _menu.Open(BattleMenu.Page.Quiet);
        if (skill != null) { await Resolve(who, skill, _rounds.Anyone(who, skill, _battle), panics: true); return true; }
        _choices.Text = $"{who.Name} perde il turno";
        if (!who.Guest) Spend(Outcome.Nothing);
        await Wait(0.8);
        return true;
    }

    /// <summary>Fra un'azione e l'altra: la fila va avanti, il veleno e il contagio fanno il loro, poi arrivano i contrattacchi.</summary>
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
            _choices.Text = $"Il veleno toglie {lost} PV a {who.Name}";
            await Wait(0.6);
        }
        foreach (var reply in replies)
        {
            if (battle != _battle || !IsInsideTree()) return;
            if (_rules.Answer(reply, who) is not { } result) continue;
            _choices.Text = $"{reply.Who.Name} risponde a {who.Name}. {Said(result)}";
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
        // chiusa la scena (0x003C7988) il respiro ricomincia da capo; a icone finite la striscia torna solo per andarsene
        if (_icons.Total == 0) _menu.Retires(Beats.SceneRibbon / 30.0);
        await Steps(_icons.Total == 0 ? Beats.SceneTurns : Beats.SceneReturns);
    }

    private double _rest;

    /// <summary>Nell'ultimo script qualcuno ha parlato, e la striscia del turno era via.</summary>
    private bool _staged;

    /// <summary>Chi ha agito per ultimo: è di lui che parla lo script quando chiede di "sé" (0x0027EB98).</summary>
    private Fighter _acted;

    /// <summary>Se per questi quattro Smirk la ricompostezza è già passata.</summary>
    private bool _composed;

    /// <summary>
    /// "Everyone has gained their composure!" (0x003CA558): dopo l'azione, tolto l'avviso dello Smirk, l'effetto passa da un ritratto all'altro a cinque
    /// passi di distanza, e cinque passi dopo ognuno vede il suo numero.
    /// </summary>
    private async System.Threading.Tasks.Task Compose()
    {
        var was = _party.Select(f => (f?.Hp ?? 0, f?.Mp ?? 0)).ToArray();
        var hits = BattleRules.Compose(_party, ref _composed);
        if (hits.Count == 0) return;
        var battle = _battle;
        // le barre salgono una alla volta: misurato in Pocky, sei passi dopo il suono e poi ogni cinque
        var gains = hits.Select((h, i) => (Hp: h.On.Hp - was[i].Item1, Mp: h.On.Mp - was[i].Item2)).ToArray(); // il numero dice di più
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
    /// <summary>Il suono dei numeri (0x0027E468): esce una volta sola.</summary>
    private const int Composes = 0x1C1;
    /// <summary>Misurato in Pocky, dalla fine dell'avviso di prima.</summary>
    private const int ComposureWaits = 12;

    /// <summary>Parla uno script della storia.</summary>
    private bool _scripted;

    private Skill SkillOf(int id) => id > 0 && id < _skills.Length ? _skills[id] : null;

    /// <summary>Lascia parlare lo script. Falso se intanto si è passati ad altro.</summary>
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
        if (when is not (BattleMoment.OurTurn or BattleMoment.TheirTurn or BattleMoment.AfterAction)) Beside(-1); // gli altri momenti sono scene da subito (0x0027E7F8); questi solo se lo script lo dice
        if (last != null) await _tale.Play(last);
        if (_tale.Cues.Closed != true) await _tale.Play(when, fallen);
        _menu?.Unmark(false);
        _scripted = false;
        if (battle != _battle || !IsInsideTree()) return false;
        if (_battle.Side(true).Any()) _tale.Cues.Resume(); // a battaglia vinta non torna più: visto in Pocky nell'incontro 57, con tre icone rimaste
        if (!_tale.Cues.Closed) return true;
        // Lo script l'ha chiusa: niente premi, e la storia va avanti come se fosse vinta.
        (_over, _ending) = (true, Ending.Won);
        GD.Print($"chiusa dallo script al turno {_battle.Turn}");
        if (_call != null) Leave(); else _choices.Text = "Chiusa dallo script.\nInvio: ancora con la stessa squadra.";
        return false;
    }

    /// <param name="opens">All'apertura non c'è nessuna fascia: la battaglia comincia e basta.</param>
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

    /// <summary>I nemici agiscono uno dopo l'altro, nell'ordine del gioco, finché hanno icone.</summary>
    private void TheirTurn(bool opens = false) => Trouble.Watch(TheirTurnNow(opens));
    private async System.Threading.Tasks.Task TheirTurnNow(bool opens)
    {
        var battle = _battle;
        if (!opens) Takes(true); // all'apertura sono entrate con la scritta
        Beside(-1);
        Traced.Note("turno loro");
        if (!opens) _sides++;
        if (await Expires()) return;
        _rounds.Begin(_battle.Side(true));
        if (!opens && _auto != AutoMode.Off) { await Steps(Banners.BriefTurns); _banner.Turn(true); await Steps(Banners.BriefDecides); }
        else if (!opens) await Wait(_banner.Turn(true)); // i nemici non aspettano che la fascia se ne vada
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
            _choices.Text = $"{self.Name} non fa niente";
            if (!self.Guest) Spend(Outcome.Nothing); else Murmur(self, w => w.Idle);
            await Wait(0.8);
            return;
        }
        _called = d.Calls;
        await Resolve(self, skill, d.Targets);
        _called = 0;
    }

    /// <summary>Prima di chiudere, lo script dice la sua su ogni nemico caduto e poi sulla vittoria.</summary>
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
        _news = (won ? "Vittoria. " : "Sconfitta. ") + news + (_call != null ? "\nInvio: si torna a camminare." : (won ? "\nInvio: ancora con la stessa squadra. N: squadra nuova." : "\nInvio per ricominciare con una squadra nuova.")
            + " Pag giù: un altro gruppo.");
        if (won && _result != null && _booty != null) Celebrate(before);
        else if (won && _call != null && _formations[_group].Unpaid) Leave();
        else Ask();
        return true;
    }

    /// <summary>Persa: dall'ultimo colpo passano 65 passi, 36 dei quali già contati, poi lo schermo si chiude in altri 41. Misurato in Pocky.</summary>
    private const int DarkensAfter = 29, DarkensFor = 41;
    /// <summary>Persa: si lascia vedere com'è finita, poi se ne occupa la mappa.</summary>
    private void Fall() => Trouble.Watch(FallNow());
    private async System.Threading.Tasks.Task FallNow()
    {
        var battle = _battle;
        await Wait(DarkensAfter / 30.0);
        if (battle != _battle || !IsInsideTree() || !Visible) return;
        Start(Defeat, Vector3.Zero, 1);
        _sounds.Music(0, falls: Burroughs.Events.EventStage.MusicEnds); // 0x001FD528: al secondo giro lo script non ne mette un'altra
        await Wait(DarkensFor / 30.0);
        if (battle == _battle && IsInsideTree() && Visible) Leave();
    }

    private string _news = "";
    private static readonly string[] StatNames = { "Forza", "Destrezza", "Magia", "Agilità", "Fortuna" };

    /// <summary>Chi aspetta una decisione, dopo la vittoria: prima il protagonista con i suoi punti, poi i demoni senza posto per un'abilità.</summary>
    private Fighter Asking => !_over || _celebrates ? null : Party.Squad.FirstOrDefault(f => f.Hero && f.Points > 0) ?? Party.Squad.FirstOrDefault(f => f.Waiting.Count > 0);

    private void Ask()
    {
        string question = Asking switch
        {
            null => "",
            { Hero: true } h => $"\n{h.Name} ha {h.Points} punti. " + string.Join("  ", StatNames.Select((s, i) => $"{Lit(i + 1)}: {s} {h.Stats[i]}")),
            var d => $"\n{d.Name} vuole imparare {SkillOf(d.Waiting[0])?.Name}. Al posto di: " + string.Join("  ", d.Skills.Select((s, i) => $"{Lit(i + 1)}: {SkillOf(s)?.Name ?? $"abilità {s}"}")) + $"  {Lit(0)}: rinuncia",
        };
        _choices.Text = _news + question;
        string Lit(int i) => i == _answer ? $"►{i}" : $"{i}";
    }

    /// <summary>La risposta su cui si sta: serve a chi non ha i numeri, cioè joypad e dita. Destra e sinistra la spostano, A la conferma.</summary>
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
    /// Si va via, scappando o per una tregua. Si prende quello che c'è nel conto (0x001F81EC): i nemici abbattuti ci entrano appena cadono (0x003BE9F8), e così
    /// l'esperienza presa parlando (misurato in Pocky). Se non c'è niente la schermata dei risultati è tutta a zero, con la musica della vittoria.
    /// </summary>
    private void Away(bool truce = false)
    {
        (_over, _ending) = (true, Ending.Fled);
        var before = Rewards.Standing();
        GD.Print($"{(truce ? "tregua" : "fuga")} al turno {_battle.Turn}: {string.Join(", ", _party.Select(p => $"{p.Name} {p.Hp}/{p.MaxHp}"))}");
        _booty = null;
        _news = (truce ? "Tregua. " : "Fuggiti. ") + Reward(left: true) + (_call != null ? "\nInvio: si torna a camminare." : "\nInvio: ancora con la stessa squadra. N: squadra nuova. Pag giù: un altro gruppo.");
        _choices.Text = _news;
        if (_result != null && _booty != null) Celebrate(before); else Ask();
    }

    /// <summary>Esperienza, livelli e oggetti. La squadra esce dalla battaglia com'è: PV, PM e veleno restano per la prossima.</summary>
    /// <param name="left">Ce ne siamo andati noi: le abilità che curano a battaglia vinta non valgono (0x003389D0).</param>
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
        var lines = gains.Select(g => $"{g.Who.Name} +{g.Experience}" + (g.Levels > 0 ? $", livello {g.Who.Level}" : "") + string.Concat(g.Learned.Select(s => $", impara {SkillOf(s)?.Name ?? $"l'abilità {s}"}"))).ToList();
        _fresh = spoils.Items.Keys.Where(Story.Now.Fresh).ToHashSet();
        foreach (var (id, many) in spoils.Items)
            if (_items.TryGetValue(id, out var item))
            {
                _bag[item] = Math.Min(item.Most, _bag.GetValueOrDefault(item) + many);
                lines.Add($"{item.Name} x{many}");
            }
            else { Story.Give(id, many); lines.Add($"{NameOf(id)} x{many}"); } // reliquie e cose da consegnare: qui non si usano
        string news = string.Join("; ", lines);
        GD.Print($"dopo: {news} | {string.Join(", ", Party.Squad.Select(p => $"{p.Name} liv {p.Level} {p.Hp}/{p.MaxHp} {p.Mp}/{p.MaxMp} stati {p.Ailments:X} esp {p.Experience}"))}");
        return news;
    }

    private IReadOnlyDictionary<int, Thing> _things = new Dictionary<int, Thing>();
    private string NameOf(int item) => _things.TryGetValue(item, out var thing) ? thing.Name : $"{item}";

    private void LoadTables(string folder)
    {
        var index = TbcrFile.Parse(File.ReadAllBytes(Path.Combine(folder, "NKMSortIndex.tbb")));
        (_names, _races) = (GameTables.Names(index), GameTables.Races(index));
        var demons = TbcrFile.Parse(File.ReadAllBytes(Path.Combine(folder, "NKMBaseTable.tbb")));
        _demons = demons.Tables[0];
        _pictures = GameTables.Pictures(demons);
        _hordes = Horde.Files(demons);
        _scripts = GameTables.Scripts(demons);
        _sheets = GameTables.Enemies(demons);
        _talkers = ParleySheet.ReadAll(demons);
        Hearken(folder);
        string numbers = Path.Combine(folder, "numeri.txt");
        if (File.Exists(numbers)) using (var file = new StreamReader(numbers)) _numbers = BattleNumbers.Load(file);
        var skills = TbcrFile.Parse(File.ReadAllBytes(Path.Combine(folder, "SkillData.tbb")));
        (_skills, _passives) = (GameTables.Skills(skills), Passive.ReadAll(skills));
        var encounters = TbcrFile.Parse(File.ReadAllBytes(Path.Combine(folder, "EncountData.tbb")));
        _areas = EncounterArea.ReadAll(encounters).OrderBy(a => a.Map == Naraku ? 0 : 1).ToArray();
        // Si chiede per ogni demone di ogni gruppo: l'elenco della cartella costa quanto una domanda sola.
        var drawn = Directory.Exists(_enemyFolder) ? Directory.GetFiles(_enemyFolder).Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase) : new HashSet<string>();
        bool Seen(int d) => d < _names.Length && (drawn.Contains(Path.GetFileName(ArtOf(d))) || HordeOf(d) != null); // di una schiera contano le figure: 703–722 un disegno loro non ce l'hanno
        var groups = encounters.Tables[2];
        for (int i = 0; i < groups.RowCount; i++)
        {
            var one = Formation.Read(i, groups.Row(i));
            if (one.Demons.Length > 0 && one.Demons.All(Seen)) _formations.Add(one);
        }
        TbcrFile Extra(string name) => File.Exists(Path.Combine(folder, name)) ? TbcrFile.Parse(File.ReadAllBytes(Path.Combine(folder, name))) : null;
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
        if (File.Exists(air)) _looks = StageLook.ReadAll(File.ReadAllBytes(air));
        if (Extra("MapAccessory.tbb") is { } skies) _skies = StageSky.ReadAll(skies);
        if (_formations.Count == 0) throw new InvalidDataException("nessun gruppo di nemici completo.");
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

    /// <summary>Il cielo, le luci, la nebbia e il bagliore del posto.</summary>
    private void Dress(string name)
    {
        AddChild(_backdrop);
        // --senza=figure,nebbia,bagliore,aloni,cieli,sun_ambient,sun_diffuse,fill_diffuse: per confrontare un pezzo alla volta con le foto del gioco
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
        if (int.TryParse(Viewer.Argument("smarrito"), out int missed) && _fought == 0 && _call == null) // per provarlo: il primo demone manca da tante battaglie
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
        // accanto a una schiera i compagni vanno più avanti, se lei sta nella fila di tutti (0x003C0D50)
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

    /// <summary>Finita la scena d'apertura il gioco carica i nemici: tanti passi in Pocky.</summary>
    private const int FoesLoad = 6;
    /// <summary>Chi comincerà, finita la scena d'apertura; niente se non ce n'è una.</summary>
    private Opening? _prelude;

    /// <summary>Certi scontri della storia si aprono con una scena, prima che arrivi qualcuno: sfumata la mappa si parla davanti al fondale vuoto (momento 9, 0x00334C58).</summary>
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

    /// <summary>Prepara lo script della battaglia, e gli dice dove guardare.</summary>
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
            _tale.Cues.Bursts = name => Start(name, InView + Drift, OnFoes, InScene, true); // davanti alla telecamera, posto 6 (0x002CFC10, 0x003DDA68)
            _tale.Cues.Health = id => _battle.Side(true).FirstOrDefault(f => f.Demon == id) is { } f ? (f.Hp, f.MaxHp) : null;
        }
        return _tale;
    }

    /// <summary>Il verso di chi comincia: un passo prima del suono dei nemici già in campo, tre prima che la mappa si sciolga (misurato in Pocky).</summary>
    private const int SpeaksAfter = TuneAfter + OpensAfter - 1;

    /// <summary>Le nostre icone entrano prima del turno, con i nemici che arrivano.</summary>
    private bool _early;

    private void Open(Opening first, bool staged = false) => Trouble.Watch(OpenNow(first, _carries, staged));
    private async System.Threading.Tasks.Task OpenNow(Opening first, bool wave, bool staged)
    {
        Trouble.Provoke("battaglia");
        var battle = _battle;
        bool theirs = _rules.EnemiesBegin(_battle, first, wave);
        bool announced = wave && !_formations[_group].Hushed;
        Tale().Cues.Herald = theirs ? 0 : _formations[_group].Herald;
        // Se cominciano loro, il primo a cui tocca si fa sentire appena prima che la mappa si sciolga (0x0023F65C; in Pocky due fotogrammi prima).
        if (theirs && !_formations[_group].Mute && _rounds.Order(_battle.Side(true)).FirstOrDefault() is { } eager) Later(_call != null && !staged ? SpeaksAfter : 0, () => Tale().Cry(eager.Demon, DemonVoices.Glad));
        // Se cominciamo noi i riquadri entrano coi nemici, prima che si parli; se cominciano loro, solo con l'allarme. Se non c'è niente da dire le icone seguono i riquadri di due passi, e il menu
        // di ventiquattro: uno o cinque nemici, già in campo o no, è lo stesso (misurato in Pocky, incontro 2 con 1, 2, 3 e 5 nemici).
        _early = _call != null && !wave && !theirs && !Tale().Has(BattleMoment.Start) && !_field.Any(e => e.Of > 0 && Speaks(e.Who.Demon)); // una schiera muta fa come gli altri (Pocky, 681 e 703)
        if (_call != null && !wave && !theirs) Later(staged ? 0 : SeatsCome, () => { if (battle == _battle) _menu.Seats(true); });
        int comes = wave && _call != null ? WaveLoads + ComesAfter - OpensAfter : wave || staged ? ComesAfter - OpensAfter : TuneAfter + ComesAfter;
        if (announced) Notice(BattleNotices.Reinforced); // subito, prima che si apra il buco (0x001B638C; misurato in Pocky)
        if (_early) Later(SeatsCome + 2, () => { if (battle == _battle) Takes(false); });
        // La mappa sta ancora sfumando, poi arrivano. Una scena d'inizio non li aspetta: comincia coi riquadri (misurato in Pocky, incontri 5, 13 e 20).
        if (_call != null) await Wait((!wave && !theirs && Tale().Has(BattleMoment.Start) ? (staged ? 0 : SeatsCome) : !wave && Posed && (theirs || staged) ? (staged ? 0 : ReadyAt + 4) : _early && !staged ? SeatsCome + AsksAfter : comes + Queue() + ReadyAfter) / 30.0);
        if (battle != _battle || !IsInsideTree()) return;
        if (!theirs) await Chatter(first == Opening.Ambush ? HordeWord.Struck : HordeWord.Arrives); // se cominciano loro non parla (0x001B5A28)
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
            Later(Banners.TuneWarns, March); // il primo colpo loro porta il tema, e lo porta prima della sua etichetta (0x003D3DB8)
            await Wait((Banners.Warns - 2) / 30.0); // due passi se ne vanno prima che si veda il colpo: sedici in tutto, come in Pocky
            if (battle != _battle || !IsInsideTree()) return;
            TheirTurn(true);
        }
        else MyTurn(true);
    }

    /// <summary>Mette in campo i nemici del gruppo e la squadra: quella della battaglia prima, o una nuova.</summary>
    /// <summary>Da che parte sta: Flynn da quanto pende, tutti gli altri dalla scheda del demone (+5; 0x0023EE94, 0x00337500, 0x00338180).</summary>
    private int SideOf(Fighter f) => f.Hero ? BattleRules.SideOf(Story.Leaning) : f.Demon > 0 && f.Demon < _demons.RowCount ? BattleRules.SideFrom(_demons.Row(f.Demon)[5]) : 0;

    private void Gather(int[] demons)
    {
        _battle = new Battlefield(uint.TryParse(Viewer.Argument("seme"), out uint seed) ? seed + (uint)_fought++ : (uint)Time.GetTicksMsec());
        _rules = new BattleRules(_battle.Random, _numbers, int.TryParse(Viewer.Argument("difficolta"), out int level) ? level : Story.Difficulty) { Steady = _formations[_group].Steady, Tilt = _formations[_group].Tilt, Rooted = _formations[_group].Ranked, Side = SideOf };
        _rounds = new Rounds(_battle.Random) { Ranked = _formations[_group].Ranked };
        Story.Now.TakeGifts(); // di una battaglia persa o lasciata non resta niente
        if (_call == null && !_over) Party.Squad = Array.Empty<Fighter>(); // lasciata a metà: si ricomincia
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
            // per provare Swap: chi sta in riserva, con --riserva=78,245
            Party.Squad = Party.Squad.Concat((Viewer.Argument("riserva") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(d => Party.Follower(int.Parse(d)))).ToArray();
            foreach (var app in (Viewer.Argument("app") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)) Story.Now.Apps.Add(int.Parse(app));
        }
        _auto = AutoMode.Off;
        if (_menu != null) _menu.Auto = _auto;
        _party = Party.Into(_carries, _party);
        var hero = _party.First(f => f.Hero);
        _battle.Join(_party);
        if (_call == null && !_carries && Viewer.Argument("caduto") != null) hero.Hp = 0;
        if (int.TryParse(Viewer.Argument("stati"), out int ails)) foreach (var f in _battle.Fighters) f.Ailments |= ails; // per le foto
        if (_carries && _guest is { Hp: > 0 }) _battle.Join(new[] { _guest });
        else { _guest = null; Invite(int.TryParse(Viewer.Argument("ospite"), out int asked) ? asked : null); }
        if (_menu != null) (_menu.Party, _menu.AllEnemies, _menu.Guest, _menu.Bag) = (_party, _battle.Side(true).ToArray(), _guest, _bag);
        _choices.Text = "";
    }

    /// <summary>Un compagno a caso fra quelli che seguono Flynn: qualcuno viene sempre (0x003C88E4).</summary>
    private void Invite(int? asked = null)
    {
        if (Viewer.Argument("scorta") != null) // la battaglia da sola, per prova: le regole di chi si porta le legge il campo
        {
            Story.Skip();
            string rules = Path.Combine(_all, "eventi", "SubQuestData.tbb");
            if (Story.Now.Escorts.Count == 0 && File.Exists(rules)) Story.Now.Escorts = Escort.ReadAll(TbcrFile.Parse(File.ReadAllBytes(rules)));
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
    /// <summary>Le ondate già arrivate dopo la prima, quanti erano nella prima, quante volte è passata la mano in questa, e il livello più alto fra quelli con cui si è parlato.</summary>
    private int _waves, _first, _sides, _wits;
    /// <summary>Se ne sono andati tutti parlando: non arriva nessun altro (gestore +0x44A0, 0x00400000).</summary>
    private bool _quits;
    /// <summary>--rinforzi=100: la probabilità, per provarli.</summary>
    private readonly int? _relief = int.TryParse(Viewer.Argument("rinforzi"), out int relief) ? relief : null;

    /// <summary>Quale gruppo viene dopo questo, 0 se nessuno: si tira a sorte una volta sola, appena cade l'ultimo.</summary>
    private int? _follower;
    /// <summary>Vinto questo gruppo ne arriva un altro. Il suo avviso non aspetta che la striscia del turno sia uscita: cinque passi prima di ogni altra fine (misurato in Pocky, incontri 2 e 3).</summary>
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

    /// <summary>Vinto un incontro che ne ha un altro dietro, i nuovi nemici entrano e si continua: stessa squadra, stesse condizioni.</summary>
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

    /// <summary>Una squadra di prova: il protagonista e tre demoni di Naraku. Le sue abilità, le statistiche e la borsa sono inventate.</summary>
    private Fighter[] Recruit()
    {
        if (!Story.Underway && Story.Macca == 0) Story.Macca = 500; // per provare le trattative
        if (_lift == null && Story.Underway || Viewer.Argument("solo-flynn") != null) { _bag.Clear(); Party.Gather(); return Party.Squad; }
        const int level = 3;
        var (hp, mp) = _growth?.Hero(level) ?? (66, 40);
        var hero = new Fighter { Name = "Flynn", Hero = true, Doomed = 100, Level = level, Hp = hp, MaxHp = hp, Mp = mp, MaxMp = mp, Skills = new[] { 1, 19, 81 },
            Stats = new[] { 9, 9, 9, 9, 9 }, Strike = new Strike(0, 1, 1, 100, 100, 60) };
        // gradi=10:2,81:9 : le abilità che ha, e a che livello
        if (Viewer.Argument("gradi") is { } said) hero.Hear(said.Split(',').Select(p => p.Split(':')).Select(p => (int.Parse(p[0]), int.Parse(p[1]))).ToArray());
        Clothe(hero);
        var all = new[] { hero }.Concat(new[] { 474, 249, 109 }.Take(int.TryParse(Viewer.Argument("demoni"), out int beside) ? beside : 3).Where(d => d < _names.Length).Select(d =>
        {
            var row = _demons.Row(d);
            return Fighter.From(Demon.Read(d, row), _names[d].Name).Knowing(_passives);
        })).ToArray();
        if (_growth != null && (_lift ?? (int.TryParse(Viewer.Argument("livello"), out int asks) ? asks : null)) is { } start) foreach (var f in all) f.Rise(start, _growth, _battle.Random);
        // sanno=124,125 : abilità in più ai tre demoni, coi PM per usarle
        if (Viewer.Argument("sanno") is { } known) foreach (var f in all.Skip(1)) { f.Skills = f.Skills.Concat(known.Split(',').Select(int.Parse)).ToArray(); f.Mp = f.MaxMp = 999; }
        _bag.Clear();
        foreach (var (id, many) in Viewer.Argument("borsa") is { } asked ? asked.Split(',').Select(p => p.Split('x')).Select(p => (int.Parse(p[0]), int.Parse(p[1]))).ToArray() : new[] { (1, 5), (2, 3), (5, 3), (13, 2), (18, 2) }) if (_items.TryGetValue(id, out var item)) _bag[item] = many;
        return all;
    }

    // i vestiti sono veri, quelli con cui comincia la storia
    private void Clothe(Fighter hero)
    {
        var worn = (Viewer.Argument("vesti") ?? "61,420,540,660,661").Split(',').Select(v => int.TryParse(v, out int id) ? _gear.GetValueOrDefault(id) : null).Where(x => x != null).ToArray();
        if (worn.Length > 0) hero.Dress(worn, _passives);
    }

    /// <summary>Che cosa vuole fare un nemico: lo dice il suo script.</summary>
    private Decision Decide(Fighter self)
    {
        string file = Path.Combine(_mindFolder, (self.Guest ? _guestScript : _scripts[self.Demon]).ToUpperInvariant() + ".bf");
        if (!File.Exists(file)) file = Path.Combine(_mindFolder, "TMP.bf");
        return new EnemyMind(_battle, self, SkillOf).Decide(Flw0File.Parse(File.ReadAllBytes(file)));
    }

    /// <summary>La prima zona in cui si incontra il gruppo, a cominciare da Naraku.</summary>
    private EncounterArea AreaOf(Formation group) => _areas.FirstOrDefault(a => !group.Event && a.Groups.Any(g => g.Group == group.Id));

    private readonly Dictionary<int, Vector3?> _middles = new();
    private Vector3? MiddleOf(int demon) => _middles.GetValueOrDefault(demon);

    /// <summary>Le figure di un nemico che è una schiera, o null se è uno solo o ne manca un pezzo.</summary>
    /// <summary>L'Orda si fa sentire: arrivando, colpita di sorpresa, o quando discute e litiga invece di agire (0x001B5A04, 0x00346748).</summary>
    private async System.Threading.Tasks.Task Chatter(HordeWord word, Fighter who = null)
    {
        who ??= _field.Where(e => e.Of > 0 && e.Who.Standing).Select(e => e.Who).FirstOrDefault();
        string script = Path.Combine(_placeFolder, "..", "schiere", "LegionScr"), table = Path.Combine(_placeFolder, "..", "schiere", "LegionMsgTable.tbb");
        if (who == null || !_field.Any(e => e.Who == who && e.Of > 0) || !File.Exists(script + ".bf") || !File.Exists(table)) return;
        Tale().Cues.Horde = who.Demon;
        if (!Speaks(who.Demon, word)) return;
        _sounds?.Play(HordeTalk.Murmur);
        await Tale().Tell(script, HordeTalk.Procedures[(int)word], lines: Path.Combine(_placeFolder, "..", "schiere", "LegionMsg"));
        Tale().Hush();
    }

    /// <summary>Se quella schiera ha qualcosa da dire.</summary>
    private bool Speaks(int demon, HordeWord word = HordeWord.Arrives)
    {
        string table = Path.Combine(_placeFolder, "..", "schiere", "LegionMsgTable.tbb");
        if (!File.Exists(table)) return false;
        return (Tale().Cues.Words ??= new HordeTalk(TbcrFile.Parse(File.ReadAllBytes(table)))).Line(demon, (int)word) > 0;
    }

    private HordeFigure[] HordeOf(int demon)
    {
        if (_hordes[demon] is not { } name) return null;
        string file = Path.Combine(_placeFolder, "..", "schiere", name);
        if (!File.Exists(file)) return null;
        float depth = name.StartsWith("00") ? 15 : name.StartsWith("02") ? -20 : 0; // 0x003344D4
        byte[] bytes = File.ReadAllBytes(file);
        var all = Horde.Parse(bytes, depth);
        _middles[demon] = Horde.Middle(bytes, depth) is { } m ? new Vector3(m.X, m.Y, m.Z + Closer) : null;
        return all.All(f => File.Exists(Path.Combine(_enemyFolder, $"en{f.Art:000}.bin"))) ? Horde.Lined(all) : null;
    }

    /// <summary>I posti scritti nel file del gruppo, uno per nemico: chi il file non nomina, o nomina con un altro disegno, tiene quello d'ufficio (0x0033A250).</summary>
    private float?[] PlacesOf(Formation group)
    {
        _opening = _shift = Vector3.Zero;
        _since = 0;
        string file = Path.Combine(_placeFolder, group.PlacesFile);
        var none = new float?[group.Demons.Length];
        if (!File.Exists(file)) return none;
        var one = Arrangement.Parse(File.ReadAllBytes(file));
        var places = one.Places;
        _opening = new Vector3(one.OpeningShift.X, one.OpeningShift.Y, one.OpeningShift.Z);
        if ((Viewer.Argument("senza") ?? "").Contains("spinta")) _opening = Vector3.Zero; // per le foto accanto agli stati salvati, dove il boss è scritto a mano
        _slides = one.Slides / 30.0;
        _shift = (Viewer.Argument("senza") ?? "").Contains("spinta") ? Vector3.Zero : new Vector3(one.CameraShift.X, one.CameraShift.Y, one.CameraShift.Z);
        // del posto il gioco prende solo la X: le altre due servono alle schiere
        return none.Select((_, i) => places.Where(p => p.Unit == i + 4 && p.Demon == group.Demons[i] && p.Art == _pictures[p.Demon]).Select(p => (float?)p.Position.X).FirstOrDefault()).ToArray();
    }

    private void Describe()
    {
        if (_formations.Count == 0) return;
        var group = _formations[_group];
        string place = _backdrops.Count > 0 ? Path.GetFileNameWithoutExtension(_backdrops[_place]) : "nessun fondale";
        string home = AreaOf(group) is { } area ? $"mappa {area.Map} zona {area.Part}, {area.BackdropName}" : "nessuna zona";
        _label.Text = $"{(group.Event ? "evento" : "gruppo")} {group.Id} ({home}): {string.Join(", ", group.Demons.Select(d => $"{_names[d].Name} L{Demon.Read(d, _demons.Row(d)).Level}"))}" +
            $"\n{place}   inquadratura {_view}" +
            "\nfrecce, Invio, Backspace: menu   Pag su/giù: gruppo   Inizio/Fine: fondale   C: inquadratura   F: ferisci   Esc: modelli" +
            (_numbers.Estimated ? "\npotenziamenti, Smirk e difficoltà stimati: manca numeri.txt" : "");
    }

    public override void _Process(double delta)
    {
        _label.Visible = _call == null && !_celebrates && _menu?.Pointed == null && !_empty; // lì sopra c'è l'abilità scelta
        _choices.Visible = _call == null || _result == null; // in partita il gioco non scrive niente lì: su una voce grigia resta fermo e zitto (visto in Pocky)
        if (_scripted && _tale is { Says: true }) _staged = true;
        if (_menu != null) (_menu.Told, _menu.Bare) = (_scripted && (_tale.Says || _menu.Told && !_tale.Cues.Panels), _tale is { Cues.Panels: false } && (_scripted || !_battle.Side(true).Any()));
        if (_menu != null && (_empty || _bench is { Opened: true })) _menu.Visible = false;
        else if (_menu != null && _covered) _menu.Visible = true;
        _covered = _bench is { Opened: true };
        if (_opening != _shift && _since < _slides) _since += delta;
        MoveEffects(delta);
        Fly(delta);
        // I nemici sono figure piatte in uno spazio 3D: rimpiccioliscono con la distanza, come nel gioco.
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
            if (!stays && (who.Hp <= 0 || one.Left)) glow = 0; // nero da quando cade; chi se ne va o passa con noi svanisce e basta
            if (_flight is { } flight) { glow *= Getaway.Light((float)flight.Step, flight.Away); one.There = Math.Min(one.There, Getaway.There((float)flight.Step, flight.Away)); }
            float Lit(float shade) => glow * (one.Of > 0 ? (_dim + shade) / 2 : _dim);
            sprite.Modulate = new Color(Lit(one.Look.Shade.X), Lit(one.Look.Shade.Y), Lit(one.Look.Shade.Z), one.There * shown * Arrived(one));
        }
        Front(half);
        DrawEffects();
    }

    private readonly Dictionary<StageFigure, (EnemySprite Sprite, Vector3 At, float Scale)> _front = new();
    // dopo il bagliore (111 contro 107-109, 0x0030A214) e sotto gli effetti: in Pocky i Gaeani dell'incontro 31 hanno i colori scritti nel loro disegno
    private Node2D _ahead;

    /// <summary>
    /// Chi gli script mettono davanti ai nemici (0x001A7898): a terra, dove guarda la telecamera o 15 unità più vicino, e grande in modo che un suo pixel ne
    /// occupi uno. Il posto si calcola una volta sola, quando compare. Che la telecamera guardi un punto a z -5 è misurato.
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
                if (!File.Exists(file)) continue;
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
            // Prima di andarsene il protagonista mette i suoi punti e i demoni scelgono che cosa dimenticare.
            if (Weigh(e)) GetViewport().SetInputAsHandled();
            // chi ha perso non salta niente: se ne occupa Fall
            else if (_over && _ending is not (Ending.Lost or Ending.Bereft) && !_celebrates && Asking == null && e.IsActionPressed("ui_accept")) { GetViewport().SetInputAsHandled(); Leave(); }
            else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: >= Key.Key0 and <= Key.Key9 } digit) Decide((int)(digit.Keycode - Key.Key0));
            return;
        }
        if (e.IsActionPressed("ui_cancel")) { GetTree().ChangeSceneToFile("res://Viewer.tscn"); return; }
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

    /// <summary>Per vedere chi cambia idea quando sta male: chi cura, chi si infuria.</summary>
    private void Hurt()
    {
        var enemies = _battle.Side(true).ToArray();
        if (enemies.Length == 0) return;
        var one = enemies[GD.RandRange(0, enemies.Length - 1)];
        one.Hp = Math.Max(1, one.MaxHp / 5);
        _choices.Text = $"{one.Name} è al {one.HpPercent}% dei PV";
    }
}
