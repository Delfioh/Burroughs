using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Formats;
using Godot;
using Burroughs.Events;
using Touch;

namespace Burroughs.Viewer;

/// <summary>
/// Gioca da solo, dal titolo in avanti, per provare che la partita regga tutta di fila. Legge un copione, una riga per volta; i dialoghi, le domande e
/// le battaglie se li sbriga da sé, coi tasti e le regole di chiunque. Senza --pilota non fa niente.
///   -- --pilota=copione.txt      le righe, in ordine:
///        città NOME              sceglie quel posto della città (l'inizio del nome), o quella persona
///        posto NOME              lo stesso, anche se sta in un'altra schermata
///        vai ZONA                ci va a piedi, passando dalle porte
///        punto X;Z               va lì
///        evento                  va al punto più vicino in cui la storia ha qualcosa da dire
///        storia N                un evento dopo l'altro, finché non si alza la bandiera N
///        uscita, barriera, avanti, indietro    il portone di Naraku, la barriera di un Dominio, i suoi due varchi
///        demoni N, livello N     cerca nemici finché ha N compagni, o finché Flynn è di quel livello
///        chiama D D D / A A       cambia la squadra con quei demoni, e le abilità di Flynn: anche questo solo per la storia
///        alza N                  porta tutti a quel livello senza combattere: serve a provare la storia, non i livelli
///        incarico N PP           prende quell'incarico senza passare dalla lavagna, e considera la sua procedura PP parte della storia: serve a provarla
///        vinte N                 cerca nemici finché ha vinto N battaglie
///        riposa                  va a dormire in caserma e torna; lo fa anche da sé, cercando nemici, quando la squadra è a pezzi
///        fruga N                 cerca in N posti di reliquie, su questa mappa
///        issa N                  alza quella bandiera: solo per provare che cosa viene dopo
///        facile                  passa a Fellow, se i carcerieri l'hanno permesso
///        parte N                 esce sulla mappa del mondo in quella parte
///        porta N                 entra dalla porta di quel tipo più vicina (7 un banco, 9 un locale, 13 una stanza, 4 un ascensore...)
///        oggetto ID N            cerca nemici e raccoglie ciò che luccica finché ne ha N
///        taverna N               va da K e sceglie la voce N: 0 la lavagna, 2 le consegne
///        incarichi TASTI         da K, dopo una riga `taverna`: Y, e i tasti nella schermata che si apre
///        compra COSA N           al banco di un negozio (prima: città B's): N di quella cosa; qualunque altra riga fa uscire
///        viaggia N               va a un terminale, da lì a quello numero N (0 Mikado, 1 Sky...), e scende
///        proposta N              d'ora in poi Flynn fa sempre quella proposta ai demoni, se ha l'App: 0 Scout, 1 Negotiate, 2 Chitchat, 3 Plead, 4 Fundraise, 5 Trade; -1 smette
///        app N                   compra quell'App, se si può
///        bandiera N              si ferma se la bandiera non è alzata
///        risposte 1,0            che cosa rispondere alle prossime domande; se no, la prima
///        riprendi                dal titolo sceglie Load Game invece di New Game
///        soldi N                 per provare la storia: tanti Macca in più
///        scatti N [lotta]        una foto ogni N passi, d'ora in poi; con "lotta" solo mentre si combatte
///        aspetta N              non fa niente per N passi
///        foto NOME, salva, fine
///   -- --foto-in=cartella        dove mettere le foto; il resto non si disegna (serve --fixed-fps), a meno di --dal-vivo
///   -- --filmati                 guarda ogni filmato per otto secondi, lo misura e lo fotografa
///   -- --ripresa                 con calma: si leggono i testi, si vedono i filmati e le scelte nei menu (per --write-movie)
///   -- --persona                 lo stesso, ma coi modi di una persona invece che coi tempi fissi; i capricci li decide --seme
/// </summary>
public partial class Pilot : Node
{
    private readonly Queue<string> _script = new();
    /// <summary>Lo script di un incarico che conta come quelli della storia (l'incarico N ha lo script 500 + N).</summary>
    public string Errand { get; private set; }
    /// <summary>A che piano si va: la risposta alla prossima domanda.</summary>
    public int? Floor { get; set; }
    private readonly Queue<int> _answers = new();
    /// <summary>"preferisci TESTO": da qui in poi, dove c'è una risposta che comincia così, è quella. Per i bivi della storia.</summary>
    private readonly List<string> _likes = new();
    private readonly HashSet<int> _seen = new();
    private int _tick, _stuck, _asked, _since;
    private object _shown;
    private bool _heard;
    private StageChoice _choice;
    private int _idle, _browse, _wait = 75;
    private bool _fights;
    private int _reloads, _shots, _beaten, _falls;
    private bool _weary;
    /// <summary>Gli eventi già sentiti da quando si è alzata l'ultima bandiera: tornarci non serve.</summary>
    public HashSet<string> Heard { get; } = new();
    /// <summary>L'ultima domanda aveva altre risposte da provare, prima di "lascia stare": tre chiavi per una porta.</summary>
    public bool Unsure { get; set; }
    /// <summary>Le zone in cui si è stati, dall'ultima sconfitta.</summary>
    public HashSet<(int Map, int Part)> Trodden { get; } = new();
    /// <summary>I posti della città già visitati in tutta la partita.</summary>
    public HashSet<string> Been { get; } = new();
    /// <summary>I punti che rimandano indietro, per ora.</summary>
    public HashSet<uint> Shut { get; } = new();
    /// <summary>I livelli sono alzati a mano per provare la storia: allora ci si riposa anche dopo ogni battaglia.</summary>
    public bool Lifted { get; private set; }
    private readonly Dictionary<string, int> _again = new();
    private string _last = "";

    public static Pilot Now { get; private set; }

