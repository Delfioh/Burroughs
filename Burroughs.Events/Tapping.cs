using System;

namespace Burroughs.Events;

/// <summary>
/// A finger on the menus. In the game whoever puts a finger on an entry moves the cursor there, and makes a choice only if the finger is lifted right away: within ten steps inclusive and without moving it by nine points (the distance is truncated: 0x00107E3C). Measured in the original. Held or
/// dragged, it goes from one entry to another, and lifting it does nothing (0x00107CCC; who reads it: 0x00230AE8 and 0x0029F878).
/// </summary>
public sealed class Tapping
{
    private const int Brief = 10;
    private const float Strays = 9;
    private float _x, _y;
    private double _from;
    private int _told;
    private bool _slides;

    /// <summary>There is a finger down.</summary>
    public bool Down { get; private set; }

    /// <param name="step">Which step of the game we are at, of one thirtieth of a second.</param>
    public void Press(float x, float y, double step) => (_x, _y, _from, _told, _slides, Down) = (x, y, step, 0, false, true);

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

    /// <summary>
    /// A finger held on a list arrow: nothing until it counts as held, at the tenth step or once it has strayed, then one row at every step (0x0026ADCC, which asks 0x0029D8FC for the 2 written by 0x00107CCC; measured in
    /// Pocky, in battle and in the menu). To be asked at every step, whatever is under the finger.
    /// </summary>
    /// <returns>How many rows since it was last asked.</returns>
    public int Beats(double step)
    {
        if (!Down) return 0;
        int now = (int)(step - _from + 0.01), many = now - (_slides ? _told : Math.Max(_told, Brief - 1));
        _told = Math.Max(_told, now);
        return Math.Max(0, many);
    }

    public void Forget() => Down = false;
}
