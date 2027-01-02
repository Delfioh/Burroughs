using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;
using Script = Burroughs.Events.Script;

namespace Burroughs.Viewer;

/// <summary>
/// Esegue gli script del gioco sopra a qualunque scena: li apre, li fa andare avanti di un passo, mette in scena messaggi, immagini, suoni,
/// filmati e nomi. Ciò che riguarda il mondo in 3D lo legge chi lo ospita, in <see cref="Stage"/>.
/// </summary>
public partial class Director : Node
{
    private readonly string _folder, _films, _town;
    private Flw0File _checks;
    private readonly Shared _shared = new();
    private readonly IReadOnlyDictionary<int, int> _takes;
    private readonly GameText _text;
    private readonly EventView _view;
    /// <summary>Le schede degli incarichi: servono anche al menu del campo.</summary>
    public QuestView Papers => _view.Quests;
    /// <inheritdoc cref="EventView.Slip"/>
    public void Slip(CanvasItem one, bool above) => _view.Slip(one, above);
    private Script _script;
    private Flw0File _file;
    private int _event = -1;
    private string _from = "";
    private Sounds _sounds;
    private readonly string _all;
    private VideoStreamPlayer _film;
    private ColorRect _hall;
    private CanvasLayer _over;
    private NameEntry _names;

    public EventStage Stage { get; }
    public bool Running => _script != null;
    /// <summary>La procedura che corre adesso.</summary>
    public string Scene => _script?.Name;
    /// <summary>I passi fatti da quando è cominciato il primo evento.</summary>
    public int Passed { get; private set; }
    /// <summary>Senza suoni, filmati e nomi: per saltare avanti nelle prove.</summary>
    public bool Silent { get; set; }
    /// <summary>Si sta scrivendo un nome: i tasti sono suoi.</summary>
    public bool Naming => _names != null;
    public string At => $"{_script?.Name}, istruzione {_script?.Index}, passo {Passed}, sipario {Stage.Curtain:0.00}";

    public Director() { }
    /// <param name="all">La cartella uscita, scritta dalla sonda.</param>
    public Director(string all, string events = null, bool white = false, BattleCues cues = null)
    {
        _folder = events ?? Path.Combine(all, "eventi");
        _films = Path.Combine(all, "filmati");
        _town = Path.Combine(all, "citta");
        Stage = new EventStage(white) { Flags = Story.Flags, Log = Story.Quests, Battle = cues ?? new BattleCues(), Ambush = n => Story.Ambush = n, Duel = n => Story.Duel = n, Sequel = n => Story.Sequel = n, Beside = Story.Beside };
        string smoke = Path.Combine(_folder, "smoke_fade.tbl");
        if (GameFiles.Exists(smoke)) Stage.SmokeTimes = SmokeFade.Read(GameFiles.ReadAllBytes(smoke));
        string cuts = Path.Combine(_folder, "primi_piani.bin");
        if (GameFiles.Exists(cuts)) using (var file = new BinaryReader(GameFiles.OpenRead(cuts))) Stage.Cuts = CloseCut.Read(file);
        using (var table = new StreamReader(GameFiles.At(Path.Combine(_folder, "comandi.txt")))) _takes = CommandTable.Load(table);
        _commands = Traced.Wanted || Traced.Seen != null ? new Traced(Stage, () => Passed, _takes) : Stage;
        GameText Font(string name) => new(Path.Combine(all, "interfaccia", "caratteri", name + ".bcfnt"));
        _text = Font("rodin_12_12");
        _view = new EventView(Stage, new SpriteSheet(Path.Combine(all, "interfaccia", "messagewindow")), new WindowBits(Path.Combine(all, "interfaccia")), new SpriteSheet(Path.Combine(all, "interfaccia", "call")), Font("rodin_16_16"), Font("rodin_14_14"), _folder)
        {
            Fights = cues != null, Things = ThingOf, Small = _text, Voices = Font("rodin_14_14"), Engage = EngageView.Of(Stage, Font("rodin_14_14"), Path.Combine(all, "interfaccia")), Icons = Directory.Exists(Path.Combine(all, "interfaccia", "icon")) ? new SpriteSheet(Path.Combine(all, "interfaccia", "icon")) : null,
            Quests = Directory.Exists(Path.Combine(all, "interfaccia", "quest"))
                ? new QuestView(new SpriteSheet(Path.Combine(all, "interfaccia", "quest")), _text, Font("rodin_14_14"))
                {
                    Icons = new SpriteSheet(Path.Combine(all, "interfaccia", "icon")), Numbers = new SpriteSheet(Path.Combine(all, "interfaccia", "NUMBERFONT")),
                    ThingOf = ThingOf, LotName = i => i < Stage.Lots.Count ? Stage.Lots[i].Name : "",
                } : null,
        };
        var quests = new[] { "QuestData.tbb", "SubQuestData.tbb" }.Select(t => Path.Combine(_folder, t)).Where(GameFiles.Exists).Select(t => TbcrFile.Parse(GameFiles.ReadAllBytes(t))).ToArray();
        Stage.Lots = quests.Select(QuestLot.ReadAll).LastOrDefault(l => l.Count > 0) ?? Array.Empty<QuestLot>();
        Stage.Quests = quests.SelectMany(Quest.ReadAll).GroupBy(q => q.Number).ToDictionary(q => q.Key, q => q.First());
        Story.Quests.Settle(Stage.Quests.Values);
        Story.Quests.Book = () => Stage.Quests.Values;
        Story.Now.Escorts = quests.Select(Escort.ReadAll).LastOrDefault(e => e.Count > 0) ?? new();
        string notices = Path.Combine(_folder, "questsys.mbm");
        DialoguePage Told(Quest quest, string file, int phrase) => !GameFiles.Exists(file) ? null : Dialogue.Parse(GameFiles.ReadAllBytes(file),
            (code, at) => quest.Word(code, at, ThingName, n => Party.Roster?.NameOf(n) ?? "")).GetValueOrDefault(phrase)?.FirstOrDefault();
        Stage.About = q => Told(q, Path.Combine(_folder, $"quest{q.Number:000}.mbm"), 0);
        Stage.Noted = (q, step) => Told(q, Path.Combine(_folder, $"quest{q.Number:000}.mbm"), step);
        Stage.Counted = Counts;
        Stage.Asked = q => q.Phrase is { } phrase ? Told(q, notices, phrase)?.Text : null;
        if (GameFiles.Exists(notices)) Stage.Notices = Dialogue.Parse(GameFiles.ReadAllBytes(notices), (code, _) => code switch { 0x11 => "{0}", 0x72 or 0x73 => "{what}", 0x78 => "{many}", 0x43 => "{who}", _ => "" });
        (_all, _fights) = (all, cues != null);
    }
    /// <summary>In battaglia il demone che parla lo disegna la battaglia, sotto al menu.</summary>
    private readonly bool _fights;

