using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Field;
using Burroughs.Formats;

namespace Burroughs.Play;

/// <summary>
/// Una partita: tutto ciò che resta passando dalla mappa alla città, a una battaglia e a un salvataggio. Una partita nuova è un oggetto nuovo, e
/// di quella prima non resta niente.
/// </summary>
public sealed partial class Playthrough
{
    /// <summary>I vestiti con cui comincia la storia, letti nella memoria di Pocky.</summary>
    public static readonly int[] Uniform = { 61, 420, 540, 660, 661 };
    /// <summary>Quanti se ne portano di ogni oggetto.</summary>
    public const int MostOfOne = Hoard.Most;
    private const int Prentice = 0, Fellow = 1, Master = 2;

    private readonly Func<double> _clock;
    private readonly GameRandom _dice;
    private double _before, _since;

    /// <param name="clock">I secondi che passano, da un inizio qualunque.</param>
    public Playthrough(Func<double>? clock = null, uint seed = 0)
    {
        (_clock, _dice) = (clock ?? (() => 0), new GameRandom(seed));
        _since = _clock();
        SortMenu.Forget(Sorts);
        Quests = new() { Leaning = () => Leaning, Accompany = demon => { foreach (var g in Guests) this[g.Flag] = g.Demon == demon; }, Wipe = () => { for (int flag = 0x500; flag < 0x520; flag++) Flags.Remove(flag); for (int slot = 0; slot < Sentry.Slots; slot++) Flags.Remove(Sentry.FirstBeaten + slot); } };
    }

    public string HeroName { get; set; } = "Flynn";
    /// <summary>Il nome dato al terminale di Naraku; niente se si chiama ancora come lo chiama la tabella.</summary>
    public string? TerminalName { get; set; }
    /// <summary>Che cosa indossa Flynn quando la squadra si raduna la prima volta.</summary>
    public IReadOnlyList<int> Clothes { get; set; } = Uniform;
    /// <summary>È una partita vera, cominciata o ripresa dal titolo: solo queste si salvano.</summary>
    public bool Playing { get; set; }
    /// <summary>Comincia: da qui è una partita vera.</summary>
    public Playthrough Begin() { Playing = true; return this; }
    /// <summary>Si sta giocando la storia, e non provando una scena da sola.</summary>
    public bool Underway => Playing || Flags.Count > 0;

    public FlagSet Flags { get; } = new();
    public QuestLog Quests { get; }
    /// <summary>Chi ci accompagna senza stare in squadra.</summary>
    public List<int> Beside { get; } = new();
    /// <summary>I forzieri aperti e i cristalli.</summary>
    public HoardMemory Hoarded { get; } = new();
    /// <summary>Ciò che si è scoperto sulla mappina dei luoghi (<c>Mapper</c>).</summary>
    public HashSet<int> Charted { get; } = new();
    /// <summary>Le mappe che il Guanto ha esaminato: le altre non hanno ancora un nome (<see cref="Survey"/>).</summary>
    public HashSet<int> Surveyed { get; } = new();
    /// <summary>I segni della mappa già esaminati, per riga della tabella delle porte (0x00208B00).</summary>
    public HashSet<int> Spotted { get; } = new();
    /// <summary>Quale delle tre distanze della telecamera si è scelta nei sotterranei.</summary>
    public int Zoom { get; set; }
    /// <summary>Quante volte si è ricominciato dopo un finale: il cartellino "Cycle" dice uno di più.</summary>
    public int Cycle { get; private set; }
    public const int MostCycles = 0x270F;
    public int Macca
    {
        get => _macca;
        set { Deeds.Add(Deed.Earned, value - _macca); _macca = value; } // 0x00295EAC
    }
    private int _macca;
    /// <summary>I conti del Play Log.</summary>
    public Deeds Deeds { get; } = new();
    /// <summary>La borsa, per numero d'oggetto: la stessa sulla mappa, in battaglia e in città.</summary>
    /// <summary>Il Guanto: c'è dall'inizio di ogni partita, anche dopo un finale (0x0026FBA0).</summary>
    public const int Gauntlet = 880;
    public Dictionary<int, int> Bag { get; } = new() { [Gauntlet] = 1 };
    /// <summary>I punti per le App del Guanto: dieci a ogni livello di Flynn.</summary>
    public int AppPoints { get; set; }
    /// <summary>Le App del Guanto che si hanno.</summary>
    public HashSet<int> Apps { get; } = new();
    /// <summary>Le merci già viste nei negozi (0x00343E44).</summary>
    public HashSet<int> Seen { get; } = new();
    public Sales Sales { get; } = new();
    /// <summary>Come si è ordinato l'ultima volta ogni elenco (0x002A0FAC). Stanno nella partita, accanto alle fasi delle offerte.</summary>
    public Dictionary<int, int> Sorts { get; } = new();
    /// <summary>Da che secondo di gioco ognuno di quei compratori ne vuole ancora. Il gioco toglie uno a ogni minuto (0x00105338).</summary>
    public Dictionary<int, int> Resting { get; } = new();
    public void Rest(int who, int minutes) => Resting[who] = Seconds + minutes * 60;
    /// <summary>I Dominii a caso disfatti: fino a che secondo di gioco non ci sono; <see cref="Never"/> se non tornano (0x0027D850).</summary>
    public Dictionary<int, int> Dens { get; } = new();
    /// <summary>Quello in cui si è adesso.</summary>
    public SavedDen? Den { get; set; }
    public const int Never = -1;
    public void Doze(int den, int minutes) => Dens[den] = minutes == 0 ? Never : Seconds + minutes * 60;
    public bool Dozes(int den) => Dens.GetValueOrDefault(den) is var due && due != Never && Seconds < due;
    public bool Spent(int den) => Dens.GetValueOrDefault(den) == Never;
    /// <summary>Le guardie che si spostano, e a che tappa sono.</summary>
    public Patrols Patrols { get; } = new();
    public bool Rested(int who) => Seconds >= Resting.GetValueOrDefault(who);
    /// <summary>Le offerte di adesso. A ogni quarto d'ora di gioco si tirano di nuovo: basta chiederle spesso.</summary>
    public Sales SalesNow(IReadOnlyList<SaleRow> rows) { Sales.Reach(Seconds, rows, Flags.Contains, _dice.UpTo); return Sales; }
    /// <summary>Quanto ogni demone ci vuole bene, e quali sono già stati con noi.</summary>
    public Dictionary<int, int> Fondness { get; } = new();
    public HashSet<int> Registered { get; } = new();
    /// <summary>Il compendio: ogni demone com'era quando lo si è scritto. Si scrive da solo la prima volta che lo si ha, poi solo a mano (0x0029C178).</summary>
    public Dictionary<int, FighterRecord> Ledger { get; } = new();
    /// <summary>I demoni battuti almeno una volta: qualche fusione lo chiede.</summary>
    public HashSet<int> Beaten { get; } = new();
    /// <summary>
    /// Se di un nemico si conoscono le affinità (0x0029EC6C): lo si è avuto (0x001A7CAC) o battuto, a battaglia finita (0x001FD638), lui o una sua
    /// altra forma. 801 e 802 sono noti già a inizio partita (misurato).
    /// </summary>
    public bool Knows(EnemySheet who) => who.Listed && who.Kin.Prepend(who.Id).Any(d => d is 801 or 802 || Registered.Contains(d) || Beaten.Contains(d));

    /// <summary>I terminali già visti: ci si può tornare da un altro.</summary>
    public HashSet<int> Terminals { get; } = new();
    /// <summary>Positivo o negativo secondo le risposte date (comando 07D). Il gioco lo tiene segreto.</summary>
    public int Leaning { get; set; }
    /// <summary>Quanto si deve a Caronte, e quante volte lo si è incontrato.</summary>
    public int Debt { get; set; }
    public int Defeats { get; set; }
    /// <summary>0 Prentice, 1 Fellow, 2 Master: si comincia sempre dalla prima, come nel gioco.</summary>
    public int Difficulty { get; private set; }

    /// <summary>L'incontro della storia che aspetta il prossimo nemico toccato; zero se non ce n'è (0x0026FCA0 lo scrive, 0x002FAF3C lo legge).</summary>
    public int Ambush { get; set; }
    /// <summary>L'incontro che uno script vuole subito; zero se non ce n'è.</summary>
    public int Duel { get; set; }
    /// <summary>L'evento da aprire tornando da una battaglia vinta.</summary>
    public string? AfterBattle { get; set; }
    /// <summary>L'evento che segue la battaglia chiesta da uno script, se la si vince.</summary>
    public NextEvent? Sequel { get; set; }
    /// <summary>I demoni battuti nell'ultima battaglia, per le cacce: il conto lo fa chi conosce gli incarichi.</summary>
    public List<int> Fallen { get; } = new();

