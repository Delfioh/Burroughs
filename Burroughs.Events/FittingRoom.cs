using System;

namespace Burroughs.Events;

/// <summary>
/// The blacksmith's fitting room: with a list of weapons or clothes open, the top screen shows Flynn's card as it would become, and Flynn wearing what is being looked at
/// (0x002303C8 opens it, 0x003A1720 waits for it to be loaded, 0x0022F9C8 changes the pieces). The timings are measured in the original, one step every two frames; there the
/// loading adds about ten of them before the card, which are not needed here.
/// </summary>
public sealed class FittingRoom
{
    /// <summary>In how many steps the money goes from right to left, the black bands settle, the room brightens.</summary>
    private const int Purses = 6, Bars = 8, Bleaches = 6;
    /// <summary>The room comes back while the money is still on its way: at the fourth step whoever is at the counter talks again, at the seventh it is over.</summary>
    internal const int Speaks = 3;
    private const int Ends = 7, Away = -120;
    /// <summary>One step to remove the figure, one to put it back dressed (0x0022F9C8).</summary>
    private const int Swaps = 2;
    /// <summary>The figure appears all at once, six steps after the card has started coming in.</summary>
    private const int Appears = 6;
    private int _steps, _out = -1, _still, _beside;
    private int? _item;

    public bool Leaves => _out >= 0;
    public bool Gone => _out >= Ends;
    internal int Out => _out;
    /// <summary>How far the money has gone to the left: at one it has taken the place of the shop's name.</summary>
    public float Purse => Leaves ? 1 - Math.Clamp((_out - 1) / (float)Purses, 0, 1) : Math.Min(1, _steps / (float)Purses);
    /// <summary>The two black bands: how visible they are, and how far they still are toward the center (the same step as 0x0029538C).</summary>
    public float Bar => Math.Min(1, _steps / (float)Bars);
    public int Apart => Math.Max(0, Bars - _steps) is var left ? left * (left + 7) / 2 : 0;
    /// <summary>The white veil over the room.</summary>
    public float Veil => Math.Clamp((_steps - Purses) / (float)Bleaches, 0, 1);
    /// <summary>On leaving it all goes away together to the left.</summary>
    public int Slide => Leaves ? Away * _out : 0;
    /// <summary>The pieces of the card come in from the left one after another: level and HP, then one stat per step, the power last.</summary>
    public int Enters(int piece) => -StageChoice.Comes[Math.Clamp(_steps - Purses - Bleaches - piece, 0, StageChoice.Opens)];
    public bool Figure => !Leaves && _steps >= Purses + Bleaches + Appears && _still >= Swaps;

    /// <summary>
    /// Y, "Current": what is being worn, in a panel that comes in from the right in three steps and vanishes all at once. It stays when changing line or type; on leaving it closes.
    /// Measured: I did not find what reads the button (searched among the callers of 0x0024C48C, and in 0x003A1ABC and 0x003A5984).
    /// </summary>
    public bool Worn { get; private set; }
    public int Beside => Math.Max(0, 240 - 80 * _beside);
    internal void Toggle() => (Worn, _beside) = (!Worn, 0);

    internal void Leave() { if (!Leaves) (_out, Worn) = (0, false); }

    /// <param name="item">The thing picked in the list.</param>
    internal void Step(int? item)
    {
        if (Leaves) { _out++; return; }
        _steps++;
        if (Worn) _beside++;
        if (item == _item) _still++; else (_item, _still) = (item, 0);
    }
}
