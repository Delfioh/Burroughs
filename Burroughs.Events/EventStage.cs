using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>L'evento da eseguire dopo: per numero di procedura oppure per nome.</summary>
public sealed record NextEvent(int Event, int Procedure = 0, string? Name = null);

/// <summary>Un'immagine in primo piano. Il numero è quello di tex/stex/bg.</summary>
public sealed class StagePicture
{
    public int Number { get; }
    public float Alpha { get; internal set; } = 1;
    internal float Pace;
    internal StagePicture(int number) => Number = number;
}

public enum FigureKind
{
    /// <summary>In piedi dentro la mappa o sul campo di battaglia, dove guarda la telecamera (0A9 e 0AC, 0x0030A0B8).</summary>
    InWorld,
    /// <summary>In piedi davanti a un'immagine.</summary>
    Standing,
    /// <summary>A mezzo busto (tex/stex/bustup).</summary>
    Bust,
    /// <summary>In collegamento sul Guanto, dentro una finestra (tex/ConnectChar2D).</summary>
    Call,
}

/// <summary>Un personaggio disegnato. A figura intera ha le sue animazioni (event/npcgtix/npcNNN.bin), a mezzo busto cambia faccia.</summary>
public sealed class StageFigure
{
    public int Number { get; }
    public FigureKind Kind { get; }
    /// <summary>Quanto è spostato di lato, in pixel. Per i busti 0 è a sinistra, 1 a destra, 2 al centro.</summary>
    public int Side { get; private set; }
    /// <summary>Di quanti pixel al passo torna al suo posto (08F, 0x001DFC00): da fermo non si muove, e arrivata ci resta.</summary>
    internal int Glide;
    /// <summary>È un demone, e il numero è il suo: si usa il disegno che ha in battaglia.</summary>
    public bool Demon { get; internal init; }
    /// <summary>Come la chiamano i testi: un demone è il suo numero col meno davanti, in sedici bit (0x00252488).</summary>
    public int Name => Demon ? (ushort)-Number : Number;
    /// <summary>Dentro la mappa: di quanti decimi della distanza fra la telecamera e ciò che guarda sta a destra (0x001A7898).</summary>
    public float Aside { get; internal init; }
    /// <summary>Dentro la mappa: di quanto sta davanti a ciò che la telecamera guarda.</summary>
    public float Nearer { get; internal init; }
    public float Alpha { get; internal set; } = 1;
    /// <summary>Chi tace, quando il testo dice chi parla, è a metà luce (0x002B7510).</summary>
    public bool Speaks { get => _speaks || Demon && Number is >= 873 and <= 875; internal set => _speaks = value; } // quei tre non si scuriscono mai
    private bool _speaks = true;
    public int Pose { get; private set; } = 1;
    /// <summary>La faccia di prima e quanto se ne vede ancora: se ne va in 6 passi.</summary>
    public (int Pose, float Share) Before { get; private set; }
    /// <summary>I busti di lato entrano da 48 pixel più in fuori.</summary>
    public float Slide { get; private set; }
    /// <summary>La finestra del Guanto si apre dal centro, schiarendo mentre cresce; chiudendosi sfuma e basta (0x00285948).</summary>
    public float Scale => Kind == FigureKind.Call && Pace > 0 ? Alpha : 1;
    /// <summary>Da quanti passi c'è: ci vanno a tempo la scritta LIVE e la luce che scorre.</summary>
    public int Age { get; private set; }
    /// <summary>La scritta LIVE va e viene in 30 passi (0x0026E910). Burroughs non ce l'ha: non è in collegamento, abita lì.</summary>
    public float Live => Kind != FigureKind.Call || Number == Navigator ? 0 : 0.5f + Math.Abs(Age % 30 - 15) / 30f;
    /// <summary>Dov'è la fascia di luce che scende per la finestra: 160 pixel in 150 passi.</summary>
    public float Sweep => -10 + 160 * (Age % 150) / 150f;
    private const int Navigator = 2;
    internal float Pace;
    internal bool Leaves;

    internal StageFigure(int number, int side, FigureKind kind = FigureKind.InWorld, int pose = 1)
    {
        (Number, Side, Kind, Pose) = (number, side, kind, pose);
        if (kind == FigureKind.Call) (Alpha, Pace) = (0, 0.265f); // 0x00327634
        if (kind is FigureKind.InWorld or FigureKind.Standing) (Alpha, Pace) = (0, 1 / 4f); // 0x0030A118, 0x00286110
        if (kind != FigureKind.Bust) return;
        if (side == 2) (Alpha, Pace) = (0, 1 / 4f); // 0x0031BDD0
        else Slide = side == 0 ? -48 : 48;
    }

    /// <summary>Verso chi punta la finestra dei messaggi: gruppi di 0x002860B4 e, per chi è nella mappa, 0x0030A0B8.</summary>
    public int Tail => Kind switch
    {
        FigureKind.Call => 5,
        FigureKind.Bust => Side switch { 0 => 3, 1 => 4, _ => 5 },
        FigureKind.Standing => Side switch { <= -100 => 16, <= -60 => 3, >= 100 => 17, >= 40 => 4, < 0 => 18, _ => 5 },
        _ => Aside switch { <= -4 => 16, <= -3 => 3, >= 3 => 17, >= 1.5f => 4, < 0 => 18, _ => 5 },
    };

    internal void Face(int pose)
    {
        if (pose == Pose || Kind != FigureKind.Bust) return;
        Before = (Pose, 1);
        Pose = pose;
    }

    internal void Tick()
    {
        Alpha = Math.Clamp(Alpha + Pace, 0, 1);
        Age++;
        if (Glide != 0 && Side != 0 && Alpha > 0) Side = Math.Sign(Side + Glide) == Math.Sign(Side) ? Side + Glide : 0;
        if (Kind == FigureKind.Call && Pace > 0) Pace = Alpha >= 1 ? 0 : Pace * 0.77f; // 0x001DFCDC
        if (Math.Abs(Slide *= 0.7f) < 1) Slide = 0; // 0x001DFCB0
        if (Before.Share > 0) Before = (Before.Pose, Math.Max(0, Before.Share - 0.166f));
    }
}

/// <summary>
/// Il risveglio (comando 025, 0x00222428): due palpebre che si aprono, sbattono due volte e si riaprono, sotto un bianco che sfuma.
/// </summary>
/// <param name="Lid">Di quanto ogni palpebra è spostata dallo schermo: 40 è chiusa, -180 è fuori.</param>
/// <param name="White">Quanto copre il bianco.</param>
public readonly record struct Waking(int Lid, float White)
{
    public const int Lasts = 300, Shut = 40, Wide = -180;

    public static Waking At(int step)
    {
        int lid = Shut;
        foreach (var (from, lasts, closes) in new[] { (15, 120, false), (136, 6, true), (143, 7, false), (195, 4, true), (200, 6, false), (207, 4, true), (212, 45, false) })
        {
            if (step < from) break;
            int t = Math.Min(lasts, step - from), a = closes ? Wide : Shut, b = closes ? Shut : Wide;
            lid = a - a * t / lasts + b * t / lasts;
        }
        float white = step < 15 ? 1 : step < 203 ? 1 - 0.4f * Math.Min(1, (step - 15) / 202f) : step < 240 ? 0.6f + 0.1f * Math.Min(1, (step - 203) / 8f) : 0.7f * Math.Max(0, 1 - (step - 240) / 60f);
        return new(lid, white);
    }
}

/// <summary>
/// La dissolvenza di fumo (SmokeFade, 0x001AD5F8): un bianco che copre tutto e, sotto, il fumo che si somma. I tempi stanno in
/// event/smoke_fade.tbl, quattro per riga: apertura, ritardo del fumo, chiusura, ritardo.
/// </summary>
/// <param name="White">Quanto copre il bianco.</param>
/// <param name="Smoke">Quanto si vede il fumo.</param>
public readonly record struct SmokeFade(float White, float Smoke)
{
    /// <summary>In chiusura il gioco fa partire il fumo da qui, e non dal ritardo della tabella: sembra una svista, dura per questo 30 passi in più.</summary>
    private const int ClosingFrom = 50;

    public static SmokeFade At(ReadOnlySpan<int> times, bool closes, int step)
    {
        static float Share(int whole, int now) => now <= 0 ? 0 : now >= whole ? 1 : now / (float)whole;
        return closes ? new(Share(times[2], step), step < times[3] ? 0 : Share(times[2] - times[3], step - ClosingFrom))
            : new(1 - Share(times[0], step), step < times[1] ? 1 : 1 - Share(times[0] - times[1], step - times[1]));
    }

    public static int[][] Read(ReadOnlySpan<byte> table)
    {
        var rows = new int[table.Length / 16][];
        for (int r = 0; r < rows.Length; r++)
        {
            rows[r] = new int[4];
            for (int i = 0; i < 4; i++) rows[r][i] = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(table[(r * 16 + i * 4)..]);
        }
        return rows;
    }
}

/// <summary>Una battuta in corso: la finestra si apre, scrive due lettere a passo, aspetta il tasto, passa alla pagina dopo o si chiude.</summary>
public sealed class StageMessage
{
    /// <summary>Passi per aprirsi, prima di scrivere e per chiudersi, e lettere scritte a ogni passo. Misurati in Pocky.</summary>
    public const int Opens = 8, Pauses = 2, Closes = 6, Letters = 2;
    /// <summary>La fascia del narratore si spegne prima che la finestra sia chiusa.</summary>
    private const int Dims = 4;
    private readonly DialoguePage[] _pages;
    private int _page, _steps, _closing = -1;

    internal StageMessage(DialoguePage[] pages, bool narrates = false, bool stays = false, bool explains = false, bool open = false) =>
        (_pages, Narrates, Stays, Explains, _steps) = (pages, narrates, stays, explains, open ? Opens + 1 : 0);
    /// <summary>È una domanda: finita di leggere resta aperta, finché non si risponde.</summary>
    public bool Stays { get; }
    public bool Asked { get; private set; }
    internal void Close() { if (_closing < 0) _closing = 0; }
    /// <summary>Le voci di un'Orda che parla in coro; null se parla uno solo.</summary>
    public ChoirVoice[]? Choir { get; internal init; }
    /// <summary>Quanto è grande il fumetto di una voce: arriva in fondo prima che si veda del tutto, e andandosene non rimpicciolisce.</summary>
    public float Grown(ChoirVoice voice) => _closing >= 0 ? 1 : Math.Clamp((_steps - voice.Late) / (float)Events.Choir.Grows, 0, 1);
    /// <summary>Quanto si vede il fumetto di una voce.</summary>
    public float Heard(ChoirVoice voice) => _closing >= 0 ? Math.Clamp((Events.Choir.Leaves - _closing) / (Events.Choir.Leaves - 1f), 0, 1) : Math.Clamp((_steps - voice.Late) / (float)Events.Choir.Clears, 0, 1);
    /// <summary>I passi da quando c'è.</summary>
    public int Steps => _steps;
    public bool Leaving => _closing >= 0;
    private bool Sung => Choir!.All(v => _steps >= v.Late + Events.Choir.Comes);
    /// <summary>Chiusa da fuori, senza che nessuno dica altro dopo.</summary>
    internal bool Sent { get; set; }
    /// <summary>Se ne va da sola: sotto non c'è la A.</summary>
    public bool Leaves { get; internal set; }
    /// <summary>Il testo compare tutto insieme.</summary>
    internal bool Whole { get; set; }
    /// <summary>Lo dice il gioco e non un personaggio: la fascia in basso, a tutta larghezza.</summary>
    public bool Narrates { get; }
    /// <summary>Le istruzioni per chi gioca: un riquadro in mezzo allo schermo, con la scena scurita dietro (comando 043).</summary>
    public bool Explains { get; }
    /// <summary>Di quanto le istruzioni scuriscono tutto. In battaglia (260) niente: lì si scurisce, e poco, solo ciò che sta dietro alle icone.</summary>
    public float Shade { get; internal init; } = 0.53f;
    /// <summary>Verso chi punta la finestra; null se chi parla non si vede.</summary>
    public int? Tail { get; internal set; }
    public DialoguePage Page => _pages[_page];
    internal IEnumerable<int> Lines => _pages.Select(p => p.Voice);
    public int Shown { get; private set; }
    public bool Written => Shown >= Page.Text.Length;
    /// <summary>È tutto scritto, e aspetta il tasto.</summary>
    public bool Waits => _closing < 0 && (Choir != null || _steps >= Opens + Pauses) && Written;
    /// <summary>Finita di scrivere una domanda il gioco passa già al comando dopo (stato 4 di 0x00286928, misurato in e029_03): ad aspettare A è chi apre le risposte.</summary>
    internal bool Put => Stays && Waits && _page == _pages.Length - 1;
    public float Alpha => _closing >= 0 ? Math.Max(0, 1 - _closing / (float)(Narrates ? Dims : Closes)) : Math.Min(1, _steps / (float)Opens);
    internal bool Gone => _closing >= Closes;
    /// <summary>La finestra cresce dal centro.</summary>
    public float Growth => _closing >= 0 ? 1 : Math.Min(1, _steps / (float)Opens);
    /// <summary>La targhetta arriva da sinistra, passa il segno di 10 pixel e torna.</summary>
    public int PlateShift => _closing >= 0 || _steps >= Opens ? 0 : _steps == Opens - 1 ? 5 : 35 * _steps - 200;
    /// <summary>La punta spunta per ultima.</summary>
    public float TailGrowth => _closing >= 0 ? 0 : Math.Clamp((_steps - Opens + 1) / 3f, 0, 1);

