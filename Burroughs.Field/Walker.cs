using System;
using System.Collections.Generic;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>Angles as the game counts them: degrees from 0 to 360, 0 toward +Z, 90 toward +X.</summary>
public static class Turn
{
    /// <summary>Radians to degrees, with the game's number (57.325, not 57.296).</summary>
    public const float Degrees = 57.325f, Radians = 0.017453292f;

    /// <summary>0x00287D74: how much to turn to go from one angle to the other. It throws away the decimals.</summary>
    public static float Between(float from, float to)
    {
        if (from < 0 || to < 0) { from += 360; to += 360; }
        float a = (int)from % 360, b = (int)to % 360;
        if (MathF.Abs(a - b) > 180) { if (a < b) a += 360; else b += 360; }
        return b - a;
    }

    public static float Whole(float angle) => angle < 0 ? angle + 360 : angle > 360 ? angle - 360 : angle;

    public static Vector3 Forward(float angle) => new(MathF.Sin(angle * Radians), 0, MathF.Cos(angle * Radians));

    /// <summary>Which way a point is, seen from another (0x00287E4C).</summary>
    public static float Toward(Vector3 from, Vector3 to) => Whole(MathF.Atan2(to.X - from.X, to.Z - from.Z) * Degrees);

    /// <summary>Half the way at a time, never less than one degree; beyond <paramref name="limit"/>, all at once.</summary>
    internal static float Halfway(float from, float to, float limit)
    {
        float turn = Between(from, to), size = MathF.Abs(turn), step = MathF.Max(1, size * 0.5f);
        return size > limit || size <= step ? to : turn >= 0 ? from + step : from - step;
    }
}

/// <summary>The sword at the moment it can hit: where the hit starts from and toward where.</summary>
public readonly record struct Blade(Vector3 At, float Facing);

/// <summary>
/// Whoever walks in a dungeon (0x001FA840), thirty steps a second. The body does 20 per step from the start and stops dead;
/// the figure chases it by a third, and that is where the soft start and stop come from.
/// </summary>
public sealed class Walker
{
    public const float Speed = 20;

    public Vector3 Body { get; private set; }
    /// <summary>Where it is drawn, and what the camera looks at.</summary>
    public Vector3 Shown { get; private set; }
    /// <summary>Where it is going.</summary>
    public float Heading { get; private set; }
    /// <summary>Where the figure looks.</summary>
    public float Facing { get; private set; }
    public bool Moving { get; private set; }

    /// <summary>How far along the sword hit is, in steps; −1 if there is none.</summary>
    public int Slash { get; private set; } = -1;
    /// <summary>The sword, only in the four steps in which it wounds.</summary>
    public Blade? Cut { get; private set; }

    /// <summary>The weapon in hand: which hit it deals.</summary>
    public int Arm { get; set; }
    public Swing Swing => Swing.All[Math.Clamp(Arm, 0, Swing.All.Count - 1)];

    private float _stick, _fall;

    /// <summary>The people around: you do not pass through them (0x0027FAB8).</summary>
    public IEnumerable<Passerby> Crowd { get; set; } = Array.Empty<Passerby>();

    /// <summary>
    /// On the world map (0x002FB94C) you go at 35 per step, straight where the stick says: no thirty-two directions, no chasing by the figure, and the
    /// fall is that of someone being placed on the ground. There is no sword.
    /// </summary>
    public const float WorldSpeed = 35;
    public bool World { get; }

    public Walker(Vector3 at, float heading, bool world = false)
    {
        Body = Shown = at;
        Heading = Facing = heading;
        World = world;
    }

    /// <summary>Whether there was a floor underneath at the last step.</summary>
    public bool Standing { get; private set; } = true;

    private void Stride(Ground ground, Vector2 stick, float camera)
    {
        Moving = MathF.Abs(stick.X) >= 0.5f || MathF.Abs(stick.Y) >= 0.5f;
        if (!Moving) return;
        float angle = MathF.Atan2(stick.X, stick.Y) * Turn.Degrees - camera;
        Heading = Facing = -(angle < 0 ? angle + 360 : angle > 360 ? angle - 360 : angle);
        var to = Body + Turn.Forward(Heading) * WorldSpeed;
        Standing = ground.Push(ref to, Body);
        Body = Shown = to;
    }

