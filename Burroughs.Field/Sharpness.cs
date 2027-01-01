namespace Burroughs.Field;

/// <summary>
/// How many pixels to give the 3D world so that frames arrive in time. It looks at how long a frame takes on average, one group at a time: as long as it is too much it goes down. Once at the bottom it tries
/// full size once: if it takes the same, what is lacking is something else, and it stays there; otherwise it goes back to the bottom. The comparison is done only this way, between two consecutive groups: while going down the scene changes (a menu opens, someone arrives), and
/// up to 0.1.13 that was enough to believe that going down did not help and to stay at full size for half a minute. When there is slack it tries to go back up, more and more rarely if it then does not hold.
/// </summary>
public sealed class Sharpness
{
    private static readonly float[] Sizes = { 1, 0.85f, 0.7f, 0.6f, 0.5f };
    private const double Late = 1.04, Useless = 0.97, Spare = 0.92;
    private const int Rests = 30, Patient = 12, Longest = 192;

    private int _step, _rest, _calm, _wait = Patient;
    private double _bottom;
    private bool _climbs, _asks, _judged;

    public float Size => Sizes[_step];

    /// <param name="start">Where to start from: what held last time, here or elsewhere. Always starting from full size cost a few slow seconds at every launch.</param>
    public Sharpness(float start = 1) =>
        (_step, _judged) = (System.Math.Max(0, System.Array.FindLastIndex(Sizes, s => s >= start - 0.01f)), start < 1);

    /// <param name="mean">The average duration of a frame of the group just finished.</param>
    /// <param name="aim">The one we would like.</param>
    /// <param name="plain">The screen runs faster than wanted: then the duration also says how much is to spare, and it does not try to go up for nothing.</param>
    public float Next(double mean, double aim, bool plain = false)
    {
        if (_asks)
        {
            _asks = false;
            if (mean * Useless <= _bottom) _rest = Rests; else (_step, _judged) = (Sizes.Length - 1, true);
            return Size;
        }
        if (mean <= aim * Late)
        {
            _climbs = false;
            if (plain && mean > aim * Spare) _calm = 0;
            else if (_step > 0 && ++_calm >= _wait) (_step, _calm, _climbs) = (_step - 1, 0, true);
            return Size;
        }
        _calm = 0;
        if (_climbs) (_step, _climbs, _wait) = (_step + 1, false, System.Math.Min(_wait * 2, Longest)); // it does not hold: back to where it was
        else if (_rest > 0) _rest--;
        else if (_step < Sizes.Length - 1) _step = System.Math.Min(_step + (mean > aim * 1.4 ? 3 : mean > aim * 1.2 ? 2 : 1), Sizes.Length - 1);
        else if (!_judged) (_asks, _bottom, _step) = (true, mean, 0);
        return Size;
    }
}