    /// <summary>Fondali, busti, finestre e sipario spariscono per un momento, e resta ciò che c'è sotto.</summary>
    public void Bare(bool gone) => _over.Visible = !gone;

    public override void _Ready()
    {
        _sounds = Sounds.Of(this, Path.Combine(_all, "suoni"));
        AddChild(_over = new CanvasLayer { Layer = Shelf });
        _over.AddChild(_view);
        if (!_fights) _view.Slip(new NearFace(_all, () => Stage.Battle, Party.PictureOf, () => Stage.Cleared), above: false);
        if (!_fights)
        {
            var flares = new SceneFlares(_all);
            _view.Slip(flares, above: false);
            Stage.Flare = flares.Play;
        }
        _view.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        Stage.Speak = n => { if (!Silent) _sounds.Whisper(n); };
        Stage.Leads = Sounds.Leads;
        Stage.Foresees = all => { if (!Silent && !_reading.Runs) _sounds.Foresee(all); };
        Stage.Voice = (n, manner) => { Traced.Note(Passed, $"voce {n:D6}"); if (!Silent && !_reading.Runs) _sounds.Say(n, manner); /* scorrendo non si parla: 0x002BFE60 */ };
        Stage.Hush = () => { Traced.Note(Passed, "zitti"); if (!Silent) _sounds.Hush(); };
        Stage.Earn = n => Story.Macca += n;
        Stage.Purse = () => Story.Macca;
        Stage.Dice = n => _dice.Between(0, n);
        Stage.Played = () => Story.Seconds;
        Stage.Difficulty = () => Story.Difficulty;
        Stage.Debt = () => Story.Debt;
        Stage.Owe = n => Story.Debt = n;
        Stage.Price = () => Charon.Price(Party.Standing.Level, Story.Seconds, Story.Difficulty switch { 1 => 0.5f, 2 => 3, _ => 1 });
        Stage.Heal = Party.Rest;
        Stage.Give = Story.Give;
        Stage.Recruit = demon => { if (!Party.Squad.Any(f => !f.Hero && f.Demon == demon)) Story.Now.Enroll(Party.Follower(demon)); };
        Stage.Ready = demon => Party.Squad.FirstOrDefault(f => !f.Hero && f.Demon == demon) is { } f ? f.Standing && (f.Ailments & Disabling) == 0 : null;
        Stage.Dress = item => Story.Now.Don(item);
        Stage.Acquaints = Field.Acquaint;
        Stage.Count = item => Story.Bag.GetValueOrDefault(item);
        Stage.Follows = demon => Party.Squad.Any(f => !f.Hero && f.Demon == demon);
        Stage.Release = demon => { if (Party.Squad.FirstOrDefault(f => !f.Hero && f.Demon == demon) is { } gone) Story.Now.Dismiss(gone); };
        Stage.Astray = demon => Party.Squad.FirstOrDefault(f => !f.Hero && f.Demon == demon)?.Astray == true;
        (Stage.ThingOf, Stage.DemonOf, Stage.HeroOf) = (ThingName, demon => Party.Roster?.NameOf(demon) ?? "", () => Story.HeroName);
        Stage.Rest = Story.Now.Rest;
        Stage.Rested = Story.Now.Rested;
        Stage.Stat = n => Story.Now.Hero?.Stats.ElementAtOrDefault(n) ?? 0;
        Stage.Selling = item => PriceList().GetValueOrDefault(item)?.Sell ?? 0;
        Stage.Joins = demon => Story.Now.Enroll(Party.Roster.Follower(demon));
        Stage.Room = many => Party.Followers + many <= Story.Now.StockSize;
        Stage.Puzzled = (command, procedure, index) => Trouble.Puzzle(command, _from, procedure, index);
        Stage.Paid = q => { Story.Now.Deeds.Pay(q); foreach (var (item, many) in q.Goods) Story.Give(item, many); };
        Stage.Tally = Reward;
        Stage.Lean = n => Story.Leaning += n;
        Stage.Leaning = () => Story.Leaning;
        Stage.Sound = Play;
        Stage.Ring = Ring;
        Stage.Silence = _sounds.Silence;
        Stage.Deeds = (what, by, most) => { if (most) Story.Now.Deeds.Peak(what, by); else Story.Now.Deeds.Add(what, by); };
        Stage.Tuned = (music, rises, falls) => { if (!Silent) _sounds.Music(music, rises, falls); };
        Stage.Paused = () => { if (!Silent) _sounds.Pause(); };
        Stage.Resumed = () => { Rehome?.Invoke(); if (!Silent && Home != 0) _sounds.Resume(Home); };
    }

