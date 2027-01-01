using System;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class GapTests
{
    /// <summary>Where a reinforcement is placed (0x0033AA2C). Figures 100 wide with the anchor in the middle, a pixel is worth 0.1: 10.25 are needed.</summary>
    [Theory]
    [InlineData(new float[] { 0 }, -10.25f)]              // left of everybody
    [InlineData(new float[] { -6, 6 }, -16.25f)]
    [InlineData(new float[] { -13, -2, 13 }, -12.25f)]    // it does not fit on the left: in the gap before the second
    [InlineData(new float[] { -13, 0, 13 }, -10.25f)]
    [InlineData(new float[] { -13, 13 }, 0f)]             // the gap is there, but the absolute values are equal: in the middle all the same
    [InlineData(new float[] { -12, -5, 5 }, 0f)]          // there is no room: on top of the others
    public void Finds_the_gap(float[] standing, float then) =>
        Assert.Equal(then, Arrangement.Gap(Array.ConvertAll(standing, x => (x, 50, 0.1f)), 50, 100, 0.1f), 3);

    /// <summary>The default seats (0x0023F8F8). The two Preta (36 pixels) are measured in the original: -2.251 and 2.251 with a pixel of 0.1169.</summary>
    [Theory]
    [InlineData(new[] { 36, 36 }, 0.1169f, 0, new[] { -2.25f, 2.25f }, 0)]
    [InlineData(new[] { 120 }, 0.1f, 0, new[] { 0f }, 0)]
    [InlineData(new[] { 100, 40, 60 }, 0.1f, 0, new[] { -5.25f, 2f, 7.25f }, 0)]    // 20.5 in all
    [InlineData(new[] { 200, 200 }, 0.1f, 0, new[] { -7.5f, 12.75f }, 0)]             // they do not fit in 35: it starts from -17.5
    [InlineData(new[] { 200, 200 }, 0.1f, 1, new[] { 0f, 20.25f }, 15)]
    [InlineData(new[] { 200, 200 }, 0.1f, 2, new[] { -10.125f, 10.125f }, -20)]
    public void Stands_them_abreast(int[] widths, float unit, int row, float[] then, float depth)
    {
        var places = Arrangement.Abreast(Array.ConvertAll(widths, w => (w, unit)), row);
        for (int i = 0; i < then.Length; i++) Assert.Equal(then[i], places[i].X, 2);
        Assert.All(places, p => Assert.Equal((0, depth), (p.Y, p.Z)));
    }
}
