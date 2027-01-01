using System;

namespace Burroughs.Events;

/// <summary>
/// I battiti delle schermate: che cosa sale, scende o si accende, e in quanti passi. Nel gioco sono tabelle dentro il codice, una
/// per schermata, che 0x002C32F8 prende e 0x002BF9F0 fa avanzare; <c>attrezzi/moti.py</c> le stampa tutte. Un tratto di N passi ne
/// occupa N+1: l'ultimo valore si vede, e il tratto dopo ricomincia dal suo primo.
/// </summary>
public static class Beats
{
    /// <summary>Un compagno cade: la croce e il ritratto scuro arrivano 33 passi dopo il colpo, 25 se la vita se la prende chi tratta (0x002508C0).</summary>
    public const int CrossComes = 33, CrossSoon = 25;
    private const int SeatFades = 20, EmptyComes = 5;
    /// <summary>
    /// Swap, Sabbatma e Invitation, contando dall'etichetta: chi lascia il posto scende dopo 23 passi e il cerchio si apre 21 dopo; su un posto già vuoto si apre dopo 12.
    /// Dal cerchio, il turno passa dopo 32; da un posto lasciato vuoto dopo 12. L'icona si spende al quarto. Misurati in Pocky, funzione non trovata.
    /// </summary>
    public const int SeatLeaves = 23, CircleFollows = 21, CircleOpens = 12, TurnFollows = 32, TurnAfterReturn = 12, SwapSpends = 4;
    /// <summary>
    /// La fusione a metà battaglia, contando da quando si è scelto il posto (misurati in Pocky; il cerchio comincia all'ottavo in 0x001C7620): l'icona si spende, il pannello
    /// esce, i genitori cominciano a sfumare, il posto del figlio scende, e il cerchio si apre dopo l'etichetta "Summon". Se il figlio resta in riserva il turno passa a MeltLeft.
    /// </summary>
    public const int MeltLabel = 2, MeltCircle = 8, MeltSpends = 13, MeltCloses = 45, ParentsFade = 47, SeatSinks = 78, SinkCircle = 18, MeltLeft = 94;
    /// <summary>Il cerchio verde, due strati: quanto si vedono, e quanto è grande il primo (0x00402AA0, moti 3 e 4). L'altro cresce e resta com'è.</summary>
    public static (float Seen, float First, float Second) Melting(int step) => step < 0 || step > 33 ? (0, 0, 0)
        : step <= 8 ? (step / 8f, step / 8f, step / 8f) : (1 - (step - 9) / 24f, 1 + 0.5f * (step - 9) / 24f, 1);
    /// <summary>Quanto si fa buio il pannello intanto (misurato).</summary>
    public static float MeltDark(int step) => Math.Min(Math.Clamp((step - 2) / 10f, 0, 1), Math.Clamp((MeltCloses - step) / 9f, 0, 1));
    private const int Rises = 7, EmptyBack = 7;
    /// <summary>Un riquadro che scende: di quanto, in parti della sua altezza, e quanto si vede. Sei passi, un settimo l'uno.</summary>
    public static (float Down, float Seen) SeatDown(int step) => step < 0 ? (0, 1) : step > 5 ? (1, 0) : ((step + 1) / 7f, step switch { < 3 => 1, 3 => 0.6f, 4 => 0.3f, _ => 0.1f });
    /// <summary>E uno che sale dentro il cerchio: lo stesso al contrario, da due passi dopo che si è aperto.</summary>
    public static (float Down, float Seen) SeatUp(int step) => SeatDown(Rises - step);
    /// <summary>EMPTY che prende il posto di chi è tornato in riserva: scende al suo posto, e subito dopo è fermo.</summary>
    public static (float Down, float Seen) SeatEmpties(int step) => step < EmptyBack ? SeatDown(step) : (0, 1);
    public static bool SeatStill(int step) => step > Rises;
    /// <summary>Quanto si vede il riquadro di chi è caduto, contando dalla croce: se ne va in venti passi. Misurato in Pocky; Flynn invece resta.</summary>
    public static float Fallen(int step) => Math.Clamp(1 - step / (float)SeatFades, 0, 1);
    /// <summary>E quanto si vede la scritta EMPTY che ne prende il posto.</summary>
    public static float Emptied(int step) => Math.Clamp((step - SeatFades) / (float)EmptyComes, 0, 1);

    /// <summary>Come <see cref="Wave"/>, ma una volta sola: prima sta all'inizio, dopo resta alla fine.</summary>
    public static float Once(int step, params (float From, float To, int Steps)[] legs)
    {
        int round = -1;
        foreach (var leg in legs) round += leg.Steps + 1;
        return Wave(Math.Clamp(step, 0, round), legs);
    }

