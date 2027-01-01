using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// La mappa del mondo: tre mondi (101 Tokyo, 102 e 103 gli altri due), ognuno in map/LNNN, un modello solo fatto a riquadri. Quello di Tokyo è
/// diviso in nove zone, e in ognuna si accendono solo i riquadri che le stanno attorno (le griglie da 0x00447088, lette da 0x00328440).
/// </summary>
public static class WorldRegion
{
    public const int Tokyo = 101, First = 101, Last = 103;
    /// <summary>I pezzi che si muovono (0x00447078): nuvole, acqua, nebbie, lampioni. A Tokyo il gioco salta il quarto (0x001D4430).</summary>
    private const int Base = 0x100000, MovingAt = 0x447078, GridsAt = 0x447088, GridSize = 80, Columns = 8, Rows = 10;
    /// <summary>I muri che fermano solo la telecamera: a Tokyo sono un file a parte, il numero dieci (0x001D4920).</summary>
    public const int EyeWalls = 10;

    public static bool Has(int map) => map is >= First and <= Last;

    /// <summary>Un riquadro si chiama LMMM_C_RR: la colonna e la riga nella griglia.</summary>
    public static (int Column, int Row)? Cell(string piece) =>
        piece.Length == 9 && piece[4] == '_' && piece[6] == '_' && int.TryParse(piece.AsSpan(5, 1), out int column) && int.TryParse(piece.AsSpan(7, 2), out int row) ? (column, row) : null;

    /// <summary>
    /// Quali riquadri si vedono in una zona. La griglia ha 1 dove si accende, 0 dove no e 9 dove il riquadro nel modello non c'è: tolti i nove, il
    /// resto va nell'ordine del file. Fuori da Tokyo si vedono tutti.
    /// </summary>
    public static bool[] Lit(ReadOnlySpan<byte> code, int map, int part, int pieces)
    {
        if (map != Tokyo || part is < 1 or > 9 || code.Length < GridsAt - Base + 9 * GridSize) return Enumerable.Repeat(true, pieces).ToArray();
        var grid = code.Slice(GridsAt - Base + (part - 1) * GridSize, Columns * Rows);
        var lit = new List<bool>();
        for (int column = 0; column < Columns; column++)
            for (int row = 0; row < Rows; row++)
                if (grid[row * Columns + column] is not 9 and var on) lit.Add(on == 1);
        return lit.Take(pieces).Concat(Enumerable.Repeat(false, Math.Max(0, pieces - lit.Count))).ToArray();
    }

    /// <summary>Quali dei file LMMM_NN.bcanim il gioco carica.</summary>
    public static IEnumerable<int> Moving(ReadOnlySpan<byte> code, int map)
    {
        int all = code.Length < MovingAt - Base + 16 ? 0 : BinaryPrimitives.ReadInt32LittleEndian(code[(MovingAt - Base + (map - 100) * 4)..]);
        return Enumerable.Range(0, Math.Clamp(all, 0, 9)).Where(i => map != Tokyo || i != 3);
    }
}
