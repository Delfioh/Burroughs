using System;
using System.Collections.Generic;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>
/// La polvere sotto i piedi: fino a 64 sbuffi (0x002568F4) che ogni passo crescono di 3, salgono di 1,5 e si sciolgono secondo una tabella
/// (0x00208B58, 0x004044A8). Il disegno è test/kemuri.tmx, in piedi, girato verso la telecamera attorno al suo asse (0x001B3DAC).
/// </summary>
public sealed class Dust
{
    public const int Most = 64;
    /// <summary>Quanto si vede con tanti passi ancora da vivere, su 255. Chi ne ha più di dieci per ora non si vede: arriva dopo.</summary>
    private static readonly int[] Shows = { 0x10, 0x20, 0x30, 0x40, 0x50, 0x60, 0x70, 0x80, 0x60, 0x40, 0x20 };

    /// <summary>Uno sbuffo. <paramref name="Half"/> è metà del lato, <paramref name="Flip"/> dice come è rovesciato: 1 di lato, 2 in alto.</summary>
    public readonly record struct Puff(Vector3 At, float Half, int Left, float Alpha, int Flip);

    private readonly List<Puff> _puffs = new();
    private int _made;

    public IReadOnlyList<Puff> Puffs => _puffs;

    /// <summary>Uno di questi numeri è la vita dello sbuffo.</summary>
    private void Add(int life, Vector3 at, float half)
    {
        if (_puffs.Count >= Most) return;
        _puffs.Add(new Puff(at + new Vector3(0, 5, 0), half, life, 0, _made++ & 3));
    }

    /// <summary>Un piede che si posa correndo (0x0025BFFC, 0x001F9008): <paramref name="aside"/> gradi di lato, <paramref name="ahead"/> avanti.</summary>
    public void Foot(Vector3 at, float facing, float aside, float ahead) => Add(10, at + Turn.Forward(facing + aside) * ahead, 20);

    /// <summary>Chi stacca un salto o atterra (0x0027FD54): uno in mezzo e otto attorno, che non partono tutti insieme.</summary>
    public void Burst(Vector3 at)
    {
        Add(12, at, 30);
        foreach (var (x, z, life) in new[] { (-50, 0, 10), (50, 0, 11), (0, -50, 10), (0, 50, 11), (-40, -40, 12), (40, -40, 11), (-40, 40, 12), (40, 40, 10) })
            Add(life, at + new Vector3(x, 0, z), 25);
    }

    public void Step()
    {
        for (int i = 0; i < _puffs.Count; i++)
        {
            var p = _puffs[i];
            _puffs[i] = p with { At = p.At + new Vector3(0, 1.5f, 0), Half = p.Half + 3, Alpha = p.Left > 10 ? 0 : Shows[p.Left] / 255f, Left = p.Left - 1 };
        }
        _puffs.RemoveAll(p => p.Left <= 0);
    }

    public void Clear() => _puffs.Clear();
}
