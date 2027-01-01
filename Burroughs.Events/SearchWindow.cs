using System;

namespace Burroughs.Events;

/// <summary>
/// La finestra del Guanto che cerca o riceve (SearchWin; 022 la apre, 023 la chiude, 0x002CED28 e 0x001AD07C): una scritta e nove quadretti, coi due
/// accesi che girano. Entra da destra rallentando, esce a sinistra svanendo.
/// </summary>
public sealed class SearchWindow
{
    public const int Opens = 0x1000180, Closes = 0x1000181;
    /// <summary>Quanti quadretti fanno il giro; quello in mezzo resta spento.</summary>
    public const int Around = 8;
    private const int FarRight = 320, Leaves = 4, FarLeft = 330;
    private int _came, _gone = -1, _speed = 55;
    private bool _dismissed;

    public SearchWindow(int kind) => Text = kind switch { 0 => "Receiving data...", 1 => "Searching...", _ => "" };

    public string Text { get; }
    public float Aside { get; private set; } = FarRight;
    public float Alpha => _gone < 0 ? 1 : 1 - Math.Min(1, _gone / (float)Leaves);
    public bool Gone => _gone >= Leaves;

    /// <summary>Se ne va; se sta ancora entrando, prima arriva (+0xC).</summary>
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

    /// <summary>Quanto è acceso un quadretto: due opposti, con dietro la loro scia; vanno avanti ogni cinque passi.</summary>
    public enum Dot { Dark, Trail, Bright }

    public Dot At(int dot)
    {
        int first = _came / 5 % Around, second = (first + Around / 2) % Around;
        if (dot == first || dot == second) return Dot.Bright;
        return dot == (first + Around - 1) % Around || dot == (second + Around - 1) % Around ? Dot.Trail : Dot.Dark;
    }
}