    /// <summary>Dove si sta andando, che cosa succede arrivando e quale schermata della città aprire.</summary>
    public (int Map, int Part, int Place)? Travel { get; set; }
    public string? OnArrival { get; set; }
    public int? Town { get; set; }
    /// <summary>Da dove riprende una partita appena riaperta; chi la rimette in scena lo toglie.</summary>
    public SavedPlace? Place { get; set; }

    /// <summary>Da quanti secondi si gioca.</summary>
    public int Seconds => (int)(_before + _clock() - _since);

    public void Give(int item, int many)
    {
        int had = Bag.GetValueOrDefault(item);
        if (many > 0) Quests.Found(item, had, many);
        Bag[item] = Math.Clamp(had + many, 0, MostOfOne);
    }

    /// <summary>Non se n'è mai avuto uno: nel gioco è un bit a +0xF49 del salvataggio (0x0025B920), da noi la borsa, che di ciò che finisce ricorda lo zero.</summary>
    public bool Fresh(int item) => !Bag.ContainsKey(item);

    /// <summary>
    /// I carcerieri permettono di passare a Fellow e di tornare indietro (bandiera 1367, 0x0018BE84). Nel gioco si fa dal menu delle impostazioni.
    /// </summary>
    public bool Ease()
    {
        if (!Flags.Contains(Charon.Warned)) return false;
        return Grade(Difficulty == Prentice ? Fellow : Prentice);
    }

    /// <summary>Fra quali si può scegliere, nell'ordine dell'originale: Fellow la danno i carcerieri, Master un finale (0x0018B878).</summary>
    public int[] Grades => (Flags.Contains(Charon.Warned), Flags.Contains(Expert)) switch
    {
        (true, true) => new[] { Fellow, Prentice, Master }, (true, false) => new[] { Fellow, Prentice }, (false, true) => new[] { Prentice, Master }, _ => new[] { Prentice },
    };

    public bool Grade(int level)
    {
        if (level == Difficulty || !Grades.Contains(level)) return false;
        Difficulty = level;
        if (level == Fellow) Deeds.Add(Deed.GivenUp); // chi passa a Fellow si è arreso una volta (0x0018BE74)
        return true;
    }

    // ---- la squadra

    /// <summary>Le tabelle da cui nasce la squadra. Senza, la squadra resta vuota.</summary>
    public Roster? Roster { get; set; }
    /// <summary>Tutti quelli che ci seguono, Flynn e i caduti compresi. Vuota finché non la si raduna.</summary>
    public Fighter[] Squad
    {
        get => _squad;
        set { Remember(); _squad = value; }
    }
    private Fighter[] _squad = Array.Empty<Fighter>();

    /// <summary>
    /// Le abilità che un nostro demone ha avuto, anche una volta sola: entrando in squadra, nascendo, trasformandosi o imparandole (0x0029C084 e 0x0029565C, un bit
    /// l'una a +0x24BC4). Sono quelle che si possono cercare da Mido (0x002A043C, 0x001A14E4).
    /// </summary>
    public bool Skilled(int skill) => _skilled.Contains(skill) || Squad.Any(f => !f.Hero && (f.Skills.Contains(skill) || f.Forgotten.Contains(skill)));
    private readonly HashSet<int> _skilled = new();
    private void Remember() { foreach (var f in _squad) if (!f.Hero) { _skilled.UnionWith(f.Skills); _skilled.UnionWith(f.Forgotten); } }
    public Fighter? Hero => Squad.FirstOrDefault(f => f.Hero);
    /// <summary>Quanti demoni sono con noi.</summary>
    public int Followers { get { Gather(); return Squad.Count(f => !f.Hero); } }

    /// <summary>La squadra sta in piedi: il protagonista ha almeno metà dei PV, e metà dei compagni è viva. È un modo nostro di decidere quando salvare da sé.</summary>
    public bool Fit => Hero is { } hero && hero.Hp * 2 >= hero.MaxHp && Squad.Count(f => f.Hp > 0) * 2 >= Squad.Length;

    /// <summary>Se non c'è ancora nessuno, c'è Flynn.</summary>
    /// <returns>Vero se la squadra è nata adesso.</returns>
    public bool Gather()
    {
        if (Squad.Length > 0 || Roster == null) return false;
        Squad = new[] { Roster.Hero(HeroName, Clothes) };
        return true;
    }

    /// <summary>Quanti se ne hanno, compreso quello che Flynn ha indosso, che nella borsa non c'è.</summary>
    public int Have(int item) => Bag.GetValueOrDefault(item) + (Wears(item) ? 1 : 0);
    public bool Wears(int item) => Hero?.Worn.Any(g => g.Id == item) == true;

    /// <summary>Flynn si mette qualcosa che ha nella borsa, e ci rimette quello che si toglie.</summary>
    public bool Wear(int item)
    {
        if (Hero is not { } hero || Roster == null || Bag.GetValueOrDefault(item) < 1 || Wears(item)) return false;
        int off = Roster.Dress(hero, item);
        if (off < 0) return false;
        Give(item, -1);
        if (off > 0) Give(off, 1);
        return true;
    }

    /// <summary>La storia gli mette addosso qualcosa che gli ha appena dato, se è da lui.</summary>
    public bool Don(int item) => Roster?.GearOf(item)?.Suits(Leaning) == true && Wear(item);

    /// <summary>Come diventerebbe Flynn con qualcosa addosso: una copia, lui non cambia.</summary>
    public Fighter? Trying(int item)
    {
        if (Hero is not { } hero || Roster == null) return null;
        var copy = Roster.Again(hero.Record());
        return Wears(item) || Roster.Dress(copy, item) >= 0 ? copy : null;
    }

    /// <summary>Tutti a un livello, per le prove.</summary>
    public void Rise(int level) { if (Roster != null) foreach (var f in Squad) f.Rise(level, Roster.Growth, _dice); }

    /// <summary>In quanti si combatte.</summary>
    public const int Fielded = 4;
    private readonly Fighter?[] _posts = new Fighter?[Fielded - 1];
    private readonly HashSet<Fighter> _met = new();

    /// <summary>
    /// I tre posti accanto a Flynn. Chi arriva prende il primo vuoto, tranne chi nasce da una fusione; dallo Stock del menu si cambiano, e un posto può restare vuoto (misurato in Pocky,
    /// la funzione non è stata letta).
    /// </summary>
    public IReadOnlyList<Fighter?> Posts
    {
        get
        {
            Gather();
            for (int i = 0; i < _posts.Length; i++) if (_posts[i] is { } gone && !Squad.Contains(gone)) _posts[i] = null;
            _met.IntersectWith(Squad);
            foreach (var f in Squad) if (!f.Hero && _met.Add(f) && Array.IndexOf(_posts, null) is >= 0 and var free) _posts[free] = f;
            return _posts;
        }
    }

    /// <summary>Un demone in un posto: chi c'era torna in riserva. Lo stesso demone nel suo posto torna in riserva lui, e il posto resta vuoto.</summary>
    public bool Post(Fighter who, int seat)
    {
        if (who.Hero || seat < 0 || seat >= _posts.Length || !Squad.Contains(who)) return false;
        int now = Posts.ToList().IndexOf(who);
        if (now >= 0 && now != seat || now < 0 && who.Fallen) return false; // un caduto non si schiera (misurato in Pocky)
        _posts[seat] = now == seat ? null : who;
        return true;
    }

    /// <summary>
    /// Un demone caduto torna in riserva e il posto resta vuoto, anche a battaglia finita: i tre byte a +0x9194 diventano -1 (misurato in Pocky). Flynn resta dov'è.
    /// </summary>
    public void Bury()
    {
        _ = Posts;
        for (int i = 0; i < _posts.Length; i++) if (_posts[i] is { Fallen: true }) _posts[i] = null;
    }

    /// <summary>
    /// Chi scende in campo: Flynn e chi sta nei tre posti. Un demone caduto il posto l'ha già lasciato (<see cref="Bury"/>), e la riserva non lo sostituisce da sola.
    /// </summary>
    public Fighter[] Afield
    {
        get => Squad.Where(f => f.Hero).Concat(Posts.OfType<Fighter>()).ToArray();
    }