    /// <summary>La storia è finita: non c'è altro da fare.</summary>
    public void Finish() { Tell(); GD.Print("[pilota] FINE: la storia è finita"); SetProcess(false); Viewer.Close(GetTree()); }
    /// <summary>C'è chi guarda: niente fretta.</summary>
    public static bool Filmed { get; } = OS.GetCmdlineUserArgs().Any(a => a is "--ripresa" or "--persona");
    /// <summary>-- --fugge=N: le prime N volte che può, invece di combattere tenta la fuga.</summary>
    public static int Flees { get; set; } = int.TryParse(Viewer.Argument("fugge"), out int many) ? many : 0;
    /// <summary>Gioca come una persona: tempi irregolari, curiosità, mosse non sempre perfette. Senza, --ripresa tiene i tempi fissi che servono ai confronti con Pocky.</summary>
    public static bool Human { get; } = OS.GetCmdlineUserArgs().Contains("--persona");
    /// <summary>La riga che si sta eseguendo, e la sua parola.</summary>
    public string Order => _script.Count > 0 ? _script.Peek() : "fine";
    public string Verb => Resting ? "riposo" : Asked;
    private string Asked => Order.Split(' ')[0] is "storia" or "compi" ? "evento" : Order.Split(' ')[0];
    public string Rest => Tells ? "" : Order.Contains(' ') ? Order[(Order.IndexOf(' ') + 1)..] : "";
    /// <summary>Di evento in evento, finché non si alza una bandiera.</summary>
    public bool Tells => Order.StartsWith("storia ") || Chore > 0;
    /// <summary>"compi N": un incarico secondario, preso senza passare dalla lavagna e portato fino a quando è a posto. Contano solo le sue scene e le sue guardie.</summary>
    public int Chore => Order.StartsWith("compi ") ? int.Parse(Order[6..]) : 0;
    private bool Told => Chore > 0 ? Story.Quests.Is(Chore, 2) || Story.Quests.Is(Chore, 4) : Tells && Story.Flags.Contains(int.Parse(Order[7..]));
    /// <summary>"oggetto 12 3": se ne hanno già tre.</summary>
    public bool Owns => Rest.Split(' ') is [var item, var many] && Story.Bag.GetValueOrDefault(int.Parse(item)) >= int.Parse(many);
    public int Item => int.Parse(Rest.Split(' ')[0]);
    public int Number => int.Parse(Rest);

    public override void _Ready()
    {
        if (Viewer.Argument("pilota") is not { } file) { SetProcess(false); return; }
        foreach (string line in File.ReadLines(file).Select(l => l.Split('#')[0].Trim()).Where(l => l != "")) _script.Enqueue(line);
        Now = this;
        GD.Print($"[pilota] {Options.Told}"); // i confronti valgono solo coi miglioramenti nostri spenti
        // Con le foto si disegna solo quando se ne scatta una; ma se Godot sta girando un video (--write-movie) serve ogni fotogramma.
        if (!Viewer.Blind && Viewer.Argument("foto-in") != null && Viewer.Argument("dal-vivo") == null && Engine.GetWriteMoviePath() == "") RenderingServer.RenderLoopEnabled = false;
    }

    /// <summary>La riga è fatta.</summary>
    /// <summary>Battaglie vinte in tutto, e quante erano quando è cominciata la riga di adesso.</summary>
    public static int Won { get; set; }
    /// <summary>In quanti posti di reliquie si è cercato.</summary>
    public static int Combed { get; set; }
    /// <summary>La proposta che Flynn fa sempre, -1 se combatte e basta.</summary>
    public static int Offer { get; private set; } = -1;
    private int _wonBefore;
    public bool WonEnough => Won - _wonBefore >= Number;

    public void Done()
    {
        if (!Tells || Told) _again.Clear(); // in cerca della storia una porta che ripete la sua domanda aspetta l'altra risposta
        _stuck = 0;
        if (Tells && !Told) return;
        GD.Print($"[pilota] fatto: {Order}  ({Story.Seconds} s)");
        if (Order == _detour) (_homing, _detour) = (false, null);
        if (Order != _detour && Order.Split(' ')[0] is "storia" or "luogo" or "viaggia" or "incarico" or "evento" or "parte" or "riposa" or "salva") _past.Add(Order);
        _script.TryDequeue(out _);
        _wonBefore = Won;
        _reloads = 0; // ci si arrende dopo trenta ricariche sulla stessa riga, non in tutta la partita
        _stuck = 0;
    }

    private bool Mikado => GetTree().CurrentScene is City;

    /// <summary>Al verde davanti a chi vuole essere pagato. I nemici denaro non ne lasciano: si frugano i posti di reliquie, si torna a Mikado a venderle, e poi si riprova.</summary>
    private static readonly string[] _errands = { "fruga 5", "viaggia 0", "riposa" };
    /// <summary>Ciò che un fabbro non può toccare: in Tokyo si paga per passare.</summary>
    private static int Kept => Story.Terminals.Count > 1 ? 1000 : 0;
    internal bool Earn(int price)
    {
        if (!Tells || Story.Macca >= price) return false;
        GD.Print($"[pilota] ha {Story.Macca} macca e ne vogliono {price}: prima si guadagna");
        var rest = _script.ToArray();
        _script.Clear();
        foreach (string line in _errands.Concat(rest)) _script.Enqueue(line);
        Combed = 0;
        _again.Clear();
        Heard.Clear();
        Shut.Clear();
        return true;
    }

    /// <summary>Un viaggio che nessuno ha chiesto: se non si può fare si torna a cercare, invece di fermarsi.</summary>
    private string _detour;

    /// <summary>Questa riga non si può portare in fondo: si passa alla prossima.</summary>
    /// <summary>La riga di adesso è fatta a metà: il resto lo fa quest'altra.</summary>
    internal void Follow(string order)
    {
        var rest = _script.Skip(1).Prepend(order).ToArray();
        GD.Print($"[pilota] {Order}: adesso {order}");
        _script.Clear();
        foreach (string line in rest) _script.Enqueue(line);
        (_stuck, _long) = (0, 0);
    }

    internal void Skip(bool done) { GD.Print($"[pilota] {(done ? "fatto" : "SALTATO")}: {Order}"); _script.Dequeue(); }

