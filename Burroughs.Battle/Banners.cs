using System;
using System.Collections.Generic;

namespace Burroughs.Battle;

/// <summary>
/// I tempi delle scritte che dicono di chi è il turno e che cosa sta facendo, in passi da un trentesimo. Misurati in Pocky a ogni passo:
/// il punto del programma che le muove non è stato trovato. I disegni sono i ritagli 41-50 e 126-127 di tex/buttleup.
/// </summary>
public static class Banners
{
    /// <summary>La fascia dura 48 passi; quando comincia a svanire, dopo 40, tocca già a noi. I nemici non aspettano: agiscono con la fascia ancora aperta.</summary>
    public const int BandLasts = 48, BandHolds = 40, TheyWait = 20 - LabelComes;

    /// <param name="Height">Quanto è aperta, dal centro.</param>
    /// <param name="Alpha">Il colore pieno.</param>
    /// <param name="Words">La scritta, bucata in una striscia nera: quanto si vede, quanto è alta e di quanto è ancora a destra.</param>
    /// <param name="Glow">Il lampo che la attraversa: dove sta il centro, da 0 a 400, e di quanto è stirato. Null se non c'è.</param>
    public readonly record struct Band(float Height, float Alpha, (float Alpha, float Height, float Shift) Words, (float At, float Wide)? Glow);

    /// <summary>La fascia al passo <paramref name="step"/>, da uno.</summary>
    public static Band? BandAt(int step)
    {
        if (step is < 1 or > BandLasts) return null;
        float gone = Math.Clamp((BandLasts - step) / (float)(BandLasts - BandHolds), 0, 1);
        int words = Math.Clamp(step - 8, 0, 3);
        return new Band(Math.Min(1, (step + 1) / 8f), Math.Min(1, step / 7f) * gone,
            (words / 3f * gone, words switch { 0 => 0, 1 => 0.5f, 2 => 0.75f, _ => 1 }, words == 3 ? 0 : 200),
            step is >= 14 and <= 24 ? (200 + 50 * (step - 19), 3 - Math.Abs(step - 19) * 0.35f) : null);
    }

    /// <summary>La fascia fra un passo e il prossimo, per chi la vuole più fluida del gioco. La scritta arriva di colpo anche qui.</summary>
    public static Band? BandBetween(int step, float share)
    {
        if (share <= 0 || BandAt(step) is not { } a || BandAt(step + 1) is not { } b) return BandAt(step);
        float Mix(float x, float y) => x + (y - x) * share;
        return new Band(Mix(a.Height, b.Height), Mix(a.Alpha, b.Alpha),
            a.Words.Alpha > 0 ? (Mix(a.Words.Alpha, b.Words.Alpha), Mix(a.Words.Height, b.Words.Height), b.Words.Shift < a.Words.Shift ? a.Words.Shift : Mix(a.Words.Shift, b.Words.Shift)) : a.Words,
            a.Glow is { } from && b.Glow is { } to ? (Mix(from.At, to.At), Mix(from.Wide, to.Wide)) : a.Glow);
    }
    /// <summary>L'etichetta con il nome dell'azione: salta fuori un po' più grande e si assesta. Misura e trasparenza.</summary>
    public static (float Scale, float Alpha) LabelIn(int step) => step switch { < 1 => (0, 0), 1 => (0.86f, 0.15f), 2 => (0.94f, 0.8f), 3 => (1.02f, 1), 4 or 5 => (1.1f, 1), _ => (1, 1) };

    public const int LabelLeaves = 3;
    public static (float Scale, float Alpha) LabelOut(int step) => step switch { <= 1 => (1.1f, 1), 2 => (1.1f, 0.9f), 3 => (0.98f, 0.6f), _ => (0, 0) };

    /// <summary>
    /// Il bordo rosso di quando i nemici cominciano per primi: sale in otto passi, si ferma, dal dodicesimo si accende di più. Il primo
    /// strato copre, il secondo si somma.
    /// </summary>
    public static (float Cover, float Add) AlarmIn(int step) => (Math.Clamp(step / 8f, 0, 1) * 0.64f, Math.Clamp((step - 12) / 6f, 0, 1) * 0.5f);
    public const int AlarmLeaves = 6;
    /// <summary>Quanto resta la scritta di chi ha cominciato, se nessuno agisce prima (0x003AE3E0).</summary>
    public const int BeatenStays = 40;

    /// <summary>
    /// Quanto dura l'avviso d'inizio; quanto resta l'etichetta; e quanti passi dopo l'inizio della regia compare, per loro e per noi (misurato con una
    /// foto sola per partita, che non ritarda le altre: War Cry suona al passo 20, 17 dopo l'etichetta). Quando arriva il colpo lo dice la regia (<see cref="Burroughs.Formats.Staging"/>).
    /// </summary>
    public const int Warns = 16, LabelStays = 42, LabelComes = 2;