    /// <summary>Chi scende in campo: chi sta in piedi, ma se è un'altra ondata della stessa battaglia restano gli stessi di prima, anche Flynn a terra.</summary>
    public Fighter[] Into(bool carries, Fighter[] before) => carries ? before : Afield;

    /// <summary>L'esperienza di un incarico: la misura la dà il livello di Flynn (0x00333FC4).</summary>
    public IReadOnlyList<Gain> Study(QuestPay pay)
    {
        Gather();
        if (Roster is not { Growth: var growth } || Hero is not { } hero) return Array.Empty<Gain>();
        var field = Afield;
        return growth.Study(pay.Worth(growth.Measure(hero.Level)), field, Squad.Except(field).ToArray(), _dice);
    }

    /// <summary>Il livello di Flynn, quanto gli manca al prossimo e quanto costa.</summary>
    public (int Level, int Left, int Step) Standing
    {
        get
        {
            Gather();
            if (Roster == null || Hero is not { } hero) return (1, 0, 0);
            long step = Roster.Growth.Next(hero.Level);
            return (hero.Level, (int)(step - hero.Experience), (int)step);
        }
    }

    private const int HpRecovery = 104, MpRecovery = 100, HpBand = 678, MpBand = 683, HpWalker = 454, MpWalker = 455;
    /// <summary>Ogni quanto si recupera camminando. Sulla mappa del mondo la strada conta la metà.</summary>
    public const float RecoversEvery = 1500;
    private float _strolled;

    /// <summary>Estoma Sword (0x001F8CD8): è attiva. Finché lo è, i nemici più deboli di Flynn spariscono invece di combattere.</summary>
    public bool Estoma { get; private set; }
    private float _brandished;
    /// <summary>È finita camminando: lo dice uno script della mappa.</summary>
    public bool EstomaOver { get; private set; }
    public const float EstomaLasts = 30000;
    public void Brandish() => (Estoma, EstomaOver, _brandished) = (true, false, 0);
    /// <summary>Vero una volta sola, quando c'è da dirlo.</summary>
    public bool TakeEstomaOver() { bool over = EstomaOver; EstomaOver = false; return over; }
    /// <summary>L'ultimo avviso di Burroughs su chi aspetta in un posto (<see cref="Burroughs.Formats.Omen"/>), -1 se nessuno: finché vale quello non lo ripete.</summary>
    public int Warned { get; set; } = -1;
    /// <summary>I mucchi di roba già abbattuti con la spada (<see cref="Burroughs.Field.Barricade"/>), per riga.</summary>
    public HashSet<int> Broken { get; } = new();

    /// <summary>
    /// Si è camminato (0x001FAF88, 0x002FBF38): ogni quindici metri, chi ha le App Recovery riprende un po' di HP e di MP. Vero se è toccato a qualcuno.
    /// </summary>
    public bool Stroll(float distance)
    {
        if (Estoma && (_brandished += distance) > EstomaLasts) (Estoma, EstomaOver) = (false, true); // 0x001FAFC0
        if ((_strolled += distance) <= RecoversEvery) return false;
        _strolled -= RecoversEvery;
        if (Hero is not { Hp: > 0 } hero) return false;
        int before = Squad.Sum(f => f.Hp + f.Mp);
        Recover(hero, HpRecovery, HpBand, HpWalker, f => f.MaxHp, (f, more) => f.Hp = Math.Min(f.MaxHp, f.Hp + more));
        Recover(hero, MpRecovery, MpBand, MpWalker, f => f.MaxMp, (f, more) => f.Mp = Math.Min(f.MaxMp, f.Mp + more));
        return Squad.Sum(f => f.Hp + f.Mp) != before;
    }

    /// <summary>0x003A68E0 e 0x003A6BA4: 2% con la prima App, 5% con la seconda o con quella della squadra, 2% in più con l'accessorio; e i demoni in campo che
    /// hanno l'abilità ne riprendono comunque il 2%.</summary>
    private void Recover(Fighter hero, int app, int band, int skill, Func<Fighter, int> most, Action<Fighter, int> give)
    {
        bool all = Apps.Contains(app + 3);
        int share = all || Apps.Contains(app + 1) ? 5 : Apps.Contains(app) ? 2 : 0;
        int own = share + (Wears(band) ? 2 : 0);
        if (own > 0) give(hero, most(hero) * own / 100);
        foreach (var demon in Posts.OfType<Fighter>().Where(f => f.Hp > 0 && (f.Ailments & (1 << (int)Ailment.Lost)) == 0))
        {
            if (all) give(demon, most(demon) * share / 100);
            if (demon.Skills.Contains(skill)) give(demon, most(demon) * 2 / 100);
        }
    }

    /// <summary>Una notte in caserma: tutti, caduti compresi (0x002D88A0).</summary>
    public void Rest() { Gather(); foreach (var f in Squad) f.Rest(); }

    // ---- le App

    /// <summary>
    /// Compra un'App coi punti (0x0026E690): vale subito. Quelle dei posti danno a ogni demone una casella in più, anche a chi c'è già.
    /// </summary>
    public bool Buy(GauntletApp app)
    {
        if (app.StateFor(Hero?.Level ?? 1, AppPoints, Flags.Contains, Apps.Contains) != AppState.Ready) return false;
        AppPoints -= app.Cost;
        Apps.Add(app.Id);
        Unteach();
        Widen();
        return true;
    }

    /// <summary>Le lezioni di Burroughs che finiscono comprando un'App (0x0026E690): la bandiera che tiene fermo il menu, e l'App.</summary>
    private static readonly (int Flag, int App)[] Courses = { (0x520, Scout), (0x521, GauntletApp.Fusion), (0x527, Mapper.App) };
    /// <summary>L'unica App che la lezione in corso mostra (0x00329404), o niente.</summary>
    public int? Taught => Courses.Where(l => Flags.Contains(l.Flag)).Select(l => (int?)l.App).FirstOrDefault();

    /// <summary>Comprata l'App, la lezione è finita. Vale anche per chi l'App ce l'ha già da una partita salvata prima che questo ci fosse: se no il menu resterebbe fermo per sempre.</summary>
    public void Unteach()
    {
        foreach (var (flag, app) in Courses) if (Apps.Contains(app)) Flags.Remove(flag);
        // Nel gioco una lezione finisce prima che ne cominci un'altra. Due insieme vengono da una partita salvata quando ancora non si facevano: il menu sarebbe tutto spento. Nostro.
        int[] all = Courses.Select(c => c.Flag).Append(ChallengeCourse).Where(Flags.Contains).ToArray();
        if (all.Length > 1) foreach (int flag in all) Flags.Remove(flag);
    }
    /// <summary>La lezione sugli incarichi a sfida, che non finisce comprando (0x00195890).</summary>
    private const int ChallengeCourse = 533;

    /// <summary>Le App di cui Burroughs ha già detto, o che si sono viste nella pagina (0x002DFE88).</summary>
    public HashSet<int> Noticed { get; } = new();
    /// <summary>Segna come viste le App in vetrina e quelle comprate.</summary>
    /// <returns>Se ce n'era una nuova da comprare.</returns>
    public bool Notice(IEnumerable<GauntletApp> all)
    {
        bool fresh = false;
        foreach (var app in all)
            if (!Noticed.Contains(app.Id) && app.StateFor(Hero?.Level ?? 1, AppPoints, Flags.Contains, Apps.Contains) is not AppState.Hidden and var state)
            {
                Noticed.Add(app.Id);
                fresh |= state != AppState.Owned;
            }
        return fresh;
    }
    /// <summary>Quello che Burroughs dice a chi sta fermo.</summary>
    public IdleTalk Idle { get; } = new();
    private double _kept;
    /// <summary>Si è salvato, o ripreso: il gioco conta da qui (0x0026B734).</summary>
    public void Kept() => _kept = Seconds;
    /// <summary>Quale frase dice adesso.</summary>
    public int Chat() => Idle.Say(Followers == 0, Deeds[(int)Deed.Saves] == 0 ? null : (int)(Seconds - _kept), Hero is { } h && h.Hp < h.MaxHp / 2);

    private const int FirstSmoother = 12, Smoothers = 4, FirstRoom = 73, Rooms = 16;
    /// <summary>Le App Demon Enhancer: quale statistica spinge ognuna.</summary>
    private static readonly (int App, int Stat)[] Enhancers = { (7, 0), (11, 1), (10, 2), (8, 3), (9, 4) };
    /// <summary>L'App senza la quale non si recluta nessuno: Burroughs la mostra dopo il primo incarico, e costa un punto.</summary>
    public const int Scout = 46;
    private const int ScoutShown = 1034;

