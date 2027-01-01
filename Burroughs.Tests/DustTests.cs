using System.Linq;
using System.Numerics;
using Burroughs.Field;
using Xunit;

namespace Burroughs.Tests;

public class DustTests
{
    /// <summary>The same puff as seen in the original: with six steps to live it is half a meter higher, 32 wide and 0x80 opaque.</summary>
    [Fact]
    public void A_footfall_raises_one_puff_that_grows_and_fades()
    {
        var dust = new Dust();
        dust.Foot(Vector3.Zero, 0, 0, 40);
        for (int i = 0; i < 4; i++) dust.Step();
        var p = Assert.Single(dust.Puffs);
        Assert.Equal((6, 32f, 0x80 / 255f), (p.Left, p.Half, p.Alpha));
        Assert.Equal(new Vector3(0, 11, 40), p.At);
        for (int i = 0; i < 6; i++) dust.Step();
        Assert.Empty(dust.Puffs);
    }

    [Fact]
    public void A_landing_raises_nine_and_some_come_later()
    {
        var dust = new Dust();
        dust.Burst(Vector3.Zero);
        dust.Step();
        Assert.Equal((9, 3), (dust.Puffs.Count, dust.Puffs.Count(p => p.Alpha > 0)));
        for (int i = 0; i < 12; i++) dust.Step();
        Assert.Empty(dust.Puffs);
    }
}
