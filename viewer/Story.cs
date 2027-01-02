using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Field;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>Un posto al chiuso a cui si arriva da una porta della mappa: lo mostra la schermata della città, che alla fine riporta dov'era Flynn.</summary>
public sealed record Annex(DoorwayKind Kind, int Number, SavedPlace Back);

/// <summary>
/// La partita che si sta giocando, vista dalle scene: tutto sta in <see cref="Playthrough"/>, qui c'è solo quale. E dove finiscono i salvataggi: file
/// JSON in uscita/salvataggi, che resta fuori dal repo. Ce ne sono due, quello che si fa da sé entrando in ogni posto e quello di chi preme F5
/// (<see cref="SaveShelf"/>); "Load Game" fa scegliere.
///   -- --salvataggi=cartella     un'altra cartella
/// </summary>
public static class Story
{
    public const string Auto = SaveShelf.Auto, Kept = SaveShelf.Kept;

    /// <summary>I dati sono appena arrivati (<see cref="Importer"/>).</summary>
    public static void Forget() { (_offers, _towns) = (null, null); Party.Forget(); }

    private static SaveShelf _shelf;
    private static string _shelved;
    /// <summary>La cartella si chiede ogni volta: sul telefono, finché i dati non sono importati, quella giusta non c'è ancora, e chi la fissava all'avvio non salvava più.</summary>
    private static SaveShelf Shelf
    {
        get
        {
            string at = Where.Part("salvataggi");
            if (_shelf == null || at != _shelved) (_shelf, _shelved) = (new(at, GD.PrintErr, Trial), at);
            return _shelf;
        }
    }

    private static HashSet<int> _towns;

    /// <summary>Apre un salvataggio per finta: squadra, borsa e il posto dove si era. Se le tabelle non ci sono non è colpa sua, e passa.</summary>
    internal static void Trial(SavedGame saved)
    {
        if (Party.Roster is not { } roster) return;
        var game = Fresh();
        game.Roster = roster;
        game.Resume(saved);
        string towns = Path.Combine(Where.Data, "citta", "MikadoTable.tbb");
        if (saved.Place?.Town is { } town && GameFiles.Exists(towns) && (_towns ??= new CityTable(GameFiles.ReadAllBytes(towns)).Maps.Select(m => m.Number).ToHashSet()).Contains(town) == false) throw new InvalidDataException($"screen {town} does not exist.");
        if (saved.Place is not { Town: null } place) return;
        if (place.At is { Length: not 3 }) throw new InvalidDataException("the saved position does not have three numbers.");
        if (place.Map == ZoneName.Domains && (place.Part is > 0 and <= Maze.Count || place.Part == 0 && saved.Den is { Plan.Length: > 8, Mouth.At.Length: 3 })) return;
        if (Directory.Exists(Where.Part("luoghi")) && !GameFiles.List(Where.Part("luoghi"), $"a{place.Map:000}_*.col").Any()) throw new InvalidDataException($"map {place.Map} does not exist.");
    }

    public static Playthrough Now { get; private set; } = Fresh();

    /// <summary>
    /// I secondi passati da quando il visore è aperto, contati dai fotogrammi come nel gioco, uno ogni trenta passi (0x00101E30), e non dall'orologio di Windows: il
    /// pilota, che corre, e le passeggiate di prova vedono passare il tempo giusto.
    /// </summary>
    private static double _passed;
    public static void Elapse(double seconds)
    {
        int steps = (int)((_passed + seconds) * 30) - (int)(_passed * 30);
        _passed += seconds;
        if (steps > 0) Now.Hoarded.Pass(steps);
    }

    private static Playthrough Fresh() => new(() => _passed, Viewer.Luck) { Clothes = Clothes };

    private static int[] Clothes => Viewer.Argument("vesti") is { } dressed ? dressed.Split(',').Select(v => int.TryParse(v, out int id) ? id : 0).ToArray() : Playthrough.Uniform;

    /// <summary>Una partita nuova: di quella prima non resta niente.</summary>
    public static void Begin() => Now = Fresh().Begin();

#if DEVELOPER
    /// <summary>No game at all, as in a scene opened by itself: the developer menu's battles make their own party.</summary>
    internal static void Blank() => Now = Fresh();
#endif

