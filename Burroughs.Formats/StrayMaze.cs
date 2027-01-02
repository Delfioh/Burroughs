using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// The entrance of a Domain with a random plan (map/all/ms_kekai_Table.tbb, table 1, 24 bytes): three inside places (kind 0x2B), the others on the overworld
/// (0x37). At the end there is a master who guards a relic.
/// </summary>
/// <param name="Quest">The quest that must be in progress, 0 if it does not matter.</param>
/// <param name="Size">How many cells per side, odd and up to fifteen.</param>
/// <param name="Area">Which map and zone the encounters come from.</param>
/// <param name="Lord">The fight at the end, among the story ones.</param>
/// <param name="Name">Which of the names in <see cref="DomainNames.Stray"/> (0x002DF878).</param>
/// <param name="Minutes">After how long it forms again; 0: never (0x0027D850).</param>
public sealed record StrayMaze(int Row, uint Door, int Quest, int After, int Until, int Size, (int Map, int Part) Area, int Lord, int Prize, int Minutes, int Name = 0)
{
    public static StrayMaze[] ReadAll(TbcrFile table) => table.Tables.Count < 2 ? Array.Empty<StrayMaze>() : Enumerable.Range(0, table.Tables[1].RowCount).Select(i =>
    {
        var r = table.Tables[1].Row(i).ToArray();
        int S(int at) => BitConverter.ToInt16(r, at);
        return new StrayMaze(i, BitConverter.ToUInt32(r, 0), S(4), S(6), S(8), S(0xA), (S(0xC), S(0xE)), S(0x10), S(0x12), S(0x14), S(0x16));
    }).Where(m => m.Door is not (0 or uint.MaxValue)).ToArray();

    /// <summary>Whether the story allows it (0x0027BC90). Whether it has just dissolved is up to the running game.</summary>
    public bool Holds(Func<int, bool> flag, Func<int, bool> quest) => (After == 0 || flag(After)) && (Until == 0 || !flag(Until)) && (Quest == 0 || quest(Quest));

    /// <summary>What is in the chest: a row of TakaraTable, from 450 up; the further the story, the wider the choice (0x001AC3EC).</summary>
    public static int Chest(Func<int, bool> flag, Func<int, int> upTo) => 450 + upTo(flag(1608) ? 4 : flag(1746) ? 3 : 2);
}

/// <summary>
/// How a random plan is dug (0x001ABCC8): from cell (5, 5) it goes on two cells at a time, sometimes forking, and when it cannot any more it starts again from a
/// point already open. The dead ends, in the order in which they come, give the entrance, the gate at the end and the chest.
/// </summary>
public static class MazeDigger
{
    private static readonly (int X, int Z)[] Ways = { (-1, 0), (1, 0), (0, -1), (0, 1) };
    private const int Unknown = 0, Rock = 1, Dug = 2, MostEnds = 16;

    /// <param name="upTo">A random number from 0 to the given one, included.</param> <returns>The open cells, row by row, and the three places; the chest is
    /// missing if there are fewer than three dead ends.</returns>
    public static (bool[,] Open, (int X, int Z) Back, (int X, int Z) Onward, (int X, int Z)? Chest) Dig(int size, Func<int, int> upTo)
    {
        while (true) if (Try(size, upTo) is { } done) return done;
    }

    private static (bool[,], (int, int), (int, int), (int, int)?)? Try(int size, Func<int, int> upTo)
    {
        var cell = new int[size, size];
        for (int x = 0; x < size; x++)
            for (int z = 0; z < size; z++)
                if (x == 0 || z == 0 || x == size - 1 || z == size - 1 || ((x | z) & 1) == 0) cell[x, z] = Rock;
        // Four plugs, one per side, so that the outer ring is not one long corridor (0x00285668).
        bool across = upTo(100) < 50;
        int Plug(int off) => upTo(size - off) + off / 2 & ~1;
        int wide = across ? 4 : 8, deep = 12 - wide;
        cell[Plug(wide), 1] = Rock;
        cell[Plug(wide), size - 2] = Rock;
        cell[1, Plug(deep)] = Rock;
        cell[size - 2, Plug(deep)] = Rock;

        var here = (X: 5, Z: 5);
        var open = new List<(int X, int Z)> { here };
        var ends = new List<(int X, int Z)>();
        int last = upTo(4), dig = 0;
        bool moved = false;
        bool Free(int way)
        {
            var (dx, dz) = Ways[way];
            int x = here.X + 2 * dx, z = here.Z + 2 * dz;
            return x >= 0 && z >= 0 && x < size && z < size && cell[x, z] == Unknown && cell[here.X + dx, here.Z + dz] == Unknown;
        }
        while (true)
        {
            var order = Order(upTo(23));
            if (order[0] == last) order = Order(upTo(23)); // turning is preferred
            if (Enumerable.Range(0, 4).Count(Free) >= 2) dig = upTo(99) < 60 ? 1 : 2;
            bool dug = false;
            foreach (int way in order)
            {
                if (!Free(way)) continue;
                var (dx, dz) = Ways[way];
                var there = (here.X + 2 * dx, here.Z + 2 * dz);
                cell[here.X, here.Z] = cell[here.X + dx, here.Z + dz] = cell[there.Item1, there.Item2] = Dug;
                open.Add(here);
                (last, dug, moved) = (way, true, true);
                if (--dig <= 0) { here = there; break; }
                open[^1] = there; // the second branch starts from here, the first is resumed later
            }
            if (dug) continue;
            if (moved && ends.Count < MostEnds) ends.Add(here);
            moved = false;
            if (open.Count == 0) break;
            int from = upTo(open.Count - 1);
            here = open[from];
            open.RemoveAt(from);
        }
        if (ends.Count < 2) return null; // not foreseen in the game
        int Far((int X, int Z) end) => Math.Abs(end.X - ends[0].X) + Math.Abs(end.Z - ends[0].Z);
        // In order of distance, swapping at once what is out of place (0x001AC258): at equal distance the previous order is not kept.
        var sorted = ends.ToArray();
        for (int i = 1; i < sorted.Length - 1; i++)
            for (int j = i + 1; j < sorted.Length; j++)
                if (Far(sorted[i]) > Far(sorted[j])) (sorted[i], sorted[j]) = (sorted[j], sorted[i]);
        // At the end goes one of the farther half, at random; if it is too close, the farthest.
        int half = sorted.Length / 2, goal = half < 2 ? sorted.Length - 1 : sorted.Length - 1 - upTo(half - 1);
        if (Far(sorted[goal]) < 5) goal = sorted.Length - 1;
        var spare = sorted.Where((_, i) => i != 0 && i != goal).ToArray();
        var dugOut = new bool[size, size];
        for (int x = 0; x < size; x++) for (int z = 0; z < size; z++) dugOut[x, z] = cell[x, z] == Dug;
        return (dugOut, sorted[0], sorted[goal], spare.Length > 0 ? spare[upTo(spare.Length - 1)] : null);
    }

    /// <summary>The twenty-four ways of ordering four directions (0x00447EC0).</summary>
    private static int[] Order(int number)
    {
        var left = new List<int> { 0, 1, 2, 3 };
        var order = new int[4];
        for (int i = 0, each = 6; i < 4; each /= Math.Max(1, 3 - i), i++)
        {
            order[i] = left[number / each];
            left.RemoveAt(number / each);
            number %= each;
        }
        return order;
    }
}
