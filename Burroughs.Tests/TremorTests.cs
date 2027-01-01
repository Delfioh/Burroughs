using System;
using Burroughs.Field;
using Xunit;

namespace Burroughs.Tests;

public class TremorTests
{
    private static Tremor New(int seed = 1) { var dice = new Random(seed); return new Tremor(dice.NextSingle); }

    [Fact]
    public void It_shakes_more_vertically_than_sideways_and_never_beyond_the_requested_strength()
    {
        var tremor = New();
        tremor.Shake(18000, 50);
        float up = 0, side = 0;
        for (int i = 0; i < 2000; i++) { tremor.Step(); up = MathF.Max(up, MathF.Abs(tremor.Offset.Y)); side = MathF.Max(side, MathF.Abs(tremor.Offset.X)); }
        Assert.InRange(up, 4, 5);
        Assert.InRange(side, 1.5f, 2);
    }

    [Fact]
    public void When_the_time_is_over_everything_stands_still_again()
    {
        var tremor = New();
        tremor.Shake(10, 50);
        for (int i = 0; i < 12; i++) tremor.Step();
        Assert.Equal(default, tremor.Offset);
    }

    [Fact]
    public void A_lower_rank_does_not_interrupt_and_zero_stops()
    {
        var tremor = New();
        tremor.Shake(0, 30, 1);
        tremor.Shake(1, 500);
        for (int i = 0; i < 100; i++) { tremor.Step(); Assert.InRange(tremor.Offset.Y, -3, 3); }
        Assert.NotEqual(default, tremor.Offset);
        tremor.Shake(1, 0);
        tremor.Step();
        Assert.Equal(default, tremor.Offset);
    }
}