    /// <summary>Gli stati per cui un compagno non può farsi avanti (0x00221044).</summary>
    private const int Disabling = 1 << 10 | 1 << 1 | 1 << 2;
    /// <summary>Se quella procedura c'è: molte porte della tabella puntano a script di altre mappe.</summary>
    public bool Knows(string procedure) => procedure is { Length: > 1 } && (procedure[0] == 'e' && Numbered(procedure)
        ? GameFiles.Exists(Path.Combine(_folder, procedure[..4] + ".bf"))
        : InPlace(procedure) is var file && GameFiles.Exists(file + ".bf") && Flw0File.Parse(GameFiles.ReadAllBytes(file + ".bf")).Procedures.Any(p => p.Name == procedure));

    private static bool Numbered(string procedure) => (procedure is ['e' or 'l' or 'm', _, _, _, '_', ..] || procedure is ['m', 's', _, _, '_', ..]) && int.TryParse(procedure[(procedure[1] == 's' ? 2 : 1)..4], out _);

    /// <summary>Il pilota che fa la storia, respinto, lascia l'incarico.</summary>
    public void Yield(uint door = 0)
    {
        if (Pilot.Now is not { Verb: "storia" or "evento", Chore: 0 }) return;
        if (door != 0 && Pilot.Now.Holds(Story.Quests.Active)) { Pilot.Now.Shut.Add(door); return; } // l'ha preso apposta: la scena aspetta, si va altrove
        GD.Print($"[pilota] lascia l'incarico {Story.Quests.Active}");
        if (Stage.Quests.TryGetValue(Story.Quests.Active, out var left)) Story.Now.Upset = Story.Quests.Quitting(left);
        Story.Quests.Abandon();
        Pilot.Now.Drops();
    }

    /// <summary>La mappa dove si sta: uno script senza numero è il suo (ksyometsu, akm_fuusa_1, ms027_keikoku).</summary>
    public int Here { get; set; }

    /// <summary>Le bandiere che una scena può alzare, anche con la battaglia che fa cominciare.</summary>
    public int[] Raises(string scene)
    {
        if (_raises.TryGetValue(scene, out var known)) return known;
        string file = scene.Length > 4 ? Path.Combine(_folder, scene[..4] + ".bf") : "";
        if (!GameFiles.Exists(file)) return _raises[scene] = Array.Empty<int>();
        var script = Flw0File.Parse(GameFiles.ReadAllBytes(file));
        // Chi manda contro un boss lascia che la bandiera la alzi la battaglia.
        var duels = new[] { 0x0D0, 0x0D6, 0x04B }.SelectMany(c => script.Sent(scene, c, 1)).Select(d => Path.Combine(_all, "battaglia", "storia", $"BtlEvent{d[0]:000}.bf")).Where(GameFiles.Exists)
            .Select(f => Flw0File.Parse(GameFiles.ReadAllBytes(f))).SelectMany(f => f.Procedures.SelectMany(p => f.Sent(p.Name, 0x001, 1)));
        _raises[scene] = script.Sent(scene, 0x001, 1).Concat(duels).Select(f => f[0]).ToArray();
        // E chi si limita ad aprire la porta conta per l'evento che ci sta dietro.
        return _raises[scene] = _raises[scene].Concat(new[] { 0x057, 0x0C6, 0x0C8 }.SelectMany(c => script.Named(scene, c)).SelectMany(Raises)).ToArray();
    }

