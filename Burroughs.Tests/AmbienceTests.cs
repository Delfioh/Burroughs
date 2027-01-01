using System;
using System.Linq;
using System.Numerics;
using Burroughs.Field;
using Xunit;

namespace Burroughs.Tests;

/// <summary>The ambient sounds placed on the maps.</summary>
public class AmbienceTests
{
    private static readonly Murmur Torch = new(10, 2, Vector3.Zero, 0x262, true), Wind = new(5, 8, Vector3.Zero, 0x260, false);

    [Fact]
    public void A_torch_is_heard_from_its_reach_and_lasts_a_little_beyond()
    {
        var here = new Ambience(new[] { Torch });
        (int, bool)[] At(float away) => here.Step(new Vector3(away, 0, 0), false, _ => true).ToArray();
        Assert.Empty(At(1500));
        Assert.Equal(new[] { (0, true) }, At(1499));
        Assert.Empty(At(1550));
        Assert.Equal(new[] { (0, false) }, At(1551));
    }

    [Fact]
    public void A_sound_that_ended_starts_again_after_eight_steps()
    {
        var here = new Ambience(new[] { Torch });
        var steps = Enumerable.Range(0, 11).Select(_ => here.Step(Vector3.Zero, false, _ => false).ToArray()).ToArray();
        Assert.Equal((0, true), Assert.Single(steps[0]));
        Assert.All(steps[1..9], Assert.Empty);
        Assert.Equal((0, false), Assert.Single(steps[9]));
        Assert.Equal((0, true), Assert.Single(steps[10]));
    }

    [Fact]
    public void An_event_can_hush_them_all_and_give_them_back()
    {
        var here = new Ambience(new[] { Torch, Wind });
        Assert.Equal(2, here.Step(Vector3.Zero, false, _ => true).Count());
        Assert.Equal(new[] { (0, false), (1, false) }, here.Step(Vector3.Zero, true, _ => true).ToArray());
        Assert.Empty(here.Step(Vector3.Zero, true, _ => true));
        Assert.Equal(new[] { (0, true), (1, true) }, here.Step(Vector3.Zero, false, _ => true).ToArray());
    }

    [Fact]
    public void Only_sixteen_play_together() =>
        Assert.Equal(16, new Ambience(Enumerable.Repeat(Torch, 40)).Step(Vector3.Zero, false, _ => true).Count());

    [Theory]
    [InlineData(0, 1)]
    [InlineData(200, 1)]
    [InlineData(1000, 0.5)]
    [InlineData(1800, 0.25)]
    public void Loudness_halves_every_eight_hundred(float away, float loud) => Assert.Equal(loud, Ambience.Loudness(away), 4);

    /// <summary>0x00377638: at 30 degrees it is already all on one side, behind it returns to the middle; within 250, and high up, it weighs less.</summary>
    [Theory]
    [InlineData(0, 0, 1000, 0)]
    [InlineData(1000, 0, 0, 0.9)]
    [InlineData(-1000, 0, 0, -0.9)]
    [InlineData(500, 0, 866.0254, 0.9)]
    [InlineData(258.819, 0, 965.9258, 0.45)]
    [InlineData(500, 0, -866.0254, 0.45)]
    [InlineData(0, 0, -1000, 0)]
    [InlineData(125, 0, 0, 0.45)]
    [InlineData(600, 800, 0, 0.54)]
    [InlineData(0, 700, 0, 0)]
    [InlineData(0, 0, 0, 0)]
    public void The_side_comes_from_the_angle(float right, float up, float ahead, float side) => Assert.Equal(side, Ambience.Side(right, up, ahead), 3);

    /// <summary>In decibels a negative volume is NaN. In the middle 0.707 per side (table 0x00412D8C).</summary>
    [Fact]
    public void No_side_is_ever_below_silence()
    {
        Assert.Equal((0f, 1f), Ambience.Sides(1));
        Assert.Equal((Ambience.Middle, Ambience.Middle), Ambience.Sides(0));
        for (float side = -1.5f; side <= 1.5f; side += 0.001f)
        {
            var (left, right) = Ambience.Sides(side);
            Assert.InRange(left, 0, 1);
            Assert.InRange(right, 0, 1);
        }
    }
}
