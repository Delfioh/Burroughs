using System;

namespace Burroughs.Events;

/// <summary>
/// Letto "Load complete." si va via dal menu: la figura sparisce, la scheda scivola a sinistra di 120 punti a passo, il fondo resta velato otto passi, poi tutto si spegne in dodici e si apre
/// la partita. Misurato in Pocky a ogni passo, dal menu del campo e dal titolo: uguale. Funzione non trovata (il velo è 0x002155A4, chi carica 0x001C9B54).
/// </summary>
public sealed class Departure
{
    private const int Parts = 2, Darkens = 14, Fades = 12;
    private const float Glides = 120, Wide = 422;
    private int _steps;

    /// <summary>Un trentesimo di secondo, da quando la finestra si è chiusa.</summary>
    /// <returns>Vero una volta sola, quando è tutto nero e si può aprire la partita.</returns>
    public bool Step() => ++_steps == Darkens + Fades;

    /// <summary>A che passo della caduta è un tasto della striscia in fondo, da L ad A.</summary>
    public int Drops(int place) => _steps - 3 - place;

    /// <summary>La figura in piedi c'è ancora.</summary>
    public bool Stands => _steps < 1;
    /// <summary>Di quanto la scheda è già andata a sinistra, in punti del 3DS.</summary>
    public float Away => Glides * Math.Max(0, _steps - Parts + 1);
    /// <summary>La scheda non si vede più.</summary>
    public bool Gone => Away >= Wide;
    /// <summary>Quanto è nero lo schermo.</summary>
    public float Dark => Math.Clamp((_steps - Darkens + 1) / (float)Fades, 0, 1);
}
