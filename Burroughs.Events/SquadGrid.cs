using System;

namespace Burroughs.Events;

/// <summary>
/// How the cursor moves in the Party and Stock panel: four places next to each other, Flynn included, then all those of the Stock, empty ones too. At normal size the Stock is in pages of twelve places
/// (0x00293A84), and the page turns by going out sideways (0x0026D080), staying at the same height; shrunk, it is all together. The last row can be short: whoever reaches it from a column it does not
/// have stops on the last place. Measured in the original with twenty-two places.
/// </summary>
/// <param name="Capacity">The places of the Stock.</param>
/// <param name="Small">Whether the panel is shrunk.</param>
public readonly record struct SquadGrid(int Capacity, bool Small)
{
    public const int Beside = 4, PageSize = 12;
    /// <summary>In how many steps the slots go to their new place when the panel changes size (0x002939A4).</summary>
    public const int Slides = 8;

    public int Pages => Small ? 1 : Math.Max(1, (Capacity + PageSize - 1) / PageSize);
    /// <summary>How many Stock places are seen on that page.</summary>
    public int Shown(int page) => Small ? Capacity : Math.Clamp(Capacity - page * PageSize, 0, PageSize);
    /// <summary>The first Stock place on that page.</summary>
    public int First(int page) => Beside + (Small ? 0 : page * PageSize);
    /// <summary>Which page a place is on; next to Flynn the one that was in view applies.</summary>
    public int PageOf(int seat, int now) => Math.Clamp(Small ? 0 : seat < Beside ? now : (seat - Beside) / PageSize, 0, Pages - 1);

    /// <summary>The other page, with the cursor in the same place of it; beside Flynn it stays there.</summary>
    public (int Seat, int Page) Turn(int seat, int page, int by)
    {
        int other = (page + by + Pages) % Pages;
        return (seat < Beside ? seat : First(other) + Math.Min(seat - First(page), Shown(other) - 1), other);
    }

    /// <param name="reach">Where one can go now: the other places are skipped.</param>
    /// <returns>The new place and whether the page turned; the previous one if there was no movement.</returns>
    public (int Seat, bool Turned) Step(int seat, int page, int across, int down, Func<int, bool> reach)
    {
        int first = First(page), shown = Shown(page), rows = 1 + (shown + 3) / 4, to = seat;
        int x = seat < Beside ? seat : (seat - first) % 4, y = seat < Beside ? 0 : 1 + (seat - first) / 4;
        int Wide(int row) => row == 0 ? 4 : Math.Min(4, shown - (row - 1) * 4);

        if (across != 0 && y > 0 && Pages > 1 && !Rolling.Held && x == (across < 0 ? 0 : Wide(y) - 1))
        {
            to = Turn(seat, page, across).Seat;
            return reach(to) ? (to, true) : (seat, false);
        }
        for (int i = 0; i < 4 * rows; i++)
        {
            if (across != 0) x = Rolling.Turn(x, across, Wide(y));
            else y = Rolling.Turn(y, down, rows);
            to = y == 0 ? x : first + (y - 1) * 4 + Math.Min(x, Wide(y) - 1);
            if (to == seat || reach(to)) return (to, false);
        }
        return (seat, false);
    }
}
