using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>What a layer of an effect is made of.</summary>
public enum EffectLayerKind { Board, Spiral, Smoke, Spark }

/// <summary>How a rectangle is laid over what is under it (0x001AAC60).</summary>
public enum EffectBlend { Mix, Add, Subtract, Invert }

/// <summary>
/// A moment in a rectangle's life. Each quantity has its own time: a key can give the color at step 6 and the size at step 10.
/// </summary>
/// <param name="Times">In the order tint, opacity, size, turn, width, height, and the three tilts.</param>
/// <param name="Whim">How much an angle can change at random; 0 not at all.</param>
public sealed record EffectKey(int[] Times, byte R, byte G, byte B, byte A, float Size, int Turn, float Wide, float High, int TiltX, int TiltY, int TiltZ, int Whim);

/// <summary>A picture of the sequence, and for how many steps it is shown.</summary>
public readonly record struct EffectPicture(string Name, int Lasts);

/// <summary>A point of the curves of a particle emitter: how many come out, how visible they are, how far the circle is turned.</summary>
public readonly record struct EffectEmission(int Count, int CountAt, int Alpha, int AlphaAt, int Turn, int TurnAt);

/// <summary> A particle emitter (element + 0x154). Lengths are in hundredths of the effect's unit, angles in degrees. </summary>
public sealed record EffectSpray(int Sway, int SwayWhim, int SwaySpeed, int Sinks, float Smallest, int Radius, int Lasts, int Rise, int RiseWhim, int Climb, int ClimbWhim,
    int TiltX, int TiltY, int TiltZ, int EndRadius, int Lean, int LeanY, int RadiusWhim, int Spread, int Facing, bool Rigid, int ConeX, int ConeZ, int Slowest, EffectEmission[] Emissions);

/// <summary>A layer: a single rectangle, or an emitter of many.</summary>
public sealed record EffectLayer(string Name, EffectLayerKind Kind, int Lasts, int BaseX, int BaseY, int BaseZ, int Flags, EffectPicture[] Pictures, EffectKey[] Keys, EffectSpray? Spray)
{
    /// <summary>The drawing's offset, and the point around which it grows: tenths of a unit.</summary>
    public (int X, int Y) Shift { get; init; }
    public (int X, int Y) Pivot { get; init; }
    /// <summary>It stays still in the scene; otherwise it always faces the camera.</summary>
    public bool Standing => (Flags & 1) != 0;
    public EffectBlend Blend => (EffectBlend)(Flags >> 1 & 3);
    /// <summary>
    /// The nearest figures would cover it: with this mark the game tests the depth (0x001AADE4), without it an effect is drawn over everybody, near or far. Measured
    /// by switching it on in memory. No effect of the game has it, so nobody here looks at it.
    /// </summary>
    public bool Sinks => (Flags & 8) != 0;
    /// <summary>It stays in front of the camera, nine units away, wherever the camera looks.</summary>
    public bool Carried => (Flags & 0x20) != 0;
    /// <summary>When the sequence of pictures ends it starts again; otherwise the last one stays.</summary>
    public bool Loops => (Flags & 0x10) != 0;
}

/// <summary>When and where a layer opens, and how many times it repeats.</summary>
public readonly record struct EffectCue(int Layer, int At, int Times, Vector3 Where);

/// <summary>
/// An effect of battle/effect: "VER.xxC", number of placements (0x0C), number of layers (0x10), the placements of 0xA4 bytes, the layers of 0x1E4 and four curves
/// for the screen. It was written by Atlus' editor, and the format changed over time: the conversions are those of 0x00249FAC. It runs at sixty steps a second.
/// </summary>
public sealed class EffectFile
{
    private const int CuesAt = 0xA4, CueSize = 20, LayersAt = 0x1E4, KeysAt = 0x30, KeySize = 0x44, SprayAt = 0x154, PicturesAt = 0x204, PictureSize = 0x28, PictureName = 0x20;
    /// <summary>Before VER.14 a layer had a single picture; before VER.13 positions were integers, in 4096ths, and opacity went from 0 to 30.</summary>
    private const int Pictured = 14, Floats = 13, Lately = 15, OldLayer = 0x228, NewLayer = 0x348, Tints = 4, TintSize = 8;

    public int Version { get; private init; }
    public EffectCue[] Cues { get; private init; } = Array.Empty<EffectCue>();
    public EffectLayer[] Layers { get; private init; } = Array.Empty<EffectLayer>();

    /// <summary>
    /// How it colors the scene (<see cref="SceneTint"/>): four keys, after the layers. There are three more curves, which the game does not read.
    /// </summary>
    public TintKey[] Tint { get; private init; } = Array.Empty<TintKey>();

    /// <summary>How many steps it lasts, from the first layer to the last one to leave (0x002FDD94).</summary>
    public int Lasts => Cues.Select(c => c.At + Math.Max(1, c.Times) * (Layers[c.Layer].Spray?.Lasts ?? Layers[c.Layer].Lasts)).DefaultIfEmpty().Max();

