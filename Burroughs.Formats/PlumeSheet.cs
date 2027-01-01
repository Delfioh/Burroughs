using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>Come si muovono le particelle: su per una linea, ondeggiando, via da un punto da ogni parte, in tondo su una sfera, o a caso lì dentro. Nell'editor degli effetti P-SMOKE, P-SPARK, P-SPHRE e P-ATOM.</summary>
public enum PlumeKind { Smoke = 1, Spark = 2, Orbit = 4, Atom = 9 }

/// <summary>Un valore che va da un capo all'altro della vita di una particella, e quanto ognuna può restare sotto (da 0 a 1).</summary>
public readonly record struct PlumeSpan(float From, float To, float Spread);

/// <summary>
/// Una fonte di particelle posata su una mappa: un file `effect_editor/*.EPL` da 640 byte. I nomi e i posti dei campi li dice l'editor, che nel programma è rimasto
/// (0x0044FEB0 per il fumo, 0x00451BB8 per P-ATOM). Il gioco ha altri dieci generi, che sulle mappe non si usano.
/// </summary>
/// <param name="Life">Quanti passi vive una particella (LIFE di EMITTER).</param>
/// <param name="Count">Quante ne nascono a ogni passo, e quanto può mancarne.</param>
/// <param name="Picture">Il numero dell'immagine: `effect/tex/be_NNNN`, contando da zero (0x002FC16C).</param>
public sealed record PlumeSheet(PlumeKind Kind, int Life, int Count, float CountSpread, int Picture)
{
    public const int Size = 640;
    private const int Variant = 0x15C;

    /// <summary>Come il nodo la volta. Nel file il giro è scritto al contrario: solo così i quattro getti con l'ora nel nome (SM03, 06, 09, 12) vanno in quattro versi, e il 06 come in Pocky.</summary>
    public Quaternion Facing { get; init; } = Quaternion.Identity;
    /// <summary>Al primo passo ce n'è già un po', di ogni età.</summary>
    public bool Running { get; init; }
    /// <summary>Per quanti passi ne nascono (LIFE del nodo); 0, sempre.</summary>
    public int Lasts { get; init; }
    /// <summary>I colori e le grandezze con le tappe in mezzo, quando ce ne sono.</summary>
    public FlashTint? Hues { get; init; }
    public FlashSpan? Sizes { get; init; }
    /// <summary>Quanto una scintilla cade in più a ogni passo.</summary>
    public float Falls { get; init; }
    /// <summary>I colori da piccola a vecchia: rosso, verde, blu.</summary>
    public (byte R, byte G, byte B) Young { get; init; }
    public (byte R, byte G, byte B) Old { get; init; }
    /// <summary>Quanto si vede al massimo, e le parti di vita in cui compare e svanisce.</summary>
    public int Alpha { get; init; }
    public float Appears { get; init; }
    public float Fades { get; init; }
    /// <summary>Si somma a ciò che copre (0x0025741C).</summary>
    public bool Glows { get; init; }
    /// <summary>
    /// Nei lampi, chi le sta davanti la copre (0x002DF3CC); se no si vede attraverso tutto. Sulle mappe è sempre falso, eppure i muri la coprono (misurato in Pocky, 3-2): lì non si guarda.
    /// </summary>
    public bool Deep { get; init; }
    /// <summary>La grandezza, e l'angolo in radianti; senza <see cref="Turns"/> non gira.</summary>
    public PlumeSpan Scale { get; init; }
    public PlumeSpan Angle { get; init; }
    public bool Turns { get; init; }
    /// <summary>Quanto lontano nasce; per P-ATOM il raggio della sfera, che cambia in <see cref="Settles"/> passi.</summary>
    public PlumeSpan Radius { get; init; }
    public float EndSpread { get; init; }
    public int Settles { get; init; }
    /// <summary>Quanto va a ogni passo (To non conta), e quanto si perde o si guadagna a ogni passo.</summary>
    public PlumeSpan Speed { get; init; }
    public float Pull { get; init; }
    /// <summary>L'ondeggiare del fumo: quanto è largo da giovane e da vecchio, e di quanti radianti avanza.</summary>
    public PlumeSpan Sway { get; init; }
    public float SwaySpread { get; init; }
    public PlumeSpan SwaySpeed { get; init; }

    public static PlumeSheet? Read(byte[] file)
    {
        if (file.Length != Size || BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(Variant)) is not ((int)PlumeKind.Smoke or (int)PlumeKind.Atom)) return null;
        var node = FlashFile.Read(file)[0];
        return Read(node);
    }

    /// <summary>La fonte di un nodo. Chi la porta ingrandisce le misure, non i tempi (0x002E5B24, 0x002DD08C).</summary>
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
        // P-SPHRE: il raggio cambia per tutta la vita; la velocità è in radianti (0x002F293C ingrandisce solo le misure).
        if (kind == PlumeKind.Orbit) return sheet with { Radius = new(L(0xC8), L(0xD0), P(0xCC)), EndSpread = P(0xD4), Speed = new(P(0xD8), 0, P(0xDC)), Pull = P(0xE0), Falls = L(0xE4) };
        if (spark) return sheet with { Radius = new(L(0xC8), 0, P(0xCC)), Speed = new(L(0xD0), 0, P(0xD4)), Pull = L(0xD8), Falls = L(0xDC) };
        return sheet with
        {
            Radius = new(L(0xC8), 0, 0), Speed = new(L(0xCC), 0, P(0xD0)), Pull = L(0xD4),
            Sway = new(L(0xD8), L(0xE0), P(0xDC)), SwaySpread = P(0xE4), SwaySpeed = new(P(0xE8), 0, P(0xEC)),
        };
    }
}

/// <summary>Dove sta una fonte di particelle (map/all/MapObjTable.tbb, tabella 3, 24 byte; 0x001FA408). In una zona ce ne stanno sedici.</summary>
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