    /// <summary>--salta=1: un "evento", "luogo", "porta" o "parte" che non riesce, o che dura più di otto minuti di gioco, non ferma il copione.</summary>
    private static readonly bool Lenient = Viewer.Argument("salta") != null;
    private int _long;
    private string _longest, _hopped;
    private Queue<int> _hops = new();
    public void Fail(string why)
    {
        // Un elenco di posti da provare: quello che non riesce si segna e si passa al prossimo.
        if (Lenient && Order.Split(' ')[0] is "evento" or "luogo" or "porta" or "parte" or "viaggia")
        {
            // A un luogo si prova a piedi, poi da ogni terminale acceso.
            if (Order.StartsWith("luogo ") && _hopped != Order) (_hopped, _hops) = (Order, new(Story.Terminals.Order()));
            if (Order.StartsWith("luogo ") && _hops.TryDequeue(out int hop))
            {
                var rest = _script.ToArray();
                _script.Clear();
                foreach (string line in rest.Prepend($"viaggia {hop}")) _script.Enqueue(line);
                (_stuck, _long) = (0, 0);
                return;
            }
            GD.Print($"[pilota] SALTATO {Order}: {why}");
            _long = 0;
            Done();
            return;
        }
        // Tornare proprio dove si era prima di dormire non è un ordine del copione: se da lì non c'è strada ci pensa la riga dopo.
        if (_there != null && Order == _there) { _there = null; GD.Print($"[pilota] {Order}: {why}; si va avanti lo stesso"); Done(); return; }
        if (_detour != null && Order == _detour)
        {
            GD.Print($"[pilota] niente {_detour}: {why}");
            _detour = null;
            _script.Dequeue();
            if (_homing)
            {
                _homing = false;
                while (_script.TryPeek(out string bed) && (bed == "riposa" || bed == _back || bed == _there)) _script.Dequeue();
                if (Inn == 0) return;
                // Negli altri mondi un terminale non porta a casa: si paga la cura al banco che c'è lì.
                var rest = _script.ToArray();
                _script.Clear();
                foreach (string line in new[] { $"luogo {Inn}", "porta 9", _there }.Where(l => l != null).Concat(rest)) _script.Enqueue(line);
                GD.Print($"[pilota] da qui a casa non si torna: ci si cura al banco della mappa {Inn}");
                return;
            }
        }
        if (_errands.Contains(Order) && _script.Skip(1).Any(l => l.StartsWith("storia "))) { GD.Print($"[pilota] niente {Order}: {why}"); _script.Dequeue(); return; } // si fa quel che si può
        if (Resting && Tells)
        {
            // Nel mondo in rovina un letto non c'è: si va avanti stanchi.
            GD.Print($"[pilota] niente riposo: {why}");
            Resting = false;
            return;
        }
        // La storia sta fra Mikado e Tokyo: finito di cercare da una parte si prova dall'altra, e poi dai terminali già accesi: a Ginza ci si torna solo così.
        // Una volta per bandiera.
        int[] stops = (Mikado ? new[] { 4, 0 } : new[] { 0, 4 }).Concat(Story.Terminals.Order()).Distinct().ToArray();
        if (Tells && Array.FindIndex(stops, t => Heard.Add($"viaggio {t}")) is >= 0 and var next && stops[next] is var stop)
        {
            GD.Print($"[pilota] qui {why}: si prova col terminale {stop}");
            var rest = _script.ToArray();
            _script.Clear();
            foreach (string line in rest.Prepend(_detour = $"viaggia {stop}")) _script.Enqueue(line);
            Shut.Clear();
            return;
        }
        if (Tells && Holds(Story.Quests.Active)) // cercato dappertutto: allora è proprio l'incarico che tiene ferma la storia
        {
            GD.Print($"[pilota] lascia l'incarico {_held}: {why}");
            Story.Quests.Abandon();
            Drops();
            Heard.Clear();
            Shut.Clear();
            return;
        }
        if (Tells && _afresh != Story.Flags.Count)
        {
            // Prima di arrendersi si dimentica tutto ciò che si credeva già sentito o chiuso, e si riguarda una volta sola.
            _afresh = Story.Flags.Count;
            Heard.Clear();
            Trodden.Clear();
            Shut.Clear();
            _again.Clear();
            foreach (int tried in stops) Heard.Add($"viaggio {tried}");
            GD.Print($"[pilota] qui {why}: si riguarda tutto da capo");
            return;
        }
        GD.Print($"[pilota] FERMO su \"{Order}\": {why}");
        Tell();
        Snap("fermo");
        SetProcess(false);
        Viewer.Close(GetTree(), 1);
    }

    /// <summary>
    /// Ogni quanti passi si preme un tasto. Se c'è chi guarda, coi tempi di una persona: mai due uguali, e ogni tanto ci si pensa su. Col seme tornano gli stessi.
    /// </summary>
    public bool Beat(int every = 6)
    {
        if (!Human) return _tick % every == 0;
        if (_tick == _beat) return true;
        if (_tick < _due) return false;
        (_beat, _due) = (_tick, _tick + (int)(Math.Max(every, 10) * (0.8 + 0.9 * Whim.NextDouble())) + (Whim.Next(12) == 0 ? 15 + Whim.Next(25) : 0));
        return true;
    }

    private int? _movie;
    private int _movieSince;

    /// <summary>Ogni filmato deve occupare lo schermo: se no è un errore. Con --filmati lo si guarda otto secondi e se ne salva una foto; vero quando si può andare avanti.</summary>
    private bool Seen(int movie, Vector2? size)
    {
        if (_movie != movie)
        {
            if (size is not { } wide) return true; // non è ancora partito, oppure non c'è
            (_movie, _movieSince) = (movie, _tick);
            if (wide.X < 1 || wide.Y < 1) GD.PrintErr($"[pilota] guasto: il filmato {movie} non si vede, riquadro {wide}");
            else GD.Print($"[pilota] filmato {movie}, riquadro {wide}");
        }
        if (!Where.Said.Contains("--filmati") || Viewer.Blind) return true;
        int watched = _tick - _movieSince;
        if (watched == 210) Snap($"filmato{movie}");
        return watched > 240;
    }

    /// <summary>È comparso qualcosa di nuovo: prima lo si guarda.</summary>
    public void Look(object at, int steps)
    {
        if (!Human || Equals(at, _seenLast)) return;
        _seenLast = at;
        _due = Math.Max(_due, _tick + (int)(steps * (0.8 + 0.5 * Whim.NextDouble())));
    }

    /// <summary>I capricci di chi gioca: quanto aspetta, dove guarda, se torna indietro.</summary>
    public static Random Whim { get; } = new(int.TryParse(Viewer.Argument("seme"), out int seed) ? seed : 1);
    public int Clock => _tick;
    private int _beat = -1, _due;
    private object _seenLast;

    /// <summary>Si va a dormire quando la squadra è a pezzi, e si torna a cercare nemici quando è fresca.</summary>
    public bool Resting { get; set; }

