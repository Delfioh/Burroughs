using System.Linq;
using Burroughs.Events;
using Xunit;

namespace Burroughs.Tests;

public class CurtainTests
{
    private static Curtain After(int steps) { var c = new Curtain(); c.Rise(); for (int i = 0; i < steps; i++) c.Step(); return c; }

    [Fact]
    public void BeforeOpeningThereIsNothing()
    {
        var c = new Curtain();
        c.Step();
        Assert.False(c.Drawn);
        Assert.Equal(0, c.Shade);
        Assert.All(Enumerable.Range(0, 24), i => Assert.Equal(0, c.Tile(i)));
    }

    /// <summary>As in the screenshots of the original: four steps of background, then the first tile at one eighth, and one step later the two next to it.</summary>
    [Fact]
    public void TilesGrowFromTheCorner()
    {
        Assert.Equal(1, After(4).Shade);
        Assert.Equal(0, After(4).Tile(0));
        Assert.Equal(new[] { 0.125f, 0, 0 }, Enumerable.Range(0, 3).Select(After(5).Tile));
        Assert.Equal(new[] { 0.25f, 0.125f, 0.125f, 0 }, Enumerable.Range(0, 4).Select(After(6).Tile));
        Assert.False(After(19).Settled);
        Assert.True(After(20).Settled);
        Assert.All(Enumerable.Range(0, 24), i => Assert.Equal(1, After(20).Tile(i)));
    }

    [Fact]
    public void RingsOnce() => Assert.Equal(new[] { 5 }, Enumerable.Range(0, 40).Where(n => After(n).Rings));

    [Fact]
    public void ClosingDropsThemInOrderThenTheShade()
    {
        var c = After(30);
        c.Fall();
        Assert.Equal(24, Enumerable.Range(0, 24).Count(i => c.Tile(i) == 1));
        c.Step();
        Assert.Equal(23, Enumerable.Range(0, 24).Count(i => c.Tile(i) == 1));
        for (int i = 0; i < 7; i++) c.Step();
        Assert.Equal((1f, 1f), (c.Tile(23), c.Shade));
        c.Step();
        Assert.Equal((0f, 0.75f), (c.Tile(23), c.Shade));
        for (int i = 0; i < 3; i++) { Assert.True(c.Drawn); c.Step(); }
        Assert.False(c.Drawn);
        Assert.Equal(0, c.Shade);
    }

    /// <summary>Closing halfway through the opening, the tiles keep the size they had.</summary>
    [Fact]
    public void ClosingEarlyFreezesTheirSize()
    {
        var c = After(8);
        c.Fall();
        c.Step();
        Assert.Equal(new[] { 0, 0.375f, 0.375f }, Enumerable.Range(0, 3).Select(c.Tile));
    }

    [Fact]
    public void ThePurseSlidesInAndFadesOut()
    {
        var p = new PurseSlide();
        p.Step(false);
        Assert.Equal(0, p.Seen);
        for (int i = 0; i <= 7; i++) p.Step(true, 3);
        Assert.Equal((130, 0.5f), (p.Away, p.Seen)); // seventh step: the screenshot at f=102
        Assert.Equal((160, 1f), (p.GuestAway, p.GuestSeen)); // the same screenshot, with the candle next to Flynn
        for (int i = 0; i < 6; i++) p.Step(true, 3);
        Assert.Equal((0, 1f), (p.Away, p.Seen));
        p.Step(false);
        Assert.Equal((0, 1f), (p.Away, p.Seen));
        p.Step(false);
        Assert.Equal((0, 0.75f), (p.Away, p.Seen));
        Assert.Equal((0, 0.75f), (p.GuestAway, p.GuestSeen));
    }
}
