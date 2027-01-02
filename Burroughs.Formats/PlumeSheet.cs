using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>
/// How particles move: up along a line, swaying, away from a point in every direction, round on a sphere, or at random inside it. In the effect editor P-SMOKE,
/// P-SPARK, P-SPHRE and P-ATOM.
/// </summary>
public enum PlumeKind { Smoke = 1, Spark = 2, Orbit = 4, Atom = 9 }

/// <summary>A value that goes from one end to the other of a particle's life, and how far below it each one can stay (from 0 to 1).</summary>
public readonly record struct PlumeSpan(float From, float To, float Spread);

/// <summary>
/// A particle source placed on a map: an `effect_editor/*.EPL` file of 640 bytes. Names and places of the fields come from the editor, which is still in the
/// program (0x0044FEB0 for smoke, 0x00451BB8 for P-ATOM). The game has ten more kinds, which are not used on maps.
/// </summary>
/// <param name="Life">How many steps a particle lives (LIFE of EMITTER).</param>
/// <param name="Count">How many are born at each step, and how many can be missing.</param>
/// <param name="Picture">The picture's number: `effect/tex/be_NNNN`, counting from zero (0x002FC16C).</param>
public sealed record PlumeSheet(PlumeKind Kind, int Life, int Count, float CountSpread, int Picture)
{
    public const int Size = 640;
    private const int Variant = 0x15C;

    /// <summary>
    /// How the node turns it. In the file the turn is written in reverse: only so do the four jets with the hour in their name (SM03, 06, 09, 12) go four ways, and
    /// 06 as in the original.
    /// </summary>
    public Quaternion Facing { get; init; } = Quaternion.Identity;
    /// <summary>At the first step there are already some, of every age.</summary>
    public bool Running { get; init; }
    /// <summary>For how many steps they are born (LIFE of the node); 0, always.</summary>
    public int Lasts { get; init; }
    /// <summary>Colors and sizes with their stops in between, when there are any.</summary>
    public FlashTint? Hues { get; init; }
    public FlashSpan? Sizes { get; init; }
    /// <summary>How much faster a spark falls at each step.</summary>
    public float Falls { get; init; }
    /// <summary>The colors from young to old: red, green, blue.</summary>
    public (byte R, byte G, byte B) Young { get; init; }
    public (byte R, byte G, byte B) Old { get; init; }
    /// <summary>How visible it is at most, and the parts of its life in which it appears and fades.</summary>
    public int Alpha { get; init; }
    public float Appears { get; init; }
    public float Fades { get; init; }
    /// <summary>Added to what it covers (0x0025741C).</summary>
    public bool Glows { get; init; }
    /// <summary>
    /// In the flashes, what is in front covers it (0x002DF3CC); otherwise it shows through everything. On maps it is always false, and yet walls do cover it
    /// (measured in the original, 3-2): there it is not looked at.
    /// </summary>
    public bool Deep { get; init; }
    /// <summary>The size, and the angle in radians; without <see cref="Turns"/> it does not turn.</summary>
    public PlumeSpan Scale { get; init; }
    public PlumeSpan Angle { get; init; }
    public bool Turns { get; init; }
    /// <summary>How far away it is born; for P-ATOM the radius of the sphere, which changes in <see cref="Settles"/> steps.</summary>
    public PlumeSpan Radius { get; init; }
    public float EndSpread { get; init; }
    public int Settles { get; init; }
    /// <summary>How far it goes at each step (To does not count), and how much is lost or gained at each step.</summary>
    public PlumeSpan Speed { get; init; }
    public float Pull { get; init; }
    /// <summary>The swaying of smoke: how wide when young and when old, and how many radians it advances.</summary>
    public PlumeSpan Sway { get; init; }
    public float SwaySpread { get; init; }
    public PlumeSpan SwaySpeed { get; init; }

    public static PlumeSheet? Read(byte[] file)
    {
        if (file.Length != Size || BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(Variant)) is not ((int)PlumeKind.Smoke or (int)PlumeKind.Atom)) return null;
        var node = FlashFile.Read(file)[0];
        return Read(node);
    }

    /// <summary>A node's source. Whoever carries it enlarges sizes, not times (0x002E5B24, 0x002DD08C).</summary>
    public static PlumeSheet Read(FlashNode node)
    {
        var kind = (PlumeKind)((int)node.Kind & 0xFF);
        var d = node.Data;
        float P(int at) => node.Real(at);
        float L(int at) => P(at) * node.Zoom;
        (byte, byte, byte) Colour(int at) => (d[at], d[at + 1], d[at + 2]);
        bool atom = kind == PlumeKind.Atom, spark = kind == PlumeKind.Spark;
        var sheet = new PlumeSheet(kind, node.Whole(0xB8), node.Whole(0x24), P(0x28), node.Picture)
        {
            Facing = node.Facing, Running = d[0xBD] != 0, Deep = d[0xC0] != 0, Lasts = node.Whole(0x20), Hues = d[0x2C] > 0 ? node.Tint(0x2C) : null,
            Young = Colour(0x30), Old = Colour(0x34), Alpha = node.Whole(0x50), Glows = node.Whole(0x54) == 2, Appears = P(0x58), Fades = P(0x5C),
            Scale = new(L(0x64), L(0x68), P(0x6C)), Angle = new(P(0x90), P(0x94), P(0x98)), Turns = d[0x9C] == 1,
            Sizes = d[0x60] > 0 && node.Span(0x60) is var s ? s with { From = s.From * node.Zoom, To = s.To * node.Zoom, Stops = Array.ConvertAll(s.Stops, x => (x.Value * node.Zoom, x.At)) } : null,
        };
        if (atom) return sheet with { Radius = new(L(0xC8), L(0xD0), P(0xCC)), EndSpread = P(0xD4), Settles = node.Whole(0xD8), Speed = new(L(0xDC), 0, P(0xE0)), Pull = L(0xE4) };
        // P-SPHRE: the radius changes for the whole life; speed is in radians (0x002F293C enlarges only sizes).
        if (kind == PlumeKind.Orbit) return sheet with { Radius = new(L(0xC8), L(0xD0), P(0xCC)), EndSpread = P(0xD4), Speed = new(P(0xD8), 0, P(0xDC)), Pull = P(0xE0), Falls = L(0xE4) };
        if (spark) return sheet with { Radius = new(L(0xC8), 0, P(0xCC)), Speed = new(L(0xD0), 0, P(0xD4)), Pull = L(0xD8), Falls = L(0xDC) };
        return sheet with
        {
            Radius = new(L(0xC8), 0, 0), Speed = new(L(0xCC), 0, P(0xD0)), Pull = L(0xD4),
            Sway = new(L(0xD8), L(0xE0), P(0xDC)), SwaySpread = P(0xE4), SwaySpeed = new(P(0xE8), 0, P(0xEC)),
        };
    }
}

/// <summary>Where a particle source is (map/all/MapObjTable.tbb, table 3, 24 bytes; 0x001FA408). A zone holds sixteen.</summary>
public sealed record PlumeSpot(int Map, int Part, Vector3 At, string Name)
{
    public const int Most = 16;

    public static IEnumerable<PlumeSpot> ReadAll(TbcrFile file)
    {
        if (file.Tables.Count <= 3) yield break;
        var rows = file.Tables[3];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            if (r[0] is 0 or 0xFF) continue;
            yield return new PlumeSpot(r[0], r[1], new(BitConverter.ToInt16(r, 2), BitConverter.ToInt16(r, 4), BitConverter.ToInt16(r, 6)), GameTables.TextOf(rows.Row(i)[8..]));
        }
    }
}
