using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>Una luce delle figure: quanto colora, quanto fa brillare dove riflette, e quanto schiarisce dappertutto.</summary>
public sealed record FigureLight(Vector3 Diffuse, Vector3 Gloss, float Sheen)
{
    internal FigureLight Raised(float by, float sheen) => new(Vector3.Min(Diffuse + new Vector3(by), Vector3.One), Vector3.Min(Gloss + new Vector3(by), Vector3.One), sheen);
    internal FigureLight Scaled(float diffuse, float gloss, float sheen) => new(Vector3.Min(Diffuse * diffuse, Vector3.One), Vector3.Min(Gloss * gloss, Vector3.One), MathF.Min(1, Sheen * sheen));
    internal FigureLight Toward(FigureLight to, float share) => new(Vector3.Lerp(Diffuse, to.Diffuse, share), Vector3.Lerp(Gloss, to.Gloss, share), Sheen + (to.Sheen - Sheen) * share);
}

/// <summary>Le tre luci delle figure insieme (Light_Player1, 2 e 3).</summary>
public sealed record FigureLights(FigureLight Key, FigureLight Rim, FigureLight Fill)
{
    /// <summary>Quanto si avvicinano a ogni passo a quelle del posto (0x001E3DA0).</summary>
    private const float Pace = 0.2f;

    /// <summary>Come cambiano dove il pavimento dice che è più buio, fino a −2, o più chiaro, fino a 2 (0x001E3A4C). I numeri sono del gioco.</summary>
    public FigureLights Under(int level) => level switch
    {
        2 => new(Key.Raised(0.6f, Key.Sheen), Rim.Raised(0.8f, 1), Fill.Scaled(1.6f, 1.6f, 1.6f)),
        1 => new(Key.Raised(0.3f, Key.Sheen), Rim.Raised(0.5f, 1), Fill.Scaled(1.2f, 1.2f, 1.2f)),
        -1 => new(Key.Scaled(0.4f, 0.5f, 0.5f), Rim.Scaled(0.4f, 0.5f, 1), Fill.Scaled(0.6f, 0.6f, 0.6f)),
        -2 => new(Key.Scaled(0.2f, 0.2f, 0.2f), Rim.Scaled(0.2f, 0.2f, 1), Fill.Scaled(0.4f, 0.4f, 0.4f)),
        _ => this,
    };

    public FigureLights Toward(FigureLights to) => new(Key.Toward(to.Key, Pace), Rim.Toward(to.Rim, Pace), Fill.Toward(to.Fill, Pace));
}

