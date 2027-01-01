using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Un tratto: da un valore a un altro in tanti passi.</summary>
/// <param name="Loops">Finito, ricomincia da sé.</param>
public readonly record struct Stretch(float From, float To, int Steps, bool Loops);

/// <summary>Un tempo di un moto: quale tratto seguono il posto, la trasparenza e la grandezza. -3 "sta fermo", -2 "da capo", -1 "fine".</summary>
/// <param name="Back">Il tratto si percorre al contrario.</param>
public readonly record struct MotionBeat(int Place, bool PlaceBack, int Seen, bool SeenBack, int Scale, bool ScaleBack);

/// <summary>
/// I moti dei disegni dell'interfaccia: pezzi di tratti messi in fila, uno per il posto, uno per la trasparenza e uno per la grandezza, che
/// vanno ognuno per conto suo (0x002BF030, 0x002BF9F0). Stanno nel programma, un pacco per chi li usa.
/// </summary>
public sealed class MotionPack
{
    private const int LoadedAt = 0x00100000;
    private const int PlaceSize = 12, StretchSize = 12, BeatSize = 28;

    /// <summary>Dove sta un pacco: i posti, le trasparenze, le grandezze e i moti, coi loro byte. Sono in fila nel programma.</summary>
    public readonly record struct Spot(int At, int Places, int Seen, int Scales, int Beats)
    {
        public int Size => Places + Seen + Scales + Beats;
    }

    /// <summary>I demoni che parlano da vicino (0x00295ABC).</summary>
    public static readonly Spot Talkers = new(0x003FF884, 0x60, 0x144, 0x90, 0x9BC);

    public (Stretch X, Stretch Y)[] Places { get; private init; } = Array.Empty<(Stretch, Stretch)>();
    public Stretch[] Seen { get; private init; } = Array.Empty<Stretch>();
    public Stretch[] Scales { get; private init; } = Array.Empty<Stretch>();
    public MotionBeat[][] Moves { get; private init; } = Array.Empty<MotionBeat[]>();

    /// <summary>Il pacco com'è nel programma, da mettere da parte; null se lì c'è altro (una versione del gioco diversa dalla USA 1.0).</summary>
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
        if (d.Length != spot.Size) throw new InvalidDataException("Non è il pacco di moti che ci si aspetta.");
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
            throw new InvalidDataException("Un moto nomina un tratto che non c'è.");
        // un moto finisce alla riga che ha -1 al primo posto (0x002BF030), e quella riga la leggono anche gli altri due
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
            if (!float.IsFinite(all[i].From) || !float.IsFinite(all[i].To)) throw new InvalidDataException("Un tratto senza numeri.");
        }
        return all;
    }
}