    /// <returns>Vero quando si comincia a scrivere: è lì che attacca la voce, non all'apertura (misurato in Pocky, 11 passi dopo il comando).</returns>
    internal bool Advance()
    {
        if (_closing >= 0) { _closing++; return false; }
        if (Choir != null)
        {
            _steps++;
            if (Sung) Shown = Page.Text.Length;
            return _steps == 1;
        }
        int lead = Page.Voice > 0 ? Lead : 0;
        bool speaks = ++_steps > Opens + Pauses - lead && !_begun;
        if (speaks) (_begun, _holds) = (true, Math.Max(0, lead - (Opens + Pauses + 1 - _steps)));
        if (_steps <= Opens + Pauses - (Whole ? 1 : 0)) return speaks; // intero, compare insieme alle voci
        if (_holds-- > 0) return speaks;
        Shown = Whole ? Page.Text.Length : Math.Min(Page.Text.Length, Shown + Letters);
        return speaks;
    }
    private bool _begun;
    private int _holds;
    /// <summary>Di quanti passi la voce precede le lettere (<see cref="EventStage.Leads"/>).</summary>
    internal int Lead { get; set; }

    /// <summary>Il tasto: finisce di scrivere, oppure va avanti.</summary>
    /// <returns>Vero se è passato a un'altra pagina.</returns>
    internal bool Press()
    {
        if (_closing >= 0 || (Choir != null ? !Written : _steps < Opens + Pauses)) return false;
        if (!Written) { Shown = Page.Text.Length; return false; }
        if (_page + 1 < _pages.Length) { _page++; (Shown, _holds) = (0, Page.Voice > 0 ? Lead : 0); return true; }
        if (Stays) { Asked = true; return false; }
        _closing = 0;
        return false;
    }
}

/// <summary>Una scelta tra le righe di un testo (comando 005).</summary>
public sealed class StageChoice
{
    /// <summary>
    /// La finestra, che è una sola per script, taverna, negozi e stanze della città, entra vuota da destra in dieci passi (0x002B9220) e in quattro esce a sinistra (0x002BF9F0), uno per
    /// chiudere: finché si muove nessun tasto vale. Entrando sfuma, un ottavo a passo; uscendo no (misurato: contatore e valore a `+122` e `+E4`). Alle domande del comando 005 poi A non risponde per altri dieci (`+5E`, 0x001151C4, 0x00114BC8), a meno
    /// che non si sposti il cursore, che azzera l'attesa (0x00114B60). B non aspetta.
    /// </summary>
    public const int Opens = 10, Pauses = 10, Shuts = 5, Clears = 8;
    /// <summary>Quanto manca al suo posto, in pixel dello schermo basso, largo 320.</summary>
    public static readonly int[] Comes = { 320, 265, 215, 170, 130, 95, 65, 40, 20, 5, 0 };
    private const int Away = -320, Leaves = 80;
    private readonly bool _backs;
    private int _steps, _wait, _shuts;

    /// <param name="backs">Se B vale l'ultima voce.</param>
    /// <param name="pauses">Se A aspetta ancora un po', a finestra aperta.</param>
    /// <param name="written">Se si apre solo quando la frase sopra è tutta scritta.</param>
    public StageChoice(string[] options, bool backs = false, bool pauses = false, bool written = false, int chosen = 0)
    {
        (Options, _backs, _wait, Waits) = (options, backs, pauses ? Pauses : 0, written);
        Point(chosen);
    }
    public IReadOnlyList<string> Options { get; }
    /// <summary>Se B risponde.</summary>
    public bool Backs => _backs;
    public int Chosen { get; private set; }
    internal bool Waits { get; }
    public bool Taken { get; private set; }
    /// <summary>Risposto, e la finestra è uscita: solo adesso succede qualcosa.</summary>
    public bool Shut => _shuts >= Shuts;
    public int Slide => Taken ? Math.Max(Away, -Leaves * _shuts) : Comes[Math.Min(_steps, Opens)];
    public float Alpha => Math.Min(1, _steps / (float)Clears);
    /// <summary>Le scritte ci sono solo a finestra ferma.</summary>
    public bool Lettered => _steps >= Opens && !Taken;
    /// <summary>Se A adesso risponde.</summary>
    public bool Ready => Lettered && _wait == 0;

    internal void Tick() { if (Taken) _shuts++; else if (_steps++ >= Opens && _wait > 0) _wait--; }
    private void Point(int at) => Chosen = (at % Options.Count + Options.Count) % Options.Count;
    internal bool Move(int by)
    {
        if (!Lettered || Options.Count < 2) return false;
        Point(Chosen + by);
        _wait = 0;
        return true;
    }
    /// <returns>Vero se la risposta è stata presa adesso.</returns>
    internal bool Take() => Ready && (Taken = true);
    /// <summary>Si va via senza rispondere: la finestra si chiude lo stesso.</summary>
    internal bool Quit() => Lettered && (Taken = true);
    /// <summary>B: l'ultima voce (0x00114C80).</summary>
    internal bool Back()
    {
        if (!_backs || !Lettered) return false;
        Chosen = Options.Count - 1;
        return Taken = true;
    }
}

/// <summary>
/// Il Guanto da toccare (comando 05E): si apre, aspetta il tocco, lavora, dice che ha finito e sbianca. I tempi sono gli stati di 0x00221214:
/// cinque tempi da otto per aprirsi, in cui non si tocca; 9 dopo il tocco, 91 di lavoro, 9 di passaggio, 57 a lavoro finito, il bianco in 30, e altri 11.
/// </summary>
public sealed class StageEngage
{
    public const int Opens = 5 * 8, Works = 9, Turns = Works + 91, Ends = Turns + 9, Whitens = Ends + 57, Whites = 30, Lasts = Whitens + Whites + 11;
    internal const int Touches = 0x10000CD;
    private int _age;
    private int? _since;

    public bool Touched => _since != null;
    public bool Working => _since >= Works;
    public bool Finished => _since >= Ends;
    /// <summary>Lo stato di 0x00221214: si apre, aspetta, toccato, lavora, passa, ha finito, sbianca.</summary>
    public int Phase => _since switch { null => _age < Opens ? 0 : 1, < Works => 2, < Turns => 3, < Ends => 4, < Whitens => 5, _ => 6 };
    /// <summary>I cinque tempi in cui si apre, da otto passi l'uno.</summary>
    public int Opening => Math.Min(_age / 8, 4);
    /// <summary>I passi da quando è cominciato lo stato, o il tempo dell'apertura.</summary>
    public int Step => Phase switch { 0 => _age % 8, 1 => _age - Opens, 2 => _since!.Value, 3 => _since!.Value - Works, 4 => _since!.Value - Turns, 5 => _since!.Value - Ends, _ => _since!.Value - Whitens };
    /// <summary>I passi da quando c'è.</summary>
    public int Age => _age;
    /// <summary>Quanto è bianco lo schermo.</summary>
    public float White => Math.Clamp(((_since ?? 0) - Whitens) / (float)Whites, 0, 1);
    internal bool Over => _since >= Lasts;
    /// <returns>Vero se è stato toccato adesso.</returns>
    public bool Touch()
    {
        if (_age < Opens || Touched) return false;
        _since = 0;
        return true;
    }
    public void Tick() { _age++; if (_since != null) _since++; }
}

/// <summary>
/// Il Guanto esamina il posto in cui si è entrati (0E7, 0x00272C40): Flynn lo alza, davanti a lui si apre la scheda del luogo, poi il
/// buio e si torna a camminare. La ripresa e il modello li mette chi ospita la scena.
/// </summary>
public sealed class StageScan
{
    public const int Lasts = 332, Darkens = 10, Black = 3, Rests = 16, Pose = 33;
    /// <summary>Prima di alzare il braccio Flynn sta fermo: il gesto parte al passo 20 dello stato 0x41 (0x001BD728). In Pocky ventidue passi dal comando (e508_15).</summary>
    public const int Waits = 22;
    /// <summary>I passi da quando è cominciato.</summary>
    public int Age { get; internal set; }
    /// <summary>Il riquadro "Activating..." al posto della mappina: entra da destra in otto passi, e due passi dopo che comincia il buio se ne va a sinistra (0x00265120, 0x002652C0; i moti 5 e 6 a 0x00404ACC).</summary>
    /// <returns>Quanto è spostato, o niente se se n'è andato.</returns>
    public int? Aside => Age < Slides ? Wide - Wide * Age / Slides : Age - Lasts - 2 is var gone && gone <= 0 ? 0 : gone < Slides ? -Wide * gone / Slides : null;
    private const int Slides = 8, Wide = 320;
    /// <summary>I quadretti accesi, due coppie opposte che girano sugli otto del bordo: avanzano ogni quattro passi (0x0039BF20).</summary>
    public (int Bright, int Soft)[] Lights { get { int n = (Age + 1) / 4 % 8; return new[] { (n, (n + 1) % 8), ((n + 4) % 8, (n + 5) % 8) }; } }
    /// <summary>I suoni e quando partono: il primo è il gesto, gli altri il cartello, la griglia e la scheda.</summary>
    internal static readonly (int At, int Sound)[] Sounds = { (2, 0x1000179), (45, 0x10001FD), (45, 0x1000202), (156, 0x1000201), (240, 0x10001FE) };
}

/// <summary>
/// Ciò che gli script comandano: immagini, sfumature, la scena 3D, messaggi, voci, musica, filmati, e sulla mappa Flynn, la telecamera e chi appare. Qui c'è solo lo stato, un
/// passo per volta; chi disegna lo guarda e risponde alle domande (la scena è pronta? il filmato è finito?). Ogni comando porta l'indirizzo
/// della funzione del gioco. I comandi che non conosce non fanno niente e finiscono in <see cref="Unknown"/>.
/// </summary>
public sealed class EventStage : ICommands
{
    /// <summary>Le maniglie delle immagini: nel gioco sono numeri opachi, l'importante è che non siano piccoli.</summary>
    private const int Handles = 0x200000;
    private readonly List<StagePicture?> _pictures = new();
    private readonly List<StageFigure?> _figures = new();
    private const int FigureHandles = 0x300000, CardHandles = 0x400000;
    private readonly List<CloseCard?> _cards = new();
    private float _lifts;
    /// <summary>Alla prossima domanda B vale l'ultima voce (0x002118CC).</summary>
    private bool _backs;
    private bool _settled;

    public ISet<int> Flags { get; init; } = new FlagSet();
    public IEnumerable<StagePicture> Pictures => _pictures.OfType<StagePicture>();
    /// <summary>Il sipario davanti a tutto: 0 è aperto. Le finestre dei messaggi stanno sopra.</summary>
    public float Curtain { get; private set; }
    public bool White { get; private set; }
    /// <summary>La caduta tra le nuvole (event/oc).</summary>
    public bool Scene { get; private set; }
    public int Music { get; private set; }
    /// <summary>Un comando ha cambiato musica: quale (0 nessuna), in quanti passi sale e in quanti scende quella di prima.</summary>
    public Action<int, int, int>? Tuned { get; set; }
    /// <summary>La musica si ferma dov'è (0DD), o torna quella del posto riprendendo da lì (0DE).</summary>
    public Action? Paused { get; set; }
    public Action? Resumed { get; set; }
    /// <summary>Dove si va si arriva in silenzio, finché laggiù non succede qualcosa (il terzo sogno, e054_02).</summary>
    public bool Unsung { get; set; }
    /// <summary>In quanti passi se ne va una musica quando ne arriva un'altra (0x0032C94C) e quando la si spegne (083).</summary>
    public const int MusicYields = 45, MusicEnds = 15;

    private const int CallOpens = 0x171, CallCloses = 0x172; // 0x001DFC54, 0x001DFD2C

