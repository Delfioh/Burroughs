using System;
using Burroughs.Events;
using Xunit;

namespace Burroughs.Tests;

/// <summary>The tours measured in the original, with twenty-two seats in the Stock: 4 is the first, 16 the first of the second page.</summary>
public class SquadGridTests
{
    private static string Play(SquadGrid grid, int seat, string keys, Func<int, bool>? reach = null)
    {
        int page = 0;
        string all = "";
        foreach (char c in keys)
        {
            var (to, turned) = grid.Step(seat, page, c == 'L' ? -1 : c == 'R' ? 1 : 0, c == 'U' ? -1 : c == 'D' ? 1 : 0, reach ?? (_ => true));
            page = grid.PageOf(seat = to, page);
            all += $"{(all == "" ? "" : " ")}{seat}{(turned ? "p" : "")}";
        }
        return all;
    }

    [Theory]
    [InlineData("DLDDLRRDDU", "4 16p 20 24 12p 13 14 2 6 2")]
    [InlineData("LDRDDDUR", "3 7 19p 23 25 1 25 13p")]
    [InlineData("DDDDDDR", "4 8 12 0 4 8 9")]
    public void Twelve_a_page_and_the_sides_turn_it(string keys, string seats) => Assert.Equal(seats, Play(new(22, false), 0, keys));

    [Theory]
    [InlineData("LULLRDD", "3 25 24 25 24 0 4")]
    public void Small_it_is_all_there(string keys, string seats) => Assert.Equal(seats, Play(new(22, true), 0, keys));

    [Fact]
    public void Eight_places_are_one_page()
    {
        Assert.Equal("4 7 4 8 0 3", Play(new(8, false), 0, "DLRDDL"));
        Assert.Equal((16, 1), new SquadGrid(24, false).Turn(4, 0, 1)); // with an arrow beside "Stock"
        Assert.Equal((0, 1), new SquadGrid(24, false).Turn(0, 0, -1)); // beside Flynn the cursor stays
        Assert.Equal((17, 1), new SquadGrid(14, false).Turn(15, 0, 1));
        Assert.Equal((1, 2, 2), (new SquadGrid(12, false).Pages, new SquadGrid(13, false).Pages, new SquadGrid(24, false).Pages));
    }

    [Fact]
    public void Places_out_of_reach_are_skipped()
    {
        Assert.Equal("1 2 3 1", Play(new(8, false), 3, "RRRR", s => s is > 0 and < 4));
        Assert.Equal("1", Play(new(8, false), 1, "D", s => s < 4)); // there is nowhere to go below: it stays
        try { Rolling.Held = true; Assert.Equal("3 3", Play(new(22, false), 2, "RR")); Assert.Equal("4", Play(new(22, false), 4, "L")); }
        finally { Rolling.Held = false; }
    }
}