    /// <summary>A che punto è un giro di tratti, che ricomincia da capo.</summary>
    public static float Wave(int step, params (float From, float To, int Steps)[] legs)
    {
        int round = 0;
        foreach (var leg in legs) round += leg.Steps + 1;
        step = (step % round + round) % round;
        foreach (var (from, to, steps) in legs)
        {
            if (step <= steps) return from + (to - from) * step / steps;
            step -= steps + 1;
        }
        return legs[^1].To;
    }

    /// <summary>Il cursore, in tutte le schermate: da pieno a metà in 20 passi, e ritorno in 40 (0x0028A688, gruppo 2; uguale in altre otto tabelle).</summary>
    public static float Cursor(int step) => Wave(step, (1, 0.5f, 20), (0.5f, 1, 40));

    /// <summary>La luce del pulsante scelto in una striscia: si somma al suo colore (0x0028A688, gruppo 1).</summary>
    /// <summary>Lo schermo di sotto si spegne mentre tocca a chi si porta, e quando la sua candela si consuma: un nero che scende in quattro passi, resta e risale. Dura uguale nei due casi (misurato in Pocky, funzione non trovata).</summary>
    public const int HushLasts = 39;
    public static float Hush(int step) => 0.507f * Math.Clamp(Math.Min(step, HushLasts + 4 - step), 0, 4) / 4;

    private static readonly int[] _strides = { 95, 65, 40, 20, 5, 0 };
    /// <summary>Il ritratto di chi si porta, mentre tocca a lui: quanto è lontano dal suo posto. Entra da destra rallentando (misurato in Pocky) ed esce a sinistra di 80 punti a passo (moto 6 di 0x003AD98C). Null se non c'è.</summary>
    public static (int Away, float Seen)? Bust(int step) => step switch
    {
        < 5 or > HushLasts + 5 => null,
        > HushLasts => (-80 * (step - HushLasts), 1 - (step - HushLasts) / 5f),
        _ => (_strides[Math.Min(step - 5, _strides.Length - 1)], 1),
    };

    public static float Lit(int step) => Wave(step, (0, 0.8f, 20), (0.8f, 0, 40));

    /// <summary>
    /// Di quanti pixel è salito il pulsante scelto: tre in 6 passi, e torna giù in 9 (stesso gruppo). Il gioco conta in
    /// 4096esimi e tronca: rifatto uguale, perché così i pixel cadono negli stessi passi.
    /// </summary>
    public static int Lift(int step)
    {
        step = (step % 17 + 17) % 17;
        return -(step <= 6 ? step * (-3 * 4096 / 6) : -3 * 4096 + (step - 7) * (3 * 4096 / 9)) switch { var up => up + 4095 >> 12 };
    }

    /// <summary>
    /// Dove sta la luce che corre sotto la riga scelta: da 300 a -60 in 40 passi, da destra a sinistra (0x0028A688, posizione 8;
    /// uguale in 0x0026A02C). Fuori dalla riga non si vede.
    /// </summary>
    public static int Shine(int step) => 300 - 9 * ((step % 41 + 41) % 41);

    /// <summary>Come <see cref="Shine"/>, dove la riga è larga la metà (0x002D931C, posizione 5).</summary>
    public static int ShortShine(int step) => 180 - 6 * ((step % 41 + 41) % 41);

    /// <summary>La stessa luce negli elenchi della battaglia: da 230 a 0 (0x00199A94, posizione 6). Il suo ritaglio parte 57 pixel più a sinistra.</summary>
    public static int BattleShine(int step) => 230 - (int)(5.75f * ((step % 41 + 41) % 41));

    /// <summary>
    /// I pulsanti della battaglia entrano da destra, coi tempi delle finestre dei messaggi: prima la loro fascia, poi uno per
    /// passo (0x00199A94, gruppo 0: 320 pixel in otto passi; gli scarti e il ritardo misurati in Pocky). 0: è al suo posto.
    /// </summary>
    public static int Enters(int step, int button) => StageChoice.Comes[Math.Clamp(step - 1 - button, 0, StageChoice.Comes.Length - 1)];

    /// <summary>Dopo quanti passi sono entrati tutti, e il primo si accende.</summary>
    public static int Entered(int buttons) => StageChoice.Comes.Length - 1 + buttons;

    /// <summary>Una riga dell'elenco che compare: quattro passi, e ognuna comincia uno dopo quella di sopra (stessa tabella, opacità 1; ritardo misurato).</summary>
    public static float Row(int step, int row) => Math.Clamp((step - row) / 4f, 0, 1);

    /// <summary>Dopo quanti passi l'elenco è tutto visibile: solo allora una riga risulta scelta, e i tasti rispondono.</summary>
    public static int Listed(int rows) => 4 + Math.Max(0, rows - 1);

