using System;

namespace Burroughs.Events;

/// <summary>
/// The window of the gauntlet searching or receiving (SearchWin; 022 opens it, 023 closes it, 0x002CED28 and 0x001AD07C): a text and nine small squares, with the two
/// lit ones going round. It comes in from the right slowing down, leaves to the left fading out.
/// </summary>
public sealed class SearchWindow
{
    public const int Opens = 0x1000180, Closes = 0x1000181;
    /// <summary>How many squares make the round; the middle one stays off.</summary>
    public const int Around = 8;
    private const int FarRight = 320, Leaves = 4, FarLeft = 330;
    private int _came, _gone = -1, _speed = 55;
    private bool _dismissed;

    public SearchWindow(int kind) => Text = kind switch { 0 => "Receiving data...", 1 => "Searching...", _ => "" };

    public string Text { get; }
    public float Aside { get; private set; } = FarRight;
    public float Alpha => _gone < 0 ? 1 : 1 - Math.Min(1, _gone / (float)Leaves);
    public bool Gone => _gone >= Leaves;

    /// <summary>It goes away; if it is still coming in, it arrives first (+0xC).</summary>
    public void Dismiss() => _dismissed = true;

    public void Tick()
    {
        _came++;
        if (_gone >= 0) (_gone, Aside) = (_gone + 1, Aside - FarLeft / (float)Leaves);
        else if (Aside > 0)
        {
            Aside = Math.Max(0, Aside - _speed);
            _speed = Math.Max(5, _speed - 5);
        }
        else if (_dismissed) _gone = 0;
    }

    /// <summary>How lit a square is: two opposite ones, with their trail behind; they move on every five steps.</summary>
    public enum Dot { Dark, Trail, Bright }

    public Dot At(int dot)
    {
        int first = _came / 5 % Around, second = (first + Around / 2) % Around;
        if (dot == first || dot == second) return Dot.Bright;
        return dot == (first + Around - 1) % Around || dot == (second + Around - 1) % Around ? Dot.Trail : Dot.Dark;
    }
}
