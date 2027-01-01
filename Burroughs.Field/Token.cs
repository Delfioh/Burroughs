using System;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>
/// The token with which Flynn moves on the world map (0x00264B68): it shrinks when it leaves, grows back when it arrives, and between two areas it flies
/// in a straight line. Which of these things it is thinking of is decided by a script (0EC, 0E9) or by whoever has it enter a place.
/// </summary>
public sealed class Token
{
    public enum Mood { Walking = 1, Shrinking = 2, Growing = 3, Gone = 4, Flying = 5, Landed = 6, Hurt = 7 }

    private const float FlightSpeed = 30;

    public Mood Now { get; private set; } = Mood.Walking;
    /// <summary>From 0 to 1: how big it is.</summary>
    public float Size { get; private set; } = 1;
    /// <summary>At what speed its animation runs: while shrinking it runs twice as fast.</summary>
    public float Pace { get; private set; } = 1;
    public Vector3 At { get; private set; }
    public bool Flying => Now == Mood.Flying;

    /// <summary>How much the poison knocks it away from its place (0x00264E18).</summary>
    public Vector3 Shake { get; private set; }
    /// <summary>From 0 to 1, at random.</summary>
    public Func<float> Chance { get; init; } = Random.Shared.NextSingle;
    private const int Shakes = 15;
    private Vector3 _strength;

    private float Shaken(float now, float most)
    {
        float by = most * (0.5f + Chance() * 0.5f);
        now += MathF.Abs(now) >= most * 0.6f ? now > 0 ? -by : by : (Chance() - 0.5f) * by * 2;
        return Math.Clamp(now, -most, most);
    }

    private Vector3 _to, _ahead;
    private int _left;
    private bool _begun;

    public void Be(Mood mood) { if (Now != mood) (Now, _begun) = (mood, false); }

    /// <summary>0x001E2384: 30 per step, and at the last it settles on the exact point.</summary>
    public void Fly(Vector3 from, Vector3 to)
    {
        float away = Vector3.Distance(from, to);
        (At, _to, _ahead, _left) = (from, to, away > 0 ? (to - from) / away : default, (int)(away / FlightSpeed));
        Now = Mood.Flying;
    }

    public void Step()
    {
        switch (Now)
        {
            case Mood.Walking: (Size, Pace) = (1, 1); return;
            case Mood.Shrinking:
                if (!_begun) (_begun, Size, Pace) = (true, 1, 2);
                else if ((Size -= 1 / 30f) < 0.01f) (Size, Now, _begun) = (0.01f, Mood.Gone, false);
                return;
            case Mood.Growing:
                if (!_begun) (_begun, Size, Pace) = (true, 0, 2);
                else if ((Size += 1 / 15f) > 1) (Size, Now, _begun) = (1, Mood.Walking, false);
                return;
            case Mood.Gone: Size = 0; return;
            case Mood.Hurt:
                if (!_begun) (_begun, _left, _strength, Shake) = (true, Shakes, new(16, 40, 16), default);
                else if (_left == 0) (Shake, Now, _begun) = (default, Mood.Walking, false);
                else
                {
                    Shake = new(Shaken(Shake.X, _strength.X), Shaken(Shake.Y, _strength.Y), Shaken(Shake.Z, _strength.Z));
                    _strength -= _strength / (_left-- + 5);
                }
                return;
            case Mood.Flying:
                At += _ahead * FlightSpeed;
                if (--_left <= 0) (At, Now) = (_to, Mood.Landed);
                return;
        }
    }
}
