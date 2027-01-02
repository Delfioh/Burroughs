using System;

namespace Burroughs.Events;

/// <summary>
/// How the cursor moves in a list: a single rule for the whole game (0x001FF3C4, set up by 0x0029FAE8). The list scrolls when the cursor is about to touch the last row in view,
/// not when it leaves it: as long as there is more, one row beyond is always visible. Measured in the original on the skills and on the Play Log.
/// </summary>
public static class Rolling
{
    private const int Margin = 1;

    /// <summary>
    /// A button held down repeats after eight steps and then every two (0x002B902C, with 7 and 2 written by 0x00104DCC and 0x00103EF8; read in the code: in the original that counter stays still).
    /// </summary>
    public const int Waits = 8, Every = 2;

    /// <summary>The button being read is a repeat: at the two ends it stops instead of wrapping around.</summary>
    public static bool Held { get => _held; set => _held = value; }
    [ThreadStatic] private static bool _held;

    /// <summary>Whether a repeat is due after this step.</summary>
    /// <param name="steps">For how many steps the button has been down; the one in which it is pressed is zero.</param>
    public static bool Repeats(int steps) => steps >= Waits && (steps - Waits) % Every == 0;

    /// <summary>In a list that is entirely visible.</summary>
    public static int Turn(int now, int by, int many) => Held ? Math.Clamp(now + by, 0, Math.Max(0, many - 1)) : (now + by + many) % many;

    /// <summary>The next occupied place, skipping the empty ones; if there is none that way, it stays. Holding the button it stops at the ends, and an end can be empty.</summary>
    public static int Next(int now, int by, int many, Func<int, bool> taken)
    {
        for (int at = now, i = 0; i < many; i++) if (taken(at = Turn(at, by, many))) return at;
        return now;
    }

    /// <summary>One row up or down.</summary>
    /// <param name="row">Which entry, counting from the first of the list.</param>
    /// <param name="top">The first one in view.</param>
    public static (int Row, int Top) Step(int row, int top, int by, int many, int shown)
    {
        if (many <= 0) return (0, 0);
        int next = row + by, last = Math.Max(0, many - shown);
        if (next < 0 || next >= many) return Held ? (row, top) : next < 0 ? (many - 1, last) : (0, 0);
        int at = next - top;
        if (by > 0 && at >= Math.Max(1, shown - Margin) && top < last) top++;
        if (by < 0 && at < Margin && top > 0) top--;
        return (next, top);
    }

    /// <summary>To an entry chosen on the scroll bar or with its arrows (0x002892C0): the list moves, and the cursor keeps its place in the window as long as there is list to move.</summary>
    public static (int Row, int Top) Jump(int row, int top, int to, int many, int shown)
    {
        if (many <= 0) return (0, 0);
        to = Math.Clamp(to, 0, many - 1);
        return (to, Math.Clamp(to - (row - top), 0, Math.Max(0, many - shown)));
    }

    /// <summary>The Play Log does not show the cursor, but has one: it is pressed until the list moves or the cursor is at an end (0x00195260). That is why at the bottom one press does nothing.</summary>
    /// <returns>Whether the list moved.</returns>
    public static bool Roll(ref int row, ref int top, int by, int many, int shown)
    {
        int before = top;
        do (row, top) = Step(row, top, by, many, shown);
        while (many > shown && top == before && row != 0 && row != many - 1);
        return top != before;
    }

    /// <summary>
    /// Right and left in a list: it scrolls by one page and the cursor stays at the same height; if there is nothing left to scroll that way, it goes to the bottom or to the
    /// top (0x001FF3C4). Measured in the original on the skills (twelve entries, eleven in view) and on the quests (twenty-two, ten in view: 0, 10, 12 and then the last row).
    /// </summary>
    public static (int Row, int Top) Leaf(int row, int top, int across, int many, int shown)
    {
        int last = Math.Max(0, many - shown), to = Math.Clamp(top + across * shown, 0, last);
        return to != top ? (row + to - top, to) : (across > 0 ? many - 1 : 0, top);
    }
}