    /// <summary>Le App valgono per tutti i demoni: posti per le abilità (0x0029CB94), PM risparmiati (0x0029ABC0), statistiche spinte (0x003C26D0).</summary>
    public void Widen() { foreach (var f in Squad) if (f.Hero) f.Slots = Cathedral.OwnSlots(Apps.Contains); else Tune(f); }

    public Fighter Tune(Fighter f)
    {
        (f.Slots, f.Thrift) = (Cathedral.Slots(Apps.Contains), Enumerable.Range(FirstSmoother, Smoothers).Count(Apps.Contains));
        f.Pushed = Enhancers.Where(e => Apps.Contains(e.App)).Select(e => e.Stat).ToArray();
        return f;
    }

    // ---- come crescono i demoni

    /// <summary>Che cosa succede a chi è appena salito, oltre a imparare: si decide una volta sola, qui.</summary>
    public Omens Foresee(Gain gain) => gain.Levels > 0 && !gain.Who.Hero && Roster?.Maturing is { } rules
        ? rules.Read(gain.Who, gain.From, gain.Knew, Fondness.GetValueOrDefault(gain.Who.Demon), Apps.Contains, Has, _dice) : Omens.None;

    /// <summary>A ogni livello preso un demone ci vuole più bene (0x003C27C4), e questo vale già per ciò che gli succede adesso (0x0018D2E0).</summary>
    public void Cherish(IEnumerable<Gain> gains)
    {
        foreach (var g in gains)
            if (!g.Who.Hero && g.Levels > 0) Fondness[g.Who.Demon] = Math.Min(Fondness.GetValueOrDefault(g.Who.Demon) + g.Levels * FondPerLevel, Negotiation.MostFond);
    }
    private const int FondPerLevel = 50;

    private bool Has(int demon) => Squad.Any(f => !f.Hero && f.Demon == demon);

    /// <summary>Quale casella muta e in che cosa; abilità 0 se il tiro va a vuoto, e allora non succede niente.</summary>
    public (int Slot, int Skill) Mutation(Fighter who) => Roster?.Maturing?.Mutation(who, Apps.Contains, _dice) ?? (-1, 0);

    /// <summary>L'abilità che un demone appena preso impara con l'App 55.</summary>
    public int Lesson(Fighter who)
    {
        int skill = Roster?.Maturing?.Lesson(who, _dice) ?? 0;
        who.Hp = who.MaxHp;
        return skill;
    }

    /// <summary>L'oggetto che un demone porta, 0 se non ne porta: nella borsa lo mette lo script che lo racconta.</summary>
    public int Present(Fighter who) => Roster?.Maturing?.Present(who, Apps.Contains, _dice) ?? 0;

    /// <summary>
    /// Un demone si trasforma (0x0033BDC8): al suo posto ne arriva uno nuovo, com'è di nascita, con le abilità di prima nei posti liberi. Quelle che non
    /// ci stanno aspettano che chi gioca decida, come quando si impara.
    /// </summary>
    public Fighter? Evolve(Fighter who)
    {
        if (Roster is not { } roster || Maturing.Turns(who, Has) != Change.Ready) return null;
        var born = Tune(roster.Follower(who.Sheet!.Evolves));
        born.Descend(new[] { who }); // 0x001EC0CC
        born.Waiting.AddRange(who.Skills.Except(born.Skills));
        while (born.Waiting.Count > 0 && born.Skills.Length < born.Slots) born.Learn(born.Waiting[0]);
        born.Rest();
        int seat = Posts.ToList().IndexOf(who);
        Squad = Squad.Select(f => f == who ? born : f).ToArray();
        if (seat >= 0) _posts[seat] = born;
        _met.Add(born);
        Widen();
        Registered.Add(born.Demon);
        Ledger.TryAdd(born.Demon, born.Record());
        return born;
    }

    /// <summary>Che cosa quel demone può insegnare a Flynn; niente se non ha niente da insegnare.</summary>
    public Whispering? Lessons(Fighter from) => Squad.FirstOrDefault(f => f.Hero) is { } hero && Roster is { } roster && from.Skills.Any(roster.Whispers)
        ? new Whispering(hero.Skills, hero.Slots, from.Skills, roster.Whispers) : null;

    /// <summary>Flynn è contento: tutto ciò che si è scelto vale adesso, insieme (0x001CFAB4).</summary>
    public void Whisper(Whispering said)
    {
        if (Roster is { } roster && Squad.FirstOrDefault(f => f.Hero) is { } hero) hero.Hear(said.Outcome(hero.RankOf, roster.Highest));
    }

    // ---- il compendio

    /// <summary>Quanti demoni si possono tenere: otto, più uno per ogni Expand Stock fino a ventiquattro (0x0033522C).</summary>
    public int StockSize => LeastStock + Enumerable.Range(FirstRoom, Rooms).Count(Apps.Contains);
    public const int LeastStock = 8;
    public bool HasRoom => Followers < StockSize;

    public Grimoire? Grimoire { get; set; }

    /// <summary>Un demone se ne va (Delete). Il compendio lo ricorda ancora.</summary>
    public bool Dismiss(Fighter f)
    {
        if (f.Hero || !Squad.Contains(f)) return false;
        Squad = Squad.Where(s => s != f).ToArray();
        return true;
    }

    /// <summary>Un demone nuovo in squadra. La prima volta finisce anche nel compendio.</summary>
    public void Enroll(Fighter f)
    {
        Squad = Squad.Append(f).ToArray();
        Widen();
        Registered.Add(f.Demon);
        Ledger.TryAdd(f.Demon, f.Record());
    }

    /// <summary>Riscrive nel compendio un demone che si ha, com'è adesso.</summary>
    public bool Register(Fighter f)
    {
        if (f.Hero || !Squad.Contains(f)) return false;
        Ledger[f.Demon] = f.Record();
        return true;
    }

    /// <summary>
    /// Chi si può riscrivere nel compendio (0x0022D5C8, 0x002CD2CC): solo chi è diverso da com'è scritto, per livello, esperienza, PV e PM massimi, statistiche, o un'abilità che là
    /// non c'è. Nell'ordine della squadra.
    /// </summary>
    public Fighter[] Changed => Squad.Where(f => !f.Hero && (Recorded(f.Demon) is not { } was || (f.Level, f.Experience, f.MaxHp, f.MaxMp) != (was.Level, was.Experience, was.MaxHp, was.MaxMp)
        || !f.Stats.SequenceEqual(was.Stats) || f.Skills.Except(was.Skills).Any())).ToArray();

    /// <summary>Un demone com'è scritto nel compendio, in piena salute. Se è di un salvataggio di prima del compendio, com'è di nascita.</summary>
    public Fighter? Recorded(int demon)
    {
        if (Roster is not { } roster || !Registered.Contains(demon)) return null;
        var f = Ledger.TryGetValue(demon, out var was) ? roster.Again(was) : roster.Follower(demon);
        Tune(f);
        f.Rest();
        return f;
    }

    public int PriceOf(Fighter f) => Grimoire?.Price(f, Difficulty, Apps.Contains) ?? 0;

    /// <summary>Che cosa manca per richiamarlo: prima i soldi, poi se c'è già, poi il posto.</summary>
    public Hindrance WhyNot(int demon) => Recorded(demon) is not { } f ? Hindrance.Unknown : PriceOf(f) > Macca ? Hindrance.Macca : Squad.Any(x => !x.Hero && x.Demon == demon) ? Hindrance.Owned
        : HasRoom ? Hindrance.None : Hindrance.Room;

    /// <summary>Lo richiama dal compendio, pagando.</summary>
    public Fighter? Summon(int demon)
    {
        if (WhyNot(demon) != Hindrance.None || Recorded(demon) is not { } f) return null;
        Deeds.Add(Deed.OnCompendium, PriceOf(f));
        Macca -= PriceOf(f);
        Enroll(f);
        return f;
    }

    // ---- la Cattedrale

    /// <summary>Le regole delle fusioni. Senza le tabelle non si fonde.</summary>
    public Cathedral? Cathedral { get; set; }

    /// <summary>A che punto si è, per le fusioni.</summary>
    public Progress Progress => new(Hero?.Level ?? 1, Flags.Contains, Beaten.Contains, Registered.Contains, id => Squad.Any(f => !f.Hero && f.Demon == id), Apps.Contains);

