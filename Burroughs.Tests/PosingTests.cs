using System;
using Burroughs.Events;
using Xunit;

namespace Burroughs.Tests;

public class PosingTests
{
    [Fact]
    public void The_stick_brings_him_near_and_turns_him_and_start_moves_him()
    {
        var him = new Posing();
        for (int i = 0; i < 50; i++) him.Step(-1, 1);
        Assert.Equal((0.0305, 2.96, 100), (Math.Round(him.Scale, 4), Math.Round(him.Lift, 2), him.Turn));
        him.Next();
        Assert.Equal(2, him.Clip);
        him.Next();
        Assert.Equal(18, him.Clip);
        him.Next();
        Assert.Equal(0, him.Clip);
        for (int i = 0; i < 40; i++) him.Step(0, -1);
        Assert.Equal((0.012f, 0f), (him.Scale, him.Lift));
        for (int i = 0; i < 53; i++) him.Step(1, 0);
        Assert.Equal(5, him.Turn); // past 360 it starts over
        him.Rest();
        Assert.Equal((0.012f, 350, 0), (him.Scale, him.Turn, him.Clip));
    }
}

/// <summary>The small figure that Start puts on the card (0x0018F7B8, 0x0018FA68).</summary>
public class FigurineTests
{
    [Fact]
    public void Some_have_no_portrait_and_some_nothing_else()
    {
        var one = new Burroughs.Formats.Figurine(12, false, false);
        Assert.False(one.Shows(false));
        Assert.True(one.Shows(true));
        Assert.True((one with { Always = true, Never = true }).Shows(false));
        Assert.False((one with { Never = true }).Shows(true));
        Assert.False((one with { Art = 0 }).Shows(true));
    }
}