    private readonly Dictionary<string, int[]> _raises = new();

    /// <summary>Gli script di un luogo hanno il suo numero: mNNN o msNN per i sotterranei, lNNN per la mappa del mondo.</summary>
    private string InPlace(string procedure) => Path.Combine(Where.Part("luoghi"), !Numbered(procedure) ? Here > 100 ? $"l{Here - 100:000}" : $"m{Here:000}" : procedure[1] == 's' ? "m0" + procedure[2..4] : procedure[..4]);

    public void Start(string procedure)
    {
        if (procedure[0] == 'e' && Numbered(procedure)) { Start(new NextEvent(int.Parse(procedure[1..4]), Name: procedure)); return; }
        (_event, _loaded) = (-1, null);
        Load(InPlace(procedure));
        _script = new Script(_file, procedure, _commands, _shared, _takes);
    }

    /// <summary>Quello che dice una persona sulla mappa: la procedura sta sempre nello script del posto, anche se si chiama come un evento (0x001BC88C).</summary>
    public void StartAt(string folder, int map, string procedure)
    {
        string file = Path.Combine(folder, map > 100 ? $"l{map - 100:000}" : $"m{map:000}");
        if (!GameFiles.Exists(file + ".bf") || Flw0File.Parse(GameFiles.ReadAllBytes(file + ".bf")) is var known && !known.Procedures.Any(p => p.Name == procedure)) { GD.PrintErr($"{procedure} is not in {Path.GetFileName(file)}"); return; }
        (_event, _loaded) = (-1, null);
        Load(file);
        _script = new Script(_file, procedure, _commands, _shared, _takes);
    }

    /// <summary>Una procedura della città: check, talk, npc, mNNN o nNNN.</summary>
    public void StartInTown(string file, string procedure)
    {
        (_event, _loaded) = (-1, null);
        Load(Path.Combine(_town, file));
        _script = new Script(_file, procedure, _commands, _shared, _takes);
    }

    /// <summary>Lascia perdere la scena che corre, per il giro dei luoghi.</summary>
    internal void Drop() { _script = null; Stage.TakeNext(); Stage.TakeTravel(); Stage.TakeArrival(); Stage.TakeTown(); }

    /// <summary>Una procedura di un file qualunque, per il giro delle scene.</summary>
    internal void StartFile(string path, string procedure)
    {
        (_event, _loaded) = (-1, null);
        Load(path);
        _script = new Script(_file, procedure, _commands, _shared, _takes);
    }

    /// <summary>Una procedura della taverna (quest_center): i testi tengono il posto di oggetti e quantità. Se il locale non ce l'ha, è fra quelle di tutti (0x002356EC).</summary>
    public void StartInTavern(string file, string procedure)
    {
        (_event, _loaded) = (-1, null);
        string Hall(string name) => Path.Combine(_town, "..", "taverna", name);
        Load(Hall(file), goods: true);
        if (_file.Procedures.All(p => p.Name != procedure)) Load(Hall(Tavern.Shared), goods: true);
        _script = new Script(_file, procedure, _commands, _shared, _takes);
    }

    /// <summary>Una procedura che il programma fa partire sulla mappa (map/all/mapsys_scr).</summary>
    /// <summary>Una procedura dei terminali, per posto nel file. Nelle sue frasi il nome del luogo è quello dato: F811 lo prende dal gioco, F830 è Mikado.</summary>
    public void StartInTerminal(string folder, int procedure, string name)
    {
        (_event, _loaded, _spot) = (-1, null, name);
        Load(Path.Combine(folder, "tmnl_scr"), lines: Path.Combine(folder, "mes_data"));
        _spot = null;
        _script = new Script(_file, _file.Procedures[procedure].Name, _commands, _shared, _takes);
    }

    private string _spot;

    /// <param name="thing">Il nome che la frase dice, se ne dice uno.</param>
    /// <param name="search">Quelle di Burroughs che cerca reliquie e Dominii (ibutu_scr, 0x001E5448).</param>
    public void StartOnMap(string folder, string procedure, string thing = null, bool search = false)
    {
        _spot = thing;
        (_event, _loaded) = (-1, null);
        Load(Path.Combine(folder, search ? "ibutu_scr" : "mapsys_scr"), lines: Path.Combine(folder, search ? "ibutu_mes" : "mapsys_mes"));
        _spot = null;
        _script = new Script(_file, procedure, _commands, _shared, _takes);
    }

