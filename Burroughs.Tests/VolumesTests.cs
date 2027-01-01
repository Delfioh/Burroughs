using System.Linq;
using Burroughs.Play;
using Xunit;

namespace Burroughs.Tests;

public class VolumesTests
{
    [Fact]
    public void TheyStartAtTheEighthStep() => Assert.Equal(new[] { 8, 8, 8 }, Enumerable.Range(0, Volumes.Rows).Select(Volumes.First.Step));

    [Fact]
    public void EveryStepComesBackAsItWasSet()
    {
        for (int row = 0; row < Volumes.Rows; row++)
            for (int step = 0; step <= Volumes.Top; step++) Assert.Equal(step, Volumes.First.With(row, step).Step(row));
    }

    [Fact]
    public void ResetGivesBackOneRowOnly()
    {
        var low = Volumes.First.With(0, 1).With(1, 2).With(2, 3);
        Assert.Equal(low with { Effects = 80, Near = 48 }, low.Reset(1));
    }

    /// <summary>The game does not let it go past the ends.</summary>
    [Fact]
    public void ItStopsAtTheEnds()
    {
        Assert.Equal(0, Volumes.First.With(0, -1).Music);
        Assert.Equal(120, Volumes.First.With(2, 11).Voices);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(64, 1)]
    [InlineData(127, 1.992)]
    [InlineData(200, 1.992)]
    public void SixtyFourLeavesASoundAsItIs(int volume, double gain) => Assert.Equal(gain, Volumes.Gain(volume), 3);

    [Fact]
    public void AmbientTunesFollowTheEffectsExceptTen()
    {
        var v = Volumes.First.With(1, 0);
        Assert.Equal(0, v.Tune(0x7A, true));
        Assert.True(v.Tune(0x7B, true) > 0);
        Assert.True(v.Tune(0x01, false) > 0);
        Assert.Equal(0, v.Around);
    }

    [Fact]
    public void AnOldSaveHasNone()
    {
        Assert.Null(Volumes.From(null));
        Assert.Equal(Volumes.First, Volumes.From(Volumes.First.Kept()));
    }
}