    /// <summary>Un demone più indietro di così, rispetto a Flynn, non lo aiuta più.</summary>
    internal const int Behind = 8;
    /// <summary>O è al passo, o è nato abbastanza in alto da arrivarci: dieci livelli sopra la nascita un demone quasi non cresce più.</summary>
    private static bool Able(Burroughs.Battle.Fighter f) => !f.Hero && !f.Astray && (f.Level >= Party.Hero.Level - Behind || f.Sheet?.Level >= Party.Hero.Level - 2 * Behind);
    /// <summary>Vale la pena parlargli: è al passo di Flynn, o almeno è nato più in alto di chi si porterebbe fuori.</summary>
    internal static bool Worthy(int level) => Now?.Verb == "demoni" || level >= Party.Hero.Level - Behind
        || level >= Party.Hero.Level - 2 * Behind && Party.Squad.Any(f => !f.Hero && !Able(f) && f.Sheet?.Level < level);
    /// <summary>Si tratta per reclutare: se lo chiede il copione, se si è quasi soli, e lungo la storia finché tre demoni non reggono il passo di Flynn.</summary>
    internal bool Scouts => Party.Followers < Battle.Followers && (Party.Followers < 2 && Verb == "livello" || Verb == "demoni" && Number > Party.Followers || !Lifted && Verb is ("livello" or "storia") && Party.Squad.Count(Able) < 3);
    /// <summary>Con la squadra piena di demoni rimasti indietro si saluta il più debole, come da Delete, per far posto a uno buono.</summary>
    internal void Prune()
    {
        if (Lifted || Filmed || Verb is not ("livello" or "storia") || Party.Followers < Battle.Followers || Party.Followers < 3 || Party.Squad.Count(Able) >= 3) return;
        if (Party.Squad.Where(f => !f.Hero && !f.Astray && !Able(f)).MinBy(f => (f.Standing ? 1000 : 0) + f.Level) is { } last && Story.Now.Dismiss(last)) GD.Print($"[pilota] saluta {last.Name}, livello {last.Level}: c'è posto per uno più forte");
    }
    /// <summary>Qualcosa è successo: non si è fermi.</summary>
    public void Moves() => _stuck = 0;

    private void Tell()
    {
        if (GetTree().CurrentScene is Field f) GD.Print($"[pilota] {f.Around}");
        GD.Print($"[pilota] squadra {string.Join(", ", Party.Squad.Select(f => $"{f.Name} {f.Level} {f.Hp}/{f.MaxHp} {f.Mp}/{f.MaxMp}"))}; soldi {Story.Macca}; debito {Story.Debt}; borsa {string.Join(' ', Story.Bag.Select(b => $"{b.Key}x{b.Value}"))}; incarichi {string.Join(' ', Story.Quests.Record().Marks.Select(m => $"{m[0]}:{m[1]}"))}; bandiere {string.Join(' ', Story.Flags.OrderBy(f => f))}");
    }

    /// <summary>La difficoltà è un interruttore: chi la vuole facile lo tocca una volta sola.</summary>
    private static void Ease() { if (Story.Difficulty == 0) Story.Ease(); }

    private int _held;
    /// <summary>Quello del copione l'ha lasciato lui, per andare avanti: non lo si riprende.</summary>
    internal void Drops() => _held = 0;
    /// <summary>L'incarico in corso è uno che il copione ha chiesto (o quello del salvataggio), non uno preso per strada.</summary>
    internal bool Holds(int quest) => quest > 0 && quest == _held;
    /// <summary>Uscendo da certi posti un guardiano fa lasciare l'incarico in corso: una persona lo riprenderebbe dal menu.</summary>
    internal void Resume()
    {
        if (_held == 0 || Story.Quests.Is(_held, 1) || Story.Quests.Is(_held, 2) || !Story.Quests.Is(_held, 0)) return;
        Story.Quests.Give(_held, begins: true);
        GD.Print($"[pilota] ripreso l'incarico {_held}");
    }