    /// <summary>Che cosa portare con sé dopo un finale (clear_save).</summary>
    public void StartInFinale(string folder, string procedure)
    {
        (_event, _loaded) = (-1, null);
        Load(Path.Combine(folder, "clearSave"));
        _script = new Script(_file, procedure, _commands, _shared, _takes);
    }

    /// <summary>A che piano si disegna chi racconta.</summary>
    public const int Shelf = 20;

    /// <summary>Una procedura di Mido (unite.bf), per posto nel file.</summary>
    public void StartWithMido(string path, int procedure)
    {
        (_event, _loaded) = (-1, null);
        Load(path, fill: (code, _) => code switch { 0x73 => "{name}", 0x75 => "{race}", _ => null });
        Stage.News = () => Story.Now.News().Select(n => (n.Message, n.Demon is { } d ? Party.Roster.RaceOf(d) : "", n.Demon is { } who ? Party.Roster.NameOf(who) : ""));
        _script = new Script(_file, _file.Procedures[procedure].Name, _commands, _shared, _takes);
    }

    /// <summary>Se la città ha quella procedura.</summary>
    public bool KnowsInTown(string file, string procedure) =>
        Path.Combine(_town, file + ".bf") is var path && GameFiles.Exists(path) && Flw0File.Parse(GameFiles.ReadAllBytes(path)).Procedures.Any(p => p.Name == procedure);

    /// <summary>Una procedura dello script di una battaglia. Il file si legge una volta: le battute restano quelle.</summary>
    /// <param name="value">Il numero che i testi dicono (F878).</param>
    /// <param name="lines">Da dove vengono i testi, se non stanno accanto allo script.</param>
    /// <param name="fill">Chi riempie i segnaposto dei testi, che cambiano ogni volta.</param>
    public void StartInBattle(string path, string procedure, int value = 0, string lines = null, Func<int, int, string> fill = null)
    {
        if (_loaded != path || fill != null) Load(path, lines: lines, fill: fill);
        _loaded = fill == null ? path : null;
        Stage.Number = value;
        _event = -1;
        _script = new Script(_file, procedure, _commands, _shared, _takes);
    }
    /// <summary>I testi rimpiccioliti nell'angolo in basso a destra, per non coprire ciò di cui parlano (config/hud_layouts.txt, levelask).</summary>
    public bool Aside
    {
        set
        {
            const float scale = 0.66f;
            _over.Scale = Vector2.One * (value ? scale : 1);
            _over.Offset = value ? GetViewport().GetVisibleRect().Size * (1 - scale) : Vector2.Zero;
        }
    }

    private readonly ICommands _commands;
    private string _loaded;
    private readonly Burroughs.Battle.GameRandom _dice = new(Viewer.Luck);
    /// <summary>Che cosa ha risposto l'ultima procedura finita.</summary>
    public int Answered { get; private set; }

    /// <summary>Una procedura che risponde sì o no senza far vedere niente (0x003B9E20): sì è zero.</summary>
    public bool Passes(string procedure)
    {
        _checks ??= Flw0File.Parse(GameFiles.ReadAllBytes(Path.Combine(_town, "check.bf")));
        if (_checks.Procedures.All(p => p.Name != procedure)) return false;
        var aside = new EventStage { Flags = Story.Flags, Log = Story.Quests };
        var script = new Script(_checks, procedure, aside, _shared, _takes);
        for (int i = 0; i < 100 && script.Step(); i++) { }
        return aside.Reply is null or 0;
    }

    /// <summary>Un testo della città, per numero.</summary>
    /// <summary>I testi di un negozio: dicono la cosa, quante e a quanto.</summary>
    public IReadOnlyDictionary<int, DialoguePage[]> ShopWords(string file) =>
        Dialogue.Parse(GameFiles.ReadAllBytes(file), (code, what) => code switch { 0x72 => "{item}", 0x78 => what == 1 ? "{many}" : "{price}", _ => "" });

    public string TownLine(string file, int number) =>
        Dialogue.Parse(GameFiles.ReadAllBytes(Path.Combine(_town, file + ".mbm"))).TryGetValue(number, out var pages) && pages.Length > 0 ? pages[0].Text : "";

    private IReadOnlyDictionary<int, Thing> _things;
    public string ThingName(int item) => ThingOf(item)?.Name ?? $"{item}";

