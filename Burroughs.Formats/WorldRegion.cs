using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// The overworld: three worlds (101 Tokyo, 102 and 103 the other two), each in map/LNNN, a single model made of tiles. Tokyo's is split into nine zones, and in
/// each only the tiles around it are switched on (the grids from 0x00447088, read by 0x00328440).
/// </summary>
public static class WorldRegion
{
    public const int Tokyo = 101, First = 101, Last = 103;
    /// <summary>The pieces that move (0x00447078): clouds, water, mists, street lamps. In Tokyo the game skips the fourth (0x001D4430).</summary>
    private const int Base = 0x100000, MovingAt = 0x447078, GridsAt = 0x447088, GridSize = 80, Columns = 8, Rows = 10;
    /// <summary>The walls that only stop the camera: in Tokyo they are a separate file, number ten (0x001D4920).</summary>
    public const int EyeWalls = 10;

    public static bool Has(int map) => map is >= First and <= Last;

    /// <summary>A tile is called LMMM_C_RR: column and row in the grid.</summary>
    public static (int Column, int Row)? Cell(string piece) =>
        piece.Length == 9 && piece[4] == '_' && piece[6] == '_' && int.TryParse(piece.AsSpan(5, 1), out int column) && int.TryParse(piece.AsSpan(7, 2), out int row) ? (column, row) : null;

    /// <summary>
    /// Which tiles are visible in a zone. The grid has 1 where one is on, 0 where not and 9 where the model has no tile: without the nines, the rest is in the
    /// order of the file. Outside Tokyo all are visible.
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

    /// <summary>Which of the LMMM_NN.bcanim files the game loads.</summary>
    public static IEnumerable<int> Moving(ReadOnlySpan<byte> code, int map)
    {
        int all = code.Length < MovingAt - Base + 16 ? 0 : BinaryPrimitives.ReadInt32LittleEndian(code[(MovingAt - Base + (map - 100) * 4)..]);
        return Enumerable.Range(0, Math.Clamp(all, 0, 9)).Where(i => map != Tokyo || i != 3);
    }
}
