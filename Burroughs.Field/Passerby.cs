using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>A person on a map: standing, or going around along their path (0x0021E128), thirty steps a second.</summary>
public sealed class Passerby
{
    /// <summary>How far they walk per step, and how far they keep Flynn away: a walking one less than a standing one (0x0027FAB8).</summary>
    private const float Speed = 4, Body = 50, Stands = 20;
    /// <summary>From how far you can talk to them, and by how much Flynn may be looking elsewhere (0x001D3410); on the world map only the distance counts (0x001FA75C).</summary>
    private const float Near = 90, Aside = 70, NearInWorld = 200;

    private readonly Vector3[] _way;
    private int _step;

    public MapPerson Who { get; }
    public Vector3 At { get; private set; }
    public float Facing { get; private set; }
    public bool Walks => _way.Length > 1;

    /// <param name="ways">The paths of the area.</param>
    public Passerby(MapPerson who, IReadOnlyList<Vector3[]> ways)
    {
        Who = who;
        _way = who.Route is { } n && n < ways.Count ? ways[n] : Array.Empty<Vector3>();
        (At, Facing) = Walks ? (_way[0], 0) : (who.At, who.Facing);
    }

    /// <summary>One step. At the end of the path they reappear at the beginning: that is what the game does.</summary>
    public void Step()
    {
        if (!Walks) return;
        var gap = _way[_step + 1] - At;
        float far = gap.Length();
        if (far < Speed)
        {
            if (++_step + 1 >= _way.Length) _step = 0;
            At = _way[_step];
            return;
        }
        float way = MathF.Atan2(gap.X, gap.Z) * Turn.Degrees, turn = Turn.Between(Facing, way), size = MathF.Abs(turn), step = MathF.Max(1, size / 6);
        Facing = Turn.Whole(size <= step ? way : turn < 0 ? Facing - step : Facing + step);
        At += gap / far * Speed;
    }

    /// <summary>Whether they count as in view (0x00274EB8, the mark at +1 of their entry): within 50 degrees of where the camera looks, in whole degrees.</summary>
    public static bool InView(Vector3 at, Vector3 eye, Vector3 look)
    {
        float Way(Vector3 to) { float way = MathF.Atan2(to.X - eye.X, to.Z - eye.Z) * Turn.Degrees; return way < 0 ? way + 360 : way; }
        return MathF.Abs(Turn.Between(Way(look), Way(at))) < 50;
    }

    /// <summary>They are right on top of the camera, below it: they are not drawn, otherwise they would cover everything (0x00274C50). Figures 5 and 6 are shorter.</summary>
    public bool Covers(Vector3 eye) => MathF.Sqrt((At.X - eye.X) * (At.X - eye.X) + (At.Z - eye.Z) * (At.Z - eye.Z)) < 85 && At.Y < eye.Y && eye.Y - At.Y < (Who.Model is 5 or 6 ? 130 : 250);

    /// <summary>The figures that stay even while a script holds the camera still (0x00274AD4): they are furnishings, not people.</summary>
    public bool Furniture => Who.Model is 16 or 17 or 22;

    /// <summary>
    /// Who is visible now and who counts for the shadow (0x00274A08). On the world map only the three closest to Flynn count; elsewhere whoever is in the framing, removing from the
    /// drawing those who cover the camera. With the still camera of a script only the furnishings remain; while someone speaks only they are visible.
    /// </summary>
    /// <param name="here">Who is there, according to the flags.</param>
    public static (HashSet<Passerby> InView, HashSet<Passerby> Drawn) Seen(IReadOnlyList<Passerby> here, Passerby? speaker, bool staged, bool world, Vector3 hero, Vector3 eye, Vector3 look)
    {
        var view = new HashSet<Passerby>(world ? here.OrderBy(p => Vector3.Distance(p.At, hero)).Take(3) : here.Where(p => InView(p.At, eye, look)));
        if (speaker != null) return (view, new() { speaker });
        return (view, new(here.Where(p => staged ? p.Furniture : view.Contains(p) && !p.Covers(eye))));
    }

    /// <summary>Whoever runs into them is pushed back out, on the level.</summary>
    public Vector3 Push(Vector3 to)
    {
        var gap = new Vector3(to.X - At.X, 0, to.Z - At.Z);
        float far = gap.Length(), room = Body + (Walks ? 0 : Stands);
        if (far > room) return to;
        return new Vector3(At.X, to.Y, At.Z) + gap / (far == 0 ? 0.01f : far) * room;
    }

    /// <summary>Who you talk to by pressing A: the closest of those in front of you.</summary>
    public static Passerby? Heard(IEnumerable<Passerby> all, Vector3 body, float facing, bool world = false) => world
        ? all.FirstOrDefault(p => Vector3.Distance(p.At, body) < NearInWorld)
        : all.Where(p => Vector3.Distance(p.At, body) < Near && MathF.Abs(Turn.Between(facing, MathF.Atan2(p.At.X - body.X, p.At.Z - body.Z) * Turn.Degrees)) < Aside)
            .MinBy(p => Vector3.Distance(p.At, body));

    /// <summary>
    /// Where they are looked at from while speaking (0x002712D4): face on, head and shoulders. If someone strolling has a wall in front they turn a quarter at a time, starting from
    /// Flynn's side; if they are closed in on every side they stay as they are, and the camera takes the longest view.
    /// </summary>
    public (Vector3 From, float Facing) Portrait(Ground ground, Vector3 flynn)
    {
        var chest = At + new Vector3(0, 100, 0);
        Vector3 Eye(float facing) => chest + Turn.Forward(facing) * Away;
        float shown = Facing;
        if (Walks && ground.Blocked(chest, Eye(Facing), out var stop))
        {
            float far = Vector3.Distance(chest, stop), side = Turn.Between(Facing, MathF.Atan2(flynn.X - At.X, flynn.Z - At.Z) * Turn.Degrees) < 0 ? -90 : 90;
            for (int i = 0; i < 4; i++)
            {
                float facing = Turn.Whole(Facing + side * i);
                if (!ground.Blocked(chest, Eye(facing), out stop)) { shown = Facing = facing; break; }
                if (Vector3.Distance(chest, stop) > far) (far, shown) = (Vector3.Distance(chest, stop), facing);
            }
        }
        return (Eye(shown), Turn.Whole(shown + 180));
    }

    private const float Away = 400;
}
