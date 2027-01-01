using System;

namespace Burroughs.Events;

/// <summary>
/// Chi perde una battaglia si ritrova sul fiume, davanti a Caronte (battle/gameover). Pagandolo si torna a prima della battaglia, e la parcella
/// resta come debito: la riscuote appena si torna. La seconda volta c'è invece level_event, che rimanda indietro senza chiedere niente.
/// </summary>
public static class Charon
{
    /// <summary>Le bandiere: lo si è già incontrato, i due carcerieri hanno già parlato, gli si è parlato di altre monete.</summary>
    public const int Met = 1057, Warned = 1367, Coins = 1320;
    /// <summary>Dopo un'ora di gioco ha qualcosa in più da dire (234).</summary>
    public const int LongPlay = 3600;
    /// <summary>Lui, fra i demoni.</summary>
    public const int Ferryman = 1080;

    /// <summary>
    /// Quando si presenta a riscuotere (Result.bf), appena tornati dalla sconfitta, sulla mappa: se i soldi non bastano lascia il debito (0x001B67B8,
    /// 0x001B81BC; visto in Pocky).
    /// </summary>
    /// <returns>La procedura, o niente.</returns>
    public static string? Collects(int debt, bool coins) => debt != 0 || coins ? "ProcCharonRequestFirst" : null;

    /// <summary>
    /// Poi torna in fondo alla prima schermata dei risultati che trova abbastanza Macca, dopo i livelli di tutti (0x0018F0CC, stato 20 di 0x00296A18): vale dopo
    /// una battaglia, un incarico e una fusione.
    /// </summary>
    public static string? Settles(int debt, int macca) => debt != 0 && macca >= debt ? "ProcCharonRequestSecond" : null;

    /// <summary>
    /// Quanto chiede (0x003BF674): livello^2,5 + 80 × livello, fino al doppio dopo due ore di gioco, per il fattore della difficoltà (nona colonna di
    /// 0x00439AE8: 1, 0,5 e 3).
    /// </summary>
    public static int Price(int level, int seconds, float factor = 1)
    {
        float minutes = Math.Min(seconds / 60, 120), worth = MathF.Pow(level, 2.5f) + level * 80f;
        return Math.Max(1, (int)(factor * (int)(worth + worth * minutes * (1 / 120f))));
    }
}