    private IReadOnlyDictionary<int, Worth> _prices;
    private IReadOnlyDictionary<int, Worth> PriceList()
    {
        string file = Path.Combine(_town, "..", "battaglia", "tabelle", "ItemTable.tbb");
        return _prices ??= GameFiles.Exists(file) ? Worth.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(file))) : new Dictionary<int, Worth>();
    }

    internal Thing ThingOf(int item)
    {
        string file = Path.Combine(_town, "..", "battaglia", "tabelle", "ItemTable.tbb");
        _things ??= GameFiles.Exists(file) ? Thing.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(file))) : new Dictionary<int, Thing>();
        return _things.GetValueOrDefault(item);
    }

    /// <summary>Si ridisegna anche se chi ci tiene si ferma adesso: finita la battaglia, l'ultima frase resterebbe scritta sulla mappa.</summary>
    public void Redraw() => _view._Process(0);
    /// <summary>Una voce fuori dalle battute: Burroughs sulla mappa.</summary>
    public void Utter(int voice) => Utter(voice, 1);
    public void Utter(int voice, int manner) { Traced.Note(Passed, $"voce {voice:D6}"); if (!Silent) _sounds.Say(voice, manner); }
    public void Hush() { if (!Silent) _sounds.Hush(); }
    public void Play(int sound) { Traced.Note(Passed, $"suono {sound:X}"); if (!Silent) _sounds.Play(sound); }

    /// <summary>La casella dove il gioco mette ciò che si è scritto (0x002CDC68).</summary>
    private const int TypedAt = 0x33;

    private void Load(string path, bool goods = false, string lines = null, Func<int, int, string> fill = null)
    {
        _from = Path.GetFileName(path);
        _file = Flw0File.Parse(GameFiles.ReadAllBytes(path + ".bf"));
        lines ??= path;
        Stage.Lines = GameFiles.Exists(lines + ".mbm") ? Dialogue.Parse(GameFiles.ReadAllBytes(lines + ".mbm"), (code, what) => fill?.Invoke(code, what) ?? code switch
        {
            // F841 un oggetto, F842 un demone, F874 la sua razza: il numero viene col codice.
            0x11 or 0x30 when _spot != null => _spot,
            0x11 when what == TypedAt => "{typed}",
            0x43 => Story.HeroName, 0x41 => ThingName(what), 0x42 => Party.Roster?.NameOf(what) ?? "", 0x74 => Party.Roster?.RaceOf(what) ?? "", 0x72 or 0x73 when goods => "{item}", 0x78 => goods ? "{many}" : "{number}", _ => "",
        }) : new Dictionary<int, DialoguePage[]>();
    }

    public void Start(NextEvent next)
    {
        _loaded = null;
        if (next.Event != _event) Load(Path.Combine(_folder, $"e{_event = next.Event:D3}"));
        string name = next.Name ?? _file.Procedures.ElementAtOrDefault(next.Procedure).Name;
        // e159_01 ed e169_02 ne chiedono due di e135 che nel gioco non ci sono: 057 mette la richiesta in coda col nome (0x00254674), e chi non trova niente non fa partire niente (dedotto).
        if (_file.Procedures.All(p => p.Name != name)) { GD.PrintErr($"scene {name} is not in e{next.Event:D3}"); _script = null; return; }
        _script = new Script(_file, name, _commands, _shared, _takes);
    }

    private const int Yields = 3;
    private int _yields;

    /// <summary>Un passo. Se uno script ne ha chiesto un altro, si continua con quello; falso quando non ce n'è più.</summary>
    public bool Step()
    {
        _view?.Stepped();
        Talk();
        if (_script == null) { Stage.Tick(); return false; }
        Passed++;
        bool running = _script.Step();
        Stage.Tick();
        Film();
        Names();
        // Chiesta un'altra scena (057), questa ha ancora tre passi e poi è tagliata dov'è (misurato in Pocky; si vede in e159_01 ed e169_02).
        _yields = Stage.Travel == null && Stage.Next is { Name: not null } ? _yields + 1 : 0;
        if (running && _yields <= Yields) return true;
        _yields = 0;
        Answered = _script.Answered;
        _script = null;
        // Chi parte per un'altra mappa ci arriva prima di continuare.
        if (Stage.Travel == null && Stage.TakeNext() is { } next) { Stage.Sweep(); Start(next); }
        return _script != null;
    }

    /// <summary>Dopo un viaggio: la procedura d'arrivo, o quella chiesta prima di partire.</summary>
    public void Resume()
    {
        if (Stage.TakeArrival() is { } on) Start(on.Procedure);
        else if (Stage.TakeNext() is { } next) Start(next);
    }

    private BattleResult _result;
    private BattleTale _tale;

    private BattleResult Result
    {
        get
        {
            if (_result == null) _over.AddChild(_result = new BattleResult(Path.Combine(_all, "interfaccia")) { Heard = n => _sounds.Play(n), Hums = n => _sounds.Music(n, falls: n == 0 ? Burroughs.Events.EventStage.MusicEnds : Burroughs.Events.EventStage.MusicYields), Rings = _sounds.Ring, Silences = _sounds.Silence });
            return _result;
        }
    }

    private BattleTale Tale()
    {
        if (_tale != null) return _tale;
        AddChild(_tale = new BattleTale(_all) { PictureOf = Party.PictureOf });
        var behind = new CanvasLayer { Layer = 19 };
        AddChild(behind);
        _tale.Behind(behind);
        return _tale;
    }

    public void Tune(int music, int rises = 0, int falls = EventStage.MusicYields) { if (!Silent) _sounds.Music(music, rises, falls); }
    public int Ring(int sound) { Traced.Note(Passed, $"suono {sound:X}"); return Silent ? 0 : _sounds.Ring(sound); }
    public void Silence(int ring) => _sounds.Silence(ring);

    /// <summary>Chi è appena nato si presenta, da vicino (DevilLvUp.bf).</summary>
    public async System.Threading.Tasks.Task Greet(Birth birth, Func<System.Threading.Tasks.Task> dims)
    {
        if (Silent || !Ripening.Ready(_all)) { await dims(); return; }
        await new Ripening(_all, null, Tale, () => !IsInsideTree()).Greet(birth.Child, birth.Stray, dims);
    }

    /// <summary>L'esperienza che una fusione lascia alla squadra, e la schermata che la mostra (0x001849A0, 0x0018BFEC).</summary>
    public async System.Threading.Tasks.Task Raise(Birth birth)
    {
        GD.Print($"fusione: {string.Join("; ", birth.Gains.Select(g => $"{g.Who.Name} +{g.Experience}" + (g.Levels > 0 ? $", livello {g.Who.Level}" : "")))}");
        if (Silent || birth.Gains.Count == 0 || !Rewards.Ready(_all)) return;
        _sounds.Music(RiteCourse.Results);
        await new Rewards(_all, Result, Tale, () => !IsInsideTree()).Show(Party.Afield, birth.Was, birth.Gains, Array.Empty<BattleResult.Found>(), Story.Macca, 0, BattleResult.Of.Fusion);
    }

    /// <summary>Un'abilità usata dal menu che ha qualcosa da dire (camp.bf, SpSkillUse).</summary>
    public async System.Threading.Tasks.Task Announce()
    {
        string file = Path.Combine(_all, "interfaccia", "camp");
        if (Silent || !GameFiles.Exists(file + ".bf") || !GameFiles.Exists(file + ".mbm")) return;
        await Tale().Tell(file, "SpSkillUse", lines: file);
        Tale().Hush();
    }

    private string[] _papers;
    private Burroughs.Formats.DialoguePage Counts(Quest q)
    {
        string file = Path.Combine(_all, "interfaccia", "QuestUITable.tbb");
        _papers ??= GameFiles.Exists(file) && TbcrFile.Parse(GameFiles.ReadAllBytes(file)).Tables[0] is var notes ? Enumerable.Range(0, notes.RowCount).Select(i => GameTables.TextOf(notes.Row(i)[1..])).ToArray() : Array.Empty<string>();
        ThingOf(0);
        return CampMenu.Brief(q, _things, _papers);
    }

    /// <summary>L'esperienza di un incarico, e la schermata che la mostra. Il denaro e l'oggetto arrivano quando la si chiude.</summary>
    private Func<bool> Reward(QuestPaid due)
    {
        Party.Gather();
        var (before, field) = (Rewards.Standing(), Party.Afield);
        var gains = Party.Study(due.Pay);
        GD.Print($"incarico {due.Quest.Number}: {string.Join("; ", gains.Select(g => $"{g.Who.Name} +{g.Experience}" + (g.Levels > 0 ? $", livello {g.Who.Level}" : "")))}");
        bool Lit() { if (gains.Any(g => g.Levels > 0)) Stage.Light(null); return true; } // chi sale di livello se lo sente dire con un 006, che riaccende i busti (Result.bf, 15; e203_01 in Pocky)
        if (Silent || !Rewards.Ready(_all)) return Lit;
        var items = due.Goods.Select(g => Rewards.Of(g.Item, ThingOf(g.Item), g.Many, Story.Now.Fresh(g.Item))).ToArray();
        var shown = new Rewards(_all, Result, Tale, () => !IsInsideTree()).Show(field, before, gains, items, Story.Macca, due.Pay.Macca, BattleResult.Of.Quest);
        Trouble.Watch(shown);
        return () => shown.IsCompleted && Lit();
    }

    /// <summary>Un tasto per chi sta mostrando i risultati; falso se non c'è nessuno.</summary>
    public bool Hear(string action)
    {
        if (_tale is { Running: true }) _tale.Hear(action);
        else if (_result is { Open: true }) _result.Hear(action);
        else return false;
        return true;
    }

    /// <summary>Il tasto che ci vuole adesso ai risultati, per chi va avanti da solo: quasi sempre A.</summary>
    internal string Guess() => _tale is not { Running: true } && _result is { Open: true } ? _result.Guess() : "ui_accept";

    /// <summary>R tiene nascosta la finestra.</summary>
    public bool Hides => _view.Hides;

    public void Press()
    {
        if (Hear("ui_accept") || _view.Hides) return;
        if (Stage.Message == null && Stage.Choice == null && Stage.Engage == null && Stage.Sheet == null && Stage.Ended == null) return;
        var asked = Stage.Choice;
        bool turns = Tells && Stage.Message.Waits, opens = turns && Opening;
        Stage.Press();
        if (asked is { Taken: true }) Play(BattleMenu.Decides); // 0x00114BE4
        else if (turns) Play(opens ? Questions : BattleMenu.Shifts); // 0x0010EEC0; finire di scrivere, invece, è muto
    }

    /// <summary>Le frecce davanti a una domanda. La finestra è una sola, e suona sempre (0x00114B5C, 0x00114BE4, 0x00114CA0).</summary>
    public void Choose(int by) { if (Stage.Move(by)) Play(BattleMenu.Shifts); }

    /// <summary>C'è una voce che parla.</summary>
    public bool Speaking => _sounds.Speaking;

    /// <summary>La riva dei morti usa i comandi della battaglia: Caronte si fa avanti come un demone (146, 0x002FFFEC).</summary>
    public void Ferry() => Stage.Battle = new BattleCues();

    /// <summary>Va bene il nome che c'è scritto.</summary>
    /// <summary>Il pilota firma: il nome che c'è già, la parola che lo script aspetta, o quello del posto.</summary>
    internal void Sign()
    {
        if (_names is { Written: "" }) _names.Fill(_file.Awaited(EventStage.Compares) ?? "Naraku");
        _names?.End();
    }

    /// <summary>B: salta il filmato, o risponde a una domanda che lo permette.</summary>
    public void Cancel()
    {
        if (_film == null)
        {
            var asked = Stage.Choice;
            Stage.Back();
            if (asked is { Taken: true }) Play(BattleMenu.Leaves);
            return;
        }
        Dark();
        Stage.MovieEnded();
    }

    /// <summary>La musica del posto in cui si è, che un comando può richiamare; 0 se non ne ha.</summary>
    public int Home { get; set; }
    /// <summary>Le bandiere alzate nella scena possono cambiare la musica del posto: si richiede prima di rimetterla.</summary>
    public Action Rehome { get; set; }

    public void Listen() { if (Stage.Music != 0) _sounds.Music(Stage.Music); }

    /// <summary>Quanto è grande a schermo il filmato in corso, null se non ce n'è: una volta era zero per zero, e si sentiva soltanto.</summary>
    internal Vector2? Screened => _film?.GetGlobalRect().Size;

    private void Dark() { _hall?.QueueFree(); (_hall, _film) = (null, null); }

    private void Film()
    {
        if (Stage.Movie is not { } number) { Dark(); return; }
        if (_film != null) return;
        string file = Path.Combine(_films, Movies.Name(number) + ".ogv");
        if (Silent || !GameFiles.Exists(file)) { if (!Silent) GD.PrintErr($"Movie {file} is missing: run the probe with --ffmpeg."); Stage.MovieEnded(); return; }
        _film = new VideoStreamPlayer { Stream = new VideoStreamTheora { File = GameFiles.At(file) }, Expand = true };
        var frame = new AspectRatioContainer { Ratio = 400 / 240f };
        frame.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        // Sul 3DS il filmato copre tutto; qui sotto ci va il nero, perché può essere rimasto un lampo, e ai lati le quinte coi colori del filmato.
        _over.AddChild(_hall = new ColorRect { Color = Colors.Black });
        _hall.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect); // solo gli ancoraggi, dopo averlo aggiunto, gli lascerebbero la misura che ha: zero
        _hall.AddChild(frame);
        frame.AddChild(_film);
        _film.Finished += () => { Stage.MovieEnded(); Dark(); };
        _film.Play();
        var (film, mist, sides) = (_film, new LiveMist(), new Control { MouseFilter = Control.MouseFilterEnum.Ignore });
        _hall.AddChild(mist);
        _hall.AddChild(sides);
        sides.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        mist.Take(film.GetVideoTexture());
        sides.Draw += () => Wings.Around(sides, sides.Size, mist.GetTexture(), 0);
    }

    private void Names()
    {
        if (Stage.Naming == null || _names != null) return;
        if (Silent && Passed > 0 && Viewer.Argument("nome") == null) { Stage.Named(); return; }
        bool hero = Stage.Naming == EventStage.NamesHero;
        _names = new NameEntry(_text, hero ? Story.HeroName : "", Path.Combine(_all, "interfaccia")) { Heard = n => Play(n) };
        _over.AddChild(_names);
        _names.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _names.Chosen += () =>
        {
            string written = _names.Written.Trim();
            if (hero) Story.HeroName = written;
            else if (Stage.Naming == EventStage.NamesTerminal) Story.TerminalName = written;
            _names.QueueFree();
            _names = null;
            Stage.Named(hero ? null : written);
        };
    }
}
