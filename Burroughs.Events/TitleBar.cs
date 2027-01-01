using System;

namespace Burroughs.Events;

/// <summary>
/// The bar with the name of the place, at the top: the same in town and in the taverns (shown by 0x00263978, removed by 0x002638DC, step 0x0032AC30).
/// It comes in from the left, from 320 pixels outside, slower and slower (0x002B9220), and leaves by fading where it is (table at 0x00403AE4).
/// </summary>
public sealed class TitleBar
{
    public const int Comes = 10, Fades = 4;
    private const int Outside = -320, Fastest = 55, Slower = 5;
    private int _steps;
    private bool? _here;

    public bool Shown => _here == true ? _steps > 0 : _here == false && _steps < Fades;
    public float Light => _here == true ? 1 : _here == false ? Math.Max(0, 1 - _steps / (float)Fades) : 0;
    public int Offset
    {
        get
        {
            int at = Outside;
            for (int n = 0; n < _steps; n++) at += Math.Max(0, Fastest - Slower * n);
            return _here == true ? Math.Min(0, at) : 0;
        }
    }

    /// <summary>Comes in from the start even if it was already there.</summary>
    public void Enter() => (_here, _steps) = (true, 0);
    public void Leave() { if (_here == true) (_here, _steps) = (false, 0); }
    public void Step() => _steps = Math.Min(_steps + 1, Comes);
}