    public static EffectFile Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < LayersAt || !data.StartsWith("VER."u8)) throw new InvalidDataException("Not an effect.");
        int version = (data[4] - '0') * 10 + data[5] - '0', cues = I32(data, 0x0C), layers = I32(data, 0x10), size = version >= Pictured ? NewLayer : OldLayer;
        if (cues < 0 || layers < 0 || cues > (LayersAt - CuesAt) / CueSize || LayersAt + (long)layers * size > data.Length) throw new InvalidDataException($"Truncated effect: {cues} placements, {layers} layers.");
        bool whole = version < Floats;

        var placed = new EffectCue[cues];
        for (int i = 0; i < cues; i++)
        {
            var r = data.Slice(CuesAt + i * CueSize, CueSize);
            placed[i] = new EffectCue(I32(r, 0), I16(r, 4), I16(r, 6), new Vector3(Length(r, 8, whole), Length(r, 12, whole), Length(r, 16, whole)));
            if (placed[i].Layer < 0 || placed[i].Layer >= layers) throw new InvalidDataException($"Placement {i} asks for layer {placed[i].Layer}, which does not exist.");
        }
        var all = new EffectLayer[layers];
        for (int i = 0; i < layers; i++) all[i] = Layer(data.Slice(LayersAt + i * size, size), version);
        var tint = new TintKey[data.Length >= LayersAt + layers * size + Tints * TintSize ? Tints : 0];
        for (int i = 0; i < tint.Length; i++)
        {
            var one = data.Slice(LayersAt + layers * size + i * TintSize, TintSize);
            tint[i] = new TintKey(one[0], I32(one, 4));
        }
        return new EffectFile { Version = version, Cues = placed, Layers = all, Tint = tint };
    }

    private static EffectLayer Layer(ReadOnlySpan<byte> r, int version)
    {
        var kind = (EffectLayerKind)r[version >= Pictured ? 0x344 : 0x224];
        if (kind > EffectLayerKind.Spark) throw new InvalidDataException($"Layer of type {kind}.");
        var keys = new EffectKey[4];
        for (int k = 0; k < 4; k++)
        {
            var one = r.Slice(KeysAt + k * KeySize, KeySize);
            var times = new int[9];
            for (int t = 0; t < 9; t++) times[t] = I32(one, t * 4);
            keys[k] = new EffectKey(times, one[0x24], one[0x25], one[0x26], (byte)Alpha(one[0x27], version), F32(one, 0x28), I16(one, 0x2C), F32(one, 0x30), F32(one, 0x34),
                I16(one, 0x38), I16(one, 0x3A), I16(one, 0x3C), I32(one, 0x40));
        }
        var pictures = new EffectPicture[version >= Pictured ? Math.Max(1, (int)r[0x151]) : 1];
        for (int p = 0; p < pictures.Length; p++)
        {
            int at = PicturesAt + p * PictureSize;
            if (at + PictureName > r.Length) { Array.Resize(ref pictures, p); break; }
            pictures[p] = new EffectPicture(Plain(GameTables.Text(r.Slice(at, PictureName))), pictures.Length > 1 ? I32(r, at + PictureName) : 0);
        }
        // two effects of version 15 tested the depth by mistake: the game clears the mark while loading them (0x0024A2E4)
        int flags = version == Lately ? r[0x150] & ~8 : r[0x150];
        return new EffectLayer(GameTables.Text(r[..32]), kind, I32(r, 0x20), I32(r, 0x24), I32(r, 0x28), I32(r, 0x2C), flags, pictures, keys,
            kind == EffectLayerKind.Board ? null : Spray(r[SprayAt..], kind, version))
        {
            Shift = ((sbyte)r[0x1FA], (sbyte)r[0x1FB]), Pivot = ((sbyte)r[0x1FC], (sbyte)r[0x1FD]),
        };
    }

    private static EffectSpray Spray(ReadOnlySpan<byte> p, EffectLayerKind kind, int version)
    {
        var emissions = new EffectEmission[4];
        for (int i = 0; i < 4; i++)
        {
            var one = p[(0x44 + i * 24)..];
            emissions[i] = new EffectEmission(I32(one, 0), I32(one, 4), Alpha(I32(one, 8), version), I32(one, 12), I32(one, 16), I32(one, 20));
        }
        bool anywhere = version < Lately && kind == EffectLayerKind.Spark; // before VER.15 sparks went in every direction
        return new EffectSpray(I32(p, 0), I32(p, 4), I32(p, 8), I32(p, 12), F32(p, 0x10), I32(p, 0x14), I32(p, 0x18), I32(p, 0x1C), I32(p, 0x20), I32(p, 0x24), I32(p, 0x28),
            I32(p, 0x2C), I32(p, 0x30), I32(p, 0x34), I16(p, 0x38), I16(p, 0x3A), I16(p, 0x3C), I16(p, 0x3E), p[0x40], p[0xA4], p[0xA5] != 0, anywhere ? 180 : p[0xAA], anywhere ? 180 : p[0xAB], I32(p, 0xAC), emissions);
    }

    private static int Alpha(int value, int version) => version >= Floats || value == 0 ? value : value >= 31 ? 255 : Math.Min(255, (int)(value * 8.2260437f));
    private static float Length(ReadOnlySpan<byte> r, int at, bool whole) => whole ? I32(r, at) / 4096f : F32(r, at);
    /// <summary>The name can end with "_53" or "_35", which the game cuts before opening the picture (0x0024A3F4).</summary>
    private static string Plain(string name) => name.EndsWith("_53", StringComparison.Ordinal) || name.EndsWith("_35", StringComparison.Ordinal) ? name[..^3] : name;

    private static int I32(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadInt32LittleEndian(r[at..]);
    private static int I16(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadInt16LittleEndian(r[at..]);
    private static float F32(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadSingleLittleEndian(r[at..]);
}