    /// <summary>La cornice del posto scelto nella squadra, nel menu del campo (0x0028BA60, gruppo 2).</summary>
    public static float Seat(int step) => Wave(step, (0.5f, 1, 10), (1, 0.5f, 20));

    /// <summary>"Fusing", mentre si aspetta (0x0028C2A8, gruppo 4). Che sia questo gruppo è dedotto: è l'unico di quella schermata che va e viene.</summary>
    public static float Fusing(int step) => Wave(step, (0, 1, 20), (1, 0, 10));

    /// <summary>Quanto bianco si somma al nemico mirato: su in 15 passi e giù in 15 (misurato, funzione non trovata: non è in queste tabelle).</summary>
    public static float Aimed(int step) => 1 - Math.Abs((step % 30 + 30) % 30 - 15) / 15f;

    /// <summary>Quale dei due disegni ha il segno sul nemico mirato: sedici passi l'uno (0x002E8294).</summary>
    public static int Sign(int step) => (step % 32 + 32) % 32 / 16;

    /// <summary>La posa della figurina nelle icone del turno: due, otto passi l'una (0x001F4FC4).</summary>
    public static int Pose(int step) => (step % 18 + 18) % 18 / 9;

    /// <summary>Un'icona del turno che entra: il rombo, il bagliore che cresce e svanisce, l'alone che si apre, la figurina e se è ancora ferma nella sua terza posa.</summary>
    public readonly record struct IconEntry(float Rhomb, float GlowScale, float Glow, float RingScale, float Ring, bool Figure, bool Still);

    /// <summary>Quanti passi separano un'icona dalla prossima, quando comincia un turno (0x001F54A8).</summary>
    public const int IconEvery = 2;

    /// <summary>
    /// Le icone entrano una per volta (0x00206204, 0x001F5494): il rombo da zero in 4 passi (gruppo 2), due passi dopo il bagliore (gruppo 5), altri due e c'è
    /// la figurina, con l'alone che raddoppia e sparisce (gruppi 1 e 3). Finito l'alone la figurina comincia a muoversi.
    /// </summary>
    /// <param name="age">1 al primo passo in cui si vede.</param>
    public static IconEntry IconEnters(int age)
    {
        int glow = age - 2, ring = age - 4;
        var (light, wide) = glow is < 1 or > 19 ? (0, 0) : (glow <= 2 ? glow / 2f : 1 - (glow - 3) / 16f, glow <= 4 ? glow / 4f : 1 + (glow - 5) / 14f);
        return new(Math.Clamp(age / 4f, 0, 1), wide, light, ring is < 1 or > 3 ? 0 : 1 + ring / 4f, ring is < 1 or > 3 ? 0 : 1 - ring / 4f, ring >= 1, ring <= 4);
    }

    /// <summary>La stessa fra un passo e il prossimo. La figurina compare e si muove ai passi interi.</summary>
    public static IconEntry IconEnters(double age)
    {
        int step = (int)Math.Floor(age);
        float share = (float)(age - step);
        var (a, b) = (IconEnters(step), IconEnters(step + 1));
        float Mix(float x, float y) => x + (y - x) * share;
        return a with { Rhomb = Mix(a.Rhomb, b.Rhomb), GlowScale = b.Glow > 0 ? Mix(a.GlowScale, b.GlowScale) : a.GlowScale, Glow = Mix(a.Glow, b.Glow), RingScale = a.Ring > 0 && b.Ring > 0 ? Mix(a.RingScale, b.RingScale) : a.RingScale, Ring = a.Ring > 0 ? Mix(a.Ring, b.Ring) : 0 };
    }

    /// <summary>
    /// Di quanto è fuori, in diagonale, la striscia col nome di chi tocca: entra in quattro passi, uno dopo la prima icona, e se ne va allo stesso modo sette
    /// passi prima che entri la prossima. Misurato in Pocky al pixel; la funzione che la muove non l'ho trovata (0x001E1000 è la fascia grande).
    /// </summary>
    public const int RibbonLeaves = 7, RibbonTakes = 4;
    public static (float X, float Y) RibbonOut(float steps) => (12.7f * Math.Clamp(steps, 0, RibbonTakes), -13f * Math.Clamp(steps, 0, RibbonTakes));

    /// <summary>
    /// Finito un discorso a battaglia in corso: dopo quanti passi torna il menu, o comincia l'altro turno se le icone sono finite, e quando se ne va la striscia, che torna per
    /// quello. <c>OpeningMenu</c>: all'apertura, dalla prima icona al menu. Misurati in Pocky con il Minotaur (incontro 8, Flynn solo); chi li conta non l'ho trovato.
    /// </summary>
    public const int SceneReturns = 9, SceneTurns = 14, SceneRibbon = 4, OpeningMenu = 4;

