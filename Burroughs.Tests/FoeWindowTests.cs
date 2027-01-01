using System;
using System.Linq;
using Burroughs.Events;
using Xunit;

namespace Burroughs.Tests;

/// <summary>The seats of the Analyze window: the rows of one and of three were seen in the original, the others are only read in the code (0x00198FCC).</summary>
public class FoeWindowTests
{
    [Fact]
    public void One_row_stands_in_the_middle()
    {
        Assert.Equal(new[] { 419 }, FoeWindow.Places(new[] { (0f, 0f) }).Select(p => p.Spot));
        Assert.Equal(new[] { 418, 419, 420 }, FoeWindow.Places(new[] { (-10f, 0f), (0f, 0f), (10f, 0f) }).Select(p => p.Spot));
        Assert.Equal(new[] { 423, 424 }, FoeWindow.Places(new[] { (-5f, 0f), (5f, 0f) }).Select(p => p.Spot));
    }

    [Fact]
    public void They_go_from_left_to_right_whoever_came_first() =>
        Assert.Equal(new[] { 2, 0, 1 }, FoeWindow.Places(new[] { (0f, 0f), (10f, 0f), (-10f, 0f) }).Select(p => p.Who));

    [Fact]
    public void Those_behind_go_above()
    {
        var all = FoeWindow.Places(new[] { (0f, 5f), (-8f, -20f), (8f, -20f) });
        Assert.Equal(new[] { (1, 358), (2, 359), (0, 317) }, all.Select(p => (p.Who, p.Spot)));
        Assert.Equal(new[] { FoeWindow.StripBehind, FoeWindow.StripBehind, FoeWindow.StripAhead }, all.Select(p => p.Strip));
    }

    [Fact]
    public void A_horde_shows_its_figures_in_turn()
    {
        Assert.Equal(new[] { 153, 135, 153, 135, 153 }, FoeWindow.Faces(new[] { 153, 135, 153, 153, 135 }));
        Assert.Empty(FoeWindow.Faces(Array.Empty<int>()));
    }
}