    private bool Tune(int music, int rises, int falls)
    {
        Music = music;
        Tuned?.Invoke(music, Math.Max(0, rises), Math.Max(0, falls));
        return true;
    }
    public StageMessage? Message
    {
        get => _message;
        private set
        {
            _message = value;
            if (value == null) return;
            value.Lead = Leads;
            if (value.Lines.Where(v => v > 0).ToArray() is { Length: > 0 } voices) Foresees?.Invoke(voices);
        }
    }
    private StageMessage? _message;
    /// <summary>Le voci che stanno per servire, tutte quelle di un testo appena si apre: chi le suona intanto le prepara.</summary>
    public Action<int[]>? Foresees { get; set; }
    /// <summary>
    /// Nostro, non del gioco: quanti passi ci mette un suono a uscire dalle casse. Di tanto si manda prima la voce, mentre la finestra si apre, e voltando pagina si aspettano le lettere:
    /// così si sentono e si leggono insieme. Zero nei confronti.
    /// </summary>
    public int Leads { get; set; }
    public int? Movie { get; private set; }
    /// <summary>Di chi si sta chiedendo il nome: 0 il protagonista.</summary>
    /// <summary>A quale banco porta la porta che ha fatto partire lo script (comando 0DB).</summary>
    public int Booth { get; set; }
    public int? Naming { get; private set; }
    /// <summary>L'ultima cosa scritta che non sia il nome di Flynn: quello del terminale, o una parola che qualcuno aspetta.</summary>
    public string Typed { get; private set; } = "";
    /// <summary>Che cosa si sta scrivendo (0x002CDB6C).</summary>
    public const int Compares = 0x084;
    public const int NamesHero = 0, NamesTerminal = 1;
    /// <summary>L'evento e la procedura che lo script ha chiesto dopo di sé.</summary>
    public NextEvent? Next { get; private set; }
    /// <summary>La mappa, la zona e il punto d'arrivo, e la procedura da eseguire appena arrivati.</summary>
    public (int Map, int Part, int Place)? Travel { get; private set; }
    public (int Event, string Procedure)? OnArrival { get; private set; }
    /// <summary>Prenota un incontro della storia (comando 0C4): il prossimo nemico toccato, chiunque sia, porta a quello.</summary>
    public Action<int>? Ambush { get; set; }
    /// <summary>Si combatte subito quell'incontro (0D6).</summary>
    public Action<int>? Duel { get; set; }
    /// <summary>L'evento con cui si va avanti vinta la battaglia, quando lo script lo dice insieme all'incontro (045).</summary>
    public Action<NextEvent?>? Sequel { get; set; }
    /// <summary>I compagni che seguono Flynn: 3 Jonathan, 4 Walter, 5 Isabeau. In battaglia ne viene uno (078, 079).</summary>
    public List<int> Beside { get; init; } = new();
    /// <summary>Lo script ha aperto il menu del campo (0C5): si apre appena ha finito. Lo legge chi ha il menu.</summary>
    public bool Camps { get; set; }
    /// <summary>
    /// La pedina di Flynn sulla mappa del mondo: come sta (0EC: 1 cammina, 2 rimpicciolisce, 3 ricresce, 4 non c'è), da dove a dove vola (0E9, zona e punto;
    /// la zona 0 è dove sta), se sta ancora volando (0EA), e la zona in cui la si posa (0EB).
    /// </summary>
    public Action<int>? Token { get; set; }
    public Action<(int Part, int Place), (int Part, int Place)>? Fly { get; set; }
    public Func<bool>? Flying { get; set; }
    public Action<int, int>? Land { get; set; }
    public List<int> Unknown { get; } = new();
    /// <summary>Avvisa di un comando sconosciuto: numero, procedura e istruzione. Anche se si ripete.</summary>
    public Action<int, string, int>? Puzzled { get; set; }

    public IEnumerable<StageFigure> Figures => _figures.OfType<StageFigure>();
    /// <summary>Dalla fascia di un incarico concluso alla fine del conto spariscono tutti, di netto, e poi tornano (063: 0x00221C60, 0x002D652C, e 0x00295780 per il demone che parla).</summary>
    public bool Cleared => _closing == Closing.Pays;
    /// <summary>Le figure che si vedono.</summary>
    public IEnumerable<StageFigure> Shown => Cleared ? Array.Empty<StageFigure>() : Figures;
    /// <summary>L'animazione che Flynn deve fare e in quanti passi ci arriva; null quando fa da sé.</summary>
    public (int Number, float Blend)? Pose { get; private set; }
    /// <summary>La ripresa in corso: map/mNNN/camNNN_nn.bccam.</summary>
    public (int Map, int Shot)? Filmed { get; private set; }
    /// <summary>Da dove guarda la telecamera ferma di un evento, e verso dove in gradi. Flynn allora non si vede.</summary>
    public (Vector3 From, float Facing)? View { get; private set; }
    /// <summary>Chi parla con qualcuno sulla mappa lo guarda in faccia: lo decide il gioco, non lo script.</summary>
    public void Regard((Vector3 From, float Facing) view) => View = view;
    public SmokeFade Smoke { get; private set; }
    /// <summary>Un velo steso sulla scena, separato dal sipario: vero se è bianco, null se non c'è.</summary>
    public bool? Veil { get; private set; }
    public float VeilAlpha { get; private set; } = 1;
    /// <summary>Il colore del velo, quando non è bianco o nero (016).</summary>
    public (byte R, byte G, byte B)? VeilTint { get; private set; }
    /// <summary>La procedura che segue la prossima battaglia, detta prima di cominciarla (0E0, 0x003240B4).</summary>
    private NextEvent? _ahead;
    /// <summary>Un demone si unisce alla squadra senza trattative (201, 0x0030ADE8).</summary>
    public Action<int>? Joins { get; set; }
    public StageChoice? Choice { get; private set; }
    /// <summary>L'ultima risposta data. Dopo una domanda della mappa il gioco guarda questa, non il risultato dello script (0x00297674).</summary>
    public int Picked { get; private set; }
    public StageEngage? Engage { get; private set; }
    /// <summary>Si sta parlando con un demone per reclutarlo o per averne qualcosa.</summary>
    public Negotiation? Parley { get; set; }
    /// <summary>In battaglia: ciò che i suoi script possono chiedere in più.</summary>
    /// <summary>Da che parte pende Flynn.</summary>
    public Func<int> Leaning { get; set; } = () => 0;
    public BattleCues? Battle { get; set; }
    /// <summary>Il Guanto che esamina il posto.</summary>
    public StageScan? Scan { get; private set; }
    /// <summary>La scheda di un incarico, mentre la si legge.</summary>
    public QuestSheet? Sheet { get; private set; }
    /// <summary>Un incarico appena concluso.</summary>
    public QuestEnd? Ended { get; private set; }
    /// <summary>Lo script chiede la città: quale schermata, o null per quella di prima (0F9, 0F8).</summary>
    public (int? Map, int How)? Town { get; private set; }
    /// <summary>Lo script chiede la taverna, o un altro posto dove si prendono gli incarichi (059): quale, e se ci si era già.</summary>
    public (int Hall, bool Back)? Hall { get; set; }
    /// <summary>Il negozio che uno script apre (0F7): il numero, e se vende oggetti.</summary>
    public (int Number, bool Goods)? Market { get; set; }
    /// <summary>Il banco a cui si sta.</summary>
    public Counter? Counter { get; set; }
    /// <summary>Un evento che si svolge in quel locale: lo si vede dietro (032, 033).</summary>
    public int? Inside { get; private set; }
    /// <summary>Chi si può scegliere quando si chiede con chi parlare (0FE).</summary>
    public string[] Patrons { get; set; } = Array.Empty<string>();
    /// <summary>Con chi si è parlato per ultimo: il cursore torna lì (0x00222F38, tenuto da 0x0038516C).</summary>
    public int Met { get; set; }
    /// <summary>Ciò che si sta consegnando (0FD).</summary>
    public Handover? Handing { get; set; }
    /// <summary>La risposta di uno script della città (0FA).</summary>
    public int? Reply { get; set; }
    /// <summary>La targhetta dei soldi, o di un oggetto, in alto a destra.</summary>
    public SideTag? Tag { get; private set; }
    /// <summary>Il Guanto sta cercando, o riceve qualcosa.</summary>
    public SearchWindow? Search { get; private set; }
    /// <summary>Il fondale di una stanza della città: sta sotto alle immagini, e gli script non lo tolgono.</summary>
    public int? Wall { get; private set; }
    /// <summary>Le palpebre che si aprono: null quando non ci sono.</summary>
    public Waking? Eyes { get; private set; }
    /// <summary>Il palco dei primi piani, quando uno script lo apre.</summary>
    public CloseStage? Close { get; private set; }
    /// <summary>Le 28 riprese dei primi piani.</summary>
    public IReadOnlyList<CloseCut> Cuts { get; set; } = Array.Empty<CloseCut>();
    public IReadOnlyList<int[]> SmokeTimes { get; set; } = Array.Empty<int[]>();

    /// <summary>A che punto sono gli incarichi, e che cosa chiedono.</summary>
    public QuestLog Log { get; init; } = new();
    public IReadOnlyDictionary<int, Quest> Quests { get; set; } = new Dictionary<int, Quest>();
    /// <summary>Il testo lungo di un incarico (event/quest/questNNN.mbm).</summary>
    public Func<Quest, DialoguePage?>? About { get; set; }
    /// <summary>La nota di quel punto della sua storia: la frase con quel numero, nello stesso file (0x002900B0).</summary>
    public Func<Quest, int, DialoguePage?>? Noted { get; set; }
    /// <summary>Il compito, quando va composto (<see cref="Quest.Phrase"/>).</summary>
    public Func<Quest, string?>? Asked { get; set; }
    /// <summary>Le frasi fatte degli incarichi (event/quest/QuestSys.mbm): 0 "è stato accettato", con {0} al posto del nome.</summary>
    public IReadOnlyDictionary<int, DialoguePage[]> Notices { get; set; } = new Dictionary<int, DialoguePage[]>();
    /// <summary>Gli oggetti che un incarico può dare a sorte.</summary>
    public IReadOnlyList<QuestLot> Lots { get; set; } = Array.Empty<QuestLot>();
    /// <summary>Un incarico pagato: gli oggetti.</summary>
    public Action<QuestPaid>? Paid { get; set; }
    /// <summary>La schermata dei risultati di un incarico, passata la fascia: la apre chi ospita, e la funzione che rende dice quando è stata chiusa.</summary>
    public Func<QuestPaid, Func<bool>>? Tally { get; set; }
    private QuestPaid? _due;
    private Func<bool>? _tallied;

    /// <summary>I testi dell'evento in corso.</summary>
    public IReadOnlyDictionary<int, DialoguePage[]> Lines { get; set; } = new Dictionary<int, DialoguePage[]>();
    /// <summary>La scena 3D è pronta? Se nessuno risponde, sì.</summary>
    public Func<bool>? SceneReady { get; set; }
    /// <summary>La ripresa è ancora in corso? Se nessuno risponde, no.</summary>
    public Func<bool>? Filming { get; set; }
    /// <summary>Rimette Flynn su un punto d'arrivo.</summary>
    public Action<int, int, int>? Place { get; set; }
    /// <summary>Un effetto sonoro.</summary>
    public Action<int>? Sound { get; set; }
    /// <summary>Un effetto sonoro che lo script può fermare più tardi: dice con che numero richiamarlo.</summary>
    public Func<int, int>? Ring { get; set; }
    /// <summary>I conti del Play Log: quale, di quanto, e se invece si tiene solo il più alto.</summary>
    public Action<int, int, bool>? Deeds { get; set; }
    /// <summary>Che cosa Mido ha da annunciare: il messaggio, la razza e il nome. C'è solo mentre parla lui.</summary>
    public Func<IEnumerable<(int Message, string Race, string Name)>>? News { get; set; }
    /// <summary>Ferma un effetto fatto partire da <see cref="Ring"/>.</summary>
    public Action<int>? Silence { get; set; }
    /// <summary>Una delle sei voci del prologo: riga di snd/voice_pan.tbl.</summary>
    public Action<int>? Speak { get; set; }
    /// <summary>La voce di una battuta, snd/voice/nnnnnn.bcwav, e il suo modo (<see cref="Burroughs.Formats.VoiceManner"/>).</summary>
    public Action<int, int>? Voice { get; set; }
    /// <summary>La voce si taglia: succede premendo A quando il testo è già tutto scritto (0x0010EDD4; il gioco lo fa se è acceso il primo bit dell'opzione, e di serie lo è).</summary>
    public Action? Hush { get; set; }
    /// <summary>Denaro ricevuto (207).</summary>
    public Action<int>? Earn { get; set; }
    /// <summary>Quanto denaro ha Flynn (206).</summary>
    public Func<int>? Purse { get; set; }
    /// <summary>Un numero a caso da zero a quello dato, compreso (00B). Se nessuno risponde, zero.</summary>
    public Func<int, int>? Dice { get; set; }
    /// <summary>Da quanti secondi si gioca, e quale difficoltà (234, 262).</summary>
    public Func<int>? Played { get; set; }
    /// <summary>Quanto dà un negozio per quella cosa: chi compra per strada paga il triplo (272, 0x002466DC).</summary>
    public Func<int, int>? Selling { get; set; }
    /// <summary>Per quanti minuti di gioco quel compratore non vuole altro (0ED), e se adesso ne vuole (0EE).</summary>
    public Action<int, int>? Rest { get; set; }
    public Func<int, bool>? Rested { get; set; }
    /// <summary>Una caratteristica di Flynn, da 0 forza a 4 fortuna: la chiede chi la mette alla prova (258).</summary>
    public Func<int, int>? Stat { get; set; }
    public Func<int> Difficulty { get; set; } = () => 0;
    /// <summary>Quanto si deve a Caronte (05C, 05D), e quanto chiederebbe adesso (233).</summary>
    public Func<int>? Debt { get; set; }
    public Action<int>? Owe { get; set; }
    public Func<int>? Price { get; set; }
    /// <summary>Come finisce la sconfitta (232): uno si torna indietro, zero è finita.</summary>
    public int? Verdict { get; set; }
    /// <summary>Tutta la squadra si riposa (07B).</summary>
    public Action? Heal { get; set; }
    /// <summary>I rumori della mappa zittiti da uno script (0F3, 0x002FE9A8).</summary>
    public bool Hushed { get; private set; }
    /// <summary>Un oggetto e quanti: se sono meno di zero, si tolgono.</summary>
    public Action<int, int>? Give { get; set; }
    /// <summary>Un demone si unisce perché lo vuole la storia; e se uno dei nostri è in forze (niente: non c'è).</summary>
    public Action<int>? Recruit { get; set; }
    public Func<int, bool?>? Ready { get; set; }
    /// <summary>La storia è finita: si torna al titolo.</summary>
    public bool Over { get; private set; }
    /// <summary>Quanto si paga per farsi curare in un bar; quanto si pende quando si è scelta una parte; la mappa dei Dominii.</summary>
    private const int HealFee = 100, Sworn = 800, Domains = 24;
    /// <summary>Quanti se ne hanno di un oggetto; se un demone è con noi; se c'è posto per altri tanti.</summary>
    public Func<int, int>? Count { get; set; }
    public Func<int, bool>? Follows { get; set; }
    public Func<int, bool>? Room { get; set; }
    /// <summary>Flynn si mette addosso qualcosa.</summary>
    public Action<int>? Dress { get; set; }
    /// <summary>La terra trema: per quanti passi e di quanto.</summary>
    public Action<int, int>? Quake { get; set; }
    /// <summary>Da qui l'immagine sullo schermo si ferma e si scioglierà nella battaglia (030).</summary>
    public Action<bool>? Weaves { get; set; }
    /// <summary>Un passaggio che da adesso si conosce: niente più punto di domanda (0x0027D67C).</summary>
    public Action<uint>? Acquaints { get; set; }
    /// <summary>Il numero che i testi dicono (F878): lo mette chi li apre, o lo script (042).</summary>
    public int Number { get; set; }
    /// <summary>L'oggetto che un demone sta portando in dono.</summary>
    public int Offering { get; set; }
    /// <summary>L'animo di Flynn si sposta, verso la legge o verso il caos (07D).</summary>
    public Action<int>? Lean { get; set; }

