using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>Di che cosa è fatto uno strato di un effetto.</summary>
public enum EffectLayerKind { Board, Spiral, Smoke, Spark }

/// <summary>Come un rettangolo si posa su quello che c'è sotto (0x001AAC60).</summary>
public enum EffectBlend { Mix, Add, Subtract, Invert }

/// <summary>
/// Un momento della vita di un rettangolo. Ogni grandezza ha il suo tempo: una chiave può dire il colore al passo 6 e la misura al 10.
/// </summary>
/// <param name="Times">Nell'ordine tinta, opacità, misura, giro, larghezza, altezza, e le tre inclinazioni.</param>
/// <param name="Whim">Quanto a caso può cambiare un angolo; 0 niente.</param>
public sealed record EffectKey(int[] Times, byte R, byte G, byte B, byte A, float Size, int Turn, float Wide, float High, int TiltX, int TiltY, int TiltZ, int Whim);

/// <summary>Un'immagine della sequenza e per quanti passi si vede.</summary>
public readonly record struct EffectPicture(string Name, int Lasts);

/// <summary>Un punto delle curve di chi lancia particelle: quante ne escono, quanto si vedono, di quanto è girato il cerchio.</summary>
public readonly record struct EffectEmission(int Count, int CountAt, int Alpha, int AlphaAt, int Turn, int TurnAt);

/// <summary>
/// Chi lancia particelle (elemento + 0x154). Le lunghezze sono in centesimi dell'unità dell'effetto, gli angoli in gradi.
/// </summary>
public sealed record EffectSpray(int Sway, int SwayWhim, int SwaySpeed, int Sinks, float Smallest, int Radius, int Lasts, int Rise, int RiseWhim, int Climb, int ClimbWhim,
    int TiltX, int TiltY, int TiltZ, int EndRadius, int Lean, int LeanY, int RadiusWhim, int Spread, int Facing, bool Rigid, int ConeX, int ConeZ, int Slowest, EffectEmission[] Emissions);

/// <summary>Uno strato: un rettangolo solo, o uno che ne lancia tanti.</summary>
public sealed record EffectLayer(string Name, EffectLayerKind Kind, int Lasts, int BaseX, int BaseY, int BaseZ, int Flags, EffectPicture[] Pictures, EffectKey[] Keys, EffectSpray? Spray)
{
    /// <summary>Di quanto è spostato il disegno, e attorno a che punto si ingrandisce: decimi di unità.</summary>
    public (int X, int Y) Shift { get; init; }
    public (int X, int Y) Pivot { get; init; }
    /// <summary>Sta fermo nella scena; se no guarda sempre la telecamera.</summary>
    public bool Standing => (Flags & 1) != 0;
    public EffectBlend Blend => (EffectBlend)(Flags >> 1 & 3);
    /// <summary>Non lo copre niente.</summary>
    public bool Over => (Flags & 8) != 0;
    /// <summary>Sta davanti alla telecamera, nove unità più in là, dovunque guardi.</summary>
    public bool Carried => (Flags & 0x20) != 0;
    /// <summary>Finita la sequenza d'immagini si ricomincia; se no resta l'ultima.</summary>
    public bool Loops => (Flags & 0x10) != 0;
}

/// <summary>Quando e dove si apre uno strato, e quante volte si ripete.</summary>
public readonly record struct EffectCue(int Layer, int At, int Times, Vector3 Where);

/// <summary>
/// Un effetto di battle/effect: "VER.xxC", quanti piazzamenti (0x0C), quanti strati (0x10), i piazzamenti da 0xA4, gli strati da 0x1E4 e
/// quattro curve per lo schermo. L'ha scritto l'editor di Atlus, e nel tempo è cambiato: qui valgono le conversioni di 0x00249FAC.
/// Gira a sessanta passi al secondo.
/// </summary>
public sealed class EffectFile
{
    private const int CuesAt = 0xA4, CueSize = 20, LayersAt = 0x1E4, KeysAt = 0x30, KeySize = 0x44, SprayAt = 0x154, PicturesAt = 0x204, PictureSize = 0x28, PictureName = 0x20;
    /// <summary>Prima di VER.14 lo strato aveva un'immagine sola; prima di VER.13 le posizioni erano intere, in 4096-esimi, e l'opacità andava da 0 a 30.</summary>
    private const int Pictured = 14, Floats = 13, Lately = 15, OldLayer = 0x228, NewLayer = 0x348, Tints = 4, TintSize = 8;

