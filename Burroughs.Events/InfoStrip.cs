using System;

namespace Burroughs.Events;

/// <summary>
/// The "info" strip at the bottom of the screen (0x0011B1BC; 0x0027E9E4 opens it, 0x00295E48 closes it). It rises from below in eight steps and goes down in four (motions at 0x00403AA8). How long it stays is decided by whoever
/// opens it: usually thirty steps.
/// </summary>
public sealed class InfoStrip
{
    /// <summary>How long it usually stays (0x0027EA10), and the value for those who do not want it to leave by itself.</summary>
    public const int Usual = 30, Stays = -1;
    /// <summary>When Burroughs talks on the map: counted from when it opens, not from when it is at rest (0x001E813C). And the text comes in from the right, slowing down (measured, step by step).</summary>
    public const int Spoken = 90;
    private const int FarRight = 320;
    private bool _runs, _asks;
    private int _since;
    /// <summary>How far right of its place the text is.</summary>
    public int Shift
    {
        get
        {
            if (!_runs || _stage == Stage.Leaves) return 0;
            int n = _stage == Stage.Holds ? _step - 1 : 0; // each step takes off five less: 55, 50, 45...
            return Math.Max(0, FarRight - (n > 10 ? FarRight : n * 55 - 5 * n * (n - 1) / 2));
        }
    }
    private const int Rises = 8, Falls = 4, Below = 64;
    private enum Stage { Closed, Opens, Holds, Leaves }
    private Stage _stage;
    private int _step;

    public bool Open => _stage != Stage.Closed;
    /// <summary>For how many steps it has been at rest in its place.</summary>
    public int Held => _stage == Stage.Holds ? _step : 0;
    public int Lasts { get; private set; }
    /// <summary>How far below its place it is.</summary>
    public int Drop => _stage switch { Stage.Opens => Below - Below / Rises * Math.Min(_step, Rises), Stage.Holds => 0, Stage.Leaves => Below / Falls * Math.Min(_step, Falls), _ => Below };

    public void Show(int lasts = Usual) => (_stage, _step, Lasts, _runs, _asks, _since) = (Stage.Opens, 0, lasts, false, false, 0);
    public void Speak() { Show(Stays); _runs = true; }
    /// <summary>The town's question: it comes in the same way, and stays until a choice is made.</summary>
    public void Ask() { Speak(); _asks = true; }
    public void Close() { if (_stage is Stage.Opens or Stage.Holds) (_stage, _step) = (Stage.Leaves, 0); }
    /// <summary>Gone all at once.</summary>
    public void Drown() => (_stage, _step) = (Stage.Closed, 0);

    public void Step()
    {
        if (_stage == Stage.Closed) return;
        if (_stage == Stage.Holds && Lasts >= 0 && _step > Lasts) { Close(); return; }
        if (_runs && !_asks && _stage != Stage.Leaves && ++_since > Spoken) { Close(); return; }
        _step++;
        if (_stage == Stage.Opens && _step > Rises) (_stage, _step) = (Stage.Holds, 1);
        else if (_stage == Stage.Leaves && _step > Falls) Drown();
    }
}