    public EventStage() { }
    /// <param name="white">Se si arriva da una sfumatura nel bianco, come dal titolo.</param>
    public EventStage(bool white) => (White, Curtain) = (white, white ? 1 : 0);

    public void Press()
    {
        if (Engage is { } glove) { if (glove.Touch()) Sound?.Invoke(StageEngage.Touches); }
        else if (Sheet is { } sheet) sheet.Press();
        else if (Ended is { } ended) ended.Press();
        else if (Choice is { } choice) { if (choice.Take()) Hush?.Invoke(); } // 0x00114E0C
        else if (Message is { } m)
        {
            if (m.Waits && !m.Stays) Hush?.Invoke(); // aprendo le risposte la voce continua: la ferma chi risponde
            if (m.Press()) Say(m);
        }
    }

    /// <summary>B davanti a una domanda: l'ultima voce, se chi l'ha fatta lo permette. Davanti alla scheda con una nota nuova la chiude, come A (0x00196B08).</summary>
    public void Back() { if (Sheet is { Leaves.Length: > 1 } sheet) sheet.Press(); else if (Choice?.Back() == true) Hush?.Invoke(); }

    /// <summary>Si sposta sulla scelta di sopra o di sotto.</summary>
    /// <returns>Falso se non c'è niente da scegliere.</returns>
    public bool Move(int by)
    {
        return Choice?.Move(by) == true;
    }

    /// <summary>Una stanza della città: il fondale e chi c'è, in luce solo chi si sta per scegliere; null la toglie.</summary>
    public void Furnish(int? wall, IReadOnlyList<CityPerson[]> people, int chosen)
    {
        if (wall != Wall) _figures.Clear();
        Wall = wall;
        var here = people.SelectMany(p => p).OrderBy(p => p.Depth).ToArray();
        for (int i = 0; i < _figures.Count; i++) if (_figures[i] is { } f && !here.Any(p => p.Figure == f.Number)) _figures[i] = null;
        foreach (var p in here)
            if (!Figures.Any(f => f.Number == p.Figure)) _figures.Add(p.Bust ? new StageFigure(p.Figure, 2, FigureKind.Bust) : new StageFigure(p.Figure, p.Side, FigureKind.Standing));
        Favor(people, chosen);
    }

    /// <summary>Una domanda della città, che nessuno script fa: la fascia in basso e le voci si aprono insieme, e i testi compaiono interi alla fine (visto in Pocky).</summary>
    public void Ask(string text, StageChoice choice)
    {
        Message = new StageMessage(new[] { new DialoguePage("", text, 0) }, narrates: true, stays: true);
        Message.Whole = true;
        Choice = choice;
    }
    /// <summary>In luce c'è uno solo, o tutti; con un posto che non c'è, nessuno.</summary>
    private void Favor(IReadOnlyList<CityPerson[]> people, int chosen)
    {
        foreach (var f in Figures) f.Speaks = chosen < 0 || chosen < people.Count && people[chosen].Any(p => p.Figure == f.Number);
    }

    /// <summary>Una frase detta da chi sta al banco: anche questa non viene da uno script, ma i testi sono quelli del gioco.</summary>
    internal void Tell(DialoguePage[] pages, bool stays) => (Message, Choice) = (new StageMessage(pages, stays: stays), null);

    /// <summary>Le voci da scegliere sotto una frase già detta.</summary>
    /// <param name="written">Se le voci aspettano che la frase sia finita.</param>
    internal void Propose(string[] options, int chosen = 0, bool written = false) => Choice = new StageChoice(options, written: written, chosen: chosen);

    internal void Put(StageMessage? message, StageChoice? choice) => (Message, Choice) = (message, choice);

    public void Settle() => (Message, Choice) = (null, null);
    /// <summary>Nessuno dice altro: la finestra si chiude con calma.</summary>
    public void Dismiss() { Choice = null; if (Message is { } m) { m.Sent = true; m.Close(); } }
    /// <summary>Un sipario calato o alzato da fuori, tra un evento e la città.</summary>
    public void Cover(bool dark) => (White, Curtain, _lifts) = (false, dark ? 1 : 0, 0);
    /// <summary>Coperto di bianco, com'era rimasta la battaglia: se nessuno script comanda, si riapre da sé.</summary>
    public void Blanch() => (White, Curtain, _lifts) = (true, 1, 1 / 10f);
    public bool Blanched => White && Curtain >= 1;
    /// <summary>La musica di dove si è.</summary>
    public void Tune(int music) => Music = music;

    /// <summary>Lo script porta a un terminale (0x002F670C).</summary>
    public int? Terminal { get; private set; }
    public int? TakeTerminal() { var to = Terminal; Terminal = null; return to; }
    public (int? Map, int How)? TakeTown() { var to = Town; Town = null; return to; }
    public void MovieEnded() => Movie = null;
    public void Named(string? typed = null) => (Typed, Naming) = (typed ?? Typed, null);
    /// <summary>Chi esegue prende la richiesta e la toglie.</summary>
    public NextEvent? TakeNext() { var next = Next; Next = null; return next; }
    public (int Map, int Part, int Place)? TakeTravel() { var to = Travel; Travel = null; return to; }
    public (int Event, string Procedure)? TakeArrival() { var on = OnArrival; OnArrival = null; return on; }

    /// <summary>
    /// Finito uno script, anche se ne segue un altro, il gioco porta via tutto ciò che aveva messo in scena (0x0019F608): i primi piani (0x002F5988), le figure e i
    /// quadri (0x002E1FB4), il velo (0x0031BFCC), la caduta (0x0031ECB0), e chiude la finestra (0x00289984). Resta solo il sipario.
    /// </summary>
    public void Sweep()
    {
        _figures.Clear();
        _pictures.Clear();
        _cards.Clear();
        (Close, Veil, VeilTint, VeilAlpha, Scene) = (null, null, null, 1, false);
        Trembles.Start(0, 0);
        CloseTrembles.Start(0, 0);
        if (Message is { Gone: false } open) open.Close();
    }

    /// <summary>L'evento è finito: si torna a camminare, e la mappa si riapre dal nero in dieci passi (misurato).</summary>
    public void Leave()
    {
        (Pose, Filmed, View, Smoke, Message, _settled, Seat) = (null, null, null, default, null, false, 0); // 0x002A7530: anche la punta torna in mezzo
        _figures.Clear();
        _cards.Clear();
        (Eyes, Close, Veil, Choice, Engage, Tag, Sheet, Ended, Scan, Search) = (null, null, null, null, null, null, null, null, null, null);
        Trembles.Start(0, 0);
        CloseTrembles.Start(0, 0);
        if (Curtain > 0) _lifts = 1 / 10f;
    }

    /// <summary>Mette in scena un effetto di battaglia col suo numero, o con 0 li toglie; dice quanti passi dura.</summary>
    public Func<int, int>? Flare { get; set; }
    private readonly List<int> _flares = new();

    /// <summary>Quanto tremano immagini e figure, in pixel, e le lastre dei primi piani.</summary>
    private readonly Random _whim = new();
    public SceneTremor Trembles { get; } = new(new Random());
    public SceneTremor CloseTrembles { get; } = new(new Random());

    /// <summary>Le linee di velocità dietro alle figure (comando 0A7, FILTER10), finché durano.</summary>
    public ScreenFilter? Streaks { get; private set; }
    private int _linesLeft;
    private readonly Random _dice = new();
    private const float Flash = 0.8f;

    /// <summary>Ciò che va avanti da solo, dopo lo script.</summary>
    public void Tick()
    {
        for (int i = 0; i < _flares.Count; i++) if (_flares[i] > 0) _flares[i]--;
        Trembles.Tick();
        CloseTrembles.Tick();
        if (Streaks != null)
        {
            Streaks.Step();
            if (--_linesLeft <= 0 || Streaks.Over) Streaks = null;
        }
        foreach (var p in Pictures) p.Alpha = Math.Clamp(p.Alpha + p.Pace, 0, 1);
        foreach (var f in Figures) f.Tick();
        for (int i = 0; i < _figures.Count; i++) if (_figures[i] is { Leaves: true, Alpha: 0 }) _figures[i] = null;
        Close?.Tick();
        Battle?.Tick();
        if (Choice is not { Waits: true } || Message is not { Written: false }) Choice?.Tick();
        Engage?.Tick();
        if (Tag?.Tick() is > 0 and var clink) Sound?.Invoke(clink);
        if (Tag is { Gone: true }) Tag = null;
        Search?.Tick();
        if (Search is { Gone: true }) Search = null;
        Sheet?.Tick();
        if (Ended is { } ended)
        {
            ended.Tick();
            if (ended.Sound is not 0 and var sound) Sound?.Invoke(sound);
            if (ended.Sound == QuestEnd.Cheers) Tuned?.Invoke(QuestEnd.Fanfare, 0, MusicYields); // il 60 che gli si passa 0x0032C94C non lo guarda
        }
        if (_lifts > 0 && (Curtain = Math.Max(0, Curtain - _lifts)) == 0) _lifts = 0;
        if (Close is not { Flying: true } && Message is { } m && m.Advance()) Say(m);
        if (Message is { Sent: true, Gone: true }) Message = null;
    }

    /// <summary>Comincia una pagina: la voce, chi parla, le facce.</summary>
    private void Say(StageMessage m)
    {
        if (m.Page.Voice > 0) Voice?.Invoke(m.Page.Voice, m.Page.Manner);
        Turn(m);
    }

    /// <summary>Le facce e le luci cambiano subito, anche se la finestra aspetta la fine di un volo.</summary>
    private void Turn(StageMessage m)
    {
        foreach (var face in m.Page.Faces ?? Array.Empty<DialogueFace>())
        {
            if (Close?.Of(face.Person) is { } near) CloseStage.Face(near, face.Pose, face.Dress, face.Shade);
            else foreach (var f in Figures) if (f.Name == face.Person) f.Face(face.Pose);
        }
        if (m.Page.Person is { } lit) Light(lit == 0 ? null : lit); // anche se parla un busto: chi sta dietro si spegne, e spento resta (0x00118E3C; e695_03 in Pocky)
        if (Battle?.Speaker != null) { m.Tail = Middle; return; } // il demone sta in mezzo
        if (m.Page.Person is { } who)
        {
            _points = who == 0 ? null : Close?.Of(who) is { } card ? Close.Side(card) : Figures.LastOrDefault(f => f.Name == who && (f.Alpha > 0 || f.Pace > 0))?.Tail ?? Nowhere;
        }
        m.Tail = (_points ?? (_barside && Seat == Rightmost ? 4 : Middle)) is not Nowhere and var way ? way : null;
    }

    private const int Middle = 5, Nowhere = 2, Rightmost = 6;
    /// <summary>
    /// Verso chi punta la finestra, come l'ha detto l'ultimo testo che nomina qualcuno (0x00108018): chi non è in scena la toglie, chi vale 0 la rimette in mezzo. Resta così anche per i testi dopo,
    /// che non nominano nessuno; se non l'ha detto nessuno sta in mezzo (0x001AA144), e nei bar di Tokyo a destra per l'ultimo posto (0x003823C8).
    /// </summary>
    private int? _points;
    private bool _barside;
    /// <summary>A che posto siede chi parla in un locale, da 1; 0 altrove.</summary>
    public int Seat { get => _seat; set => (_seat, _points) = (value, null); }
    private int _seat;

    /// <summary>Chi parla sta acceso e gli altri spenti; con niente si accendono tutti: lo fanno i testi di chi racconta detti con 006 e 04E, e nessun altro (0x00201040, 0x00220458).</summary>
    public void Light(int? who)
    {
        Close?.Light(who);
        foreach (var f in Figures) f.Speaks = who == null || f.Name == who;
    }