    public int Version { get; private init; }
    public EffectCue[] Cues { get; private init; } = Array.Empty<EffectCue>();
    public EffectLayer[] Layers { get; private init; } = Array.Empty<EffectLayer>();

    /// <summary>Come colora la scena (<see cref="SceneTint"/>): quattro chiavi, in coda dopo gli strati. Ce ne sono altre tre curve, che il gioco non legge.</summary>
    public TintKey[] Tint { get; private init; } = Array.Empty<TintKey>();

    /// <summary>Quanti passi dura, dal primo strato all'ultimo che se ne va (0x002FDD94).</summary>
    public int Lasts => Cues.Select(c => c.At + Math.Max(1, c.Times) * (Layers[c.Layer].Spray?.Lasts ?? Layers[c.Layer].Lasts)).DefaultIfEmpty().Max();

    public static EffectFile Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < LayersAt || !data.StartsWith("VER."u8)) throw new InvalidDataException("Non è un effetto.");
        int version = (data[4] - '0') * 10 + data[5] - '0', cues = I32(data, 0x0C), layers = I32(data, 0x10), size = version >= Pictured ? NewLayer : OldLayer;
        if (cues < 0 || layers < 0 || cues > (LayersAt - CuesAt) / CueSize || LayersAt + (long)layers * size > data.Length) throw new InvalidDataException($"Effetto troncato: {cues} piazzamenti, {layers} strati.");
        bool whole = version < Floats;

        var placed = new EffectCue[cues];
        for (int i = 0; i < cues; i++)
        {
            var r = data.Slice(CuesAt + i * CueSize, CueSize);
            placed[i] = new EffectCue(I32(r, 0), I16(r, 4), I16(r, 6), new Vector3(Length(r, 8, whole), Length(r, 12, whole), Length(r, 16, whole)));
            if (placed[i].Layer < 0 || placed[i].Layer >= layers) throw new InvalidDataException($"Il piazzamento {i} chiede lo strato {placed[i].Layer}, che non c'è.");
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
        if (kind > EffectLayerKind.Spark) throw new InvalidDataException($"Strato di tipo {kind}.");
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
        // le versioni 15 disegnavano sopra tutto per sbaglio: il gioco toglie il segno mentre le carica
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
        bool anywhere = version < Lately && kind == EffectLayerKind.Spark; // prima di VER.15 le scintille andavano da ogni parte
        return new EffectSpray(I32(p, 0), I32(p, 4), I32(p, 8), I32(p, 12), F32(p, 0x10), I32(p, 0x14), I32(p, 0x18), I32(p, 0x1C), I32(p, 0x20), I32(p, 0x24), I32(p, 0x28),
            I32(p, 0x2C), I32(p, 0x30), I32(p, 0x34), I16(p, 0x38), I16(p, 0x3A), I16(p, 0x3C), I16(p, 0x3E), p[0x40], p[0xA4], p[0xA5] != 0, anywhere ? 180 : p[0xAA], anywhere ? 180 : p[0xAB], I32(p, 0xAC), emissions);
    }

    private static int Alpha(int value, int version) => version >= Floats || value == 0 ? value : value >= 31 ? 255 : Math.Min(255, (int)(value * 8.2260437f));
    private static float Length(ReadOnlySpan<byte> r, int at, bool whole) => whole ? I32(r, at) / 4096f : F32(r, at);
    /// <summary>In fondo al nome può esserci "_53" o "_35", che il gioco taglia prima di aprire l'immagine (0x0024A3F4).</summary>
    private static string Plain(string name) => name.EndsWith("_53", StringComparison.Ordinal) || name.EndsWith("_35", StringComparison.Ordinal) ? name[..^3] : name;

    private static int I32(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadInt32LittleEndian(r[at..]);
    private static int I16(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadInt16LittleEndian(r[at..]);
    private static float F32(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadSingleLittleEndian(r[at..]);
}
