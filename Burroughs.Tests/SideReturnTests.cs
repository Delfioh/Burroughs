using System.Linq;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class SideReturnTests
{
    private const int Rate = SideReturn.Rate, Late = SideReturn.Block;

    [Fact]
    public void NothingSentLeavesTheWaveAsItIs()
    {
        short[] wave = { 1, 2, 3 };
        Assert.Same(wave, SideReturn.Mix(wave, Rate, 0));
        Assert.Equal(1, SideReturn.Gain(0));
    }

    /// <summary>Raised back by its gain, the wave is the same as before plus the copy; and the copy has its own tail.</summary>
    [Fact]
    public void WhatIsSentComesBackABlockLater()
    {
        var wave = new short[200];
        wave[0] = 12700;
        var mixed = SideReturn.Mix(wave, Rate, 48);
        Assert.Equal(200 + Late, mixed.Length);
        Assert.Equal(12700, mixed[0] * SideReturn.Gain(48), 0.8);
        Assert.Equal(4800, mixed[Late] * SideReturn.Gain(48), 0.8);
        Assert.Equal(2, mixed.Count(s => s != 0));
    }

    [Fact]
    public void AHalfRateWaveWaitsHalfTheSamples() => Assert.NotEqual(0, SideReturn.Mix(new short[] { 12700 }, Rate / 2, 127)[Late / 2]);

    /// <summary>A looping wave keeps the same length: the end of the previous pass comes back at the start of the loop.</summary>
    [Fact]
    public void ALoopHearsItsOwnEnd()
    {
        var wave = new short[400];
        wave[399] = 12700;
        var mixed = SideReturn.Mix(wave, Rate, 127, 100);
        Assert.Equal(400, mixed.Length);
        Assert.Equal(6350, mixed[100 + Late - 1]);
        Assert.Equal(6350, mixed[399]);
    }

    [Fact]
    public void ItNeverOverflows()
    {
        var loud = Enumerable.Repeat(short.MinValue, 500).ToArray();
        Assert.Equal(short.MinValue, SideReturn.Mix(loud, Rate, 127)[300]);
    }
}