    private bool Talk(Script s, bool narrates, bool stays = false, bool explains = false, float shade = 0.53f, bool system = false, bool choir = false, bool held = false, bool lights = false)
    {
        if (s.Elapsed == 0)
        {
            bool open = Parley is { Keeps: true } && Message is { Gone: false, Narrates: false } && !narrates;
            Message = Pages(s.Int(0), system) is { Length: > 0 } pages ? new StageMessage(pages, narrates, stays, explains, open) { Shade = shade, Choir = choir ? Events.Choir.Of(Events.Choir.Voices(Battle?.Standing?.Invoke() ?? 100), _whim) : null } : null;
            if (narrates) { if (lights) Light(null); _points = null; } // 0x001ECBA4; non 021, 026 e 051
            if (Message is { } said) Turn(said);
        }
        if (Message is { Asked: true } || !held && Message is { Put: true }) return true;
        if (Message is { Gone: false }) return false;
        Message = null;
        return true;
    }

    /// <summary>Le novità di Mido, una finestra dopo l'altra.</summary>
    private bool Announce(Script s)
    {
        if (s.Elapsed == 0)
        {
            var pages = (News?.Invoke() ?? Array.Empty<(int, string, string)>())
                .SelectMany(n => (Lines.GetValueOrDefault(n.Message) ?? Array.Empty<DialoguePage>()).Select(p => p.Put("{race}", n.Race).Put("{name}", n.Name))).ToArray();
            Message = pages.Length > 0 ? new StageMessage(pages, narrates: false) : null;
            if (Message is { } said) Turn(said);
        }
        if (Message is { Gone: false }) return false;
        Message = null;
        return true;
    }

    /// <summary>In una trattativa i testi sono quelli del demone, o del gioco che racconta, e hanno dentro nomi e cifre del momento.</summary>
    private DialoguePage[]? Pages(int number, bool system) => Parley != null ? Parley.Line(number, system)
        : Lines.GetValueOrDefault(number)?.Select(p => p.Put("{number}", $"{Number}").Put("{typed}", Typed)).Select(p => Handing == null ? p.Put("{many}", $"{Number}") : p).ToArray(); // il prezzo della cura; in una consegna è quanti se ne danno

    /// <summary>I comandi di chi parla con un demone; niente se il comando vale come sempre.</summary>
    private bool? Bargain(int command, Script s)
    {
        if (Parley is not { } parley) return null;
        switch (command)
        {
            case 0x003 or 0x123: return Talk(s, narrates: false, stays: parley.Keeps, choir: command == 0x123);
            case 0x143 or 0x144: return Talk(s, narrates: true, system: true); // 0x002E4250, 0x00211824
            case 0x149: return Choose(s, system: true); // 0x002CD754
            default: return parley.Run(command, s, Flags);
        }
    }

    /// <summary>L'incarico comincia, e il narratore lo dice (0x00222F4C).</summary>
    private bool Accept(Script s) => Announce(s, 0, () => { if (Quests.GetValueOrDefault(s.Int(0)) is { } begun) Log.Begin(begun); else Log.Begin(s.Int(0)); });

    /// <summary>Che cosa è successo a un incarico, scritto in una finestra.</summary>
    private bool Announce(Script s, int notice, Action happens)
    {
        if (s.Elapsed == 0)
        {
            happens();
            string name = Quests.GetValueOrDefault(s.Int(0))?.Name ?? "";
            Message = Notices.TryGetValue(notice, out var pages) ? new StageMessage(pages.Select(p => p.Put("{0}", name)).ToArray(), narrates: true) : null;
        }
        if (Message is { Gone: false }) return false;
        Message = null;
        return true;
    }

    private bool Examine(Script s)
    {
        if (s.Elapsed == 1) Straightens?.Invoke();
        bool done = Examine(s.Elapsed, s.Int(0) == 1);
        if (done) Surveys?.Invoke();
        return done;
    }

    /// <summary>Il luogo in cui si è adesso è noto (0E7, 0x001BD774).</summary>
    public Action? Surveys { get; set; }

    /// <summary>Uno script ha chiesto l'esame: chi è fuori posto ci torna, al passo 1 (0x001BD5F4).</summary>
    public Action? Straightens { get; set; }

    /// <summary>L'esame, un passo per volta, anche senza uno script: arrivando in certi luoghi il gioco lo fa da sé (stato 0x41 di 0x001B7E78).</summary>
    /// <param name="dark">0E7 con 1: alla fine lo schermo resta nero, e la luce la ridà lo script (0x00272E6C). Confrontato con Pocky in e070_01.</param>
    /// <returns>Se è finito.</returns>
    public bool Examine(int step, bool dark = false)
    {
        if ((step -= StageScan.Waits) < 0) return false;
        if (step == 0) (Scan, Pose) = (new StageScan(), (StageScan.Pose, 0));
        if (Scan is { } scan)
        {
            scan.Age = step;
            foreach (var (at, sound) in StageScan.Sounds) if (at == step) Sound?.Invoke(sound);
            if (step >= StageScan.Lasts) (White, _lifts, Curtain) = (false, 0, Math.Min(1, (step - StageScan.Lasts) / (float)StageScan.Darkens));
            if (step >= StageScan.Lasts + StageScan.Darkens + StageScan.Black) (Scan, Pose, _lifts) = (null, null, dark ? 0 : 1 / 10f);
        }
        return step >= StageScan.Lasts + StageScan.Darkens + StageScan.Rests;
    }

    private bool Present(Script s, bool news = false)
    {
        if (s.Elapsed == 0) Show(s.Int(0), news);
        if (Sheet is { Over: false }) return false;
        Sheet = null;
        return true;
    }

    /// <summary>La scheda di un incarico.</summary>
    /// <param name="news">Va avanti: si apre sulla nota nuova.</param>
    public void Show(int number, bool news = false) => Sheet = Quests.GetValueOrDefault(number) is { } quest
        ? new QuestSheet(quest, About?.Invoke(quest) ?? new DialoguePage("", "", 0), Asked?.Invoke(quest) ?? quest.Task, quest.Pay(Log.Is(quest.Number, Done)), Log.Leaves(quest), news ? QuestLeaf.Note : QuestLeaf.Info,
            leaf => leaf == QuestLeaf.Note ? Noted?.Invoke(quest, Log.StepOf(quest.Number)) : Counted?.Invoke(quest)) : null;
    /// <summary>Quanto si ha di ciò che un incarico chiede: la linguetta Brief.</summary>
    public Func<Quest, DialoguePage?>? Counted { get; set; }
    /// <summary>L e R davanti a una scheda: la linguetta accanto.</summary>
    public bool Leaf(int by) => Sheet?.Turn(by) == true;

    /// <summary>Il nome di un oggetto, di un demone e di Flynn; un demone che se ne va dalla squadra, e se si è smarrito.</summary>
    public Func<int, string>? ThingOf { get; set; }
    public Func<int, string>? DemonOf { get; set; }
    public Func<string>? HeroOf { get; set; }
    public Action<int>? Release { get; set; }
    public Func<int, bool>? Astray { get; set; }

    /// <summary>Se di un incarico c'è tutto (0x00251100): di uno che non esiste, no.</summary>
    public bool Fulfilled(int number) => Quests.GetValueOrDefault(number) is { } quest && Log.Fulfills(quest, n => Count?.Invoke(n) ?? 0, Follows);

    /// <summary>Consegna ciò che un incarico chiede: gli oggetti si tolgono, i demoni ci lasciano (0x002140F4).</summary>
    public void Yield(Quest quest)
    {
        foreach (var (what, number, many) in quest.Needs)
            if (what == QuestNeed.Item) Give?.Invoke(number, -many); else if (what == QuestNeed.Foe) Release?.Invoke(number);
    }

    /// <summary>La voce scelta l'ultima volta a questo banco: il cursore riparte da lì.</summary>
    public int Recalled { get; set; }
    /// <summary>Si scopre un segno della mappina: quale piano, e quale numero.</summary>
    public Action<int, int>? Charts { get; set; }

    /// <summary>
    /// Chi parla quando Flynn si sveglia (06B, 0x002F6038): a sorte uno di chi gli cammina accanto, o Burroughs, che è il 2 e ha due probabilità. Con qualcuno da portare in salvo
    /// è sempre lei.
    /// </summary>
    private int Waker()
    {
        const int burroughs = 2;
        if (Log.Escorted != null || Beside.Count == 0) return burroughs;
        int roll = Dice?.Invoke(Beside.Count + 1) ?? Beside.Count;
        return roll < Beside.Count ? Beside[roll] : burroughs;
    }

    /// <summary>L'incarico preso si lascia, e lo si dice (067, 0x00223090).</summary>
    private bool GiveUp(Script s)
    {
        const int abandoned = 2;
        if (s.Elapsed == 0)
        {
            if (Log.Active == 0) return true;
            Notify(abandoned, Quests.GetValueOrDefault(Log.Active)?.Name);
        }
        if (Message is { Gone: false }) return false;
        Message = null;
        Log.Abandon();
        return true;
    }

    /// <summary>A che punto è il comando 063: gli stati dell'originale, con quante cose si sono già date e quali incarichi si scartano.</summary>
    private enum Closing { Asks, Answers, Cancels, Delivers, Pays, Discards }
    private Closing _closing;
    private int _handed;
    private Queue<int> _discards = new();

    /// <summary>
    /// Un incarico che si chiude (063, 0x00213B24). Se manca qualcosa risponde 0 e resta aperto. Una consegna fatta a qualcuno, o chi si accompagnava, si dà una cosa per
    /// volta, chiedendo: a dire di no risponde 2. Poi il premio, e risponde 1; se era quello preso, chi ne segue un'altra strada si perde.
    /// </summary>
    private bool Conclude(Script s)
    {
        const int cancelled = 12, discarded = 16, one = 58, all = 59;
        int number = s.Int(0);
        var quest = Quests.GetValueOrDefault(number);
        if (s.Elapsed == 0)
        {
            if (quest == null || !Fulfilled(number)) { s.Answer(0); return true; }
            (_handed, _discards) = (0, new());
            if (quest.Kind is QuestKind.Delivery or QuestKind.Transport) Request(quest); else Settled(number);
        }
        switch (_closing)
        {
            case Closing.Asks when Message is null or { Asked: true }:
                Offer(Notices.GetValueOrDefault((int)QuestTalk.YesNo)?.SelectMany(p => p.Text.Split('\n')).ToArray() ?? Array.Empty<string>());
                _closing = Closing.Answers;
                break;
            case Closing.Answers when Choice is null or { Shut: true }:
                bool gives = Choice is not { Chosen: > 0 };
                Settle();
                if (!gives) { Notify(cancelled); _closing = Closing.Cancels; }
                else if (quest!.Kind == QuestKind.Transport) Settled(number);
                else if (++_handed < quest.Needs.Length) Request(quest);
                else
                {
                    Yield(quest);
                    Notify(_handed > 1 ? all : one, who: HeroOf?.Invoke());
                    _closing = Closing.Delivers;
                }
                break;
            case Closing.Cancels when Message is null or { Gone: true }: Message = null; s.Answer(2); return true;
            case Closing.Delivers when Message is null or { Gone: true }: Message = null; Settled(number); break;
            case Closing.Pays:
                bool taken = Log.Active == number;
                if (!Rewarded(number)) break;
                if (taken) _discards = new(Quests.Values.Where(q => q.Terms.Rivals.Contains(number) && Log.Is(q.Number, 0)).Select(q => q.Number).OrderBy(n => n));
                _closing = Closing.Discards;
                break;
        }
        if (_closing != Closing.Discards || Message is { Gone: false }) return false;
        Message = null;
        if (_discards.TryDequeue(out int lost)) { Notify(discarded, Quests[lost].Name); Log.Discard(lost); return false; }
        s.Answer(1);
        return true;
    }

    private void Settled(int number) { Reward(number); _closing = Closing.Pays; }

    /// <summary>La domanda su una delle cose da dare (0x00213E8C): "Hand over", col numero se sono più d'una; di chi si accompagna o di un demone il nome.</summary>
    private void Request(Quest quest)
    {
        const int single = 8, several = 9, demon = 10;
        _closing = Closing.Asks;
        if (quest.Kind == QuestKind.Transport) { Notify(single, DemonOf?.Invoke(Log.Escorted?.Demon ?? 0), stays: true); return; }
        if (quest.Needs.Length == 0) { Message = null; return; }
        var (what, number, many) = quest.Needs[_handed];
        if (what == QuestNeed.Item) Notify(many == 1 ? single : several, ThingOf?.Invoke(number), many, stays: true);
        else Notify(demon, DemonOf?.Invoke(number), stays: true);
    }

    private void Notify(int notice, string? what = null, int many = 1, string? who = null, bool stays = false)
    {
        Message = Notices.TryGetValue(notice, out var pages)
            ? new StageMessage(pages.Select(p => p.Put("{0}", what ?? "").Put("{what}", what ?? "").Put("{many}", $"{many}").Put("{who}", who ?? "")).ToArray(), narrates: true, stays: stays) : null;
        if (Message is { } said) Turn(said);
    }

    /// <summary>La fascia di un incarico concluso, e poi il conto. Si chiede a <see cref="Rewarded"/> finché non dice di sì.</summary>
    public void Reward(int number) => (Ended, _tallied, _due) = (Quests.GetValueOrDefault(number) is { } quest ? new QuestEnd(quest) : null, null, null);

    /// <summary>Due delle domande di 064: se è fatto, e se c'è tutto ciò che chiede (0x0029923C).</summary>
    private const int Done = 3, All = 5;

