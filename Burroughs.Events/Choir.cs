using System;
using System.Linq;

namespace Burroughs.Events;

/// <summary>Una voce del coro: quale riga dice, in quale dei cinque posti, e dopo quanti passi si fa sentire.</summary>
public readonly record struct ChoirVoice(int Line, int Place, int Late);

/// <summary>
/// Un'Orda che parla tutta insieme (finestra 0xC di 0x0028DF98): ogni riga è un fumetto a sé, in un posto a caso. Le frasi hanno cinque righe; quando l'Orda si assottiglia
/// qualcuna tace (0x0024BB80).
/// </summary>
public static class Choir
{
    /// <summary>
    /// Quanto ritarda al più una voce, in quanti passi il suo fumetto diventa grande e in quanti si vede del tutto (due conti diversi, 0x002AF854 e 0x002AA268), quando esce la scritta, e in
    /// quanti se ne va: il primo è intero ma già senza scritta. Misurato in Pocky con quattro schiere.
    /// </summary>
    public const int Latest = 10, Grows = 4, Clears = 8, Comes = 9, Leaves = 4;
    public const int Most = 5;
    /// <summary>Dove sta il fumetto, in alto a sinistra, sullo schermo di sopra (ritagli 8F–93 di tex/messagewindow), quanto è grande e dove comincia in alto la scritta.</summary>
    public static readonly (int X, int Y)[] Places = { (120, 32), (220, 53), (46, 68), (10, 11), (254, 3) };
    public const int Width = 140, Height = 44, TextTop = 10;
    /// <summary>I tre disegni del fumetto, che si danno il cambio ogni due passi.</summary>
    public const int Balloon = 0x8B, Shivers = 3, Beats = 2;

    /// <param name="standing">Quanti ne restano, in centesimi di quanti erano.</param>
    public static int Voices(int standing) => standing >= 70 ? 5 : standing >= 40 ? 4 : 3;

    public static ChoirVoice[] Of(int voices, Random dice)
    {
        int[] lines = voices switch { 3 => new[] { 0, 1, 4 }, 4 => new[] { 0, 1, 2 + dice.Next(2), 4 }, _ => Enumerable.Range(0, Most).ToArray() }, places = Enumerable.Range(0, Places.Length).ToArray();
        void Mix(int[] what) { for (int i = 0; i < what.Length; i++) { var (a, b) = (dice.Next(what.Length), dice.Next(what.Length)); (what[a], what[b]) = (what[b], what[a]); } }
        Mix(lines);
        Mix(places);
        // Il primo non aspetta mai: il suo ritardo viene rimesso a zero dopo averlo tirato (0x0028E93C).
        return lines.Select((line, i) => (line, late: dice.Next(Latest + 1), i)).Select(v => new ChoirVoice(v.line, places[v.i], v.i == 0 ? 0 : v.late)).ToArray();
    }
}