    /// <summary>Stops them where they are seen: the body goes back to the figure, which otherwise would still move one step further (0x00272A78, 0x002727AC).</summary>
    public void Halt()
    {
        (Body, Heading) = (Shown, Facing);
        Moving = false;
    }

    /// <summary>A passage carries them, without walking.</summary>
    public void Carry(Vector3 at, float facing) => (Body, Shown, Heading, Facing) = (at, at, facing, facing);

    /// <param name="stick">X right, Y forward. Below half travel you stand still; above, the speed is always the same.</param>
    /// <param name="camera">The camera angle: forward is what it faces.</param>
    /// <param name="slash">Whether a sword hit is dealt in this step.</param>
    public void Step(Ground ground, Vector2 stick, float camera, bool slash = false)
    {
        if (World) { Stride(ground, stick, camera); return; }
        var from = Body;
        bool still = MathF.Abs(stick.X) < 0.5f && MathF.Abs(stick.Y) < 0.5f;
        Cut = null;
        // Pressing again with the gesture almost over, the hit starts over (0x002C98E4).
        if (slash && (Slash < 0 || Slash >= Swing.Again)) Slash = 0;
        // Once the hit is past, someone who wants to walk does not wait for the end of the gesture.
        if (Slash >= Swing.Lasts || Slash >= Swing.Recovers && !still) Slash = -1;
        if (Slash >= 0) { Strike(ground, from, Slash++); return; }
        bool settled = still && MathF.Abs(_fall) < 0.1f;
        var to = settled ? from : from - new Vector3(0, 2 + _fall, 0);
        if (to.Y < -20000) to.Y = 1000;
        if (still) Moving = false;
        else
        {
            float angle = MathF.Atan2(stick.X, stick.Y) * Turn.Degrees;
            // At the first step the game does not record the angle: at the second it smooths starting from that of the previous walk.
            if (Moving) angle = _stick = Turn.Halfway(_stick, angle, 60);
            Moving = true;
            // Thirty-two directions in all.
            float seen = Turn.Whole(angle - camera);
            while (seen >= 360) seen -= 360;
            while (seen < 0) seen += 360;
            Heading = Turn.Whole(Turn.Halfway(Heading, -((int)((seen + 5.625f) / 11.25f) * 11.25f), 30));
            to += Turn.Forward(Heading) * Speed;
            foreach (var one in Crowd) to = one.Push(to);
        }
        if (!settled) _fall = ground.Push(ref to, from) ? 0 : MathF.Min(20, _fall + 2);
        Body = to;
        var gap = Body - Shown;
        Shown += still ? new Vector3(gap.X * 0.5f, gap.Y * (1 / 3f), gap.Z * 0.5f) : gap * (1 / 3f);
        Face();
    }

    private void Strike(Ground ground, Vector3 from, int time)
    {
        Moving = false;
        if (time == 0) return;
        if (time < Swing.Lunge.Length && Swing.Lunge[time] > 0)
        {
            var to = from - new Vector3(0, 2 + _fall, 0) + Turn.Forward(Heading) * Swing.Lunge[time];
            _fall = ground.Push(ref to, from) ? 0 : MathF.Min(20, _fall + 2);
            Body = to;
        }
        Shown += (Body - Shown) * (1 / 3f);
        if (time >= Swing.CutFrom && time <= Swing.CutTo) Cut = new Blade(Shown, Heading);
        if (time > 1) Shown += (Body - Shown) * (1 / 3f);
        Face();
    }

    /// <summary>0x00280BF8: the figure turns toward where it is going, a fifth or a third at a time, never less than 5 degrees.</summary>
    private void Face()
    {
        float turn = Turn.Between(Facing, Heading), size = MathF.Abs(turn), step = MathF.Max(5, size * (size < 15 ? 0.2f : 1 / 3f));
        Facing = Turn.Whole(size <= step ? Heading : turn < 0 ? Facing - step : Facing + step);
    }
}
