using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Buffers.Binary;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>Il posto di un nemico, nello spazio 3D della battaglia: il pavimento è a y 0, la telecamera sta verso +z.</summary>
/// <param name="Unit">Il suo numero tra i combattenti: i nemici cominciano da 4.</param>
/// <param name="Part">Uguale a Unit, tranne nei nemici fatti di più pezzi.</param>
/// <param name="Demon">Il demone, come numero nelle tabelle.</param>
/// <param name="Art">Il suo disegno: battle/devil/en{Art:000}.bin.</param>
public readonly record struct Place(int Unit, int Part, int Demon, int Art, Vector3 Position);

/// <summary>
/// Dove stanno i nemici di un gruppo e di quanto si corregge la telecamera: battle/pos_arrange/00_NNNN.earg, con NNNN il
/// numero del gruppo (01_NNNN per gli incontri degli eventi). Letto come fanno 0x003D9854 e 0x0033A250.
/// </summary>
public sealed class Arrangement
{
    /// <summary>
    /// Dove si mette chi arriva a battaglia cominciata (0x0033AA2C): a sinistra di tutti se fra il primo e -20 c'è posto, se no a sinistra di uno che ha un vuoto
    /// prima di sé; se non c'è posto, in mezzo, anche sopra gli altri. Il gioco guarda anche a destra dell'ultimo, ma col conto alla rovescia (|x| - 20): non ci
    /// sta mai nessuno, e qui è lo stesso. Lascia due pixel e mezzo fra una figura e l'altra. I vuoti li misura coi valori assoluti, come nel gioco.
    /// </summary>
    /// <param name="standing">Chi c'è: dov'è, quanti pixel ha a sinistra del suo punto, quanto è grande un pixel.</param>
    /// <param name="left">Lo stesso per chi arriva, e quanto è largo in tutto.</param>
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
    /// I posti d'ufficio (0x0023F8F8), per chi non ne ha uno scritto nel file: uno accanto all'altro, due pixel e mezzo fra una figura e la vicina, la fila intera
    /// centrata. Se è più larga del suo spazio comincia dal bordo sinistro e a destra esce. Uno solo sta in mezzo.
    /// </summary>
    /// <param name="shapes">Quanto è larga ogni figura, in pixel, e quanto è grande un pixel.</param>
    /// <param name="row">La fila: 0 quella di tutti, 1 davanti a una schiera, 2 in fondo.</param>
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
    /// <summary>Di quanto si sposta la telecamera quando la battaglia si apre; poi scivola fino a <see cref="CameraShift"/>.</summary>
    public Vector3 OpeningShift { get; private init; }
    /// <summary>Di quanto resta spostata per tutta la battaglia. Solo negli incontri della storia, per i boss più alti dello schermo.</summary>
    public Vector3 CameraShift { get; private init; }
    /// <summary>In quanti passi, trenta al secondo, scivola dall'uno all'altro: di solito il file non lo dice e sono 120 (0x0023FD80, 0x002400DC).</summary>
    public int Slides { get; private init; } = 120;
    public IReadOnlyList<Place> Places { get; private init; } = Array.Empty<Place>();

    public static Arrangement Parse(ReadOnlySpan<byte> file)
    {
        if (file.Length < 16) throw new InvalidDataException("Troppo corto per una disposizione.");
        int version = 0;
        foreach (byte c in file.Slice(4, 4))
        {
            if (c is < (byte)'0' or > (byte)'9') throw new InvalidDataException("Versione della disposizione illeggibile.");
            version = version * 10 + c - '0';
        }
        int at = BinaryPrimitives.ReadUInt16LittleEndian(file[8..]);
        int size = BinaryPrimitives.ReadInt32LittleEndian(file[12..]);
        if (file[10] != 1) throw new InvalidDataException($"Disposizione di tipo {file[10]}, atteso 1.");
        // il gioco toglie sempre i 280 byte della telecamera dal conto, anche quando poi non li legge
        if (at < 16 || size < CameraSize || at + (long)size > file.Length) throw new InvalidDataException("Disposizione troncata.");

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
