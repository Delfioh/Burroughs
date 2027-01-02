using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>
/// Whom the camera looks at during an action.
/// </summary>
/// <param name="Chest">Its chest, or the center of the horde.</param>
/// <param name="Row">The row: 0 the usual one, 1 in front of a horde, 2 at the back.</param>
/// <param name="Horde">It is made of many figures.</param>
public readonly record struct CameraAim(Vector3 Chest, int Row = 0, bool Horde = false);

/// <summary>
/// The battle's shots, as written in the game's function 0x003D8704. The battle starts with the first (0x003D5A5C). For the others the game also writes a tilt (between -6 and -10)
/// and a turn (180): when they are used instead of the direction is not known, and they are left out.
/// </summary>
/// <param name="Fov">Vertical field of view, in degrees.</param>
public readonly record struct BattleCamera(Vector3 Position, Vector3 Direction, float Fov)
{
    public static readonly BattleCamera[] Presets =
    {
        new(new Vector3(0, 6.3f, 44.5f), new Vector3(0, 0, -1), 35),
        new(new Vector3(0, 2.3f, 55), new Vector3(0, 0, -1), 35),
        new(new Vector3(0.7f, 5.3f, 39.6f), new Vector3(0.8f, 0, -0.6f), 35),
        new(new Vector3(1.8f, 4, 46.5f), new Vector3(0, 0, -1), 30),
        new(new Vector3(0, 2.3f, 55), new Vector3(0, 0, -1), 35),
        new(new Vector3(0, 2.3f, 53.3f), new Vector3(0, 0, -1), 35),
    };

    /// <summary>Distance of the point looked at (sheet of the first shot, +0x30).</summary>
    public const float Gaze = 44.5f;

    /// <summary>
    /// Where the camera stands on an ally's turn (0x003D6870), depending on seat and size. The point looked at stays where it is: measured in the original, 13.65 and 6.89 degrees of
    /// turn.
    /// </summary>
    /// <param name="away">How much of the offset is left: it goes away while centering the target.</param>
    public static (Vector3 At, Vector3 To) Beside(int seat, int build, Vector3 at, Vector3 to, float away = 1)
    {
        if (seat is < 0 or > 3) return (at, to);
        var by = new Vector3(new[] { -12, -6, 6, 12 }[seat], build switch { 1 => -3.5f, 2 => 3, _ => 0 }, 0) * away;
        return (at + by, to * (Beyond / Gaze) - by);
    }

    private const float Beyond = 49.45f;

    /// <summary>How much of the chooser's offset is left at a given step of an action.</summary>
    public static float Leaves(IEnumerable<CameraMove> moves, float step)
    {
        foreach (var m in moves) if (m.Kind is CameraMoveKind.Centers or CameraMoveKind.CentersToo) return 1 - m.PartAt(step);
        return 1;
    }

    /// <summary>The six ways of moving the point looked at (0x004398E8).</summary>
    private static readonly Vector3[] Gazes = { new(-7.5f, 0, 0), new(5, 0, 0), new(0, 18, 0), new(0, 2, 0), new(0, 6, 0), new(0, -14, 0) };

    /// <summary>
    /// Where the camera is and what it looks at, at a given step of an action. Those that advance or move carry the point with them; Gazes, Turns and Sweeps move only the point,
    /// each from where it found it (0x003D7470, 0x003D7338 and 0x003D6DA8, arithmetic in 0x003D618C and 0x003D6300).
    /// </summary>
    /// <param name="aim">Who is looked at.</param>
    /// <param name="tilt">How much and to which side it tilts, from -1 to 1.</param>
    /// <param name="drift">How far the encounter keeps the camera moved: already included here.</param>
    public (Vector3 At, Vector3 To, float Roll) During(IReadOnlyList<CameraMove> moves, float step, CameraAim aim, float tilt, Vector3 drift = default) => During(moves, moves.Count, step, aim, tilt, drift);

    private (Vector3 At, Vector3 To, float Roll) During(IReadOnlyList<CameraMove> moves, int count, float step, CameraAim aim, float tilt, Vector3 drift)
    {
        Vector3 at = Position + drift, off = default;
        float roll = 0;
        for (int i = 0; i < count; i++)
        {
            var move = moves[i];
            float part = move.PartAt(step);
            switch (move.Kind)
            {
                case CameraMoveKind.Closer: at.Z -= Nearing(move, aim) * part; break;
                case CameraMoveKind.Back: at.Z += move.By * part; break;
                case CameraMoveKind.Tilts when !aim.Horde: roll = move.By * 0.01f * part * tilt; break;
                case CameraMoveKind.Centers or CameraMoveKind.CentersToo: at += (Seen(aim) - (Position + drift + Direction * Gaze) - Vector3.UnitZ * Walked(moves, Math.Min(step, move.Step + move.Lasts), aim)) * part; break;
                case CameraMoveKind.Gazes or CameraMoveKind.Turns or CameraMoveKind.Sweeps when step >= move.Step:
                    var (from, to, _) = During(moves, i, move.Step, aim, tilt, drift);
                    var was = to - Direction * Gaze;
                    off = was + (move.Kind == CameraMoveKind.Gazes ? Gazes[Math.Clamp(move.By, 0, Gazes.Length - 1)] - was : Aside(move, moves.Take(i), from, from + to)) * part;
                    break;
            }
        }
        return (at, Direction * Gaze + off, roll);
    }

    /// <summary>
    /// The point that ends up in the middle of the screen: the chest. For a horde, and for whoever stands in front of it, the game takes the height, and the rest from the direction
    /// of the look (0x00344ADC).
    /// </summary>
    private Vector3 Seen(CameraAim aim) => new(aim.Horde ? Direction.X : aim.Chest.X, aim.Chest.Y, aim.Horde || aim.Row == 1 ? Direction.Z : aim.Chest.Z);

    /// <summary>
    /// How far it advances (0x00344930): never closer than 26 to the target, or 76 if the target is in the back row, which makes it move back. The still camera and the row count. It
    /// does not advance on a horde.
    /// </summary>
    private float Nearing(CameraMove move, CameraAim aim) =>
        aim.Horde ? 0 : Math.Min(move.By, Math.Abs((aim.Row switch { 1 => 15, 2 => -20, _ => 0 }) - Position.Z) - (aim.Row == 2 ? 76 : 26));

    /// <summary>How far the point moves: as if the camera turned around it, while the camera stays still.</summary>
    private float Walked(IReadOnlyList<CameraMove> moves, float step, CameraAim aim)
    {
        float walked = 0;
        foreach (var m in moves) walked += m.PartAt(step) * m.Kind switch { CameraMoveKind.Closer => -Nearing(m, aim), CameraMoveKind.Back => m.By, _ => 0 };
        return walked;
    }

    /// <summary>How far the point moves: as if the camera turned around it, while the camera stays still.</summary>
    private static Vector3 Aside(CameraMove move, IEnumerable<CameraMove> before, Vector3 from, Vector3 seen)
    {
        bool turns = move.Kind == CameraMoveKind.Turns;
        var by = turns ? Gazes[Math.Clamp(move.By, 0, Gazes.Length - 1)] : new Vector3(move.By, 0, 0);
        from.Y = seen.Y = 0;
        var around = seen + by;
        float far = turns ? move.Far : before.LastOrDefault(m => m.Kind == CameraMoveKind.Turns).Far; // Sweeps uses the distance of whoever turned before
        var ahead = seen + new Vector3(turns ? 0 : move.By * 0.5f, 0, far);
        return by - (around + Vector3.Normalize(ahead - around) * Vector3.Distance(from, seen) - from);
    }

    /// <summary>
    /// Size of an enemy's pixel in 3D space (0x003C0D08): enough to take one pixel of the upper screen, 240 high, in its row and with the first shot. The rows are at z 0, 15 and
    /// -20.
    /// </summary>
    public static float UnitsPerPixel(float z)
    {
        float row = z > 7.5f ? 15 : z < -10 ? -20 : 0;
        return (Presets[0].Position.Z - row) * MathF.Tan(Presets[0].Fov * MathF.PI / 360) / 120;
    }
}