    /// <summary>Se cominciano loro, quanti passi dopo l'allarme parte il tema: nove prima dell'etichetta del primo colpo (misurato in Pocky, `primo.py tema`).</summary>
    public const int TuneWarns = Warns - 9;

    /// <summary>
    /// Misurati in Pocky fotogramma per fotogramma, su attacchi e Zan: il numero del danno resta 25 passi, e negli ultimi 7 svanisce; dal danno alla fascia del
    /// turno dopo ne passano 36; un nemico che ne segue un altro ne aspetta altri 7; e da quando si conferma alla nostra etichetta, 11.
    /// </summary>
    /// <summary>Quanto sono grandi le cifre nei primi passi: nascono piccole, sbordano e si assestano.</summary>
    public static readonly IReadOnlyList<float> Grown = new[] { 0.33f, 0.78f, 1.07f, 1.45f, 1.36f, 1.24f, 1.12f, 1 };
    /// <summary>Di quanti pixel sono ancora a destra HP e DAMAGE, che scivolano al loro posto.</summary>
    public static readonly IReadOnlyList<float> Late = new[] { 16, 15, 12, 10, 7, 4.5f, 1.5f, 0 };
    /// <summary>Quanti passi dopo il loro comando si cominciano a vedere il numero e la parola (misurato in Pocky leggendo la coda dei comandi: 0x00344390 e 0x00345690).</summary>
    public const int NumberComes = 4, WordComes = 7;
    /// <summary>Quanti passi dopo i PV compaiono i PM, e dopo l'ultimo numero ciò che torna a chi prosciuga (misurato; il secondo anche in 0x003CEBD4).</summary>
    public const int MpAfter = 12, BackAfter = 10;
    /// <summary>Quanto è grande la parola nei primi passi: nasce larga e si stringe (misurato).</summary>
    public static readonly IReadOnlyList<float> Shrunk = new[] { 1.72f, 1.55f, 1.23f, 1 };
    /// <summary>
    /// Con la battaglia automatica le azioni sono brevi (bandiera 0x80 delle sequenze, 0x003D3DD4): niente effetto, etichetta, numeri né primo piano. In passi, misurati in Pocky:
    /// quanto si aspetta prima, poi da quando si tira l'esito il suono di chi cade, la figura che sparisce, lo Smirk sul ritratto e la telecamera dal lato del prossimo. In tutto 21 passi.
    /// </summary>
    public const int BriefWaits = 4, BriefTheirs = 5, BriefFalls = 5, BriefGone = 9, BriefGrins = 10, BriefEnds = 17, BriefTheirEnd = 11;
    /// <summary>Un ospite in automatica: quanto aspetta prima del colpo, contando da quando la sua finestrella si accende, e quanto dopo (misurato con Walter).</summary>
    public const int BriefGuestWaits = 9, BriefGuestEnds = 12;
    /// <summary>Quanto si allunga un'azione breve secondo com'è andata (misurato in Pocky cambiando le resistenze del Minotaur). Di chi si porta, annullato, tre passi meno.</summary>
    public static int BriefMore(Outcome outcome, bool guest) => outcome switch { Outcome.Blocked => guest ? 17 : 20, Outcome.Reflected => 3, Outcome.Absorbed => 2, Outcome.Missed => -1, _ => 0 };
    /// <summary>Il suono delle icone perse in più, passi dal colpo: mancato, annullato, riflesso, assorbito (0x0026C22C, 0x0026C2B4). In automatica tace.</summary>
    public const int CostlyWaits = 5;
    /// <summary>Dall'ultima azione breve nostra alla fascia del turno loro, e dalla fascia alla prima decisione.</summary>
    public const int BriefTurns = 6, BriefDecides = 4;
    /// <summary>Lo stesso al contrario: la fascia nostra aspetta che la loro sia passata.</summary>
    public const int BriefReturns = 31, BriefBegins = 10;
    public const int NumberStays = 25, NumberFades = 7, Settles = 36, TheyFollow = 7 - LabelComes, WeWait = 11 - LabelComes;

    /// <summary>L'icona spesa: raddoppia, poi si stringe e sparisce. Comincia sei passi dopo il colpo.</summary>
    public const int IconWaits = 6;
    /// <summary>Le icone che diventano mezze lo dicono quando cominciano (0x001E0CDC).</summary>
    public const int HalfSound = 0x173;
    public static float SpentIcon(int step) => step switch { <= 0 => 1, <= 4 => 1 + step * 0.25f, 5 => 2, < 9 => 2 - (step - 5) * 0.5f, _ => 0 };

    /// <summary>Mentre un nemico agisce, o viene colpito, gli altri restano a metà luce; ci arrivano e ne escono in sei passi.</summary>
    public const float Aside = 0.53f;
    public const int AsideTakes = 6;
}
