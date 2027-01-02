using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Buffers.Binary;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>
/// Where an enemy stands in the 3D space of the battle: the floor is at y 0, the camera is towards +z.
/// </summary>
/// <param name="Unit">Its number among the fighters: enemies start from 4.</param>
/// <param name="Part">Same as Unit, except in enemies made of several parts.</param>
/// <param name="Demon">The demon, as a number in the tables.</param>
/// <param name="Art">Its drawing: battle/devil/en{Art:000}.bin.</param>
public readonly record struct Place(int Unit, int Part, int Demon, int Art, Vector3 Position);

/// <summary>
/// Where the enemies of a group stand, and how much the camera is corrected: battle/pos_arrange/00_NNNN.earg, where NNNN is the group (01_NNNN for event encounters). Read as
/// 0x003D9854 and 0x0033A250 do.
/// </summary>
public sealed class Arrangement
{
    /// <summary>
    /// Where an enemy that arrives during the battle stands (0x0033AA2C): to the left of everyone if there is room between the first and -20, otherwise to the left of one that has a
    /// gap before it; if there is no room, in the middle, even over the others. The game also looks to the right of the last one, but with the sum reversed (|x| - 20), so nobody
    /// ever fits there, and here it is the same. It leaves two and a half pixels between figures. Gaps are measured with absolute values, as in the game.
    /// </summary>
    /// <param name="standing">Who is there: position, pixels to the left of its point, size of a pixel.</param>
    /// <param name="left">The same for the one arriving, and its full width.</param>
    public static float Gap(IEnumerable<(float X, int Left, float Unit)> standing, int left, int width, float unit)
    {
        const float Apart = 2.5f, Edge = 20;
        var all = standing.OrderBy(s => (int)s.X).ToArray();
        float needs = width * unit + Apart * unit;
        for (int i = 0; i < all.Length; i++)
        {
            float room = i == 0 ? Edge - Math.Abs(all[i].X) : Math.Abs(all[i - 1].X) - Math.Abs(all[i].X);
            if (room >= needs) return all[i].X - (all[i].Left + Apart) * all[i].Unit - (width - left) * unit;
        }
        return 0;
    }

    /// <summary>
    /// The default places (0x0023F8F8), for those that the file does not place: side by side, two and a half pixels apart, the whole row centered. If the row is wider than its space
    /// it starts from the left edge and overflows on the right. A single one stands in the middle.
    /// </summary>
    /// <param name="shapes">Width of each figure in pixels, and size of a pixel.</param>
    /// <param name="row">The row: 0 the usual one, 1 in front of a horde, 2 at the back.</param>
    public static Vector3[] Abreast(IReadOnlyList<(int Width, float Unit)> shapes, int row = 0)
    {
        const float Apart = 2.5f;
        float room = row switch { 1 => 20, 2 => 50, _ => 35 }, depth = row switch { 1 => 15, 2 => -20, _ => 0 }; // 0x00400A60
        var places = new Vector3[shapes.Count];
        if (shapes.Count == 1) places[0] = new Vector3(0, 0, depth);
        if (shapes.Count < 2) return places;
        float whole = shapes.Sum(s => (s.Width + Apart) * s.Unit) - Apart * shapes[0].Unit, at = -Math.Min(whole, room) / 2;
        for (int i = 0; i < places.Length; i++)
        {
            places[i] = new Vector3(at + shapes[i].Width * shapes[i].Unit / 2, 0, depth);
            at += (shapes[i].Width + Apart) * shapes[i].Unit;
        }
        return places;
    }

    private const int CameraSize = 0x118, PlaceSize = 24, WithCamera = 1100;

    public int Version { get; private init; }
    /// <summary>How far it stays moved for the whole battle. Only in story encounters, for bosses taller than the screen.</summary>
    public Vector3 OpeningShift { get; private init; }
    /// <summary>
    /// In how many steps, thirty a second, it slides from one to the other: usually the file does not say and they are 120 (0x0023FD80, 0x002400DC).
    /// </summary>
    public Vector3 CameraShift { get; private init; }
    /// <summary>In how many steps, thirty a second, it slides from one to the other: usually the file does not say and they are 120 (0x0023FD80, 0x002400DC).</summary>
    public int Slides { get; private init; } = 120;
    public IReadOnlyList<Place> Places { get; private init; } = Array.Empty<Place>();

    public static Arrangement Parse(ReadOnlySpan<byte> file)
    {
        if (file.Length < 16) throw new InvalidDataException("Too short for an arrangement.");
        int version = 0;
        foreach (byte c in file.Slice(4, 4))
        {
            if (c is < (byte)'0' or > (byte)'9') throw new InvalidDataException("Unreadable arrangement version.");
            version = version * 10 + c - '0';
        }
        int at = BinaryPrimitives.ReadUInt16LittleEndian(file[8..]);
        int size = BinaryPrimitives.ReadInt32LittleEndian(file[12..]);
        if (file[10] != 1) throw new InvalidDataException($"Arrangement of type {file[10]}, expected 1.");
        // the game always subtracts the 280 bytes of the camera, even when it then does not read them
        if (at < 16 || size < CameraSize || at + (long)size > file.Length) throw new InvalidDataException("Truncated arrangement.");

        Vector3 opening = default, shift = default;
        int slides = 0;
        int first = at;
        if (version == WithCamera)
        {
            opening = Vector(file, at);
            shift = Vector(file, at + 12);
            slides = BinaryPrimitives.ReadInt32LittleEndian(file[(at + 24)..]);
            first += CameraSize;
        }
        var places = new Place[(size - CameraSize) / PlaceSize];
        for (int i = 0; i < places.Length; i++)
        {
            var p = file.Slice(first + i * PlaceSize, PlaceSize);
            places[i] = new Place(BinaryPrimitives.ReadInt16LittleEndian(p), BinaryPrimitives.ReadInt16LittleEndian(p[2..]),
                BinaryPrimitives.ReadUInt16LittleEndian(p[4..]), BinaryPrimitives.ReadInt32LittleEndian(p[8..]), Vector(p, 12));
        }
        return new Arrangement { Version = version, OpeningShift = opening, CameraShift = shift, Slides = slides == 0 ? 120 : slides, Places = places };
    }

    private static Vector3 Vector(ReadOnlySpan<byte> b, int at) => new(
        BinaryPrimitives.ReadSingleLittleEndian(b[at..]), BinaryPrimitives.ReadSingleLittleEndian(b[(at + 4)..]),
        BinaryPrimitives.ReadSingleLittleEndian(b[(at + 8)..]));
}