    /// <summary>Il premio si decide prima di segnare l'incarico come fatto (0x00213D48, poi 0x00214388), e si tira a sorte una volta sola.</summary>
    private QuestPaid Due(Quest quest)
    {
        var pay = quest.Pay(Log.Is(quest.Number, Done));
        return new QuestPaid(quest, pay, pay.Goods(Lots, n => Dice?.Invoke(n) ?? 0));
    }

    public bool Rewarded(int number)
    {
        if (Ended is { Gone: false }) return false;
        if (Ended is { } end)
        {
            _due ??= Due(end.Quest);
            if (!(_tallied ??= Tally?.Invoke(_due) ?? (() => true))()) return false;
            Earn?.Invoke(_due.Pay.Macca);
            Paid?.Invoke(_due);
        }
        if (Quests.GetValueOrDefault(number) is { } over) Log.End(over); else Log.End(number);
        Ended = null;
        return true;
    }

    /// <summary>Una domanda già scritta e le sue risposte; chi l'ha chiesta fa scegliere da sé.</summary>
    private bool Offer(string[] options, int chosen = 0)
    {
        if (options.Length > 0) Choice = new StageChoice(options, backs: true, chosen: chosen); // 0x00201CB4
        return true;
    }

    private string[] Options(int line) => Lines.GetValueOrDefault(line) is { } pages ? pages.SelectMany(p => p.Text.Split('\n')).Where(o => o.Trim() != "").ToArray() : Array.Empty<string>();

    /// <summary>
    /// La consegna, una cosa per volta (0x00201998): che cosa cercava, quale oggetto e quanti o quale demone con "Deliver" e "Cancel", e il ringraziamento. Un demone
    /// smarrito non si può dare: lo dice, e finisce lì.
    /// </summary>
    private bool Deliver()
    {
        const int looks = 101, named = 102, demon = 103, thanks = 105, farewell = 106, lost = 110, choice = 100;
        if (Handing is not { Given: null } hand) return true;
        if (hand.At >= hand.Items.Length) { hand.Given = true; return true; }
        void Speak(int line, bool stays = false)
        {
            var (name, many) = (hand.Items[hand.At].Name, hand.Items[hand.At].Many);
            Message = Lines.TryGetValue(line, out var pages)
                ? new StageMessage(pages.Select(p => p.Put("{item}", name).Put("{many}", $"{many}")).ToArray(), stays: stays) : null;
            if (Message is { } said) Turn(said);
        }
        switch (hand.Turn)
        {
            case 0: Speak(looks); hand.Turn++; break;
            case 1 when Message is null or { Gone: true } && hand.Items[hand.At].Lost: Speak(lost); hand.Turn = 5; break;
            case 1 when Message is null or { Gone: true }: Speak(hand.Items[hand.At].Demon ? demon : named, stays: true); hand.Turn++; break;
            case 2 when Message is null or { Asked: true }:
                Offer(Options(choice));
                if (!hand.Items[hand.At].Demon) Tag = new(hand.Items[hand.At].Number, hand.Items[hand.At].Held); // 0x00201DFC
                hand.Turn++;
                break;
            case 3 when Choice is null or { Shut: true }:
                bool gives = Choice is not { Chosen: > 0 };
                Tag = null; // resta ferma mentre la finestra esce, poi sparisce di colpo (misurato in Pocky)
                Settle();
                if (!gives) { hand.Given = false; return true; }
                Speak(hand.Items[hand.At].Demon ? farewell : thanks);
                hand.Turn++;
                break;
            case 4 when Message is null or { Gone: true }: Message = null; (hand.At, hand.Turn) = (hand.At + 1, 0); break;
            case 5 when Message is null or { Gone: true }: Message = null; hand.Given = false; return true;
        }
        return false;
    }

    private bool _put;
    /// <summary>La domanda resta aperta finché non si risponde, poi si chiudono insieme.</summary>
    private bool Choose(Script s, bool system = false)
    {
        if (s.Elapsed == 0) _put = false;
        if (!_put)
        {
            if (Message is { Stays: true, Asked: false, Leaving: false }) return false; // le risposte si aprono con A (0x001150D4)
            _put = true;
            var options = Pages(s.Int(0), system) is { } pages ? pages.SelectMany(p => p.Text.Split('\n')).Where(o => o.Trim() != "").ToArray() : Array.Empty<string>();
            if (options.Length == 0) { s.Answer(0); return true; }
            Choice = new StageChoice(options, _backs, pauses: true);
            _backs = false;
        }
        if (Choice is { Taken: true } made)
        {
            if (Parley is not { Keeps: true }) Message?.Close(); // la frase si chiude mentre la finestra esce
            if (!made.Shut) return false;
            s.Answer(Picked = made.Chosen);
            Choice = null;
            if (Parley is { Keeps: true }) return true;
        }
        if (Choice != null || Message is { Gone: false }) return false;
        Message = null;
        return true;
    }

    private bool Draw(Script s, bool closes)
    {
        const int lasts = 10;
        (Veil, VeilTint, VeilAlpha) = (s.Int(0) != 0, null, Math.Min(1, s.Elapsed / (float)lasts));
        if (!closes) VeilAlpha = 1 - VeilAlpha;
        if (s.Elapsed < lasts) return false;
        if (!closes) (Veil, VeilAlpha) = (null, 1);
        return true;
    }

    private CloseCard? Card(int handle) => handle - CardHandles is >= 0 and var i && i < _cards.Count ? _cards[i] : null;

    private bool Bring(Script s, CloseCard card)
    {
        _cards.Add(card);
        s.Answer(CardHandles + _cards.Count - 1);
        return true;
    }

    private bool Drop(int handle)
    {
        if (Card(handle) is not { } card) return true;
        Close?.Remove(card);
        _cards[handle - CardHandles] = null;
        return true;
    }

    /// <param name="side">I mezzi busti entrano sempre dallo stesso lato: il loro secondo numero è la faccia (0x001ED280).</param>
    private bool Enlist(Script s, FigureKind kind, int? side = null, bool demon = false)
    {
        _figures.Add(new StageFigure(s.Int(0), side ?? s.Int(1), kind, kind == FigureKind.Bust ? s.Int(1) : 1) { Demon = demon });
        s.Answer(FigureHandles + _figures.Count - 1);
        return true;
    }

    /// <summary>Una dissolvenza chiesta da fuori: in n passi, o subito.</summary>
    private static (float Alpha, float Pace) Fade(int steps, bool comes) =>
        steps == 0 ? (comes ? 1 : 0, 0) : (comes ? 0 : 1, (comes ? 1f : -1f) / steps);

    private StagePicture? Picture(int handle) => handle - Handles is >= 0 and var i && i < _pictures.Count ? _pictures[i] : null;

    private StageFigure? Figure(int handle) => handle - FigureHandles is >= 0 and var i && i < _figures.Count ? _figures[i] : null;

    private bool Whiten(Script s, bool closes)
    {
        int steps = s.Int(0);
        (White, _lifts) = (true, 0);
        float share = steps <= 0 ? 1 : Math.Min(1, s.Elapsed / (float)steps);
        Curtain = closes ? share : 1 - share;
        return closes ? s.Elapsed > steps : s.Elapsed >= steps;
    }

    private bool Smother(Script s)
    {
        if (s.Int(0) is not (>= 0 and var row) || row >= SmokeTimes.Count) return true;
        bool closes = s.Int(1) != 0;
        var times = SmokeTimes[row];
        if (!closes || s.Elapsed == 0) (Curtain, _lifts) = (0, 0);
        Smoke = SmokeFade.At(times, closes, s.Elapsed);
        int lasts = closes ? 50 + times[2] - times[3] : times[0];
        if (s.Elapsed <= lasts) return false;
        Smoke = default;
        if (closes) (White, Curtain) = (true, 1);
        return true;
    }

    /// <summary>
    /// Dove ci si ritrova dopo uno scontro voluto da uno script partito da un punto della mappa: davanti a quel punto in ogni caso (0D0, 0x002EB59C),
    /// o solo se non si è vinto (0D6 e 0CF, 0x002EB634). Gli altri due comandi non toccano il posto. Lo rimette 0x001B8260.
    /// </summary>
    public enum Footing { Here, Outside, OutsideUnlessWon }

    public Footing After { get; private set; }

    private void Defy(int command, int encounter)
    {
        After = command switch { 0x0D0 => Footing.Outside, 0x0D6 or 0x0CF => Footing.OutsideUnlessWon, _ => Footing.Here };
        Duel?.Invoke(encounter);
    }

    /// <summary>Una sfumatura. Nel gioco schiarire dura n passi, chiudere n + 1: misurato.</summary>
    private bool Shade(Script s, bool closes)
    {
        int steps = s.Int(1);
        White = s.Int(0) == 1;
        _lifts = 0;
        float share = steps <= 0 ? 1 : Math.Min(1, s.Elapsed / (float)steps);
        Curtain = closes ? share : 1 - share;
        return closes ? s.Elapsed > steps : s.Elapsed >= steps;
    }

    /// <summary>I comandi della targhetta, uguali negli eventi e nelle trattative; niente se c'è anche altro da fare.</summary>
    private bool? Tagged(int command, Script s)
    {
        int Macca() => Parley?.World.Macca ?? Purse?.Invoke() ?? 0;
        switch (command)
        {
            case 0x017 or 0x01C: Tag = new(null, Macca(), s.Int(0)); return true; // 0x00310794, 0x00321D8C: con ciò che arriva o se ne va
            case 0x208: Tag = new(null, Macca()); return true; // 0x002E4238
            case 0x20E: Tag = new(s.Int(0), Parley?.World.Count(s.Int(0)) ?? Count?.Invoke(s.Int(0)) ?? 0); return true; // 0x002DC04C
            // Con una seconda riga ancora da pagare 209 aspetta che la targhetta sia uscita (0x0029CEE4, tipo 0xB; 5 passi in Pocky, 60 volte su 60), 20F mai.
            case 0x209 or 0x20F: Tag?.Leave(); return command == 0x20F || Tag is not { Total: not (null or 0) }; // 0x002F1430, 0x002E4234
            case 0x20B or 0x210: return Tag is not { Busy: true }; // 0x0030B96C, 0x002ED3E0
            case 0x207: if (Tag is { Item: null } purse) purse.Run(s.Int(0)); return null; // 0x002E3A58
            case 0x20D: // 0x002DB9D0
                if (Tag is not { Item: not null } bag) return null;
                Sound?.Invoke(SideTag.Goods);
                bag.Run(s.Int(1));
                return null;
            default: return null;
        }
    }