    /// <summary>Una partita ripresa: anche lei è un oggetto nuovo.</summary>
    public static void Resume(SavedGame saved)
    {
        Now = Fresh();
        Now.Roster = Party.Roster;
        Now.Resume(saved);
        Reopened = true;
        Now.Haunt();
        // I volumi sono quelli del salvataggio, tranne se li si è appena confermati nel titolo: allora vincono quelli (0x002E0B50).
        if (!Tuned && Volumes.From(saved.Volumes) is { } levels) Sounds.Tune(levels);
        Tuned = false;
    }

    /// <summary>Se in "Audio Settings" si è detto di sì e da allora non si è ancora aperta una partita.</summary>
    public static bool Tuned { get; set; }

    /// <summary>Le partite che si possono riaprire, dalla più recente.</summary>
    public static IReadOnlyList<Shelved> Saves() => Shelf.All();

    public static bool Save(SavedPlace place, string name)
    {
        if (Playing && name != Auto) Now.Deeds.Add(Deed.Saves);
        if (Playing && name != Auto) Now.Kept();
        return Playing && Shelf.Store(name, Record(place), Now.Fit);
    }
    /// <summary>La partita da cui si ricomincia, dopo un finale. Una prova non la scrive, e risponde come se l'avesse fatto.</summary>
    public static bool Bequeath(Rebirth how, string name) => !Playing || Shelf.Store(name, Now.Reborn(how) with { Volumes = Sounds.Levels.Kept() }, true);
    /// <summary>Puts in a slot a game that is not the one being played: an imported one.</summary>
    public static bool Shelve(string name, SavedGame game) => Shelf.Store(name, game, true);
    public static Shelved Find(string name) => Shelf.Find(name);
    public static bool Taken(string name) => Shelf.Taken(name);

    /// <summary>La scena in cui riprende una partita salvata.</summary>
    public static string SceneOf(SavedGame saved) => saved.Place == null ? "res://Event.tscn" : saved.Place.Town != null ? "res://City.tscn" : "res://Field.tscn";

    public static SavedGame Record(SavedPlace place) { Party.Gather(); return Now.Record(place) with { Volumes = Sounds.Levels.Kept() }; }
    public static void Rewind(SavedGame to) => Now.Rewind(to);
    /// <summary>Si torna al titolo.</summary>
    public static void Leave() => Now.Playing = false;

    public static bool Ease()
    {
        if (!Now.Ease()) return false;
        GD.Print($"difficoltà: {Grades[Difficulty]}");
        return true;
    }

    /// <summary>La battaglia è finita nel bianco: chi viene dopo comincia da lì.</summary>
    public static bool Blanched { get; set; }