    /// <summary>Come sarebbe il figlio, prima di decidere: senza il dono, che arriva dopo.</summary>
    public Fighter? Draft(int child, int[] skills)
    {
        if (Roster is not { } roster) return null;
        var draft = Tune(roster.Again(roster.Follower(child).Record() with { Skills = skills, Slots = Cathedral.Slots(Apps.Contains) }));
        draft.Rest();
        return draft;
    }

    /// <summary>
    /// Due demoni ne fanno uno (0x001893FC). I genitori se ne vanno; il figlio nasce al livello della sua scheda, con le abilità scelte, e si presenta in piena salute. La
    /// fusione lascia esperienza a tutta la squadra. Una volta ogni tanto ne nasce un altro.
    /// </summary>
    /// <param name="skills">Le abilità aggiunte alle sue, fra quelle di <see cref="Cathedral.Choices"/>: finché c'è posto. In tutto ne deve avere almeno una.</param>
    /// <returns>Niente se non si può fare: allora non cambia niente.</returns>
    public Birth? Fuse(Fighter a, Fighter b, IReadOnlyList<int> skills)
    {
        if (Roster is not { } roster || Cathedral is not { } rules || a == b || a.Hero || b.Hero || Lends(a) is false || Lends(b) is false) return null;
        int price = PriceOf(a, b);
        if (price > Macca || !HasRoom && !Squad.Contains(a) && !Squad.Contains(b)) return null;
        var now = Progress;
        int slots = Cathedral.Slots(now.Bought), child = rules.Child(a.Demon, b.Demon);
        if (rules.Judge(child, now) != Refusal.None) return null;
        int[] choices = rules.Choices(a.Skills.Concat(b.Skills), child, Around(a, b));
        if (Inherit(child, choices, skills) is not { } all) return null;

        int stray = rules.Slips(a.Demon, b.Demon, _dice, (a.Hp <= 0 ? 1 : 0) + (b.Hp <= 0 ? 1 : 0)) ? rules.Stray(a.Demon, b.Demon, child, now, _dice) : 0;
        if (stray != 0) (child, all) = (stray, rules.StraySkills(stray, choices, slots, _dice));
        Deeds.Add(Deed.OnCompendium, price);
        Macca -= price;
        return Bring(roster, rules, child, all, new[] { a, b }, stray != 0);
    }

    /// <summary>Le regole di chi si può dover portare (SubQuestData.tbb).</summary>
    public Dictionary<int, Escort> Escorts { get; set; } = new();

    /// <summary>Lo script di un incarico lasciato dal menu: parte quando il menu si chiude (0x002904EC).</summary>
    public string? Upset { get; set; }

    /// <summary>Chi si sta portando, pronto per una battaglia; null se non c'è nessuno.</summary>
    public Fighter? Ward()
    {
        if (Quests.Escorted is not var (demon, hp) || Roster?.Follower(demon) is not { } who) return null;
        (who.Guest, who.Ward) = (true, Escorts.GetValueOrDefault(demon) ?? new Escort(demon, false, true, false, 0, 0, 0));
        who.Hp = Math.Clamp(hp, 0, who.MaxHp);
        return who;
    }

    /// <summary>Le novità che Mido ha già dato: i demoni col loro numero, le ricette speciali col segno meno.</summary>
    public HashSet<int> Told { get; } = new();
    /// <summary>Gli argomenti di Mido già ascoltati: gli altri hanno NEW accanto (un bit l'uno, da +0x51 di 0x002A0FAC; 0x00200410, 0x002D7804).</summary>
    public HashSet<int> Heard { get; } = new();

    /// <summary>Che cosa Mido annuncia entrando, una volta sola (comando 0FB, 0x0031172C): il messaggio di unite.mbm e il demone di cui parla, se ce n'è uno.</summary>
    public (int Message, int? Demon)[] News()
    {
        if (Cathedral is not { } rules) return Array.Empty<(int, int?)>();
        var (demons, recipes) = rules.Open(Progress);
        var fresh = demons.Where(Told.Add).Select(d => (2, (int?)d)).ToArray();
        var special = recipes.Where(r => Told.Add(-1 - r.Number)).Select(r => (4, (int?)r.Child)).ToArray();
        if (fresh.Length > 0) fresh = fresh.Prepend((1, null)).ToArray();
        if (special.Length > 0) special = special.Prepend((3, null)).ToArray();
        return fresh.Concat(special).ToArray();
    }

    /// <summary>L'elenco del compendio fra quelli che si ordinano, e i suoi quattro criteri (0x0022D5C8).</summary>
    public const int BookSlot = 15;
    public static readonly SortKey[] BookSorts = { SortKey.Race, SortKey.Level, SortKey.Name, SortKey.Price };

    /// <summary>
    /// Le schede del compendio nell'ordine scelto: per razza e poi dal più forte (0x003AD084), per livello della scheda (0x003AC9B4), per nome (0x003AAB30), dal più caro
    /// (0x003AAAFC). Al contrario si rovescia tutto, anche i pari merito.
    /// </summary>
    public int[] Leafed(IEnumerable<int> demons)
    {
        int was = Sorts.GetValueOrDefault(BookSlot);
        int Level(int d) => Recorded(d)?.Level ?? 0;
        int Price(int d) => Recorded(d) is { } f ? PriceOf(f) : 0;
        var all = demons.Distinct();
        var sorted = (SortKey)(was & 0x7F) switch
        {
            SortKey.Level => all.OrderBy(Level).ThenBy(d => d),
            SortKey.Name => all.OrderBy(d => Roster?.NameOf(d), StringComparer.OrdinalIgnoreCase),
            SortKey.Price => all.OrderByDescending(Price).ThenBy(d => d),
            _ => all.OrderBy(d => Cathedral?.Sheet(d)?.Race).ThenByDescending(d => Cathedral?.Sheet(d)?.Level).ThenBy(d => d),
        };
        return was < 0x80 ? sorted.ToArray() : sorted.Reverse().ToArray();
    }

    /// <summary>L'elenco di Analyze, e i suoi criteri (0x003A9D44). Il posto è lo stesso dei negozi: è così anche nel gioco (0x0022FBD0).</summary>
    public const int StudySlot = 12;
    public static readonly SortKey[] StudySorts = { SortKey.Race, SortKey.Level, SortKey.Hp, SortKey.Mp, SortKey.Name };