/// <summary>
/// L'aria di una zona a piedi (map/mNNN/SKYNNN.TBL, letta da 0x001E4190): filtro sullo schermo, nebbia, luci sulle figure, bagliore.
/// Quaranta righe da 48 byte, poi un indice da 8 byte per zona che dice quale usare: più zone possono dividersela.
/// </summary>
/// <param name="Filter">Quale disegno di tex/stex/MAPFILTER sta sopra tutto lo schermo (0x001FB520); 0 nessuno. È lui che scurisce gli angoli.</param>
/// <param name="FilterBlend">0 copre, 1 si somma, 2 si sottrae.</param>
/// <param name="FilterShown">Quanto se ne vede, da 0 a 1. Il gioco sa anche farlo pulsare: a Naraku nessuna riga lo chiede, e non è portato.</param>
/// <param name="Fog">0 cresce con la distanza; 1 e 2 sono esponenziali, e non sono portate.</param>
/// <param name="FogStart">Dove comincia, in unità della mappa. Può essere dietro la telecamera.</param>
/// <param name="FogEnd">Dove copre tutto.</param>
/// <param name="FogDensity">Solo per le due esponenziali: su quella che cresce diritta non fa niente (letto nella tabella mandata alla GPU).</param>
/// <param name="Glow">Il bagliore: tinta, e quanto dello schermo ridotto si somma a se stesso.</param>
/// <param name="GlowKind">0 nessuno, 3 quello dei sotterranei; 1 e 2 non sono portati.</param>
/// <param name="GlowSpread">Di quanto la copia sporge dallo schermo, in pixel dei 400 per 240.</param>
/// <param name="Key">La luce che le figure prendono da un lato.</param>
/// <param name="ToKey">Verso dove sta, da qualsiasi punto: è lontana.</param>
/// <param name="Rim">La seconda, che sta fra chi guarda e la telecamera. La terza è uguale ovunque: <see cref="Fill"/>.</param>
/// <param name="ToShade">Da dove vengono le ombre: la parte della prima luce, ma sempre alta 50 gradi (misurato sulla matrice alla GPU).</param>
public sealed record FieldLook(int Filter, int FilterBlend, float FilterShown, int Fog, Vector3 FogColor, float FogStart, float FogEnd, float FogDensity,
    int GlowKind, Vector4 Glow, Vector2 GlowSpread, FigureLight Key, Vector3 ToKey, FigureLight Rim, Vector3 ToShade)
{
    public const int Rows = 40, RowSize = 48, ZonesAt = Rows * RowSize;

    /// <summary>I piani della telecamera a piedi (0x00277D20): la nebbia del 3DS è in 128 gradini di profondità, e dipende da questi.</summary>
    public const float Near = 10, Far = 205000;
    /// <summary>E sulla mappa del mondo (0x002665B0).</summary>
    public const float WorldNear = 20, WorldFar = 2560000;

    /// <summary>Quanto è largo il quadrato attorno a chi cammina in cui ci sono ombre.</summary>
    public const float ShadeSize = 1000;
    private const float ShadeHeight = 50 * MathF.PI / 180;

    /// <summary>La terza luce delle figure (0x001E38F8), uguale ovunque.</summary>
    public static readonly FigureLight Fill = new(new Vector3(0.8f, 0.6f, 0.6f), new Vector3(0.4f, 0.3f, 0.3f), 0.5f);

    public FigureLights Figures => new(Key, Rim, Fill);

    /// <summary>
    /// Dove stanno la seconda e la terza luce (0x002D52C8): a 300 e a 120 da ciò che la telecamera guarda, venendo verso di lei, la terza
    /// a 130 da terra. Seguono la telecamera, così chi cammina non è mai nero.
    /// </summary>
    public static (Vector3 Rim, Vector3 Fill) Lamps(Vector3 eye, Vector3 look, float floor)
    {
        var back = eye - look;
        float away = MathF.Max(0.01f, back.Length());
        back /= away;
        var fill = look + back * MathF.Min(away, 120);
        return (look + back * MathF.Min(away, 300), new Vector3(fill.X, floor + 130, fill.Z));
    }

    public static FieldLook Read(ReadOnlySpan<byte> r)
    {
        int wide = (sbyte)r[0x2A];
        float angle = Short(r, 0x1A) * MathF.PI / 180;
        return new FieldLook(Short(r, 0), Short(r, 6), Math.Clamp(255 + Short(r, 4), 0, 255) / 255f, r[8], new Vector3(r[9], r[10], r[11]) / 255, Short(r, 0xC) * 100f, Short(r, 0xE) * 100f,
            BinaryPrimitives.ReadSingleLittleEndian(r[0x10..]), r[0x28], new Vector4(r[0x2D], r[0x2E], r[0x2F], r[0x2C]) / 255,
            new Vector2(wide + 2, wide * 3 / 5 + 2),
            new FigureLight(new Vector3(r[0x14], r[0x15], r[0x16]) / 255, new Vector3(r[0x17], r[0x18], r[0x19]) / 255, 1),
            -Vector3.Normalize(new Vector3(MathF.Sin(angle), BinaryPrimitives.ReadSingleLittleEndian(r[0x1C..]), MathF.Cos(angle))),
            new FigureLight(new Vector3(r[0x20], r[0x21], r[0x22]) / 255, new Vector3(r[0x23], Short(r, 0x24), Short(r, 0x26)) / 255, 0.8f),
            new Vector3(-MathF.Sin(angle) * MathF.Cos(ShadeHeight), MathF.Sin(ShadeHeight), -MathF.Cos(angle) * MathF.Cos(ShadeHeight)));
    }

    /// <summary>Quale map/sky/sky_NN.bam sta dietro a una zona (0x0020E5A4); 0 nessuno: quasi tutta Naraku ha un soffitto.</summary>
    public static int Sky(ReadOnlySpan<byte> table, int zone) => BinaryPrimitives.ReadInt32LittleEndian(table[(ZonesAt + zone * 8)..]);

    /// <summary>La riga che il gioco usa in una zona.</summary>
    /// <param name="instead">Una riga al posto della sua (<see cref="Instead"/>).</param>
    public static FieldLook Of(ReadOnlySpan<byte> table, int zone, int? instead = null)
    {
        int row = instead ?? BinaryPrimitives.ReadInt32LittleEndian(table[(ZonesAt + zone * 8 + 4)..]);
        if (row is < 0 or >= Rows) throw new ArgumentOutOfRangeException(nameof(zone), $"La zona {zone} chiede la riga {row}.");
        return Read(table.Slice(row * RowSize, RowSize));
    }

    private const int Reddens = 0xD2, Clears = 0xD4;
    /// <summary>Un'unica eccezione, scritta nel codice (0x0027D700): in 18-4 e 18-5, dalla bandiera 0D2 alla 0D4, l'aria è la sesta riga, che nessuna zona chiede.</summary>
    public static int? Instead(int map, int zone, Func<int, bool> flag) => map == 18 && zone is 4 or 5 && flag(Reddens) && !flag(Clears) ? 6 : null;

    private static int Short(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadInt16LittleEndian(r[at..]);
}
