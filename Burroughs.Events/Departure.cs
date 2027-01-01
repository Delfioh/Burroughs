using System;

namespace Burroughs.Events;

/// <summary>
/// Once "Load complete." has been read, the menu is left: the figure disappears, the card slides left by 120 points per step, the background stays veiled for eight steps, then everything goes dark in twelve and
/// the game opens. Measured in the original at every step, from the field menu and from the title: identical. Function not found (the veil is 0x002155A4, the loader 0x001C9B54).
/// </summary>
public sealed class Departure
{
    private const int Parts = 2, Darkens = 14, Fades = 12;
    private const float Glides = 120, Wide = 422;
    private int _steps;

    /// <summary>One thirtieth of a second, counted from when the window closed.</summary>
    /// <returns>True only once, when everything is black and the game can be opened.</returns>
    public bool Step() => ++_steps == Darkens + Fades;

    /// <summary>Which step of its fall a button of the bottom strip is at, from L to A.</summary>
    public int Drops(int place) => _steps - 3 - place;

    /// <summary>The standing figure is still there.</summary>
    public bool Stands => _steps < 1;
    /// <summary>How far left the card has already gone, in 3DS points.</summary>
    public float Away => Glides * Math.Max(0, _steps - Parts + 1);
    /// <summary>The card is no longer visible.</summary>
    public bool Gone => Away >= Wide;
    /// <summary>How black the screen is.</summary>
    public float Dark => Math.Clamp((_steps - Darkens + 1) / (float)Fades, 0, 1);
}
