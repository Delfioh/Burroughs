using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>
/// A corner of a veil: where it is in front of the camera, which point of the picture falls there (V from below, as on the 3DS), how visible it is.
/// </summary>
public readonly record struct FilterPoint(Vector2 At, Vector2 Picture, float Alpha);

/// <summary>A picture laid in the veil, in triangles.</summary>
public sealed record FilterSheet(string Picture, EffectBlend Blend, bool Mirrored, FilterPoint[] Triangles);

/// <summary>
/// The veils FILTER00–10 of the actions that bring someone down: a picture of interface/BtlFilter laid <see cref="Ahead"/> units in front of the battle camera,
/// over background and enemies. The numbers are in the factory (0x002467B0), the movement in 0x003477F8, the fading in 0x00340958.
/// </summary>
public sealed class ScreenFilter
{
    public const float Ahead = 11;

    private sealed record Look(string Picture, float HalfWidth, float HalfHeight, EffectBlend Blend, float SlidesU, float SlidesV, float Turns, float Grows, int Every, int In, int Stays, int Out);

    private static readonly Look[] Looks =
    {
        new("agi_b", 8.5f, 9, EffectBlend.Add, 0, 0.002f, 0, 0, 0, 3, 10, 4),
        new("buf_a", FanRadius, FanRadius, EffectBlend.Mix, 0.0001f, 0.0005f, 0, 0, 0, 2, 13, 4),
        new("zio_b", 4.2f, 3, EffectBlend.Add, 0, 0, 0, 0, 0, 3, 9, 5),
        new("zan_a", 10, 9, EffectBlend.Add, -0.07f, 0.04f, 4, 0.002f, 2, 9, 13, 4),
        new("hama1", 7.1f, 5.1f, EffectBlend.Add, 0, 0.001f, 0, 0, 0, 3, 14, 3),
        new("mudo", 9, 9, EffectBlend.Mix, 0, 0, -0.3f, 0, 1, 6, 26, 10),
        new("mgd", 9.1f, 8.1f, EffectBlend.Mix, 0, 0, -26.1f, 0, 1, 3, 20, 17),
        new("thrgh", 9, 9, EffectBlend.Add, 0, 0, -60, 0, 1, 3, 15, 12),
        new("cut", 7, 4.5f, EffectBlend.Invert, 0, 0, 0, 0.0011f, 1, 4, 24, 5),
        new("bloat", 5.4f, 4, EffectBlend.Mix, 0, 0, 0, 0.01f, 0, 3, 8, 5),
        new("ev_01", 7.1f, 7.1f, EffectBlend.Add, 0, 0, -40.6f, 0, 1, 3, 20, 17),
    };

    private const int Ice = 1, Lightning = 2, Light = 4;
    /// <summary>Ice is a fan of eight slices, fainter in the middle (0x00348450).</summary>
    private const float FanRadius = 9.5f, FanCentre = 0.8f, FanMiddle = 0.414f, FanFar = 0.828f;
    private const int FanSlices = 8;
    /// <summary>There are two lightning bolts, and each jumps elsewhere every 21 steps; the second starts from 16 (0x0034B920).</summary>
    private const int Bolts = 2, BoltJumps = 21, BoltApart = 16;
    private const float BoltFar = 3, BoltSpread = 1.2f;
    /// <summary>Light has a second picture over the first (0x0034C498).</summary>
    private static readonly Look SecondLight = new("hama2", 6.7f, 8, EffectBlend.Add, 0, 0.004f, 0, 0, 0, 3, 14, 3);

    private readonly int _number;
    private readonly Look _look;
    private readonly Random _dice;
    private readonly (Vector2 At, int Count)[] _bolts;
    private int _step;
    private float _angle, _scale = 1;

    public static int Count => Looks.Length;
    public static IEnumerable<string> Pictures => Looks.Select(l => l.Picture).Append(SecondLight.Picture);

    public ScreenFilter(int number, Random dice)
    {
        if (number < 0 || number >= Looks.Length) throw new ArgumentOutOfRangeException(nameof(number));
        (_number, _look, _dice) = (number, Looks[number], dice);
        _bolts = number == Lightning ? Enumerable.Range(0, Bolts).Select(i => (Elsewhere(), i * BoltApart)).ToArray() : Array.Empty<(Vector2, int)>();
    }

    public bool Over => _step >= _look.In + _look.Stays + _look.Out;

    /// <summary>How visible it is: it comes in, stays, leaves. It stops coming in one step early, so it is never full: frost gets to half.</summary>
    public float Alpha => Math.Clamp(Math.Min(_step, _look.In - 1) / (float)_look.In - Math.Max(0, _step - _look.In - _look.Stays + 1) / (float)_look.Out, 0, 1);

    /// <summary>A thirtieth of a second.</summary>
    public void Step()
    {
        _step++;
        if (_look.Every == 0 || _step % _look.Every == 0) _angle = (_angle + _look.Turns) % 360;
        _scale = (_scale + _look.Grows) * (1 + _look.Grows);
        for (int i = 0; i < _bolts.Length; i++)
        {
            int count = _bolts[i].Count + 1;
            _bolts[i] = (count % BoltJumps == 0 ? Elsewhere() : _bolts[i].At, count);
        }
    }

    public IEnumerable<FilterSheet> Sheets()
    {
        if (_number == Ice) return new[] { new FilterSheet(_look.Picture, _look.Blend, true, Fan().ToArray()) };
        if (_number == Lightning) return new[] { new FilterSheet(_look.Picture, _look.Blend, false, _bolts.SelectMany(b => Plane(_look, b.At)).ToArray()) };
        var all = new List<FilterSheet> { new(_look.Picture, _look.Blend, false, Plane(_look, Vector2.Zero).ToArray()) };
        if (_number == Light) all.Add(new FilterSheet(SecondLight.Picture, SecondLight.Blend, false, Plane(SecondLight, Vector2.Zero).ToArray()));
        return all;
    }

    private Vector2 Elsewhere()
    {
        var (sin, cos) = MathF.SinCos(_dice.NextSingle() * MathF.Tau);
        return new Vector2(cos, sin) * (BoltFar + (_dice.NextSingle() - 0.5f) * 2 * BoltSpread);
    }

    private Vector2 Turned(Vector2 p)
    {
        var (sin, cos) = MathF.SinCos(_angle * MathF.PI / 180);
        return new Vector2(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos) * _scale;
    }

    private IEnumerable<FilterPoint> Plane(Look look, Vector2 at)
    {
        var slid = new Vector2(look.SlidesU, look.SlidesV) * _step;
        FilterPoint Corner(int x, int y) => new(at + Turned(new Vector2((x * 2 - 1) * look.HalfWidth, (y * 2 - 1) * look.HalfHeight)), new Vector2(x, y) + slid, Alpha);
        return new[] { Corner(0, 1), Corner(0, 0), Corner(1, 0), Corner(0, 1), Corner(1, 0), Corner(1, 1) };
    }

    private IEnumerable<FilterPoint> Fan()
    {
        var slid = new Vector2(_look.SlidesU, _look.SlidesV) * _step;
        FilterPoint Edge(int i)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / FanSlices);
            return new FilterPoint(new Vector2(cos, sin) * FanRadius, new Vector2(i % 2 == 0 ? FanFar : 0, 1) + slid, Alpha);
        }
        for (int i = 0; i < FanSlices; i++)
        {
            yield return new FilterPoint(Vector2.Zero, new Vector2(FanMiddle, 0) + slid, Alpha * FanCentre);
            yield return Edge(i);
            yield return Edge(i + 1);
        }
    }
}
