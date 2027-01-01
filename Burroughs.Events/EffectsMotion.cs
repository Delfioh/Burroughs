using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Events;

/// <summary>
/// How the Effects panel of the battle moves (0x0033D324, drawing at 0x0033CEB8) and where the panels are (0x0033D4DC): read in the code, and
/// found again in the original step by step. The first three steps are the ones in which the menu goes away.
/// </summary>
public static class EffectsMotion
{
    /// <summary>In how many steps it goes away.</summary>
    public const int Goes = 7;
    private const int Starts = 5, Climbs = 4, Fades = 8, Settles = Starts + Fades, Holds = 20, Turns = 4;
    /// <summary>How many ailments are seen at rest.</summary>
    public const int Shown = 3;
    /// <summary>How far a panel is from the next one.</summary>
    public const int Wide = 76;

    /// <summary>The turn icons, which leave to the right.</summary>
    public static float Aside(int step) => Math.Clamp((step - 2) / 3f, 0, 1);
    public static float Dark(int step) => Math.Clamp((step - 3) / 4f, 0, 1);
    /// <summary>The enemies' panel lights up in eight steps, while it slides in from the right.</summary>
    public static float In(int step) => Math.Clamp((step - Starts) / (float)Fades, 0, 1);
    /// <summary>How many pixels to the right the enemies' panel still is: from thirty to zero, slowing down.</summary>
    public static float Slide(int step) => 30 * (1 - MathF.Sin(In(step) * MathF.PI / 2));
    /// <summary>The one of my side rises from the bottom, twenty pixels per step.</summary>
    public static int Rise(int step) => 20 * Math.Clamp(Starts + Climbs - step, 0, Climbs);
    public static float Out(int step) => 1 - Math.Clamp((step - 3) / 4f, 0, 1);

    /// <summary>Which ailment is at the front: with two or more they rotate, twenty steps still and four sliding. It is also the one that tints the face icon.</summary>
    public static int First(int step, int states) => states < 2 ? 0 : Math.Max(0, step - Settles) / (Holds + Turns) % states;

    /// <summary>The ailments to draw: which one, in which place (3 is the one coming in), moved how far left and how visible.</summary>
    public static IEnumerable<(int State, int Place, int Left, float Seen)> States(int step, int states)
    {
        int first = First(step, states), turning = states < 2 ? 0 : Math.Max(0, step - Settles) % (Holds + Turns) - Holds;
        if (turning < 0 || states < 2) return Enumerable.Range(0, Math.Min(states, Shown)).Select(i => ((first + i) % states, i, 0, 1f));
        float gone = turning / (float)Turns;
        int last = Math.Min(states, Shown);
        return Enumerable.Range(0, last + 1).Select(i => ((first + i) % states, i, turning * 3, i == 0 ? 1 - gone : i == last ? gone : 1));
    }

    /// <summary>
    /// Where each enemy's panel starts, given its x: left to right as on the field, in the middle of the screen. The game also has two
    /// rows, but picks which one with a value of the whole group (0x003C0D50), so only one of them ever comes out, at half height.
    /// </summary>
    public static float[] Places(IReadOnlyList<float> foes)
    {
        var places = new float[foes.Count];
        int[] all = Enumerable.Range(0, foes.Count).OrderBy(i => foes[i]).ToArray();
        for (int k = 0; k < all.Length; k++) places[all[k]] = k * Wide + (400 - all.Length * Wide) / 2f;
        return places;
    }
}
