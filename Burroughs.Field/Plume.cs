using System;
using System.Collections.Generic;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>A particle, as it is now.</summary>
/// <param name="Size">Edge to edge, for a picture of 32 points (0x002DE554; measured in the original, map 6 area 5).</param>
public readonly record struct Mote(Vector3 At, float Size, float Angle, byte R, byte G, byte B, byte A, int Age = 0, int Slot = 0);

/// <summary>
/// The particles of a source, one step at a time: smoke rises and sways (0x002DD100), the dots of P-ATOM go straight and bounce off the sphere that holds them
/// (0x002D065C), and on the maps they are flies and moths; P-SPHRE turns on circles of a widening sphere (0x002E5C18); sparks (0x002DDA20) start from a point of the sphere and move away from it, falling.
/// </summary>
public sealed class Plume
{
    private const int Crowd = 300;

    private struct Grain
    {
        public bool Alive;
        public int Age;
        public Vector3 At, Up, Side;
        public float Speed, Phase, Pace, Wide, Widens, Was, Radius, Grows, Big, Tilt, Spin, Round, Fallen;
        public Vector3 Centre;
        public Vector2 Lean;
    }

    private readonly PlumeSheet _sheet;
    private readonly Func<float> _dice;
    private Vector3 _at;
    private readonly Grain[] _grains;
    private readonly List<Mote> _seen = new();
    private float _due;
    private int _age;

    public IReadOnlyList<Mote> Seen => _seen;
    /// <summary>No more will be born, and none is left.</summary>
    public bool Over => _sheet.Lasts > 0 && _age >= _sheet.Lasts && _seen.Count == 0;
    public PlumeSheet Sheet => _sheet;
    /// <summary>How many there can be at once: each has its own place (<see cref="Mote.Slot"/>).</summary>
    public int Room => _grains.Length;
    /// <summary>Whoever is at the head of a trail moves, changes size and takes the color of whoever carries it (0x0024C584, 0x0024C5B0, 0x001E1900). They apply to P-SPHRE.</summary>
    public Vector3 At { set => _at = value; }
    public float Zoom { get; set; } = 1;
    public Vector4 Tint { get; set; } = Vector4.One;

    /// <param name="dice">A random number, from 0 to 1 excluded.</param>
    public Plume(PlumeSheet sheet, Vector3 at, Func<float> dice)
    {
        (_sheet, _at, _dice) = (sheet, at, dice);
        _grains = new Grain[Math.Min(Crowd, sheet.Life * sheet.Count)];
    }

    /// <summary>A value of its own: between the full one and the full one less the amount it may fall short.</summary>
    private float Some(float full, float spread) => full * (1 - spread + _dice() * spread);
    private float Either() => (_dice() - 0.5f) * 2;
    private static Vector3 Unit(Vector3 v) => v.Length() is > 0 and var long_ ? v / long_ : v;

    public void Step()
    {
        _seen.Clear();
        bool first = _age == 0 && _sheet.Running;
        int born;
        float share = _sheet.CountSpread > 0 ? _dice() * (1.1f - _sheet.CountSpread) : 1;
        if (first) born = (int)(share * _grains.Length);
        else
        {
            _due += _sheet.Count * share;
            born = (int)_due;
            _due -= born;
            if (_sheet.Lasts > 0 && _age >= _sheet.Lasts) born = 0;
        }
        for (int i = 0; i < _grains.Length; i++)
        {
            ref var g = ref _grains[i];
            if (g.Alive && g.Age >= _sheet.Life) g.Alive = false;
            if (g.Alive)
            {
                if (_sheet.Kind == PlumeKind.Smoke) Drift(ref g); else if (_sheet.Kind == PlumeKind.Spark) Fly(ref g); else if (_sheet.Kind == PlumeKind.Orbit) Circle(ref g); else Buzz(ref g);
            }
            else
            {
                if (born == 0) continue;
                born--;
                g = Born(first);
            }
            _seen.Add(Look(g) with { Slot = i });
            g.Age++;
        }
        _age++;
    }

