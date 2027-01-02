using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>A stretch: from one value to another in some steps.</summary> <param name="Loops">When over, it starts again by itself.</param>
public readonly record struct Stretch(float From, float To, int Steps, bool Loops);

/// <summary>
/// A beat of a motion: which stretch place, transparency and size follow. -3 "stay still", -2 "start over", -1 "end".
/// </summary>
/// <param name="Back">The stretch is run backwards.</param>
public readonly record struct MotionBeat(int Place, bool PlaceBack, int Seen, bool SeenBack, int Scale, bool ScaleBack);

/// <summary>
/// The motions of the interface drawings: pieces of stretches in a row, one for place, one for transparency and one for size, each going on its own (0x002BF030,
/// 0x002BF9F0). They are in the program, one pack per user.
/// </summary>
public sealed class MotionPack
{
    private const int LoadedAt = 0x00100000;
    private const int PlaceSize = 12, StretchSize = 12, BeatSize = 28;

    /// <summary>Where a pack is: places, transparencies, sizes and motions, with their bytes. They are in a row in the program.</summary>
    public readonly record struct Spot(int At, int Places, int Seen, int Scales, int Beats)
    {
        public int Size => Places + Seen + Scales + Beats;
    }

    /// <summary>The demons that talk from up close (0x00295ABC).</summary>
    public static readonly Spot Talkers = new(0x003FF884, 0x60, 0x144, 0x90, 0x9BC);

    public (Stretch X, Stretch Y)[] Places { get; private init; } = Array.Empty<(Stretch, Stretch)>();
    public Stretch[] Seen { get; private init; } = Array.Empty<Stretch>();
    public Stretch[] Scales { get; private init; } = Array.Empty<Stretch>();
    public MotionBeat[][] Moves { get; private init; } = Array.Empty<MotionBeat[]>();

    /// <summary>The pack as it is in the program, to put aside; null if there is something else there (a version of the game other than USA 1.0).</summary>
    public static byte[]? Cut(ReadOnlySpan<byte> code, Spot spot)
    {
        int at = spot.At - LoadedAt;
        if (at < 0 || at + spot.Size > code.Length) return null;
        var cut = code.Slice(at, spot.Size).ToArray();
        try { Parse(cut, spot); } catch (InvalidDataException) { return null; }
        return cut;
    }

    public static MotionPack Parse(ReadOnlySpan<byte> d, Spot spot)
    {
        if (d.Length != spot.Size) throw new InvalidDataException("Not the expected motion pack.");
        var places = new (Stretch, Stretch)[spot.Places / PlaceSize];
        for (int i = 0; i < places.Length; i++)
        {
            var r = d.Slice(i * PlaceSize, PlaceSize);
            short S(ReadOnlySpan<byte> s, int k) => BinaryPrimitives.ReadInt16LittleEndian(s[k..]);
            places[i] = (new(S(r, 0), S(r, 4), S(r, 8), r[10] != 0), new(S(r, 2), S(r, 6), S(r, 8), r[10] != 0));
        }
        var beats = d[^spot.Beats..];
        var rows = new MotionBeat[spot.Beats / BeatSize];
        for (int i = 0; i < rows.Length; i++)
        {
            var r = beats.Slice(i * BeatSize, BeatSize);
            int I(ReadOnlySpan<byte> s, int k) => BinaryPrimitives.ReadInt32LittleEndian(s[k..]);
            rows[i] = new(I(r, 0), r[4] != 0, I(r, 12), r[16] != 0, I(r, 20), r[24] != 0);
        }
        var (seen, scales) = (Stretches(d.Slice(spot.Places, spot.Seen)), Stretches(d.Slice(spot.Places + spot.Seen, spot.Scales)));
        if (rows.Length == 0 || rows[^1].Place != -1 || rows.Any(b => b.Place < -3 || b.Seen < -3 || b.Scale < -3 || b.Place >= places.Length || b.Seen >= seen.Length || b.Scale >= scales.Length))
            throw new InvalidDataException("A motion names a missing segment.");
        // a motion ends at the row that has -1 in the first place (0x002BF030), and the other two read that row too
        var moves = rows.Select((b, i) => (b, Of: rows.Take(i).Count(x => x.Place == -1))).GroupBy(x => x.Of, x => x.b).Select(g => g.ToArray()).ToArray();
        return new() { Places = places, Seen = seen, Scales = scales, Moves = moves };
    }

    private static Stretch[] Stretches(ReadOnlySpan<byte> d)
    {
        var all = new Stretch[d.Length / StretchSize];
        for (int i = 0; i < all.Length; i++)
        {
            var r = d.Slice(i * StretchSize, StretchSize);
            all[i] = new(BinaryPrimitives.ReadSingleLittleEndian(r), BinaryPrimitives.ReadSingleLittleEndian(r[4..]), BinaryPrimitives.ReadUInt16LittleEndian(r[8..]), r[10] != 0);
            if (!float.IsFinite(all[i].From) || !float.IsFinite(all[i].To)) throw new InvalidDataException("A segment without numbers.");
        }
        return all;
    }
}
