using System;
using System.Linq;

namespace Burroughs.Events;

/// <summary>One voice of the choir: which line it says, in which of the five places, and after how many steps it is heard.</summary>
public readonly record struct ChoirVoice(int Line, int Place, int Late);

/// <summary>
/// A Horde talking all at once (window 0xC of 0x0028DF98): each line is a speech bubble of its own, in a random place. The sentences have five lines; as the Horde thins out
/// some go silent (0x0024BB80).
/// </summary>
public static class Choir
{
    /// <summary>
    /// The longest a voice is delayed, in how many steps its bubble grows and in how many it is fully visible (two different counts, 0x002AF854 and 0x002AA268), when the text appears, and in
    /// how many it goes away: the first one is whole but already without text. Measured in the original with four hordes.
    /// </summary>
    public const int Latest = 10, Grows = 4, Clears = 8, Comes = 9, Leaves = 4;
    public const int Most = 5;
    /// <summary>Where the bubble sits, top left, on the top screen (clips 8F–93 of tex/messagewindow), how big it is and where the text starts from the top.</summary>
    public static readonly (int X, int Y)[] Places = { (120, 32), (220, 53), (46, 68), (10, 11), (254, 3) };
    public const int Width = 140, Height = 44, TextTop = 10;
    /// <summary>The three drawings of the bubble, which take turns every two steps.</summary>
    public const int Balloon = 0x8B, Shivers = 3, Beats = 2;

    /// <param name="standing">How many are left, in hundredths of how many there were.</param>
    public static int Voices(int standing) => standing >= 70 ? 5 : standing >= 40 ? 4 : 3;

    public static ChoirVoice[] Of(int voices, Random dice)
    {
        int[] lines = voices switch { 3 => new[] { 0, 1, 4 }, 4 => new[] { 0, 1, 2 + dice.Next(2), 4 }, _ => Enumerable.Range(0, Most).ToArray() }, places = Enumerable.Range(0, Places.Length).ToArray();
        void Mix(int[] what) { for (int i = 0; i < what.Length; i++) { var (a, b) = (dice.Next(what.Length), dice.Next(what.Length)); (what[a], what[b]) = (what[b], what[a]); } }
        Mix(lines);
        Mix(places);
        // The first one never waits: its delay is reset to zero after rolling it (0x0028E93C).
        return lines.Select((line, i) => (line, late: dice.Next(Latest + 1), i)).Select(v => new ChoirVoice(v.line, places[v.i], v.i == 0 ? 0 : v.late)).ToArray();
    }
}