    private Grain Born(bool old)
    {
        var s = _sheet;
        var g = new Grain { Alive = true, Age = old ? (int)(_dice() * s.Life) : 0 };
        int age = g.Age;
        if (s.Kind == PlumeKind.Smoke)
        {
            Vector3 Turned(Vector3 v) => Vector3.Transform(v, s.Facing);
            g.Up = Turned(Vector3.UnitY);
            g.Side = Turned(Unit(new(Either(), 0, Either())));
            g.Speed = Some(s.Speed.From, s.Speed.Spread);
            g.Wide = Some(s.Sway.From, s.Sway.Spread);
            g.Widens = (Some(s.Sway.To, s.SwaySpread) - g.Wide) / s.Life;
            g.Pace = Some(s.SwaySpeed.From, s.SwaySpeed.Spread);
            g.Phase = _dice() * MathF.Tau;
            g.Was = MathF.Sin(g.Phase);
            g.At = _at + g.Side * Either() * s.Radius.From;
            if (age > 0)
            {
                (g.Phase, g.Wide) = (g.Phase + g.Pace * age, g.Wide + g.Widens * age);
                g.Was = MathF.Sin(g.Phase);
                g.At += g.Up * (g.Speed * age - s.Pull * age * age / 2) + g.Side * g.Wide * g.Was;
                (g.Phase, g.Wide) = (g.Phase + g.Pace, g.Wide + g.Widens);
            }
        }
        else if (s.Kind == PlumeKind.Spark)
        {
            g.Up = Unit(new(Either(), Either(), Either()));
            g.Speed = MathF.Abs(Some(s.Speed.From, s.Speed.Spread));
            g.At = _at + g.Up * Some(s.Radius.From, s.Radius.Spread);
            if (s.Speed.From < 0) g.Up = -g.Up;
            if (age > 0) g.At += g.Up * MathF.Max(0, g.Speed * age + s.Pull * age * age / 2) - Vector3.UnitY * (s.Falls * age * age / 2);
        }
        else if (s.Kind == PlumeKind.Orbit)
        {
            g.Centre = _at;
            g.Radius = Some(s.Radius.From, s.Radius.Spread) * Zoom;
            g.Grows = (Some(s.Radius.To, s.EndSpread) * Zoom - g.Radius) / s.Life;
            g.Speed = Some(s.Speed.From, s.Speed.Spread);
            g.Phase = _dice() * MathF.PI / 2;
            g.Lean = new(Either() * MathF.PI, Either() * MathF.PI);
            (g.Radius, g.Fallen) = (g.Radius + g.Grows * age, -s.Falls * Zoom * age * age / 2);
            g.Round = g.Phase;
            g.At = On(g);
        }
        else
        {
            g.Up = Unit(new(Either(), Either(), Either()));
            g.Speed = MathF.Abs(Some(s.Speed.From, s.Speed.Spread));
            float from = Some(s.Radius.From, s.Radius.Spread), to = Some(s.Radius.To, s.EndSpread);
            g.Grows = (to - from) / s.Settles;
            g.Radius = from + g.Grows * Math.Min(age, s.Settles);
            g.At = _at + Unit(new(Either(), Either(), Either())) * g.Radius;
        }
        g.Big = Some(1, s.Scale.Spread);
        g.Spin = s.Turns ? Some(1, s.Angle.Spread) * (_dice() < 0.5f ? -1 : 1) : 1;
        g.Tilt = s.Turns ? _dice() * MathF.Tau : 0;
        return g;
    }

    private void Drift(ref Grain g)
    {
        float now = MathF.Sin(g.Phase);
        g.At += g.Side * g.Wide * (now - g.Was) + g.Up * (g.Speed - _sheet.Pull * g.Age);
        (g.Was, g.Phase, g.Wide) = (now, g.Phase + g.Pace, g.Wide + g.Widens);
    }

    private void Fly(ref Grain g) => g.At += g.Up * MathF.Max(0, g.Speed + _sheet.Pull * g.Age) - Vector3.UnitY * (_sheet.Falls * g.Age);

    /// <summary>The circle lies flat, then it turns around the up axis and tilts around the right axis (0x00248444).</summary>
    private static Vector3 On(in Grain g)
    {
        var (sin, cos) = MathF.SinCos(g.Round - g.Lean.Y);
        var (up, flat) = MathF.SinCos(g.Lean.X);
        return g.Centre + new Vector3(g.Radius * cos, g.Fallen - g.Radius * sin * up, g.Radius * sin * flat);
    }

    private void Circle(ref Grain g)
    {
        g.Fallen -= _sheet.Falls * Zoom * g.Age;
        g.Radius += g.Grows;
        g.Round = g.Phase + (g.Speed + _sheet.Pull * g.Age / 2) * g.Age;
        g.At = On(g);
    }

    private void Buzz(ref Grain g)
    {
        if (g.Age < _sheet.Settles) g.Radius += g.Grows;
        float run = MathF.Max(0, g.Speed + _sheet.Pull * g.Age);
        var to = g.At + g.Up * run;
        var out_ = to - _at;
        if (out_.Length() is var far && far > g.Radius)
        {
            // Past the edge: it gets there, and does the rest bouncing back, a bit askew.
            var wall = Unit(out_);
            var back = g.Up - wall * (2 * Vector3.Dot(wall, g.Up) * (0.925f + 0.075f * _dice()));
            float past = far - g.Radius;
            to = g.At + g.Up * (run - past) + back * past;
            g.Up = back;
        }
        g.At = to;
    }

    private Mote Look(in Grain g)
    {
        var s = _sheet;
        float gone = g.Age / (float)s.Life;
        float Between(float a, float b) => a + (b - a) * gone;
        byte Tone(byte a, byte b) => (byte)Between(a, b);
        int comes = (int)(s.Life * s.Appears), leaves = (int)(s.Life * s.Fades);
        float shown = g.Age < comes ? g.Age / (float)comes : g.Age > leaves ? (s.Life - g.Age) / (float)(s.Life - leaves) : 1;
        float size = s.Sizes?.Now(g.Age, s.Life) ?? Between(s.Scale.From, s.Scale.To), tilt = Between(s.Angle.From, s.Angle.To) * g.Spin + g.Tilt;
        if (Zoom != 1 || Tint != Vector4.One)
        {
            var own = s.Hues?.Now(g.Age, s.Life) ?? new Vector4(Between(s.Young.R, s.Old.R), Between(s.Young.G, s.Old.G), Between(s.Young.B, s.Old.B), 255) / 255;
            own *= Tint * 255;
            return new(g.At, size * g.Big * Zoom, tilt, (byte)own.X, (byte)own.Y, (byte)own.Z, (byte)(s.Alpha * shown * Tint.W), g.Age);
        }
        if (s.Hues?.Now(g.Age, s.Life) is { } hue) return new(g.At, size * g.Big, tilt, (byte)(hue.X * 255), (byte)(hue.Y * 255), (byte)(hue.Z * 255), (byte)(s.Alpha * shown), g.Age);
        return new(g.At, size * g.Big, tilt,
            Tone(s.Young.R, s.Old.R), Tone(s.Young.G, s.Old.G), Tone(s.Young.B, s.Old.B), (byte)(s.Alpha * shown), g.Age);
    }
}
