using System;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>
/// The ground shakes (0x00287C44, step at 0x00276D70): only the point the camera looks at moves, so everything on the map moves,
/// people and demons included, while messages and close-ups stay still. More up and down than sideways, and it dies down to zero in the requested steps.
/// </summary>
public sealed class Tremor
{
    private const float Unit = 0.01f, Weight = 0.6f;

    private readonly Func<float> _dice;
    private readonly int[] _reach = new int[3];
    private readonly float[] _at = new float[3];
    private int _left, _rank;
    private bool _on;

    /// <param name="dice">A random number from 0 to 1 (0x0027DC18).</param>
    public Tremor(Func<float> dice) => _dice = dice;

    /// <summary>By how much the looked-at point is displaced now.</summary>
    public Vector3 Offset => new(_at[0], _at[1], _at[2]);

    /// <summary>The steps left, minus one if it does not end by itself; nothing if the ground is still.</summary>
    public int? Left => _on ? _left : null;

    /// <param name="steps">For how many steps; zero, until someone stops it.</param>
    /// <param name="by">How strong; zero stops it.</param>
    /// <param name="rank">One of a lower rank does not interrupt the one in progress.</param>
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
            // Near the center it goes anywhere, far from it it comes back.
            if (reach * Weight > MathF.Abs(at)) at += (_dice() - 0.5f) * by * 2;
            else at += at <= 0 ? by : -by;
            _at[i] = Math.Clamp(at, -reach, reach);
        }
        if (_left < 0) return;
        for (int i = 0; i < 3; i++) _reach[i] -= _reach[i] / (_left + 5);
        _left--;
    }
}
