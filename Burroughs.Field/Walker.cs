using System;
using System.Collections.Generic;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>Angoli come li conta il gioco: gradi da 0 a 360, 0 verso +Z, 90 verso +X.</summary>
public static class Turn
{
    /// <summary>Radianti in gradi, col numero del gioco (57,325, non 57,296).</summary>
    public const float Degrees = 57.325f, Radians = 0.017453292f;

    /// <summary>0x00287D74: di quanto girare per andare da un angolo all'altro. Butta via i decimali.</summary>
    public static float Between(float from, float to)
    {
        if (from < 0 || to < 0) { from += 360; to += 360; }
        float a = (int)from % 360, b = (int)to % 360;
        if (MathF.Abs(a - b) > 180) { if (a < b) a += 360; else b += 360; }
        return b - a;
    }

    public static float Whole(float angle) => angle < 0 ? angle + 360 : angle > 360 ? angle - 360 : angle;

    public static Vector3 Forward(float angle) => new(MathF.Sin(angle * Radians), 0, MathF.Cos(angle * Radians));

    /// <summary>Da che parte sta un punto, visto da un altro (0x00287E4C).</summary>
    public static float Toward(Vector3 from, Vector3 to) => Whole(MathF.Atan2(to.X - from.X, to.Z - from.Z) * Degrees);

    /// <summary>Metà della strada per volta, mai meno di un grado; oltre <paramref name="limit"/>, tutta in una volta.</summary>
    internal static float Halfway(float from, float to, float limit)
    {
        float turn = Between(from, to), size = MathF.Abs(turn), step = MathF.Max(1, size * 0.5f);
        return size > limit || size <= step ? to : turn >= 0 ? from + step : from - step;
    }
}

/// <summary>La spada nel momento in cui può colpire: da dove parte il colpo e verso dove.</summary>
public readonly record struct Blade(Vector3 At, float Facing);

/// <summary>
/// Chi cammina in un sotterraneo (0x001FA840), trenta passi al secondo. Il corpo fa 20 a passo da subito e si ferma di colpo;
/// la figura lo insegue di un terzo, e da lì vengono la partenza e l'arresto morbidi.
/// </summary>
public sealed class Walker
{
    public const float Speed = 20;

    public Vector3 Body { get; private set; }
    /// <summary>Dove si disegna, e ciò che la telecamera guarda.</summary>
    public Vector3 Shown { get; private set; }
    /// <summary>Dove va.</summary>
    public float Heading { get; private set; }
    /// <summary>Dove guarda la figura.</summary>
    public float Facing { get; private set; }
    public bool Moving { get; private set; }

    /// <summary>A che punto è il colpo di spada, in passi; −1 se non ce n'è uno.</summary>
    public int Slash { get; private set; } = -1;
    /// <summary>La spada, solo nei quattro passi in cui ferisce.</summary>
    public Blade? Cut { get; private set; }

    /// <summary>L'arma che ha in mano: quale colpo dà.</summary>
    public int Arm { get; set; }
    public Swing Swing => Swing.All[Math.Clamp(Arm, 0, Swing.All.Count - 1)];

    private float _stick, _fall;

    /// <summary>Le persone attorno: non ci si passa attraverso (0x0027FAB8).</summary>
    public IEnumerable<Passerby> Crowd { get; set; } = Array.Empty<Passerby>();

    /// <summary>
    /// Sulla mappa del mondo (0x002FB94C) si va a 35 per passo, dritti dove dice la leva: niente trentadue direzioni, niente rincorsa della figura, e la
    /// caduta è quella di chi viene posato per terra. La spada non c'è.
    /// </summary>
    public const float WorldSpeed = 35;
    public bool World { get; }

    public Walker(Vector3 at, float heading, bool world = false)
    {
        Body = Shown = at;
        Heading = Facing = heading;
        World = world;
    }

    /// <summary>Se all'ultimo passo sotto c'era un pavimento.</summary>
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

    /// <summary>Lo ferma dove lo si vede: il corpo torna alla figura, che se no arriverebbe ancora avanti di un passo (0x00272A78, 0x002727AC).</summary>
    public void Halt()
    {
        (Body, Heading) = (Shown, Facing);
        Moving = false;
    }

    /// <summary>Lo porta un passaggio, senza che cammini.</summary>
    public void Carry(Vector3 at, float facing) => (Body, Shown, Heading, Facing) = (at, at, facing, facing);

    /// <param name="stick">X a destra, Y in avanti. Sotto metà corsa sta fermo; sopra, la velocità è sempre quella.</param>
    /// <param name="camera">L'angolo della telecamera: avanti è ciò che lei ha di fronte.</param>
    /// <param name="slash">Se in questo passo si dà un colpo di spada.</param>
    public void Step(Ground ground, Vector2 stick, float camera, bool slash = false)
    {
        if (World) { Stride(ground, stick, camera); return; }
        var from = Body;
        bool still = MathF.Abs(stick.X) < 0.5f && MathF.Abs(stick.Y) < 0.5f;
        Cut = null;
        // Ripremendo a gesto quasi finito il colpo ricomincia da capo (0x002C98E4).
        if (slash && (Slash < 0 || Slash >= Swing.Again)) Slash = 0;
        // Passato il colpo, chi vuole camminare non aspetta la fine del gesto.
        if (Slash >= Swing.Lasts || Slash >= Swing.Recovers && !still) Slash = -1;
        if (Slash >= 0) { Strike(ground, from, Slash++); return; }
        bool settled = still && MathF.Abs(_fall) < 0.1f;
        var to = settled ? from : from - new Vector3(0, 2 + _fall, 0);
        if (to.Y < -20000) to.Y = 1000;
        if (still) Moving = false;
        else
        {
            float angle = MathF.Atan2(stick.X, stick.Y) * Turn.Degrees;
            // Al primo passo il gioco non si segna l'angolo: al secondo smussa partendo da quello della camminata prima.
            if (Moving) angle = _stick = Turn.Halfway(_stick, angle, 60);
            Moving = true;
            // Trentadue direzioni in tutto.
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

    /// <summary>0x00280BF8: la figura gira verso dove va, un quinto o un terzo per volta, mai meno di 5 gradi.</summary>
    private void Face()
    {
        float turn = Turn.Between(Facing, Heading), size = MathF.Abs(turn), step = MathF.Max(5, size * (size < 15 ? 0.2f : 1 / 3f));
        Facing = Turn.Whole(size <= step ? Heading : turn < 0 ? Facing - step : Facing + step);
    }
}
