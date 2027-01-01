using System;

namespace Burroughs.Events;

/// <summary>
/// The grid that covers the scene behind the field menu (0x00108840): the background darkens, then twenty-four tiles grow from their center, from bottom left to top right.
/// On closing they vanish in the same order, all at once, and the background goes last (0x00275E58). A light blue glow would pass after the last tile (group 10, motions at 0x00104378), but its
/// clips have zero opacity and not a pixel changes in the original: we do not draw it.
/// </summary>
public sealed class Curtain
{
    /// <summary>At which step each tile starts (0x00108A78), and which of the two drawings it uses (0x0027601C).</summary>
    public static readonly int[] Turns = { 1, 2, 2, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 6, 6, 6, 6, 7, 7, 7, 8, 8, 9 }, Looks = { 0, 1, 1, 0, 0, 0, 1, 1, 1, 1, 0, 0, 0, 0, 1, 1, 1, 1, 0, 0, 0, 1, 1, 0 };
    /// <summary>In how many steps the background lights up, and in how many a tile grows (the two tables of 0x00104378).</summary>
    private const int Darkens = 4, Grows = 8;
    private int _step, _grown;

    public bool Open { get; private set; }
    /// <summary>Whether there is still something to draw.</summary>
    public bool Drawn => Open || _step < Turns[^1] + Darkens - 1;
    /// <summary>The step at which the first tile starts: the sound plays there (0x00108A0C).</summary>
    public bool Rings => Open && _step == Darkens + 1;
    /// <summary>Whether all the tiles have grown.</summary>
    public bool Settled => Open && _step >= Darkens + Turns[^1] + Grows - 1;

    public Curtain() => _step = int.MaxValue / 2;

    public void Rise() => (Open, _step) = (true, 0);

    public void Fall() => (Open, _step, _grown) = (false, 0, _step);

    public void Step() { if (_step < int.MaxValue / 2) _step++; }

    public float Shade => Open ? Math.Min(1, _step / (float)Darkens) : Math.Clamp(1 - (_step - Turns[^1] + 1) / (float)Darkens, 0, 1);

    /// <summary>How much a tile has grown: 0 means not visible.</summary>
    public float Tile(int index) => Open ? Size(index, _step) : _step >= Turns[index] ? 0 : Size(index, _grown);

    private static float Size(int index, int step) => Math.Clamp((step - Darkens - Turns[index] + 1) / (float)Grows, 0, 1);
}

/// <summary>The money panel above the menu: it comes in from the right with the timing of the windows, and leaves fading out in four steps (measured in the original, opening, closing and changing page).</summary>
public sealed class PurseSlide
{
    private const int Fades = 4;
    private int _step;
    private bool _in;

    /// <param name="late">After how many steps it starts: three when opening the menu, none when returning from a page.</param>
    public void Step(bool wanted, int late = 0)
    {
        if (wanted != _in) (_in, _step) = (wanted, wanted ? -late : 0);
        else if (_step < 99) _step++;
    }

    public PurseSlide() => _step = Fades;
    /// <summary>How far it is from its place.</summary>
    public int Away => _in ? StageChoice.Comes[Math.Clamp(_step, 0, StageChoice.Opens)] : 0;
    /// <summary>The partner's small window travels with the money, but slides straight, forty points per step, and already fully lit (motions at 0x00403A08 and 0x00403A20).</summary>
    public int GuestAway => _in ? Math.Max(0, 320 - 40 * Math.Max(0, _step)) : 0;
    public float GuestSeen => _in ? 1 : Seen;
    public float Seen => _in ? Math.Clamp(_step / (float)StageChoice.Clears, 0, 1) : Math.Clamp(1 - _step / (float)Fades, 0, 1);
}