    /// <summary>
    /// Chi si può guardare in Analyze: i primi 0x4FF demoni, se le loro affinità si possono conoscere e si conoscono (0x003A8CC0). Hanno i valori di quando sono nemici, e
    /// stanno nell'ordine scelto (0x0022CB88): per razza e poi dal più forte (0x003AD084), dal più forte (0x003ACB24), da chi ha meno PV o PM (0x003ACA5C, 0x003ACB64), per nome
    /// (0x003AAB30). Un criterio lasciato lì da un negozio diventa la razza, e il verso resta.
    /// </summary>
    public Fighter[] Analyzed()
    {
        if (Roster == null) return Array.Empty<Fighter>();
        int was = Sorts.GetValueOrDefault(StudySlot);
        if (!StudySorts.Contains((SortKey)(was & 0x7F))) Sorts[StudySlot] = was = was & 0x80 | (int)SortKey.Race;
        var all = Roster.Foes.Where(e => e.Id is > 0 and < 0x500 && Knows(e)).Select(e => Roster.Foe(e.Id));
        IOrderedEnumerable<Fighter> Strongest(IOrderedEnumerable<Fighter> so) => so.ThenByDescending(f => Cathedral?.Sheet(f.Demon)?.Level).ThenBy(f => f.Demon);
        return Turned((SortKey)(was & 0x7F) switch
        {
            SortKey.Level => Strongest(all.OrderBy(_ => 0)),
            SortKey.Hp => Strongest(all.OrderBy(f => f.MaxHp)),
            SortKey.Mp => Strongest(all.OrderBy(f => f.MaxMp)),
            SortKey.Name => all.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase),
            _ => ByRace(all.OrderBy(_ => 0), f => f.Demon),
        }, was);
    }

    /// <summary>La riserva, in tutte le pagine che la mostrano, e i suoi criteri (0x0026DCB4).</summary>
    public const int StockSlot = 0;
    public static readonly SortKey[] StockSorts = { SortKey.Level, SortKey.Race, SortKey.Hp, SortKey.Mp, SortKey.Kind, SortKey.Name };

    /// <summary>
    /// I demoni nell'ordine scelto (0x0026BED8): dal più forte (0x0029226C), per razza (0x001B17EC), da chi ha più HP o MP massimi (0x00292200, 0x0019205C), per tipo e poi razza
    /// (0x001A8158), per nome (0x001A8098). A pari merito il più forte, poi la razza, poi il numero. In una partita nuova si parte dal più forte (0x002CF308).
    /// </summary>
    public Fighter[] Stocked(IEnumerable<Fighter> all)
    {
        int was = Sorts.GetValueOrDefault(StockSlot);
        int RaceOf(Fighter f) => Roster?.KinOf(f.Demon) ?? 0;
        IOrderedEnumerable<Fighter> Strongest(IOrderedEnumerable<Fighter> so) => so.ThenByDescending(f => f.Level).ThenBy(RaceOf).ThenBy(f => f.Demon);
        return Turned((SortKey)(was & 0x7F) switch
        {
            SortKey.Level => Strongest(all.OrderBy(_ => 0)),
            SortKey.Race => Strongest(all.OrderBy(RaceOf)),
            SortKey.Hp => Strongest(all.OrderByDescending(f => f.MaxHp)),
            SortKey.Mp => Strongest(all.OrderByDescending(f => f.MaxMp)),
            SortKey.Kind => Strongest(all.OrderBy(f => Cathedral?.Sheet(f.Demon)?.Kind).ThenBy(RaceOf)),
            SortKey.Name => all.OrderBy(f => Roster?.NameOf(f.Demon), StringComparer.OrdinalIgnoreCase),
            _ => all,
        }, was);
    }

    /// <summary>La pagina History di Status e i suoi criteri (0x001CBAD0).</summary>
    public const int LineageSlot = 22;
    public static readonly SortKey[] LineageSorts = { SortKey.Race, SortKey.Summons, SortKey.Level, SortKey.Name };

    /// <summary>
    /// Chi è finito nelle fusioni di un demone, e quante volte, nell'ordine scelto (0x0032C4BC, anche aprendo la pagina: 0x001EE934): per razza e poi dal più forte (0x00206CBC),
    /// da chi c'è finito meno volte (0x00206C38), dal più forte (0x001D1BB8), per nome (0x001F61A4). Si parte per razza.
    /// </summary>
    public KeyValuePair<int, int>[] Ancestors(Fighter who)
    {
        int was = Sorts.GetValueOrDefault(LineageSlot);
        var all = who.Lineage.OrderBy(p => p.Key);
        return Turned((SortKey)(was & 0x7F) switch
        {
            SortKey.Race => ByRace(all.OrderBy(_ => 0), p => p.Key),
            SortKey.Summons => ByRace(all.OrderBy(p => p.Value), p => p.Key),
            SortKey.Level => ByRace(all.OrderByDescending(p => Cathedral?.Sheet(p.Key)?.Level), p => p.Key),
            SortKey.Name => all.OrderBy(p => Roster?.NameOf(p.Key), StringComparer.OrdinalIgnoreCase),
            _ => all,
        }, was);
    }

    /// <summary>I demoni che la ricerca ha trovato, le ricette speciali, e le coppie di un demone: ognuno ha la sua scelta (0x0018220C, 0x001850A4, 0x00183328).</summary>
    public const int ResultSlot = 17, SpecialSlot = 18, PairSlot = 19;
    public static readonly SortKey[] ResultSorts = { SortKey.Race, SortKey.Level, SortKey.Unregistered, SortKey.Name }, PairSorts = { SortKey.Race, SortKey.Level, SortKey.Price, SortKey.Name };

    /// <summary>
    /// Chi si può fare, nell'ordine scelto (0x00191CF4): per razza e poi dal più forte (0x00207280), per livello (0x001D1C78), prima chi non è nel compendio (0x00219624), per nome
    /// (0x001F643C). A pari merito decide sempre la razza. Al contrario si rovescia tutto.
    /// </summary>
    public T[] Ranked<T>(IEnumerable<T> all, Func<T, int> child, int slot)
    {
        int was = Sorts.GetValueOrDefault(slot);
        var first = (SortKey)(was & 0x7F) switch
        {
            SortKey.Level => all.OrderBy(x => Cathedral?.Sheet(child(x))?.Level),
            SortKey.Unregistered => all.OrderBy(x => Registered.Contains(child(x))),
            SortKey.Name => all.OrderBy(x => Roster?.NameOf(child(x)), StringComparer.OrdinalIgnoreCase),
            _ => all.OrderBy(_ => 0),
        };
        return Turned(ByRace(first, child), was);
    }

    /// <summary>
    /// Le coppie da cui nasce, nell'ordine scelto (0x00196C70): si guarda il primo dei due e, se non basta, il secondo, per razza (0x001F5EAC), livello di nascita (0x001B15A4)
    /// o nome (0x001E1440). Per prezzo, dalla meno cara, e poi per razza (0x001F5FB0).
    /// </summary>
    public Union[] Paired(IEnumerable<Union> all)
    {
        int was = Sorts.GetValueOrDefault(PairSlot);
        Func<Union, int> one = u => u.First.Demon, two = u => u.Second.Demon;
        IOrderedEnumerable<Union> Then(IOrderedEnumerable<Union> so, Func<Union, int> who) => ByRace((SortKey)(was & 0x7F) switch
        {
            SortKey.Level => so.ThenBy(u => Cathedral?.Sheet(who(u))?.Level),
            SortKey.Name => so.ThenBy(u => Roster?.NameOf(who(u)), StringComparer.OrdinalIgnoreCase),
            _ => so,
        }, who);
        return Turned(Then(Then(all.OrderBy(u => (SortKey)(was & 0x7F) == SortKey.Price ? PriceOf(u.First, u.Second) : 0), one), two), was);
    }

    private IOrderedEnumerable<T> ByRace<T>(IOrderedEnumerable<T> so, Func<T, int> who) =>
        so.ThenBy(x => Cathedral?.Sheet(who(x))?.Race).ThenByDescending(x => Cathedral?.Sheet(who(x))?.Level).ThenBy(who);
    private static T[] Turned<T>(IEnumerable<T> sorted, int was) => was < 0x80 ? sorted.ToArray() : sorted.Reverse().ToArray();

    /// <summary>Se può fare da ingrediente: è con noi, o è una scheda del compendio di uno che non c'è.</summary>
    private bool Lends(Fighter f) => Squad.Contains(f) || Ledger.ContainsKey(f.Demon) && !Squad.Any(s => !s.Hero && s.Demon == f.Demon);

    /// <summary>Quanto si paga per gli ingredienti che vengono dal compendio.</summary>
    public int PriceOf(Fighter a, Fighter b) => new[] { a, b }.Where(f => !Squad.Contains(f)).Sum(PriceOf);

    /// <summary>
    /// Come verrebbe il figlio di una fusione a metà battaglia (0x001D1728): le abilità dei genitori passano da sole (<see cref="Cathedral.Hurried"/>),
    /// finché c'è posto. Niente se non si può fare.
    /// </summary>
    public Fighter? Foretell(Fighter a, Fighter b) => a != b && Cathedral is { } rules && rules.Child(a.Demon, b.Demon) is not 0 and var child
        && rules.Judge(child, Progress) is not (Refusal.Barren or Refusal.Unmet) ? Draft(child, Passed(a, b, child)) : null;

    private int[] Passed(Fighter a, Fighter b, int child) => Cathedral!.Hurried(a.Skills.Concat(b.Skills), child, Around(), Cathedral.Slots(Apps.Contains));

    /// <summary>Le abilità di Flynn e dei demoni con lui, tolti i genitori (0x00205404).</summary>
    private IEnumerable<int> Around(params Fighter[] parents) => Squad.Where(f => f.Hero || parents.All(p => p.Demon != f.Demon)).SelectMany(f => f.Skills);

    /// <summary>Da che cosa si sceglie per un figlio: le sue di nascita, poi quelle dei genitori.</summary>
    public int[] Offered(int child, params Fighter[] parents) => Cathedral!.Offered(parents.SelectMany(p => p.Skills), child, Around(parents));

    /// <summary>La fusione a metà battaglia: niente incidenti, e il figlio va nel posto scelto. Chi ci stava torna in riserva.</summary>
    /// <param name="seat">Uno dei tre posti accanto a Flynn, da 0; -1 se il figlio resta in riserva, e i posti dei genitori restano vuoti (misurato in Pocky).</param>
    public Birth? Merge(Fighter a, Fighter b, int seat)
    {
        if (Roster is not { } roster || seat < -1 || seat >= _posts.Length || a.Hero || b.Hero || !Squad.Contains(a) || !Squad.Contains(b) || Foretell(a, b) is not { } draft || Cathedral!.Judge(draft.Demon, Progress) != Refusal.None) return null;
        int child = Cathedral!.Child(a.Demon, b.Demon);
        var birth = Bring(roster, Cathedral, child, Passed(a, b, child), new[] { a, b }, false, later: true);
        _ = Posts; // i genitori lasciano i loro
        if (seat >= 0) _posts[seat] = birth.Child;
        return birth;
    }

    /// <summary>Le abilità del figlio sono quelle scelte e nessun'altra (0x00183A00): almeno una, quante ne stanno; niente se una non si poteva scegliere.</summary>
    private int[]? Inherit(int child, int[] choices, IReadOnlyList<int> chosen) =>
        chosen.Count >= 1 && chosen.Count <= Cathedral.Slots(Apps.Contains) && chosen.Distinct().Count() == chosen.Count && !chosen.Except(Cathedral!.Native(child)).Except(choices).Any() ? chosen.ToArray() : null;

    /// <param name="later">L'esperienza si dà a fine battaglia.</param>
    private Birth Bring(Roster roster, Cathedral rules, int child, int[] skills, IReadOnlyCollection<Fighter> parents, bool stray, bool later = false)
    {
        var born = Draft(child, skills)!;
        born.Descend(parents);
        int gift = rules.Gift(child, Apps.Contains), level = born.Level;
        Squad = Squad.Except(parents).ToArray();
        _met.Add(born); // resta in riserva anche se un posto è vuoto (misurato in Pocky)
        Enroll(born);
        Deeds.Add(Deed.Fusions);
        if (stray) Deeds.Add(Deed.Accidents);
        if (later) { _gifts.Add((gift, level)); return new(born, gift, stray); }
        var was = Before.Of(Squad);
        return new(born, gift, stray) { Was = was, Gains = roster.Growth.Bestow(gift, level, Squad, _dice) };
    }

    private readonly List<(int Worth, int Level)> _gifts = new();

    /// <summary>L'esperienza delle fusioni fatte in battaglia, da dare coi premi (0x001F81EC). Si legge una volta sola.</summary>
    public (int Worth, int Level)[] TakeGifts() { var all = _gifts.ToArray(); _gifts.Clear(); return all; }

    /// <summary>Gli ingredienti di una ricetta speciale (0x0029BA58): chi è con noi, chi si può richiamare dal compendio, chi non si è mai avuto.</summary>
    public Ingredient[] Ingredients(SpecialFusion recipe) => recipe.From.Select(d => Squad.FirstOrDefault(f => !f.Hero && f.Demon == d) is { } here ? new Ingredient(d, here, true)
        : new Ingredient(d, Recorded(d), false)).ToArray();

    /// <summary>Quanto costa richiamare gli ingredienti che non sono con noi.</summary>
    public int PriceOf(SpecialFusion recipe) => Ingredients(recipe).Where(i => i is { Here: false, Who: not null }).Sum(i => PriceOf(i.Who!));

    /// <summary>Che cosa manca per una fusione speciale, nell'ordine in cui lo dice il gioco (0x0018588C).</summary>
    public Hindrance WhyNot(SpecialFusion recipe)
    {
        var parts = Ingredients(recipe);
        if (parts.Any(p => p.Who == null)) return Hindrance.Unknown;
        if (PriceOf(recipe) > Macca) return Hindrance.Macca;
        return Cathedral?.Judge(recipe.Child, Progress, special: true) switch
        {
            Refusal.TooStrong => Hindrance.Level,
            Refusal.Owned => Hindrance.Owned,
            Refusal.None => HasRoom || parts.Any(p => p.Here) ? Hindrance.None : Hindrance.Room,
            _ => Hindrance.Unknown,
        };
    }

    /// <summary>Una fusione speciale: ingredienti precisi, quelli che mancano si pagano, e non va mai storta (l'incidente lo chiama solo 0x001893FC).</summary>
    public Birth? Fuse(SpecialFusion recipe, IReadOnlyList<int> skills)
    {
        if (Roster is not { } roster || Cathedral is not { } rules || WhyNot(recipe) != Hindrance.None) return null;
        var parts = Ingredients(recipe);
        if (Inherit(recipe.Child, rules.Choices(parts.SelectMany(p => p.Who!.Skills), recipe.Child, Around(parts.Select(p => p.Who!).ToArray())), skills) is not { } all) return null;
        Deeds.Add(Deed.OnCompendium, PriceOf(recipe));
        Macca -= PriceOf(recipe);
        return Bring(roster, rules, recipe.Child, all, parts.Select(p => p.Who!).ToArray(), false);
    }

    /// <summary>
    /// Il pavimento scotta Flynn e i tre in campo (0x0027F40C): tanti centesimi dei PV massimi, almeno uno, e non uccide mai. Poi può avvelenare (0x0027F228) chi il
    /// veleno non lo annulla, non lo riflette e non lo assorbe. Chi è caduto o si è smarrito non lo sente.
    /// </summary>
    /// <returns>Quanti PV si sono persi in tutto.</returns>
    public int Scald(int percent, int poisons, GameRandom dice)
    {
        const int venom = 11;
        int lost = Drain(Afield.Where(f => f.Standing), percent);
        if (lost > 0) Deeds.Add(Deed.Burnt, lost);
        foreach (var f in Afield.Where(f => f.Standing && !f.Has((int)Ailment.Poison)))
            if (dice.UpTo(99) < poisons && f.Against(venom).Kind is not (1 or 3 or 4)) f.Ailments |= 1 << (int)Ailment.Poison;
        return lost;
    }

    /// <summary>Tanti centesimi dei PV massimi, almeno uno, ma l'ultimo resta.</summary>
    private static int Drain(IEnumerable<Fighter> whom, int percent)
    {
        int lost = 0;
        foreach (var f in whom)
        {
            int left = Math.Max(1, f.Hp - Math.Max(1, f.MaxHp * percent / 100));
            lost += f.Hp - left;
            f.Hp = left;
        }
        return lost;
    }

    private const int Venom = 5;
    private const float Spell = 1000;
    private float _venom = Spell;

    /// <summary>Quanto manca alla prossima scottatura.</summary>
    public Scorch Scorch { get; private set; } = new();

    /// <summary>
    /// Si torna sulla mappa da un'altra schermata: caricando, a fine battaglia, uscendo da una città, un terminale, un negozio o una stanza i conti di scottature e veleno
    /// ripartono, 100 e 1000 (0x001D2B14). Cambiando zona e chiudendo il menu no. Confrontato con Pocky, uno per uno.
    /// </summary>
    public void Afoot() => (_venom, Scorch) = (Spell, new());

    /// <summary>
    /// Chi è avvelenato lo sente anche camminando (0x0025A378, 0x002565B0): il 5% dei PV massimi ogni 1000 unità, ogni 3000 sulla mappa del mondo (0x001FAED0, 0x002FBD8C).
    /// Il conto va avanti solo finché in campo c'è un avvelenato.
    /// </summary>
    /// <returns>Vero quando fa male.</returns>
    public bool Ache(float distance, bool world)
    {
        var sick = Afield.Where(f => f.Has((int)Ailment.Poison)).ToArray();
        if (sick.Length == 0 || (_venom -= distance) >= 0) return false;
        _venom = world ? 3000 : Spell;
        Drain(sick.Where(f => f.Standing), Venom);
        return true;
    }

    // ---- su disco, e indietro dal fiume

    public SavedGame Record(SavedPlace? place)
    {
        static int[][] Pairs(Dictionary<int, int> of) => of.Select(p => new[] { p.Key, p.Value }).ToArray();
        Remember();
        return new(HeroName, Flags.ToArray(), Squad.Select(f => f.Record()).ToArray(), Macca, Pairs(Bag), AppPoints, Ambush, Beside.ToArray(), Pairs(Fondness), Registered.ToArray(),
            Quests.Record(), Leaning, Debt, Defeats, Seconds, Difficulty, place, Hoarded.Record(), Posts.Select(p => Array.IndexOf(Squad, p)).ToArray(), Beaten.ToArray(), Apps.ToArray(), Ledger.Values.ToArray(), Seen.ToArray(), Sales.Record(), Sorts.SelectMany(s => new[] { s.Key, s.Value }).ToArray(), Terminals.ToArray(), Charted.ToArray(), TerminalName, Spotted.ToArray(), Zoom, Deeds.Kept(), Told.ToArray(), Hoarded.Sprung.ToArray(), Resting.SelectMany(s => new[] { s.Key, s.Value }).ToArray(), false, Cycle, Hoarded.Combed.ToArray(), Hoarded.Named.ToArray(), Patrols: Patrols.Record(), Dens: Dens.SelectMany(d => new[] { d.Key, d.Value }).ToArray(), Surveyed: Surveyed.ToArray(), Den: Den, Warned: Warned, Broken: Broken.ToArray(), Noticed: Noticed.ToArray(), Chat: Idle.Next, Skilled: _skilled.ToArray(), Heard: Heard.ToArray());
    }

    /// <summary>Tutto com'era in un salvataggio. Bandiere, borsa e incarichi restano gli stessi oggetti: chi li guarda vede il cambiamento.</summary>
    public void Resume(SavedGame from)
    {
        static void Fill(Dictionary<int, int> to, int[][] with) { to.Clear(); foreach (var p in with) to[p[0]] = p[1]; }
        (HeroName, Playing, Leaning, Macca, AppPoints) = (from.Hero, true, from.Leaning, from.Macca, from.AppPoints);
        Afoot();
        TerminalName = from.TerminalName;
        Deeds.Restore(from.Deeds); // dopo i soldi, che caricando non sono un guadagno
        (Debt, Defeats, Difficulty, Ambush, Duel) = (from.Debt, from.Defeats, from.Difficulty, from.Ambush, 0);
        (Estoma, EstomaOver) = (false, false); // 0x001A1374: caricando una partita non c'è più
        (Travel, OnArrival, AfterBattle, Sequel, Town) = (null, null, null, null, from.Place?.Town);
        Place = from.Place is { Town: null } ? from.Place : null;
        (_before, _since) = (from.Seconds, _clock());
        Flags.Restore(from.Flags);
        Beside.Clear();
        Beside.AddRange(from.Beside);
        Fallen.Clear();
        Quests.Restore(from.Quests);
        Hoarded.Restore(from.Hoarded);
        Hoarded.Sprung.Clear();
        Hoarded.Sprung.UnionWith(from.Sprung ?? Array.Empty<int>());
        Hoarded.Combed.Clear();
        Hoarded.Combed.UnionWith(from.Combed ?? Array.Empty<int>());
        Warned = from.Warned ?? -1;
        Noticed.Clear();
        Noticed.UnionWith(from.Noticed ?? Array.Empty<int>());
        Idle.Next = Math.Clamp(from.Chat, 0, IdleTalk.Lines - 1);
        _kept = from.Seconds;
        Broken.Clear();
        Broken.UnionWith(from.Broken ?? Array.Empty<int>());
        Hoarded.Named.Clear();
        Hoarded.Named.UnionWith(from.Named ?? Array.Empty<int>());
        Fill(Bag, from.Bag);
        Bag.TryAdd(Gauntlet, 1); // i salvataggi di prima non ce l'hanno
        Fill(Fondness, from.Fondness);
        Registered.Clear();
        Registered.UnionWith(from.Registered);
        Ledger.Clear();
        foreach (var was in from.Ledger ?? from.Squad.Where(f => !f.Hero)) Ledger[was.Demon] = was; // chi salvava prima del compendio ci trova la squadra che ha
        Told.Clear();
        Heard.Clear();
        Heard.UnionWith(from.Heard ?? Array.Empty<int>());
        Told.UnionWith(from.Told ?? Array.Empty<int>());
        Apps.Clear();
        Apps.UnionWith(from.Apps ?? Array.Empty<int>());
        Seen.Clear();
        Seen.UnionWith(from.Seen ?? Array.Empty<int>());
        Sales.Restore(from.Sales, from.Seconds);
        SortMenu.Forget(Sorts);
        foreach (var pair in (from.Sorts ?? Array.Empty<int>()).Chunk(2)) Sorts[pair[0]] = pair[1];
        Cycle = Math.Min(MostCycles, from.Cycle + (from.Cleared ? 1 : 0)); // 0x002CECD8: il giro si conta aprendo una partita finita
        Patrols.Restore(from.Patrols);
        Den = from.Den;
        Dens.Clear();
        foreach (var pair in (from.Dens ?? Array.Empty<int>()).Chunk(2)) Dens[pair[0]] = pair[1];
        Resting.Clear();
        foreach (var pair in (from.Resting ?? Array.Empty<int>()).Chunk(2)) Resting[pair[0]] = pair[1];
        if (from.Ledger == null && Flags.Contains(ScoutShown)) Apps.Add(Scout); // prima si parlava senza comprarla
        Beaten.Clear();
        Beaten.UnionWith(from.Beaten ?? Array.Empty<int>()); // i salvataggi di prima non lo sapevano
        Terminals.Clear();
        Terminals.UnionWith(from.Terminals ?? Array.Empty<int>());
        Charted.Clear();
        Charted.UnionWith(from.Charted ?? Array.Empty<int>());
        Surveyed.Clear();
        Surveyed.UnionWith(from.Surveyed ?? Enumerable.Range(1, 99)); // prima non si teneva: chi riprende non ricomincia a esaminare
        Zoom = from.Zoom;
        Spotted.Clear();
        Spotted.UnionWith(from.Spotted ?? Array.Empty<int>());
        Squad = Roster is { } roster ? from.Squad.Select(roster.Again).ToArray() : Array.Empty<Fighter>();
        _skilled.Clear();
        _skilled.UnionWith(from.Skilled ?? Ledger.Values.SelectMany(f => f.Skills)); // chi salvava prima: ciò che dice il compendio
        Widen();
        Array.Clear(_posts);
        _met.Clear();
        if (from.Posts is not { } posts || Squad.Length == 0) return;
        for (int i = 0; i < _posts.Length && i < posts.Length; i++) _posts[i] = posts[i] >= 0 && posts[i] < Squad.Length ? Squad[posts[i]] : null;
        _met.UnionWith(Squad);
        Bury(); // chi salvava prima li teneva in campo
    }

    /// <summary>
    /// La squadra e la borsa adesso, da rimettere poi: chi si allena in una sfida, o nella prima battaglia, non ci rimette e non ci guadagna niente
    /// (0x001B6604: 0x97E8 byte di squadra e 0x104A di borsa, vinta o persa).
    /// </summary>
    public Action Rehearse()
    {
        var was = Record(null);
        return () =>
        {
            _macca = was.Macca;
            Bag.Clear();
            foreach (var p in was.Bag) Bag[p[0]] = p[1];
            if (Roster is not { } roster || was.Squad.Length == 0) return;
            Squad = was.Squad.Select(roster.Again).ToArray();
            for (int i = 0; i < _posts.Length && was.Posts != null && i < was.Posts.Length; i++) _posts[i] = was.Posts[i] >= 0 && was.Posts[i] < Squad.Length ? Squad[was.Posts[i]] : null;
            _met.UnionWith(Squad);
        };
    }

    /// <summary>In una battaglia d'allenamento si combatte con una squadra prestata (0x0033B02C). Prima si chiama <see cref="Rehearse"/>, se no la propria è persa.</summary>
    public void Borrow(DrillSheet sheet)
    {
        if (Roster is not { } roster) return;
        var hero = roster.Hero(HeroName, sheet);
        var stock = sheet.Stock.Select(roster.Follower).ToArray();
        Squad = stock.Prepend(hero).ToArray();
        for (int i = 0; i < _posts.Length; i++) _posts[i] = i < sheet.Afield.Length ? stock.FirstOrDefault(d => d.Demon == sheet.Afield[i] && !_posts.Take(i).Contains(d)) : null;
        _met.UnionWith(Squad);
        _macca = sheet.Macca;
        Bag.Clear();
        foreach (var (item, many) in sheet.Bag) Bag[item] = many;
    }

    /// <summary>
    /// Persa e pagato Caronte: tutto torna all'ultima fotografia, bandiere comprese (0x00285F14). Restano il tempo giocato, il debito e ciò che si è
    /// imparato morendo: le bandiere 1057, 1366 e 1367 le alza lo script, che da noi viene dopo.
    /// </summary>
    public void Rewind(SavedGame to)
    {
        bool playing = Playing; // una prova resta una prova: non deve finire nel salvataggio di chi gioca
        Resume(to with { Debt = Debt, Defeats = Defeats, Difficulty = Difficulty, Seconds = Seconds });
        (Place, Playing) = (null, playing);
    }
}
