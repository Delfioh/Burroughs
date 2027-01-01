using System;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>
/// La terra trema (0x00287C44, passo a 0x00276D70): si sposta solo il punto che la telecamera guarda, quindi si muove tutto ciò che sta nella mappa,
/// persone e demoni compresi, mentre messaggi e primi piani restano fermi. Più in alto e in basso che di lato, e cala fino a zero nei passi chiesti.
/// </summary>
public sealed class Tremor
{
    private const float Unit = 0.01f, Weight = 0.6f;

    private readonly Func<float> _dice;
    private readonly int[] _reach = new int[3];
    private readonly float[] _at = new float[3];
    private int _left, _rank;
    private bool _on;

    /// <param name="dice">Un numero a caso da 0 a 1 (0x0027DC18).</param>
    public Tremor(Func<float> dice) => _dice = dice;

    /// <summary>Di quanto è spostato adesso il punto guardato.</summary>
    public Vector3 Offset => new(_at[0], _at[1], _at[2]);

    /// <summary>I passi che mancano, meno uno se non finisce da sé; niente se la terra è ferma.</summary>
    public int? Left => _on ? _left : null;

    /// <param name="steps">Per quanti passi; zero, finché qualcuno non lo ferma.</param>
    /// <param name="by">Quanto forte; zero lo ferma.</param>
    /// <param name="rank">Uno di grado più basso non interrompe quello in corso.</param>
    public void Shake(int steps, int by, int rank = 0)
    {
        if (by == 0) { (_on, _rank) = (false, 0); return; }
        if (_on && _rank > rank) return;
        (_on, _left, _rank) = (true, steps == 0 ? -1 : steps, rank);
        _reach[1] = by * 10 & 0xFFFF;
        _reach[0] = _reach[2] = _reach[1] * 4 / 10;
    }

    public void Stop() { (_on, _rank) = (false, 0); Array.Clear(_at); }

    public void Step()
    {
        if (!_on) { Array.Clear(_at); return; }
        if (_left == 0) { _on = false; return; }
        for (int i = 0; i < 3; i++)
        {
            float reach = _reach[i] * Unit, at = _at[i];
            if (reach == 0) continue;
            float by = (_dice() * 0.5f + 0.5f) * reach;
            // Vicino al centro va dove capita, lontano torna indietro.
            if (reach * Weight > MathF.Abs(at)) at += (_dice() - 0.5f) * by * 2;
            else at += at <= 0 ? by : -by;
            _at[i] = Math.Clamp(at, -reach, reach);
        }
        if (_left < 0) return;
        for (int i = 0; i < 3; i++) _reach[i] -= _reach[i] / (_left + 5);
        _left--;
    }
}
