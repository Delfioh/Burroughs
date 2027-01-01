using System;

namespace Burroughs.Events;

/// <summary>
/// Un dito sui menu. Nel gioco chi appoggia il dito su una voce ci porta il cursore, e decide solo se lo rialza subito: entro dieci passi compresi e senza spostarlo di nove punti (la distanza è troncata: 0x00107E3C). Misurati in Pocky. Tenuto o
/// trascinato passa da una voce all'altra, e rialzandolo non succede niente (0x00107CCC; chi legge: 0x00230AE8 e 0x0029F878).
/// </summary>
public sealed class Tapping
{
    private const int Brief = 10, Again = 15, Every = 4;
    private const float Strays = 9;
    private float _x, _y;
    private double _from;
    private int _told;
    private bool _slides;

    /// <summary>C'è un dito giù.</summary>
    public bool Down { get; private set; }

    /// <param name="step">A che passo del gioco siamo, da un trentesimo di secondo.</param>
    public void Press(float x, float y, double step) => (_x, _y, _from, _told, _slides, Down) = (x, y, step, -1, false, true);

    /// <summary>Dov'è adesso il dito, in punti del 3DS.</summary>
    /// <returns>Vero se ormai scorre: conta la voce che ha sotto, non quella su cui è sceso.</returns>
    public bool Slide(float x, float y, double step)
    {
        if (!Down) return false;
        return _slides |= step - _from > Brief || (x - _x) * (x - _x) + (y - _y) * (y - _y) >= Strays * Strays;
    }

    /// <summary>Il dito si alza.</summary>
    /// <returns>Vero se è stato un tocco, cioè una decisione.</returns>
    public bool Lift(double step)
    {
        bool taps = Down && !_slides && step - _from <= Brief;
        Down = false;
        return taps;
    }

    /// <summary>Le frecce degli elenchi: un colpo subito, poi dal quindicesimo passo uno ogni quattro (0x002AF060).</summary>
    /// <returns>Quanti colpi da quando lo si è chiesto l'ultima volta.</returns>
    public int Beats(double step)
    {
        int now = (int)(step - _from + 0.01), many = 0;
        for (; Down && _told < now; _told++) if (_told + 1 is var k && (k < 1 || k >= Again && (k - Again) % Every == 0)) many++;
        return many;
    }

    public void Forget() => Down = false;
}
