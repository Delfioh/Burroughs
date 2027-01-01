using System;
using System.Numerics;

namespace Burroughs.Events;

/// <summary>
/// The shaking of a scene (0x002EBE10, step 0x001F3658): at every step everything moves by a random amount between half and full force, in a direction that changes on one axis only at a time;
/// in the last ten steps it dies down. It is requested by 080, for pictures and figures, in pixels, and by 092, for the plates of the close-ups, in their own units.
/// </summary>
public sealed class SceneTremor
{
    private const int Dies = 10;
    private readonly Random _dice;
    private float _force;
    private int _lasts, _time;

    public SceneTremor(Random dice) => _dice = dice;

    public Vector2 Offset { get; private set; }

    public void Start(float force, int lasts) => (_force, _lasts, _time, Offset) = (force, lasts, 0, Vector2.Zero);

    public void Tick()
    {
        if (_force <= 0) return;
        float force = _force * Math.Clamp((_lasts - _time) / (float)Dies, 0, 1);
        float Some() => force * (0.5f + _dice.NextSingle() / 2);
        int Any() => _dice.Next(2) * 2 - 1;
        var (x, y) = (Any(), Any());
        if (Offset != Vector2.Zero)
        {
            bool keepsX = Offset.X != 0 && (Offset.Y == 0 || _dice.Next(2) != 0);
            if (keepsX) x = Math.Sign(Offset.X); else y = Offset.Y > 0 ? 1 : -1;
        }
        Offset = new(Some() * x, Some() * y);
        if (++_time >= _lasts) (_force, Offset) = (0, Vector2.Zero);
    }
}
