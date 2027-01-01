using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>The trigger points of an area, and which one is being touched (0x00280F3C).</summary>
public sealed class Doorways
{
    /// <summary>The heights at which the game measures the walker: one for planes to cross, one for boxes to stand in.</summary>
    private const float CrossHeight = 110, StandHeight = 105;

    public IReadOnlyList<Doorway> All { get; }

    public Doorways(IEnumerable<Doorway> here) => All = here.ToArray();

    /// <param name="body">The body, not the figure that follows it.</param>
    /// <param name="before">Where it was one step earlier.</param>
    public Doorway? Touched(Vector3 body, Vector3 before, float facing)
    {
        Doorway? found = null;
        // The game looks at all of them and keeps the last.
        foreach (var door in All)
            if (Crossed(door.Kind) ? Crosses(door, body, before) : (AnyWay(door.Kind) || Away(door, facing)) && Holds(door, body)) found = door;
        return found;
    }

    /// <summary>Points that count when they are crossed, in the right direction and looking anywhere (0x00281160). For the others it is enough to stand inside (0x002EAFE4).</summary>
    public static bool Crossed(DoorwayKind kind) => (int)kind is 0 or 1 or 2 or 0xA or 0xF or 0x27 or 0x29 or 0x2A or >= 0x38 and <= 0x3B;

    /// <summary>Points that trigger from whichever side you come (0x002E00F0): among those we use, the events.</summary>
    public static bool AnyWay(DoorwayKind kind) => (int)kind is 0x0E or 0x11 or 0x14 or 0x16 or 0x17 or 0x19 or 0x1F or 0x25 or 0x26 or 0x28 or >= 0x2E and <= 0x37 or 0x3C;

    /// <summary>
    /// When a script starts a gauntlet scan, whoever stepped on the point must stand on it and face it: 150 units away, or turned by more than 60 degrees, they are put back
    /// on it (0x001BD5F4, 0x001BD6A8). Compared with the original on e508_15, from both sides. A point of another map no longer counts: see 0x002819F8.
    /// </summary>
    public static bool Astray(Doorway door, int map, Vector3 at, float facing) => door.Map == map && (MathF.Abs(Turn.Between(facing, Stance(door))) > 60 || Vector3.Distance(at, door.At) >= 150);
    /// <summary>How one faces a point when standing on it: opposite to its own heading.</summary>
    public static float Stance(Doorway door) => Turn.Whole(door.Facing + 180);

    /// <summary>The others are used only when facing opposite to them.</summary>
    private static bool Away(Doorway door, float facing) => MathF.Abs(Turn.Between(Turn.Whole(door.Facing), Turn.Whole(facing))) > 90;

    private static (float Side, float Up, float Ahead) Within(Doorway door, Vector3 at, float height) => Within(door.At, door.Facing, at, height);
    private static (float Side, float Up, float Ahead) Within(Vector3 place, float facing, Vector3 at, float height)
    {
        var gap = at - place;
        Vector3 ahead = -Turn.Forward(facing), side = new(ahead.Z, 0, -ahead.X);
        return (Vector3.Dot(gap, side), gap.Y + height, Vector3.Dot(gap, ahead));
    }

    private static bool Crosses(Doorway door, Vector3 body, Vector3 before)
    {
        var (width, height, _) = door.Extent;
        var (side, up, ahead) = Within(door, body, CrossHeight);
        return ahead >= 0 && Within(door, before, CrossHeight).Ahead < 0 && MathF.Abs(side) <= width / 2 && up >= 0 && up <= height;
    }

    /// <summary>Whether this step crosses a line on the ground, two meters high (type 0x3A, which places those who jump out: 0x0021DC80).</summary>
    internal static bool Passes(Vector3 at, float facing, float width, Vector3 body, Vector3 before, float heading)
    {
        var (side, up, ahead) = Within(at, facing, body, CrossHeight);
        return MathF.Abs(Turn.Between(Turn.Whole(facing), Turn.Whole(heading))) > 90 && ahead >= 0 && Within(at, facing, before, CrossHeight).Ahead < 0 && MathF.Abs(side) <= width / 2 && up >= 0 && up <= 200;
    }

    /// <summary>The golden grid that announces a passage: next to what is crossed the game puts a second volume, equally wide, two meters
    /// taller above and below and 800 deep, which counts whichever way one looks (0x0027C0EC, 0x00281770). Null when far from all of them.</summary>
    public Doorway? Warned(Vector3 body)
    {
        Doorway? found = null;
        foreach (var door in All)
            if (door.Warning >= 0)
            {
                var (width, height, _) = door.Extent;
                var (side, up, ahead) = Within(door, body, StandHeight + 200);
                if (MathF.Abs(side) <= width / 2 && MathF.Abs(ahead) <= 400 && up >= 0 && up <= height + 200) found = door;
            }
        return found;
    }

    private static bool Holds(Doorway door, Vector3 body)
    {
        var (width, height, depth) = door.Extent;
        var (side, up, ahead) = Within(door, body, StandHeight);
        return MathF.Abs(side) <= width / 2 && MathF.Abs(ahead) <= depth / 2 && up >= 0 && up <= height;
    }
}
