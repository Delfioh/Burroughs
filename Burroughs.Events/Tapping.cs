using System;

namespace Burroughs.Events;

/// <summary>
/// A finger on the menus. In the game whoever puts a finger on an entry moves the cursor there, and makes a choice only if the finger is lifted right away: within ten steps inclusive and without moving it by nine points (the distance is truncated: 0x00107E3C). Measured in the original. Held or
/// dragged, it goes from one entry to another, and lifting it does nothing (0x00107CCC; who reads it: 0x00230AE8 and 0x0029F878).
/// </summary>
public sealed class Tapping
{
    private const int Brief = 10, Again = 15, Every = 4;
    private const float Strays = 9;
    private float _x, _y;
    private double _from;
    private int _told;
    private bool _slides;

    /// <summary>There is a finger down.</summary>
    public bool Down { get; private set; }

    /// <param name="step">Which step of the game we are at, of one thirtieth of a second.</param>
    public void Press(float x, float y, double step) => (_x, _y, _from, _told, _slides, Down) = (x, y, step, -1, false, true);

    /// <summary>Where the finger is now, in 3DS points.</summary>
    /// <returns>True if it is now sliding: the entry under it counts, not the one it came down on.</returns>
    public bool Slide(float x, float y, double step)
    {
        if (!Down) return false;
        return _slides |= step - _from > Brief || (x - _x) * (x - _x) + (y - _y) * (y - _y) >= Strays * Strays;
    }

    /// <summary>The finger is lifted.</summary>
    /// <returns>True if it was a tap, that is, a decision.</returns>
    public bool Lift(double step)
    {
        bool taps = Down && !_slides && step - _from <= Brief;
        Down = false;
        return taps;
    }

    /// <summary>The list arrows: one beat at once, then from the fifteenth step one every four (0x002AF060).</summary>
    /// <returns>How many beats since it was last asked.</returns>
    public int Beats(double step)
    {
        int now = (int)(step - _from + 0.01), many = 0;
        for (; Down && _told < now; _told++) if (_told + 1 is var k && (k < 1 || k >= Again && (k - Again) % Every == 0)) many++;
        return many;
    }

    public void Forget() => Down = false;
}
