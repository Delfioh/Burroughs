using System;
using System.Collections.Generic;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>
/// The dust underfoot: up to 64 puffs (0x002568F4) that at each step grow by 3, rise by 1.5 and dissolve according to a table
/// (0x00208B58, 0x004044A8). The picture is test/kemuri.tmx, upright, turned toward the camera about its own axis (0x001B3DAC).
/// </summary>
public sealed class Dust
{
    public const int Most = 64;
    /// <summary>How visible it is with so many steps still to live, out of 255. One with more than ten is not visible yet: it arrives later.</summary>
    private static readonly int[] Shows = { 0x10, 0x20, 0x30, 0x40, 0x50, 0x60, 0x70, 0x80, 0x60, 0x40, 0x20 };

    /// <summary>A puff. <paramref name="Half"/> is half the side, <paramref name="Flip"/> says how it is mirrored: 1 sideways, 2 upside down.</summary>
    public readonly record struct Puff(Vector3 At, float Half, int Left, float Alpha, int Flip);

    private readonly List<Puff> _puffs = new();
    private int _made;

    public IReadOnlyList<Puff> Puffs => _puffs;

    /// <summary>The puff's life is one of these numbers.</summary>
    private void Add(int life, Vector3 at, float half)
    {
        if (_puffs.Count >= Most) return;
        _puffs.Add(new Puff(at + new Vector3(0, 5, 0), half, life, 0, _made++ & 3));
    }

    /// <summary>A foot landing while running (0x0025BFFC, 0x001F9008): <paramref name="aside"/> degrees to the side, <paramref name="ahead"/> forward.</summary>
    public void Foot(Vector3 at, float facing, float aside, float ahead) => Add(10, at + Turn.Forward(facing + aside) * ahead, 20);

    /// <summary>Someone taking off in a jump or landing (0x0027FD54): one in the middle and eight around, which do not all start together.</summary>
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