    public static readonly string[] Grades = { "Prentice", "Fellow", "Master" };
    public static string HeroName { get => Now.HeroName; set => Now.HeroName = value; }
    public static string TerminalName { get => Now.TerminalName; set => Now.TerminalName = value; }
    public static bool Playing => Now.Playing;
    public static bool Underway => Now.Underway;
    public static FlagSet Flags => Now.Flags;
    public static QuestLog Quests => Now.Quests;
    public static List<int> Beside => Now.Beside;
    public static HoardMemory Hoarded => Now.Hoarded;
    public static Dictionary<int, int> Bag => Now.Bag;
    public static Dictionary<int, int> Fondness => Now.Fondness;
    public static HashSet<int> Registered => Now.Registered;
    public static List<int> Fallen => Now.Fallen;
    public static void Fell(int demon) => Fallen.Add(demon);
    public static void Give(int item, int many) => Now.Give(item, many);
    public static int Macca { get => Now.Macca; set => Now.Macca = value; }
    public static int AppPoints { get => Now.AppPoints; set => Now.AppPoints = value; }
    public static int Leaning { get => Now.Leaning; set => Now.Leaning = value; }
    public static int Debt { get => Now.Debt; set => Now.Debt = value; }
    public static int Defeats { get => Now.Defeats; set => Now.Defeats = value; }
    public static int Difficulty => Now.Difficulty;
    public static int Seconds => Now.Seconds;
    private static SaleRow[] _offers;
    /// <summary>Le offerte dei negozi, tirate al loro quarto d'ora anche se si sta camminando (0x00101E50). Se scade in battaglia, appena finita.</summary>
    public static Sales Sales
    {
        get
        {
            string at = Path.Combine(Where.Part("negozi"), "ShopSale.tbb");
            return Now.SalesNow(_offers ??= GameFiles.Exists(at) ? SaleRow.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(at))).ToArray() : Array.Empty<SaleRow>());
        }
    }
    public static int Ambush { get => Now.Ambush; set => Now.Ambush = value; }
    public static int Duel { get => Now.Duel; set => Now.Duel = value; }
    public static string AfterBattle { get => Now.AfterBattle; set => Now.AfterBattle = value; }
    public static NextEvent Sequel { get => Now.Sequel; set => Now.Sequel = value; }
    public static (int Map, int Part, int Place)? Travel { get => Now.Travel; set => Now.Travel = value; }
    public static string OnArrival { get => Now.OnArrival; set => Now.OnArrival = value; }
    /// <summary>I terminali già visti, e quello che si sta aprendo.</summary>
    public static ISet<int> Terminals => Now.Terminals;
    public static int Terminal { get; set; }
    /// <summary>Dove si entra da una mappa per poi tornarci: un banco (il numero, e se vende oggetti), un locale o una stanza.</summary>
    public static Annex Annex { get; set; }
    /// <summary>Si torna sulla mappa da una bottega, un bar o un terminale: la porta aveva fatto buio con la luce da dieci passi, che si riaccende insieme all'altra.</summary>
    public static bool Stepped { get; set; }
    /// <summary>Si arriva da una partita appena caricata: la seconda luce è quella della schermata, e il nome del luogo si dice.</summary>
    public static bool Reopened { get; set; }
    public static int? Town { get => Now.Town; set => Now.Town = value; }
    public static SavedPlace Place { get => Now.Place; set => Now.Place = value; }

    private static bool _skipped;

    /// <summary>Per le prove: a che punto si è, con --bandiere=22,23, --demoni=3, --borsa=1x2, --in-corso=155 e --soldi=500.</summary>
    public static void Skip()
    {
        if (_skipped) return; // da una scena all'altra la partita è sempre quella
        _skipped = true;
        static IEnumerable<string> Said(string name) => (Viewer.Argument(name) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        foreach (string flag in Said("bandiere")) Flags.Add(int.Parse(flag));
        foreach (string who in Said("compagni")) Beside.Add(int.Parse(who));
        foreach (string pair in Said("borsa")) Bag[int.Parse(pair.Split('x')[0])] = int.Parse(pair.Split('x')[1]);
        if (int.TryParse(Viewer.Argument("soldi"), out int macca)) Macca = macca;
        foreach (string quest in Said("incarichi")) Quests.Give(int.Parse(quest), begins: true);
        foreach (int quest in Said("in-corso").Select(int.Parse)) { Quests.Begin(quest); Quests.Active = quest; } // quello secondario preso, che ferma la storia
        if (Said("scorta").Select(int.Parse).ToArray() is [var ward, var hp]) Quests.Escorted = (ward, hp); // chi si accompagna: --scorta=671,900
        foreach (string quest in Said("fatti")) { Quests.Give(int.Parse(quest), begins: true); Quests.End(int.Parse(quest)); }
    }
}

/// <summary>La squadra della partita in corso, con le tabelle lette dalla cartella uscita.</summary>
public static class Party
{
    private static Roster _roster;
    private static Cathedral _cathedral;
    private static Grimoire _grimoire;

    /// <summary>Si legge una volta; niente se la sonda non l'ha preparata.</summary>
    public static Roster Roster => _roster ??= Roster.Open(Path.Combine(Where.Part("battaglia"), "tabelle"));

    /// <summary>Le regole delle fusioni; niente se la sonda è di prima del 29/12 sera.</summary>
    public static Cathedral Cathedral => _cathedral ??= Cathedral.Open(Path.Combine(Where.Part("battaglia"), "tabelle"));

    public static Grimoire Grimoire => _grimoire ??= Grimoire.Open(Path.Combine(Where.Part("battaglia"), "tabelle"), Cathedral);

    /// <summary>I dati sono appena arrivati: ciò che si era letto prima, cioè niente, non vale più.</summary>
    public static void Forget() => (_roster, _cathedral, _grimoire, _apps) = (null, null, null, null);