    /// <summary>Il velo sopra una mezza icona (0x001F4FC4, gruppo 6).</summary>
    public static float HalfVeil(int step) => Wave(step, (1, 0.5f, 15), (0.5f, 1, 15));

    /// <summary>Ogni quanti passi una mezza icona manda il suo anello, e per quanti il rombo mostra l'altro disegno (0x001F5CB8).</summary>
    public const int HalfRound = 32, HalfGlows = 15;

    /// <summary>
    /// Il lampo di un'icona che diventa mezza: arriva grande dodici volte, in 8 passi, e sparisce in 32 girando, prima svelto e poi
    /// piano (0x001F4FC4, gruppo 10; i giri in 0x001F5680). Al passo 14 l'icona prende l'aspetto di una mezza.
    /// </summary>
    public const int HalfStarts = 14;
    public static (float Scale, float Light, float Turn) HalfFlash(int step) => step is < 0 or > 37 ? default
        : (step <= 8 ? 12 - 11 * step / 8f : 1, step <= 4 ? step / 4f : 1 - (step - 5) / 32f, MathF.PI / 16 * Math.Min(step, 9) + MathF.PI / 64 * Math.Max(step - 9, 0));

    /// <summary>L'anello di una mezza icona: si allarga da 0,9 a 2 mentre sparisce, in 20 passi (gruppo 11). Con luce 0 non c'è.</summary>
    public static (float Scale, float Light) HalfRing(int step)
    {
        int at = (step % HalfRound + HalfRound) % HalfRound - 1;
        return at is < 0 or > 20 ? (0, 0) : (0.9f + 1.1f * at / 20, 1 - at / 20f);
    }

    /// <summary>I passi fra la scelta e il puntatore sul nemico: misurati in Pocky.</summary>
    public const int AimWaits = 6;
    private const int TagOpens = 4;

    /// <summary>Un tasto della striscia in fondo che rientra: quanto sta più in basso e quanto si vede. Sale di 21 in tre passi, scende di 3 nel quarto (0x0028DA74, moto 0).</summary>
    public static (int Low, float Seen) Keyed(int step) => step <= 0 ? (18, 0) : (step >= 4 ? 0 : 18 - 7 * step, Math.Min(1, step / 4f));

    /// <summary>Lo stesso tasto quando la striscia se ne va: si alza di 3 per due passi, cade e sparisce. Misurato in Pocky dopo "Load complete."; quanto si vede è a occhio.</summary>
    public static (int Low, float Seen) Dropped(int step) => step switch { < 0 => (0, 1), < 2 => (-3, 0.75f), 2 => (4, 0.5f), 3 => (11, 0.25f), _ => (18, 0) };

    /// <summary>Quanta strada della targhetta si vede, dal corpo in fuori: un quarto a passo (0x003429C8).</summary>
    public static float TagShown(int step) => Math.Clamp((step + 1) / (float)TagOpens, 0, 1);

    /// <summary>La targhetta del bersaglio scende di 3 pixel e risale, in 40 passi, dopo i 4 in cui si apre (0x00342B54, 0x003428A4).</summary>
    public static float Sway(int step) => step < 4 ? 0 : (step - 4) % 40 is var t && t < 20 ? 3 * t / 20f : 3 - 3 * (t - 20) / 20f;

    /// <summary>
    /// Il segno sul corpo di chi si mira (0x00342B54), in ritagli di buttleup: "?" se non lo si conosce, "!" se è debole (spento, se sorride: non
    /// darebbe icone), la croce se annulla (1), riflette (3) o assorbe (4), grigia se chi attacca perfora. Se no un punto, rosso sotto il 20% dei PV.
    /// Con la croce c'è anche il segno di che cosa fa.
    /// </summary>
    public static (int Mark, int? Word) Aim(bool known, int kind, bool pierced, bool smirking, bool low, int step) => !known ? (115 + Sign(step), null) : kind switch
    {
        2 => ((smirking ? 122 : 113) + Sign(step), null),
        1 => ((pierced ? 124 : 117) + Sign(step), 119),
        3 => (117 + Sign(step), 120),
        4 => ((pierced ? 124 : 117) + Sign(step), 121),
        _ => (low ? 52 : 51, null),
    };

    /// <summary>L'anello attorno a chi con Tetrakarn o Makarakarn rifletterebbe il colpo scelto (0x0032B72C, avanza a 0x003428A4): quanto si vede e di quanti gradi è girato lo spicchio di luce.</summary>
    public static (float Light, int Turn) Shield(int step) => (Math.Abs(step % 30 - 15) / 15f, step * 12 % 360);
}