    public bool Run(int command, Script s)
    {
        if (Tagged(command, s) is { } tagged) return tagged;
        if (Bargain(command, s) is { } settled) return settled;
        switch (command)
        {
            case 0x000: s.Answer(Flags.Contains(s.Int(0)) ? 1 : 0); return true;
            case 0x001: Flags.Add(s.Int(0)); return true;
            case 0x002: Flags.Remove(s.Int(0)); return true;
            // Una schiera che parla in coro: nelle battaglie della storia (0x0030B828) e in LegionScr, dove la frase la dà la tabella (0x002F7C64).
            case 0x003 or 0x235 or 0x25B: return Talk(s, narrates: false, choir: command != 0x003);
            case 0x004: return Talk(s, narrates: false, stays: true); // 0x001DC808
            case 0x041: // 0x002ED50C: la finestra si chiude, e si aspetta che non ci sia più
                if (Message is not { Gone: false } open) { Message = null; return true; }
                open.Close();
                return false;
            case 0x04F when News != null: return true; // la riga della pagina la scrive la pagina
            case 0x04F: return Talk(s, narrates: false, stays: true, held: true); // 0x002ED47C: la domanda la fa chi chiama
            case 0x071: s.Answer(Offering); return true; // 0x003237A0
            case 0x020: _backs = true; return Talk(s, narrates: false, stays: true); // 0x002118A0: come 004, ma alla domanda B risponde
            case 0x005: return Choose(s); // 0x001DC7B4
            case 0x006 or 0x026: return Talk(s, narrates: true, lights: command == 0x006); // 0x001ECBA4, 0x001ECA84
            case 0x27A or 0x27B: // 0x002D7AE4, 0x00309FDC: come 003 e 004, nei bar
                _barside = true;
                bool said = Talk(s, narrates: false, stays: command == 0x27B);
                _barside = false;
                return said;
            case 0x207: Earn?.Invoke(s.Int(0)); return true; // 0x002E3A64
            case 0x206: s.Answer(Purse?.Invoke() ?? 0); return true;
            case 0x00B: s.Answer(Dice?.Invoke(s.Int(0)) ?? 0); return true; // 0x001B4B98
            case 0x042: if (s.Int(0) == 24) Number = s.Int(1); return true; // 0x00211934: gli altri sono nomi, e li sa la battaglia
            case 0x05C: s.Answer(Debt?.Invoke() ?? 0); return true;
            case 0x05D: Owe?.Invoke(s.Int(0)); return true;
            case 0x233: // 0x00318A14: il prezzo diventa subito un debito
                int price = Price?.Invoke() ?? 1;
                Owe?.Invoke(price);
                s.Answer(price);
                return true;
            case 0x232: Verdict = s.Int(0); return true; // 0x00312BD8
            case 0x234: s.Answer(Played?.Invoke() >= Charon.LongPlay ? 1 : 0); return true;
            case 0x262: s.Answer(Difficulty()); return true;
            case 0x141: s.Answer(s.Int(1) <= s.Int(0) && s.Int(0) <= s.Int(2) ? 1 : 0); return true; // 0x002DBFA8
            case 0x019: s.Answer(0); return true; // le Play Coins del 3DS: qui non ce ne sono, quindi si paga in Macca
            case 0x07B: Heal?.Invoke(); return true; // 0x002D88A0
            case 0x06B: s.Answer(Waker()); return true;
            case 0x022: // 0x001C2980
                if (Search == null) Sound?.Invoke(SearchWindow.Opens);
                Search ??= new(s.Int(0));
                return true;
            case 0x023: // 0x002008B4: aspetta che sia uscita
                if (Search == null) return true;
                if (s.Elapsed == 0) Sound?.Invoke(SearchWindow.Closes);
                Search.Dismiss();
                return false;
            // Suoni e conti della sconfitta (22F, 230, 269, 06E).
            case 0x22F or 0x230 or 0x269: return true;
            case 0x0F3: Hushed = s.Int(0) != 0; return true;
            case 0x20C: s.Answer(Count?.Invoke(s.Int(0)) ?? 0); return true; // 0x002DBFE8
            case 0x200: s.Answer(Follows?.Invoke(s.Int(0)) == true ? 1 : 0); return true; // 0x0030B578
            case 0x1FF: s.Answer(Room?.Invoke(s.Int(0)) != false ? 1 : 0); return true; // 0x002FFF90
            case 0x05F: Recruit?.Invoke(s.Int(0)); return true; // 0x002CD6BC
            case 0x035: s.Answer(Ready?.Invoke(s.Int(0)) switch { null => -1, true => 0, false => 1 }); return true; // 0x0022100C
            case 0x0FC: s.Answer(HealFee); return true; // 0x002E2900
            case 0x01D: Over = true; return true; // 0x002CD85C: la fine, coi titoli di coda
            case 0x0CD: Travel = (Domains, s.Int(0), 0); return true; // 0x002EEE5C: in un Dominio
            case 0x0F4: if (s.Int(0) == 0x164F) Travel = (101, 5, 0); return true; // 0x002CDA4C: l'unico numero che conosce porta a Tokyo, davanti alla mappa 17
            // Gli effetti di battaglia (`EffectProcess`): il loro banco, il file EV_NNN, messi in scena, aspettati e tolti.
            case 0x0BB or 0x0BF: return true; // 0x002D874C, 0x002FE158: qui non c'è niente da preparare né da aspettare che si carichi
            case 0x081: s.Answer(s.Int(0)); return true; // 0x002F5EC8
            case 0x0BD: _flares.Add(Flare?.Invoke(s.Int(0)) ?? 0); s.Answer(_flares.Count); return true; // 0x0031C00C
            case 0x0BE: return _flares.ElementAtOrDefault(s.Int(0) - 1) <= 0; // 0x00324010
            case 0x0BC: _flares.Clear(); Flare?.Invoke(0); return true; // 0x00221E60
            case 0x05B: Dress?.Invoke(s.Int(0)); return true; // 0x001ED3B0
            case 0x055: Terminal = s.Int(0); return true; // 0x002F670C
            // 0x002231FC e 0x0031C418: va avanti (0x00349310, 0x00349348), e si mostra la scheda finché non la si chiude.
            case 0x06A or 0x276:
                if (s.Elapsed == 0) Log.Advance(s.Int(0), command == 0x276 ? s.Int(1) : null);
                return Present(s, news: true);
            case 0x0DB: s.Answer(Booth); return true; // il banco dell'armaiolo di cui si è aperta la porta
            case 0x0DC: Market = (s.Int(0), false); return true;
            case 0x0F1: return true; // 0x0030A868
            case Compares: s.Answer(string.Equals(Typed, s.Text(0), StringComparison.Ordinal) ? 1 : 0); return true; // 0x002CD6E4
            case 0x0EF: Quake?.Invoke(s.Int(0), s.Int(1)); return true; // 0x00222894, 0x00287C44
            case 0x080: Trembles.Start(s.Int(0) switch { 0 => 2, 1 => 4, _ => 6 }, s.Int(1)); return true; // 0x0018BF54
            case 0x092: CloseTrembles.Start(s.Int(0) switch { 0 => 0.5f, 1 => 1, _ => 3 }, s.Int(1)); return true; // 0x002220A8
            case 0x0F0: Music = 0; Resumed?.Invoke(); return true; // 0x002FE8E4: torna la musica del posto (0x0027D35C), o quella della mappa del mondo (0x00266C58)
            case 0x0F2: return true; // 0x002FB1F8: rifà i muri della zona secondo le bandiere: da noi Field.Lay, quando cambiano
            case 0x09D or 0x27C: // chi viene avanti, e nel secondo con che faccia entra il nuovo
                if (Card(s.Int(0)) is { } behind && Card(s.Int(1)) is { } ahead) Close?.Swap(behind, ahead, command == 0x09D ? null : (s.Int(2), s.Int(3), s.Int(4)));
                return true;
            case 0x090: Close?.Vacate(); return true;
            case 0x01B: // 0x001ED32C: un lampo bianco sotto i messaggi, fino a otto decimi; dal nono passo se ne va, e si aspettano ventun passi
                (Veil, VeilTint, VeilAlpha) = (true, null, s.Elapsed < 9 ? Flash * s.Elapsed / 10f : Math.Max(0, Flash * (1 - (s.Elapsed - 9) / 12f)));
                if (s.Elapsed < 21) return false;
                (Veil, VeilAlpha) = (null, 1);
                return true;
            case 0x0A7: (Streaks, _linesLeft) = (new ScreenFilter(10, _dice), s.Int(0)); return true; // 0x002FE1B4
            case 0x20D: Give?.Invoke(s.Int(0), s.Int(1)); return true; // 0x002DB9D0
            case 0x021: _backs = true; return Talk(s, narrates: true, stays: true); // 0x00221168
            case 0x051: return Talk(s, narrates: true, stays: true); // 0x001ECB34
            case 0x038: if (int.TryParse(s.Text(1), out int spoken)) Voice?.Invoke(spoken, s.Int(0)); return true; // 0x001ED4D4: una voce per nome
            case 0x007 or 0x053: return Shade(s, closes: true); // 0x002C9C58 lo schermo alto; 007 tutti e due
            case 0x008 or 0x052: return Shade(s, closes: false); // 0x0021E8F0
            case 0x00C: return s.Elapsed >= s.Int(0);
            case 0x024: return Smother(s); // 0x002CF0A0
            case 0x025: // 0x0020087C
                if (s.Elapsed == 0) (Curtain, _lifts) = (0, 0);
                Eyes = Waking.At(s.Elapsed);
                if (s.Elapsed <= Waking.Lasts) return false;
                Eyes = null;
                return true;
            case 0x03B: return Tune(s.Int(0), s.Int(1), MusicYields); // 0x001DCFBC
            case 0x03C: return Music != s.Int(0) || Tune(0, 0, s.Int(1)); // 0x001DD008
            case 0x03E: if (Ring is { } ring) s.Answer(ring(s.Int(0))); else Sound?.Invoke(s.Int(0)); return true; // 0x001AB860
            case 0x03F: Silence?.Invoke(s.Int(0)); return true; // 0x001AB87C
            case 0x0FB: return Announce(s); // 0x0031172C
            case 0x06E: Deeds?.Invoke(s.Int(0), s.Int(1), false); return true; // 0x00202050
            case 0x06F: Deeds?.Invoke(s.Int(0), s.Int(1), true); return true; // 0x002CDDD8
            case 0x03D: return Tune(s.Int(0), s.Int(1), MusicYields); // 0x00211E90: come 03B, su un volume suo che qui non conta
            case 0x046 or 0x047: return Draw(s, closes: command == 0x047); // 0x001ED46C e il suo contrario
            case 0x048: (Veil, VeilTint, VeilAlpha) = (s.Int(0) != 0, null, 1); return true; // 0x002D886C
            case 0x049: (White, Curtain, _lifts) = (s.Int(0) == 1, 1, 1f / Math.Max(1, s.Int(1))); return true; // 0x002F49C8
            case 0x04C: return Whiten(s, closes: true); // 0x002FB54C
            case 0x04D: return Whiten(s, closes: false); // 0x002F4A2C
            case 0x056: (Veil, VeilTint) = (null, null); return true; // 0x002221B0
            case 0x016: // 0x002CD880: un velo di quel colore, in tanti passi; resta finché non lo si toglie
                var tint = (uint)s.Int(0);
                (Veil, VeilTint, VeilAlpha) = (true, ((byte)tint, (byte)(tint >> 8), (byte)(tint >> 16)), Math.Min(1, s.Elapsed / (float)Math.Max(1, s.Int(1))));
                return VeilAlpha >= 1;
            case 0x08F: if (Figure(s.Int(0)) is { } gliding) gliding.Glide = -(gliding.Side / Math.Max(1, s.Int(1))); return true; // 0x0030A3D4
            case 0x0E0: Sequel?.Invoke(_ahead = new(s.Int(0), Name: s.Text(1))); return true;
            case 0x0ED: Rest?.Invoke(s.Int(0), s.Int(1)); return true; // 0x0031C34C
            case 0x0EE: s.Answer(Rested?.Invoke(s.Int(0)) != false ? 1 : 0); return true; // 0x0031C314
            case 0x272: s.Answer(Selling?.Invoke(s.Int(0)) ?? 0); return true; // 0x002FEBB4
            case 0x258: s.Answer(Stat?.Invoke(s.Int(0)) ?? 0); return true; // 0x002F7BCC
            case 0x201: Joins?.Invoke(s.Int(0)); return true;
            case 0x057 or 0x0C6: Next = new(s.Int(0), Name: s.Text(1)); return true; // 0x002012EC, 0x002E289C
            case 0x036: Speak?.Invoke(s.Int(0)); return true; // 0x002CD910: aspetta solo che la voce sia caricata
            case 0x03A: return true; // 0x002D7ADC: nel gioco non fa niente
            case 0x043: return Talk(s, narrates: false, explains: true); // 0x001C291C
            case 0x044: // 0x001ED3F4: segna di averlo visto e lo proietta
                if (s.Elapsed == 0) { Flags.Add(0x800 + s.Int(0)); Movie = s.Int(0); }
                return Movie == null;
            case 0x04A: Next = new(s.Int(0), s.Int(1)); return true; // 0x001ED3C8
            case 0x050: // 0x002CDB6C
                if (s.Elapsed == 0) Naming = s.Int(0);
                return Naming == null;
            case 0x05E: // 0x001ECC08
                if (s.Elapsed == 0) Engage = new StageEngage();
                if (Engage is { Over: false }) return false;
                (Engage, Message, White, Curtain, _lifts) = (null, null, true, 1, 0); // il bianco resta: lo toglie chi viene dopo
                (White, Curtain, _lifts) = (true, 1, 0);
                return true;
            case 0x061: if (Quests.GetValueOrDefault(s.Int(0)) is { } given) Log.Give(given); else Log.Give(s.Int(0), begins: false); return true; // 0x002143B0
            case 0x031: // 0x0030A960, 0x00381CF0: arrivano tutti gli incarichi che quella bacheca può offrire adesso
                var fresh = Quests.Values.Where(q => !Log.Is(q.Number, 0) && Log.Offers(q, s.Int(0), Flags.Contains)).ToArray();
                foreach (var q in fresh) Log.Give(q);
                s.Answer(fresh.Length > 0 ? 1 : 0);
                return true;
            case 0x062: return Accept(s); // 0x00222F4C
            case 0x063: return Conclude(s); // 0x00213B24
            case 0x069: return Announce(s, 16, () => Log.Discard(s.Int(0))); // 0x002143CC
            case 0x064: s.Answer((s.Int(1) == All ? Fulfilled(s.Int(0)) : Log.Is(s.Int(0), s.Int(1))) ? 1 : 0); return true; // 0x002E291C
            case 0x065: return Present(s); // 0x002CDD1C
            case 0x067: return GiveUp(s);
            case 0x018: Log.Minds(s.Int(0), s.Int(1) == 1); return true; // 0x003492D8
            case 0x060: s.Answer(Log.Active); return true; // 0x00311328
            case 0x059: Hall = (s.Int(0), s.Int(1) != 0); return true; // 0x002FEB44
            case 0x032: Inside = s.Int(0); return true; // 0x00317F34: lo stesso locale di 059, ma senza menu
            case 0x033: Inside = null; return true; // 0x0031C3E0
            // La finestra delle voci, e le voci: lo script finisce lì, e a scegliere pensa la schermata.
            case 0x02D: s.Answer(Recalled); return true; // 0x002E28E8
            case 0x02C: return Offer(Options(s.Int(0)), s.Int(1)); // 0x001ECAD8
            case 0x0FD: return Deliver();
            case 0x0FE: return Offer(Patrons, Met); // 0x00222F18
            case 0x07D: Lean?.Invoke(unchecked((short)s.Int(0))); return true;
            case 0x082: return Tune(s.Int(0), 0, MusicYields); // 0x001C34AC
            case 0x083: return Tune(0, 0, MusicEnds); // 0x001C34CC
            case 0x0DD: Paused?.Invoke(); return true; // 0x002EF21C
            case 0x0DE: Resumed?.Invoke(); return true; // 0x0030A878
            case 0x085: Close ??= new CloseStage(Cuts); return true; // 0x00222134
            case 0x086: Close = null; _cards.Clear(); CloseTrembles.Start(0, 0); return true; // 0x002012AC
            case 0x087: Close?.Cut(s.Int(0), s.Int(1), s.Int(2)); return true; // 0x002D8818
            case 0x088: return Close is not { Flying: true };
            case 0x089: // 0x002D87E0
                Close ??= new CloseStage(Cuts);
                var back = Close.Add(0, s.Int(0));
                Close.Put(back, 0);
                return Bring(s, back);
            case 0x08A or 0x08C: return Drop(s.Int(0)); // 0x002EE9C8, 0x002FE184
            case 0x08B: Close ??= new CloseStage(Cuts); return Bring(s, Close.Add(s.Int(0), 0)); // 0x002EE9F8
            case 0x08D: if (Card(s.Int(0)) is { } put) Close?.Put(put, s.Int(1)); return true; // 0x002E231C
            // 0x0030A428. Su chi non si è ancora mai visto la richiesta si perde: sta caricando la prima faccia (misurato in Pocky, e005_01).
            case 0x08E: if (Card(s.Int(0)) is { Known: true } made) CloseStage.Face(made, s.Int(1), 1, 1); return true;
            case 0x0AE or 0x0AF: // 0x00310CB4, 0x0030A498
                int lasts = command == 0x0AE ? 10 : 20;
                if (s.Elapsed == 0 && Card(s.Int(0)) is { } fades)
                {
                    fades.Begin(command == 0x0AE ? CloseCard.Fades.Leave : CloseCard.Fades.Appear, lasts);
                    if (command == 0x0AF) fades.Hold = CloseCard.Holds.Follow;
                }
                return s.Elapsed >= lasts;
            case 0x093: return true;
            case 0x094: _pictures.Clear(); _figures.Clear(); Trembles.Start(0, 0); return true; // 0x001C3420: tutto lo strato, anche chi nessuno ha congedato
            case 0x095: _pictures.Add(new StagePicture(s.Int(0))); s.Answer(Handles + _pictures.Count - 1); return true; // 0x001A0F1C
            case 0x096: if (Picture(s.Int(0)) != null) _pictures[s.Int(0) - Handles] = null; return true;
            case 0x097: return Enlist(s, FigureKind.Standing); // 0x001AB7E8
            case 0x0A0: return Enlist(s, FigureKind.Standing, demon: true); // 0x00221F28: un demone, col disegno che ha in battaglia (0x002523D0)
            case 0x099: return Enlist(s, FigureKind.Bust, side: 1); // 0x001ED280
            case 0x09B: Sound?.Invoke(CallOpens); return Enlist(s, FigureKind.Call, side: 0); // 0x002F5F38
            case 0x09A when Figures.LastOrDefault(f => f.Kind is FigureKind.Bust or FigureKind.Call) is { Kind: FigureKind.Call } hangs: // 0x00211C50: aspetta che la finestra sia sparita
                if (!hangs.Leaves) Sound?.Invoke(CallCloses);
                (hangs.Pace, hangs.Leaves) = (-0.1f, true);
                return false;
            case 0x098 or 0x09A: // 0x001DCF20; 0x00211C50 vale per l'ultimo busto entrato
                if ((command == 0x098 ? Figure(s.Int(0)) : Figures.LastOrDefault(f => f.Kind == FigureKind.Bust)) is { } gone) (gone.Pace, gone.Leaves) = (-1 / 4f, true);
                return true;
            case 0x0A1 or 0x0A2: // 0x00211CE4, 0x00221EBC
                if (Picture(s.Int(0)) is { } shown) (shown.Alpha, shown.Pace) = Fade(s.Int(1), command == 0x0A1);
                return true;
            case 0x0A4 or 0x0A5:
                if (Figure(s.Int(0)) is { } someone) (someone.Alpha, someone.Pace) = Fade(s.Int(1), command == 0x0A4);
                return true;
            case 0x0A6 or 0x0B5: if (Figure(s.Int(0)) is { } unseen) (unseen.Alpha, unseen.Pace) = (0, 0); return true; // 0x001AB7C0, 0x001AB830
            case 0x0A3: if (Picture(s.Int(0)) is { } hidden) (hidden.Alpha, hidden.Pace) = (0, 0); return true;
            case 0x0A9 or 0x0AC: // 0x001ED2E4 e 0x002E226C: la seconda sta 15 unità più vicina
                _figures.Add(new StageFigure(s.Int(0), 0) { Aside = s.Float(1), Nearer = command == 0x0AC ? 15 : 0 });
                s.Answer(FigureHandles + _figures.Count - 1);
                return true;
            case 0x0AB or 0x0AD: // 0x00211D44, 0x002F5F60, 0x00317CDC: come 0A9 e 0AC, ma è un demone
                _figures.Add(new StageFigure(s.Int(0), 0) { Aside = s.Float(1), Nearer = command == 0x0AD ? 15 : 0, Demon = true });
                s.Answer(FigureHandles + _figures.Count - 1);
                return true;
            case 0x0D4: return true; // 0x0030A8AC: rilegge chi c'è sulla mappa dopo aver toccato le bandiere; noi lo guardiamo sempre
            case 0x0C0: return true; // 0x002CDB0C: finito l'evento si torna alla schermata della mappa, e ci siamo già
            case 0x010 or 0x011: return true; // 0x0020EAB0, 0x0020EA80: scritte per chi ha fatto il gioco
            case 0x0AA: if (Figure(s.Int(0)) is { } leaving) (leaving.Pace, leaving.Leaves) = (-1 / 4f, true); return true; // 0x00211DF4
            case 0x0B0: Light(null); return true; // 0x001A0F4C
            case 0x0B3: // 0x00211D8C
                if (Figure(s.Int(0)) is { } coming) (coming.Alpha, coming.Pace) = s.Int(1) == 0 ? (1f, 0f) : (0f, 1f / s.Int(1));
                return true;
            case 0x07E: s.Answer(Leaning() <= -Sworn ? 1 : 0); return true; // 0x002D8854, 0x0024DE30: ormai dalla parte del caos
            case 0x07F: s.Answer(Leaning() >= Sworn ? 1 : 0); return true; // 0x00222198: o da quella della legge
            case 0x07C: s.Answer(Leaning() switch { >= 9 => 1, <= -9 => 2, _ => 0 }); return true; // 0x002F6000, 0x00247344: verso la legge, verso il caos, nessuno dei due
            // Senza niente da vedere: 02B azzera tre contatori di appoggio (0x002D8B40), 279 dice a chi carica che la musica è già partita (0x0031074C), 091 accende un segno sui busti (0x0031C1AC).
            case 0x02B or 0x279 or 0x091: return true;
            case 0x0A8 or 0x09F: // 0x003289A8, 0x0032405C: un primo piano compare tutto nero, e poi prende luce
                if (s.Elapsed == 0 && Card(s.Int(0)) is { } looms) looms.Begin(command == 0x0A8 ? CloseCard.Fades.Loom : CloseCard.Fades.Kindle, s.Int(1) > 0 ? s.Int(1) : 120);
                return s.Elapsed >= s.Int(1);
            case 0x0B4: // 0x00222034: l'inverso, e la figura resta: la toglie un altro comando
                if (Figure(s.Int(0)) is { } dimming) (dimming.Alpha, dimming.Pace) = s.Int(1) == 0 ? (0f, 0f) : (1f, -1f / s.Int(1));
                return true;
            case 0x0B6: // 0x002F5FA8; quando è pronta la scena alza da sola il sipario, bianco, in 10 passi (0x00205148)
                if (SceneReady?.Invoke() == false) return false;
                Scene = White = true;
                _lifts = 1 / 10f;
                return true;
            case 0x0B7: Scene = false; return true; // 0x002E22B4
            case 0x0F7: Market = (s.Int(1), s.Int(0) == 1); return true; // prima il tipo, poi il numero
            case 0x0F8: Town = (null, 0); return true; // 0x0030A914
            case 0x0F9: Town = (s.Int(0), s.Int(1)); return true; // 0x002F6294
            case 0x0FA: Reply = s.Int(0); return true;
            case 0x0C1 or 0x0CA or 0x0C2 or 0x0CC: Travel = (s.Int(0), s.Int(1), s.Int(2)); return true; // 0x00212258, 0x002CDAC0, 0x002D8CF8, 0x00222838
            // Sulla mappa del mondo: il buio se si sta per partire (0C9), i suoni da tenere pronti (0E1).
            case 0x0C9: return true; // 0x002D8D4C: si torna a camminare, e ci siamo già
            case 0x0E1: Acquaints?.Invoke((uint)s.Int(0)); return true; // 0x00201678
            // Dove si arriva: se lo schermo si riapre da sé, che da noi è sempre lo script a dire, e se la mappa può cominciare la sua musica.
            case 0x0E6: Unsung = s.Int(1) == 0; return true; // 0x003240F4, letto a 0x0027D398
            case 0x0E9: Fly?.Invoke((s.Int(0), s.Int(1)), (s.Int(2), s.Int(3))); return true; // 0x001E2384
            case 0x0EA: return Flying?.Invoke() != true; // 0x00310D00
            case 0x0EB: Land?.Invoke(s.Int(0), s.Int(1)); return true; // 0x002D1AE8
            case 0x0EC: Token?.Invoke(s.Int(0) + 1); return true; // 0x00317ED8
            case 0x0C8: OnArrival = (s.Int(0), s.Text(1) ?? ""); return true; // 0x002EEEB4
            case 0x0D1: View = (new Vector3(s.Int(0), s.Int(1), s.Int(2)), s.Int(3)); return true; // 0x002EEF44
            case 0x0D9: // 0x003110AC: aspetta che i segni della mappa se ne vadano; 12 passi la prima volta, poi 9 (misurato)
                if (s.Elapsed < (_settled ? 9 : 12)) return false;
                _settled = true;
                return true;
            case 0x0DA: Pose = s.Int(0) == 0 && s.Int(1) == 0 ? null : (s.Int(0), s.Int(1)); return true; // 0x002F463C
            case 0x0DF: Charts?.Invoke(s.Int(0), s.Int(1)); return true; // 0x002E2808
            case 0x0E8: return true; // 0x002FE924: il racconto si prende lo schermo di sotto, mappina e tasti (0x002B8B78 è la barra dei tasti, non un suono); qui non c'è
            // La posa dopo un racconto (0D8) da noi la rimette la mappa.
            case 0x0C5: Camps = true; return true; // 0x002EEB2C
            case 0x0D8: return true;
            // 0x002FB4C0, 0x00316FFC: un'immagine ferma davanti a tutto comincia a tessersi (0x0027605C, 0x0031EC60); sotto, lo script fa buio e porta via le figure, e la battaglia affiora da lì.
            // 030 ferma la sola mappa, con chi ci sta sopra ma senza fondale, busti e finestre; 275 tutto ciò che si vede (il segno a +0xF99: 0x0010A340 copia lo schermo prima della scena,
            // 0x0010B1B4 dopo. Visto in Pocky: e263_06 torna di colpo sulla mappa, e226_01 resta sulle sue statue).
            case 0x030 or 0x275:
                if (s.Elapsed == 1) { Sound?.Invoke(0x1000184); Weaves?.Invoke(command == 0x275); }
                return s.Elapsed >= 3;
            case 0x0D0 or 0x0D6 or 0x04B: Sequel?.Invoke(_ahead); _ahead = null; Defy(command, s.Int(0)); return true; // 0x00222174
            case 0x045 or 0x0CF: Sequel?.Invoke(new(s.Int(1), s.Int(2))); Defy(command, s.Int(0)); return true; // 0x00211E54
            case 0x076: if (Log.Active != 0) Log.Escorted = (s.Int(0), int.MaxValue); return true; // 0x0030A98C: arriva intero, quanti PV ha lo sa la sua scheda
            case 0x077: Log.Escorted = null; return true; // 0x0030A97C
            case 0x078: for (int i = 0; i < 3; i++) if (s.Int(i) != 0 && !Beside.Contains(3 + i)) Beside.Add(3 + i); return true; // 0x003112B4
            case 0x079: Beside.Clear(); return true; // 0x002563D4
            case 0x07A: if (s.Int(0) is var who && !Beside.Contains(who) && Beside.Count < 3) Beside.Add(who); return true; // 0x00245414: Merkabah (92) e Lucifer (93), prima dell'ultima battaglia
            case 0x0C4: Ambush?.Invoke(s.Int(0)); return true; // 0x002EF274
            case 0x0E2: Place?.Invoke(s.Int(0), s.Int(1), s.Int(2)); return true; // 0x002D4DAC
            case 0x0E3: Filmed = (s.Int(0), s.Int(1)); return true; // 0x002DF524
            case 0x0E4: return Filming?.Invoke() != true; // 0x00307964
            case 0x0E5: Filmed = null; return true; // 0x002DF484
            case 0x0E7: return Examine(s); // 0x002EEEEC
            case 0x0C7: OnArrival = (s.Int(0), s.Text(1) ?? ""); return true; // 0x0031C380
            case 0x260 when Battle != null: return Talk(s, narrates: false, explains: true, shade: 0); // 0x002210B0
            default: if (Battle?.Run(command, s) is { } done) return done; Unknown.Add(command); Puzzled?.Invoke(command, s.Name, s.Index); return true;
        }
    }
}