    /// <summary>
    /// Passando da un fabbro si vendono le reliquie e ci si veste meglio, coi soldi che si hanno: senza passare dal banco, che si prova con "compra". Una volta per bandiera.
    /// Un pezzo vale per quanto colpisce, i PV e le caratteristiche che aggiunge, e ciò che para.
    /// </summary>
    internal void Outfit(int number, string folder)
    {
        if (Lifted || Filmed || Party.Hero is not { } hero || !Heard.Add($"vestiti {number} {Story.Flags.Count}")) return;
        var things = TbcrFile.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(folder, "battaglia", "tabelle", "ItemTable.tbb")));
        var (worth, sacks) = (Worth.ReadAll(things), Worth.Sacks(things));
        int before = Story.Macca;
        // I sacchi si aprono al banco: dentro c'è una reliquia a sorte, e si vende subito.
        foreach (var (item, many) in Story.Bag.Where(b => b.Value > 0 && sacks.ContainsKey(b.Key)).ToArray())
        {
            for (int i = 0; i < many; i++) if (sacks[item].Draw(top => Whim.Next(top + 1), _ => true) is var relic && worth.TryGetValue(relic, out var found)) Story.Macca += found.Sell;
            Story.Give(item, -many);
        }
        foreach (var (item, many) in Story.Bag.Where(b => b.Value > 0 && worth.TryGetValue(b.Key, out var w) && w.Family == Worth.Relics).ToArray())
        {
            Story.Macca += worth[item].Sell * many;
            Story.Give(item, -many);
        }
        if (Story.Macca != before) GD.Print($"[pilota] vendute le reliquie: soldi {before} -> {Story.Macca}");
        var shops = Shop.ReadAll(TbcrFile.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(folder, "negozi", "ShopTable.tbb")))).ToArray();
        bool Sold(Ware w) => w.Offered(Story.Flags.Contains, q => Story.Quests.Is(q, 3));
        // Camminando il veleno porta tutti a un PV: qualche antidoto in borsa ce l'ha chiunque.
        if (Thing.ReadAll(things).Values.FirstOrDefault(t => t.Name == "Dis-Poison") is { } cure && worth.TryGetValue(cure.Id, out var fee) && shops.Any(s => s.Goods && s.Wares.Any(w => w.Item == cure.Id && Sold(w))))
        {
            int many = Math.Min(Antidotes - Story.Bag.GetValueOrDefault(cure.Id), fee.Buy == 0 ? 0 : Math.Max(0, Story.Macca - Kept) / 4 / fee.Buy);
            if (many > 0) { Story.Macca -= fee.Buy * many; Story.Give(cure.Id, many); GD.Print($"[pilota] compra {many} {cure.Name}, restano {Story.Macca}"); }
        }
        var shop = shops.FirstOrDefault(s => s.Number == number && !s.Goods);
        if (shop == null) return;
        static double Merit(Gear g) => g == null ? 0 : g.Strike.Power * (g.Strike.MinHits + g.Strike.MaxHits) / 2.0 + g.Hp + g.Stats.Sum() * 3 + g.Resistances.Sum(r => r.Kind is 1 or 3 or 4 ? 40 : -r.Percent / 4.0);
        foreach (var kind in new[] { GearKind.Sword, GearKind.Body, GearKind.Head, GearKind.Legs })
        {
            double now = Merit(hero.Worn.FirstOrDefault(g => g.Kind == kind));
            var best = shop.Wares.Where(w => Sold(w) && worth.TryGetValue(w.Item, out var price) && price.Buy <= Story.Macca - Kept || Story.Bag.GetValueOrDefault(w.Item) > 0)
                .Select(w => Party.Roster.GearOf(w.Item)).Where(g => g != null && g.Kind == kind && g.Suits(Story.Now.Leaning)).MaxBy(Merit);
            if (best == null || Merit(best) < now + 15) continue; // per un niente non si spende
            if (Story.Bag.GetValueOrDefault(best.Id) == 0) { Story.Macca -= worth[best.Id].Buy; Story.Give(best.Id, 1); }
            if (Party.Wear(best.Id)) GD.Print($"[pilota] indossa {best.Name} ({kind}, valore {now:0} -> {Merit(best):0}), restano {Story.Macca}");
        }
    }

    private const int Antidotes = 8;
    private bool _rewinds, _wantsHelp;
    private int _beatings, _aids;
    /// <summary>A che livello si è salvato l'ultima volta: allenandosi si salva a ogni livello, se no la prima sconfitta se lo porta via.</summary>
    internal int Banked { get; set; }
    private readonly List<string> _past = new();
    /// <summary>Ricaricando si torna indietro, e magari prima di ciò che il copione dava per fatto: le righe si rifanno dalla prima bandiera che manca.</summary>
    private void Rewind()
    {
        int from = _past.FindIndex(l => l.StartsWith("storia ") && int.TryParse(l.Split(' ')[1], out int flag) && !Story.Flags.Contains(flag));
        if (from < 0) return;
        // Si riparte da dopo l'ultima volta che si è salvato: anche la strada per tornare lì va rifatta.
        from = _past.FindLastIndex(from, l => l == "salva") + 1;
        var again = _past.Skip(from).ToArray();
        _past.RemoveRange(from, _past.Count - from);
        // L'allenamento deciso perdendo si fa arrivati lì, prima della scena: dentro un Dominio non si salva, e andrebbe perso.
        var rest = _script.ToList();
        int drill = rest.IndexOf("conserva") + 1, scene = Array.FindIndex(again, l => l.StartsWith("storia "));
        if (rest.FindIndex(l => l.StartsWith("livello ")) is var level && (level < 0 || level > drill)) drill = 0;
        _script.Clear();
        foreach (string line in again.Take(scene).Concat(rest.Take(drill)).Concat(again.Skip(scene)).Concat(rest.Skip(drill))) _script.Enqueue(line);
        GD.Print($"[pilota] il salvataggio è di prima: si rifà da \"{again[0]}\"");
    }

    private int _afresh = -1;
    private bool _homing;
    /// <summary>La mappa con un banco dei cacciatori dove si arriva dal mondo in cui si è, 0 se nessuna: la sa il campo.</summary>
    internal int Inn { get; set; }
    private string _back, _there;
    /// <summary>Si sta tornando a letto coi demoni a terra: per strada si scappa.</summary>
    internal bool Homeward => _homing && Order == _detour || Maze && !Lifted && !Filmed && Tells;
    /// <summary>Dentro un Dominio, dove non si salva: le forze si tengono per chi sta in fondo.</summary>
    internal bool Maze { get; set; }

    /// <summary>A Tokyo un letto non c'è: con più di metà dei demoni a terra si torna a Mikado da un terminale, si dorme e si riparte dall'ultimo acceso. Una volta per bandiera e per zona.</summary>
    internal void Retreat(string where)
    {
        if (Lifted || Filmed || _homing && Order == _detour || !Tells && Verb != "livello" || Story.Terminals.Count < 2 || Party.Followers == 0 || Party.Squad.Count(f => !f.Hero && !f.Astray && f.Standing) * 2 >= Party.Followers || !Heard.Add($"ritiro {where} {Story.Flags.Count} {(Tells ? 0 : Party.Standing.Level)}")) return;
        var rest = _script.ToArray();
        _script.Clear();
        (_homing, _detour, _back) = (true, "viaggia 0", _past.LastOrDefault(o => o.StartsWith("viaggia ") && o != "viaggia 0") ?? $"viaggia {Story.Terminals.Last()}");
        foreach (string line in new[] { _detour, "riposa", _back, _there = $"luogo {where.Split('/')[0]}" }.Concat(rest)) _script.Enqueue(line);
        GD.Print($"[pilota] più di metà dei demoni a terra: si torna a dormire a Mikado, poi {_back}");
    }

    /// <summary>Dopo una sconfitta si dorme; ogni due sulla stessa riga si cresce di un livello prima di riprovare.</summary>
    private void Fell()
    {
        _weary = true;
        // Caronte riporta a prima dello scontro, bandiere comprese: quel che si era sentito va risentito.
        Heard.Clear();
        Trodden.Clear();
        Shut.Clear();
        _again.Clear(); // e una domanda che si rifà è di nuovo la prima volta
        if (Lifted)
        {
            Story.Now.Rise(Party.Standing.Level + 5);
            Party.Rest();
            GD.Print($"[pilota] troppo deboli: tutti a livello {Party.Standing.Level}");
            return;
        }
        // Un pilota non sa cambiare strategia contro chi resiste ai suoi colpi: ogni dieci sconfitte lo si aiuta, e lo si dice.
        if (Tells || Order.StartsWith("livello")) _beatings++;
        if (_beatings >= 10 && Viewer.Argument("senza-aiuti") == null) (_wantsHelp, _beatings) = (true, 0);
        if (++_falls % 2 != 0 || Order.StartsWith("livello")) return;
        var rest = _script.ToArray();
        _script.Clear();
        // Come una persona: prima si fonde ciò che si ha, si riempie la squadra e si riprova a fondere, poi ci si allena.
        // In cima non c'è chi reclutare né dove salire: si riprova e basta.
        bool top = Party.Standing.Level >= Burroughs.Battle.Growth.Top;
        foreach (string line in (top ? new[] { "conserva" } : new[] { "fondi 3", $"demoni {Math.Min(Story.Now.StockSize, 5)}", "fondi 3", $"livello {Party.Standing.Level + 1}", "conserva" }).Concat(rest)) _script.Enqueue(line);
        GD.Print($"[pilota] troppo deboli: prima {Order}");
    }

    /// <summary>Sta usando il menu, coi tasti del copione o per farne il giro.</summary>
    internal bool Browses => Verb is "menu" or "giromenu";
    internal int Pace => Verb == "giromenu" ? 3 : Films ? 4 : 12;

    private static int _keyed; // di tutti: Load rifà la scena a metà dei tasti

    /// <summary>Tiene la levetta da una parte per dieci passi.</summary>
    private async void Lean(char way)
    {
        void Put(bool down) => Input.ParseInputEvent(new InputEventKey { Keycode = (Key)way, Pressed = down });
        Put(true);
        for (int i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Put(false);
    }

    /// <summary>"menu agab", sul campo e in città: un tasto alla volta, a sceglie, b torna, u d l r si muovono, q e e sono L e R, y confronta o lascia, x ordina, f fa la foto, t tiene giù la freccia in basso e poi la lascia, il punto scrive dov'è il cursore.</summary>
    /// <returns>Se i tasti sono finiti; allora il menu è chiuso.</returns>
    /// <summary>Se il menu si è chiuso prima della fine dei tasti.</summary>
    internal bool Left() { bool left = _keyed > 0; _keyed = 0; return left; }

    private int _blinks;
    private bool Films => Verb == "menu" && _keyed > 0 && _keyed < Rest.Length && Rest[_keyed] == 'F';
    internal bool Keys(CampMenu camp, Action open)
    {
        if (Verb == "giromenu") { _stuck = 0; if (camp is { Lectures: true }) { Talk(camp.Teller); return false; } return camp is not { Opened: true, Listens: false } && MenuTour.Step(camp, open, Number); }
        if (camp is not { Opened: true } && _keyed == 0) { open(); if (camp is not { Opened: true }) Fail("il menu non si apre: manca il Guanto (bandiera 1028)"); return false; }
        if (camp is { Lectures: true }) { Talk(camp.Teller); return false; }
        if (camp is { Opened: true, Listens: false })
        {
            if (Films) Snap($"menu{_keyed:00}-{++_blinks:000}");
            return false;
        }
        if (_keyed >= Rest.Length || !camp.Opened) { _keyed = 0; camp.Close(); return true; }
        switch (Rest[_keyed++])
        {
            case 'a': camp.Accept(); break;
            case 'b': camp.Back(); break;
            case 'u': camp.Move(0, -1); break;
            case 'd': camp.Move(0, 1); break;
            case 'l': camp.Move(-1, 0); break;
            case 'r': camp.Move(1, 0); break;
            case 'q': camp.Leaf(-1); break;
            case 'e': camp.Leaf(1); break;
            case 'y': camp.Second(); break;
            case 'x': camp.Arrange(); break;
            case 'f': Snap($"menu{_keyed:00}"); break;
            case 'F': _blinks = 0; break; // ha già fotografato, ogni quattro passi, ciò che c'era mentre il menu non ascoltava
            case 't': if (Input.IsActionPressed("ui_down")) Input.ActionRelease("ui_down"); else Input.ActionPress("ui_down"); break; // tiene giù la freccia, o la lascia
            case 'v': camp.Strike(); break;
            case 'W' or 'A' or 'S' or 'D': Lean(Rest[_keyed - 1]); break; // la levetta, dov'è in piedi Flynn: dieci passi
            case '.': GD.Print($"[menu] {camp.Told}"); break;
        }
        return false;
    }

    private bool _tries;
    /// <summary>"sfida N": la prende, come dal menu, e la finisce, vinta o persa.</summary>
    internal bool Tries(IReadOnlyDictionary<int, Burroughs.Formats.Quest> quests)
    {
        var log = Story.Quests;
        if (_tries) { if (log.Active != 0) return false; _tries = false; return true; }
        if (!quests.TryGetValue(Number, out var quest)) { Fail($"l'incarico {Number} non c'è"); return false; }
        if (!log.Is(Number, 0)) log.Give(quest);
        _tries = log.Begin(quest);
        if (!_tries) Fail($"l'incarico {Number} non si può prendere: c'è già {log.Active}");
        return false;
    }

    /// <summary>"fondi N": spende i punti nelle App, va da Mido e prende fino a N dei suoi consigli, se valgono la pena.</summary>
    /// <returns>Se ha finito; allora il menu è chiuso.</returns>
    internal bool Blends(CampMenu camp, Action open)
    {
        if (camp is not { Opened: true })
        {
            if (_blends == 0) { _blends = -1; return true; }
            if (_blends < 0)
            {
                _blends = Math.Max(1, Number);
                foreach (int id in Useful) if (Party.Apps.FirstOrDefault(a => a.Id == id) is { } app && Story.Now.Buy(app)) GD.Print($"[pilota] App {app.Name}, restano {Story.Now.AppPoints} punti");
            }
            open();
            if (camp is not { Opened: true }) { _blends = -1; return true; } // senza Guanto non c'è Mido
            return false;
        }
        if (camp.Lectures) { Talk(camp.Teller); return false; }
        if (camp.Listens) camp.Blend(ref _blends);
        if (!camp.Opened) _blends = 0;
        return false;
    }

    private int _blends = -1;
    /// <summary>Le App che servono a chi vuole andare avanti, dalla più urgente: Mido, Scout, tre posti in riserva, abilità, PM e PV che tornano, attributi dei demoni.</summary>
    private static readonly int[] Useful = { GauntletApp.Fusion, 46, 73, 74, 75, 119, 123, 100, 120, 124, 104, 7, 10, 101, 121, 125, 105, 11, 8 };

    internal async void Snap(string name)
    {
        if (Viewer.Blind) return;
        if (Viewer.Argument("foto-in") is not { } folder) { await Viewer.Drawn(this); return; }
        // Con --fixed-fps: fra una foto e l'altra non si disegna, che senza scheda grafica costa quasi tutto il tempo.
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        for (int i = 0; i < 2; i++) RenderingServer.ForceDraw(false);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(folder, name + ".png"));
    }

    /// <summary>I millisecondi che il pilota si è preso finora: chi misura i tempi li toglie, giocando a mano non ci sono.</summary>
    public static double Spent { get; private set; }

    /// <summary>Un ordine che fa il pilota da sé, senza camminare: chi lo trova prima di lui aspetta il passo dopo.</summary>
    internal bool Own => Verb is "aspetta" or "issa" or "soldi" or "cosa" or "proposta" or "alza" or "chiama" or "incarico" or "app" or "foto" or "salva" or "risposte" or "preferisci" or "bandiera" or "dimmi" or "fine" or "facile" or "riposa" or "conserva" or "riprendi" or "scatti" or "ferisci" or "stirpe" or "nota";

    public override void _Process(double delta)
    {
        long from = System.Diagnostics.Stopwatch.GetTimestamp();
        try { Lead(); }
        finally { Spent += System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds; }
    }

    private void Lead()
    {
        _tick++;
        if (Story.Flags.Count > _seen.Count + 20) _seen.UnionWith(Story.Flags); // ripresa: non sono novità
        foreach (int flag in Story.Flags.Except(_seen).OrderBy(f => f).ToArray()) { _seen.Add(flag); Heard.Clear(); Shut.Clear(); _stuck = 0; if (Story.Playing) GD.Print($"[pilota] bandiera {flag}  ({Story.Seconds} s, {GetTree().CurrentScene?.Name})"); }
        if (_shots > 0 && _tick % _shots == 0 && (!_fights || GetTree().CurrentScene is Field { Fighting: true })) Snap($"s{_tick:00000}");
        while (Own)
        {
            string verb = Verb;
            if (verb == "aspetta" && ++_idle < Number) return;
            if (verb == "aspetta") _idle = 0;
            if (verb == "conserva") verb = GetTree().CurrentScene is City { CanKeep: true } or Field { CanKeep: true } ? "salva" : "niente"; // dopo l'allenamento: se qui non si può, pazienza
            if (verb == "salva" && GetTree().CurrentScene is not (City or Field { CanKeep: true })) { if (++_stuck > 900) Fail("qui non si può salvare"); break; } // finché c'è altro in corso si aspetta
            if (verb == "foto") Snap(Rest);
            else if (verb == "dimmi") Tell();
            else if (verb == "scatti") (_shots, _fights) = (int.Parse(Rest.Split(' ')[0]), Rest.EndsWith("lotta"));
            else if (verb == "facile") Ease();
            else if (verb == "soldi") Story.Now.Macca += Number; // solo per provare la storia
            else if (verb == "cosa") Story.Give(Number, 1); // solo per provare la storia
            else if (verb == "issa") Story.Flags.Add(Number);
            else if (verb == "ferisci") { Party.Gather(); foreach (var f in Party.Squad) f.Hp = Math.Max(1, f.MaxHp * 2 / 5); if (Number > 0) Party.Hero.Skills = Party.Hero.Skills.Append(Number).ToArray(); } // solo per provare il menu
            else if (verb == "stirpe") { Party.Gather(); foreach (var (f, i) in Party.Squad.Where(f => !f.Hero).Select((f, i) => (f, i))) for (int d = 0; d < Number - i; d++) f.Lineage[10 + 7 * d] = d * d % 256 + 1; } // antenati finti, solo per vedere la pagina History
            else if (verb == "nota") { if (!Story.Quests.Is(Number, 0)) Story.Quests.Give(Number, begins: true); Story.Quests.Advance(Number); } // un incarico va avanti di un punto
            else if (verb == "salva") { if (GetTree().CurrentScene is Field here) here.Keep(Story.Kept); else if (GetTree().CurrentScene is City town) town.Keep(); }
            else if (verb == "riprendi" && GetTree().CurrentScene is Title) break;
            else if (verb == "riprendi") (_beaten, _held) = (Story.Defeats, Story.Quests.Active); // quelle di prima sono già state digerite
            else if (verb == "riposa") Resting = true;
            else if (verb == "proposta") Offer = Number;
            else if (verb == "incarico" && !Story.Quests.Book().Any()) break; // si aspetta la mappa, che sa di che tipo sono
            else if (verb == "incarico")
            {
                var with = Rest.Split(' ');
                Story.Quests.Give(_held = int.Parse(with[0]), begins: true);
                if (Story.Quests.Book().FirstOrDefault(q => q.Number == _held) is { Main: false, Kind: not Burroughs.Formats.QuestKind.Delivery }) Story.Quests.Active = _held; // e ferma la storia
                Errand = with.Length > 1 ? $"e{500 + int.Parse(with[0])}_{with[1]}" : null;
                GD.Print($"[pilota] preso l'incarico {with[0]}, senza passare dalla lavagna");
            }
            else if (verb == "chiama") // una squadra forte per provare la storia: demoni/abilità di Flynn
            {
                int[] Many(int part) => Rest.Split('/').ElementAtOrDefault(part)?.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray() ?? Array.Empty<int>();
                Lifted = true;
                foreach (var old in Party.Squad.Where(f => !f.Hero).ToArray()) Story.Now.Dismiss(old);
                foreach (int demon in Many(0)) Story.Now.Enroll(Party.Roster.Follower(demon));
                if (Many(1) is { Length: > 0 } arts) Party.Hero.Skills = arts;
                Story.Now.Rise(Party.Hero.Level);
                Party.Rest();
                GD.Print($"[pilota] con Flynn ci sono {string.Join(", ", Party.Squad.Where(f => !f.Hero).Select(f => $"{f.Name} {f.Level}"))}, per provare la storia");
            }
            else if (verb == "alza") { Lifted = true; Story.Now.Rise(Number); Party.Rest(); GD.Print($"[pilota] tutti a livello {Number}, per provare la storia"); }
            else if (verb == "app") GD.Print($"[pilota] App {Number}: {(Party.Apps.FirstOrDefault(a => a.Id == Number) is { } app && Story.Now.Buy(app) ? $"comprata, restano {Story.Now.AppPoints} punti" : "non si può")}");
            else if (verb == "preferisci") _likes.Add(Rest);
            else if (verb == "risposte") foreach (string n in Rest.Split(',')) _answers.Enqueue(int.Parse(n));
            else if (verb == "bandiera" && !Story.Flags.Contains(Number)) { if (++_stuck > 900) Fail("la bandiera non c'è"); break; }
            if (_script.Count == 0 || verb == "fine") { Tell(); GD.Print("[pilota] FINE"); SetProcess(false); Viewer.Close(GetTree()); return; }
            Done();
        }
        if (Told) Done();
        if (_tick % 1800 == 0) GD.Print($"[pilota] ... {Order}, {(GetTree().CurrentScene is Field f ? f.Told : GetTree().CurrentScene is City c ? c.Told : "")}");
        if (_tick % 9000 == 0) GD.Print($"[pilota] {Memory.Told()}");
        if (_last != Order) { _last = Order; _stuck = 0; }
        if (Lenient) { if (_longest != Order) (_longest, _long) = (Order, 0); if (++_long > 30 * 60 * 8) { Fail("troppo lungo"); return; } }
        if (++_stuck > 30 * 60 * 5) { Fail("cinque minuti senza andare avanti"); return; }
        if (Story.Defeats > _beaten) Fell();
        if (_falls > 1 && _tick % 30 == 0) Ease();
        _beaten = Story.Defeats;
        if (_wantsHelp && !_rewinds && Story.Playing && GetTree().CurrentScene is City { AtHome: true } or Field { CanKeep: true } && _wantsHelp)
        {
            _wantsHelp = false;
            int to = Party.Hero.Level + (Party.Squad.Where(f => !f.Hero).Average(f => f.Level) > Party.Hero.Level - 3 ? 3 : 0);
            Story.Now.Rise(to);
            Party.Rest();
            GD.Print($"[pilota] AIUTO {++_aids}: tutti al livello {to}");
        }
        if (_rewinds && GetTree().CurrentScene is City or Field) { _rewinds = false; Rewind(); }
        if (_weary && GetTree().CurrentScene is City { AtHome: true } or Field { AtHome: true, Fighting: false }) (_weary, Resting) = (false, true);
        switch (GetTree().CurrentScene)
        {
            case Title when Story.Defeats > 0 && (_reloads > 30 || Story.Saves().Count == 0): Fail("la partita è finita"); break;
            case Title title when Verb is "load" or "audio": if (Beat(12) && title.Browse(this, Verb == "audio")) Done(); break;
            case Title title when Verb == "import": if (Beat(12) && title.Brings(this)) Done(); break;
            case Title title when Beat(10):
                // Finita male: si riapre l'ultimo salvataggio, come farebbe chiunque.
                bool again = Story.Defeats > 0;
                if (title.Drive(again || Asked == "riprendi") && again) { _reloads++; _rewinds = true; _choice = null; Fell(); _beaten = int.MaxValue; GD.Print($"[pilota] ricarico, volta {_reloads}"); }
                break;
            case Event scene: Talk(scene.Director); break;
            case City city: city.Drive(this); break;
            case TerminalScene terminal: terminal.Drive(this); break;
            case Field field: field.Drive(this); break;
        }
    }

    private JoyButton? _down;
    private int _hidden;

    /// <summary>--parla=auto, scorre, nasconde: i messaggi si leggono coi tasti veri, L una volta sola, X tenuto, o R ogni tanto e poi A.</summary>
    private bool Reads(Director director)
    {
        if (Viewer.Argument("parla") is not { } way) return false;
        bool reading = director.Tells;
        void Hold(JoyButton? button)
        {
            if (_down == button) return;
            if (_down is { } old) Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = old, Pressed = false });
            if ((_down = button) is { } now) Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = now, Pressed = true, Pressure = 1 });
        }
        if (way == "auto") Hold(reading && !Reading.Automatic && _down == null ? JoyButton.LeftShoulder : null);
        else if (way == "scorre") Hold(reading ? JoyButton.X : null);
        else { Hold(reading && _hidden++ % 90 < 30 ? JoyButton.RightShoulder : null); return _down != null; }
        return reading && (way != "auto" || director.Stage.Message is not { Explains: true, Waits: true }); // alle istruzioni l'automatico non basta, vogliono A
    }

    /// <summary>Se c'è uno script in corso: si legge, si risponde, si saltano i filmati, il nome è quello che c'è già.</summary>
    public bool Talk(Director director, Action press = null, Action<int> move = null)
    {
        if (director is not { Running: true }) return false;
        if (director.Naming) Look("nome", 75);
        if (director.Naming) { if (Beat(Filmed && !Human ? 60 : 6) && !Fingers.Tap(PadPart.Start)) director.Sign(); return true; }
        if (Reads(director)) return true;
        var stage = director.Stage;
        if (stage.Movie is { } movie && !Seen(movie, director.Screened)) return true;
        if (stage.Movie != null && !Filmed && (!Fingers.Fake || Beat()) && !Fingers.Tap(PadPart.B)) director.Cancel();
        if (Filmed)
        {
            // Come chi ascolta: si preme quando il testo è scritto e la voce è finita; se voce non ce n'è, due secondi e mezzo dopo.
            // È la regola di MIKADO_LEGGE=16,150 in Pocky (ramo registro), così i due filmati girano le pagine allo stesso modo.
            object shown = stage.Choice is { } open ? open : stage.Message is { Waits: true } page ? page.Page : null;
            if (shown != _shown) (_shown, _since, _heard) = (shown, _tick, false);
            if (director.Speaking) (_since, _heard) = (_tick, true);
            // Chi legge ci mette il tempo del testo; dopo una voce, mezzo secondo e qualcosa. Mai due volte uguale.
            if (!Human) _wait = _heard ? 8 : 75;
            else if (_since == _tick) _wait = (_heard ? 8 : Math.Clamp(30 + (stage.Message?.Page?.Text.Length ?? 40) * 3 / 4, 45, 110)) + Whim.Next(14);
            if (shown == null && (stage.Message != null || director.Speaking) || _tick - _since < _wait) return true;
            if (stage.Choice == null) _since = _tick;
        }
        else if (!Beat()) return true;
        if (stage.Choice is { } choice)
        {
            if (choice != _choice)
            {
                // Una domanda che ritorna uguale, frase compresa, vuole un'altra risposta: di solito l'ultima è "basta così".
                string options = stage.Message?.Page?.Text + "|" + string.Join("|", (_choice = choice).Options);
                int times = _again[options] = _again.GetValueOrDefault(options, -1) + 1;
                int liked = choice.Options.ToList().FindIndex(o => _likes.Any(l => o.StartsWith(l, StringComparison.OrdinalIgnoreCase)));
                _asked = liked >= 0 ? liked : _answers.TryDequeue(out int answer) ? answer : Floor is { } floor and >= 0 ? floor : times % choice.Options.Count;
                Unsure = choice.Options.Count > 2 ? times < choice.Options.Count - 2 : Tells && choice.Options.Count == 2 && times == 0; // "Ti ritiri?": se la prima risposta era un no, si torna a dire l'altra
                Floor = null;
                // "Lo vuoi risentire?": chi ha già letto tutto dice di no, anche alla terza volta.
                if (Human && choice.Options.Count == 2 && (choice.Options[1].Contains("again") || choice.Options[1].Contains("once more"))) _asked = 0;
                _browse = Human && choice.Options.Count > 1 && _asked == 0 && Whim.Next(5) < 2 ? choice.Options.Count : 0; // ogni tanto le scorre tutte e torna alla prima
                Look(choice, 25); GD.Print($"[pilota] domanda: {string.Join(" | ", choice.Options)} -> {_asked}"); }
            if (Human && !Beat(9)) return true;
            if (_browse > 0) { _browse--; Shift(1); return true; }
            if (choice.Chosen != _asked && _asked < choice.Options.Count) { if (!Fingers.Tap(1)) Shift(1); return true; }
        }
        // Il dito arriva un fotogramma dopo: se non c'è niente da leggere, cadrebbe sulla schermata che viene.
        if (Fingers.Fake && stage.Choice == null && stage.Message is not { Waits: true } && stage.Sheet == null && stage.Ended == null) return true;
        if (director.Guess() is not "ui_accept" and var key)
        {
            if (!(key == "ui_y" ? Fingers.Tap(PadPart.Y) : Fingers.Tap(PadPart.Cross, Godot.Vector2.Down))) director.Hear(key);
            return true;
        }
        if (!Fingers.Tap(PadPart.A)) (press ?? director.Press)();
        return true;
        void Shift(int by) { if (move != null) move(by); else stage.Move(by); }
    }
}
