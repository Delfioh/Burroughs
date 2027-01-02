using System;
using System.Linq;
using Burroughs.Events;
using Xunit;

namespace Burroughs.Tests;

/// <summary>The cursor in lists, against what is seen in the original.</summary>
public class RollingTests : IDisposable
{
    public void Dispose() => Rolling.Held = false;

    /// <summary>Thirty entries, ten visible (0x002892C0).</summary>
    [Theory]
    [InlineData(0, 0, 12, 12, 12)] // the chosen row stays the first in view
    [InlineData(4, 0, 12, 12, 8)] // or the fifth
    [InlineData(4, 0, 2, 2, 0)] // above there is no more list: the cursor moves
    [InlineData(0, 0, 27, 27, 20)] // nor below
    [InlineData(0, 0, 99, 29, 20)]
    [InlineData(20, 20, -5, 0, 0)]
    public void The_bar_moves_the_list_under_the_cursor(int row, int top, int to, int goes, int shows) => Assert.Equal((goes, shows), Rolling.Jump(row, top, to, 30, 10));

    [Fact]
    public void The_list_moves_one_row_before_the_edge()
    {
        // Twelve skills, eleven visible: going down at the tenth it scrolls, and the selected row stays the second to last.
        var at = (Row: 0, Top: 0);
        var seen = Enumerable.Range(0, 12).Select(_ => at = Rolling.Step(at.Row, at.Top, 1, 12, 11)).ToArray();
        Assert.Equal((9, 0), seen[8]);
        Assert.Equal((10, 1), seen[9]);
        Assert.Equal((11, 1), seen[10]);
        Assert.Equal((0, 0), seen[11]);
        Assert.Equal((11, 1), Rolling.Step(0, 0, -1, 12, 11));
        Assert.Equal((1, 0), Rolling.Step(2, 1, -1, 12, 11));
    }

    [Fact]
    public void A_held_key_stops_at_the_ends()
    {
        Rolling.Held = true;
        Assert.Equal((11, 1), Rolling.Step(11, 1, 1, 12, 11));
        Assert.Equal((0, 0), Rolling.Step(0, 0, -1, 12, 11));
        Assert.Equal(3, Rolling.Turn(3, 1, 4));
        Assert.Equal(new[] { 8, 10, 12 }, Enumerable.Range(0, 13).Where(Rolling.Repeats));
    }

    [Fact]
    public void Empty_seats_are_skipped_and_never_trap_a_held_key()
    {
        // Flynn and a single demon next to him, two empty seats at the end: holding right, the menu used to keep searching forever.
        bool Taken(int seat) => seat < 2;
        Assert.Equal(new[] { 1, 0 }, new[] { Rolling.Next(0, 1, 4, Taken), Rolling.Next(1, 1, 4, Taken) });
        Rolling.Held = true;
        Assert.Equal(new[] { 1, 0, 0 }, new[] { Rolling.Next(1, 1, 4, Taken), Rolling.Next(1, -1, 4, Taken), Rolling.Next(0, -1, 4, Taken) });
        Assert.Equal(3, Rolling.Next(3, 1, 4, _ => false));
        Assert.Equal(0, Rolling.Next(0, 1, 0, _ => false));
    }

    [Fact]
    public void The_play_log_wastes_a_press_at_each_end()
    {
        // Seven rows, five visible: down four times and up five, as in the original (0 = no sound).
        int row = 0, top = 0;
        var seen = new[] { 1, 1, 1, 1, -1, -1, -1, -1, -1 }.Select(by => (Rolling.Roll(ref row, ref top, by, 7, 5), top)).ToArray();
        Assert.Equal(new[] { (true, 1), (true, 2), (false, 2), (true, 0), (true, 2), (true, 1), (true, 0), (false, 0), (true, 2) }, seen);
    }

    [Fact]
    public void A_short_list_never_moves()
    {
        int row = 0, top = 0;
        Assert.False(Rolling.Roll(ref row, ref top, 1, 3, 5));
        Assert.Equal((2, 0), Rolling.Step(1, 0, 1, 3, 11));
    }

    /// <summary>The original's twenty-two quests, ten visible: right brings the first row to 10, then to 12, then the cursor to the bottom.</summary>
    [Fact]
    public void Across_turns_a_page_and_then_goes_to_the_end()
    {
        var at = (Row: 0, Top: 0);
        Assert.Equal((10, 10), at = Rolling.Leaf(at.Row, at.Top, 1, 22, 10));
        Assert.Equal((12, 12), at = Rolling.Leaf(at.Row, at.Top, 1, 22, 10));
        Assert.Equal((21, 12), at = Rolling.Leaf(at.Row, at.Top, 1, 22, 10));
        Assert.Equal((11, 2), at = Rolling.Leaf(at.Row, at.Top, -1, 22, 10));
    }
}