    private static GauntletApp[] _apps;
    /// <summary>Le App del gioco; nessuna se la sonda è di prima.</summary>
    public static GauntletApp[] Apps => _apps ??= Path.Combine(Where.Part("interfaccia"), "GauntletAppTable.tbb") is var file && GameFiles.Exists(file) ? GauntletApp.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(file))) : Array.Empty<GauntletApp>();

    /// <summary>Se un'App è attiva. Senza la tabella non si può comprare niente, e allora Scout c'è lo stesso: la storia chiede di reclutare.</summary>
    public static bool Active(int app) => !Story.Underway || Story.Now.Apps.Contains(app) || app == Playthrough.Scout && Apps.Length == 0;

    private static Playthrough Mine { get { (Story.Now.Roster, Story.Now.Cathedral, Story.Now.Grimoire) = (Story.Now.Roster ?? Roster, Story.Now.Cathedral ?? Cathedral, Story.Now.Grimoire ?? Grimoire); return Story.Now; } }

    public static Fighter[] Squad { get => Story.Now.Squad; set => Story.Now.Squad = value; }
    public static Fighter Hero => Story.Now.Hero;
    public static int Followers { get { Gather(); return Mine.Followers; } }
    public static (int Level, int Left, int Step) Standing { get { Gather(); return Mine.Standing; } }
    public static int PictureOf(int demon) => Roster?.PictureOf(demon) ?? 0;
    public static int PoseOf(int demon) => Roster?.PoseOf(demon) ?? 0;
    public static Burroughs.Formats.Figurine FigurineOf(Fighter who) => Roster?.FigurineOf(who) ?? default;
    public static string NameOf(int demon) => Roster?.NameOf(demon) ?? "";
    public static string RaceNamed(int demon) => Roster?.RaceOf(demon) ?? "";
    /// <summary>Ciò che un demone impara crescendo.</summary>
    public static IEnumerable<int> LessonsOf(int demon) => Roster?.Follower(demon).Sheet?.Lessons.Select(l => l.Skill).Where(s => s != 0) ?? Array.Empty<int>();
    public static string RaceOf(Fighter f) => f.Hero ? "Samurai" : Roster?.RaceOf(f.Demon) ?? "";
    /// <summary>Il nome del suo ritratto in "stbustup".</summary>
    public static string PortraitOf(Fighter f) => f.Hero ? "st_bu_pc001" : PortraitOf(f.Demon);
    public static string PortraitOf(int demon) => $"st_bu_en{PictureOf(demon):000}";
    /// <summary>Quanto gli manca al livello dopo.</summary>
    public static long Lacks(Fighter f) => Growth is not { } g ? 0 : Math.Max(0, (f.Sheet is { } born ? g.Next(f.Level, born.Level) : g.Next(f.Level)) - f.Experience);
    public static Fighter Follower(int demon) => Roster.Follower(demon);
    public static Fighter[] Afield => Mine.Afield;
    public static IReadOnlyList<Fighter> Posts => Mine.Posts;
    public static bool Post(Fighter who, int seat) => Mine.Post(who, seat);
    public static void Bury() => Mine.Bury();
    public static Fighter Trying(int item) => Mine.Trying(item);
    public static bool Wear(int item) => Mine.Wear(item);
    public static int Have(int item) => Mine.Have(item);
    public static Fighter[] Into(bool carries, Fighter[] before) => Mine.Into(carries, before);
    public static IReadOnlyList<Gain> Study(Burroughs.Formats.QuestPay pay) { Gather(); return Mine.Study(pay); }
    public static Growth Growth => Mine.Roster?.Growth;
    public static void Rest() { Gather(); Mine.Rest(); }

    /// <summary>Se non c'è ancora nessuno, c'è Flynn. Per le prove, con --demoni=3 e --livello=60 si comincia già accompagnati, e con --app=73,74 con quelle App.</summary>
    public static void Gather()
    {
        if (!Mine.Gather()) return;
        int demons = int.TryParse(Viewer.Argument("demoni"), out int many) ? many : 0;
        Squad = Squad.Concat(new[] { 474, 249, 109 }.Take(demons).Select(Follower)).ToArray();
        if (int.TryParse(Viewer.Argument("livello"), out int start)) Mine.Rise(start);
        foreach (var app in (Viewer.Argument("app") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)) Story.Now.Apps.Add(int.Parse(app));
    }
}
