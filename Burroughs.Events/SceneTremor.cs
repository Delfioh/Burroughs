using System;
using System.Numerics;

namespace Burroughs.Events;

/// <summary>
/// Il tremolio di una scena (0x002EBE10, passo 0x001F3658): a ogni passo tutto si sposta di una misura a caso fra mezza e intera forza, in una direzione che cambia su un asse solo per volta;
/// negli ultimi dieci passi si spegne. Lo chiedono 080, per immagini e figure, in pixel, e 092, per le lastre dei primi piani, nelle loro unità.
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
