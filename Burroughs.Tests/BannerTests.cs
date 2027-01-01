using System.Linq;
using Burroughs.Battle;
using Xunit;

namespace Burroughs.Tests;

public class BannerTests
{
    [Fact]
    public void Only_an_icon_turning_half_makes_a_sound()
    {
        var full = new TurnIcons(4, 4);
        Assert.True(full.After(Outcome.Critical).Halved(full));
        Assert.True(full.After(Outcome.Passed).Halved(full));
        Assert.True(full.Plus(1).Halved(full));
        Assert.False(full.After(Outcome.Normal).Halved(full));
        var one = new TurnIcons(3, 4);
        Assert.False(one.After(Outcome.Normal).Halved(one)); // the half point that was there goes away
        Assert.Equal(10, Banners.BriefGrins); // in auto-battle the portrait changes twenty frames after the hit
    }

    [Fact]
    public void An_automatic_action_takes_twenty_one_steps()
    {
        Assert.Equal(21, Banners.BriefWaits + Banners.BriefEnds); // measured in the original: one outcome every 42 frames, in our turn and in theirs
        Assert.Equal(56, Banners.BriefTheirEnd + Banners.BriefReturns + Banners.BriefBegins + Banners.BriefWaits); // from their hit to ours
        Assert.Equal(21, Banners.TheyFollow + Banners.BriefTheirs + Banners.BriefTheirEnd);
    }

    [Fact]
    public void TheBandOpensHoldsAndFades()
    {
        Assert.Null(Banners.BandAt(0));
        Assert.Equal(0.25f, Banners.BandAt(1)!.Value.Height);
        Assert.Equal(0.5f, Banners.BandAt(3)!.Value.Height);
        Assert.Equal(1, Banners.BandAt(7)!.Value.Height);
        Assert.All(Enumerable.Range(7, Banners.BandHolds - 6), k => Assert.Equal(1, Banners.BandAt(k)!.Value.Alpha));
        Assert.Equal(0.5f, Banners.BandAt(44)!.Value.Alpha);
        Assert.Equal(0, Banners.BandAt(48)!.Value.Alpha);
        Assert.Null(Banners.BandAt(49));
    }

    [Fact]
    public void TheWordsComeFromTheRightAndTheGlowCrosses()
    {
        Assert.Equal(0, Banners.BandAt(8)!.Value.Words.Alpha);
        Assert.Equal(200, Banners.BandAt(9)!.Value.Words.Shift);
        Assert.Equal(0.75f, Banners.BandAt(10)!.Value.Words.Height);
        Assert.Equal((1f, 1f, 0f), Banners.BandAt(11)!.Value.Words);
        Assert.Null(Banners.BandAt(13)!.Value.Glow);
        Assert.Equal((200f, 3f), Banners.BandAt(19)!.Value.Glow);
        Assert.Equal(-50, Banners.BandAt(14)!.Value.Glow!.Value.At);
        Assert.Null(Banners.BandAt(25)!.Value.Glow);
    }

    [Fact]
    public void TheSpentIconDoublesThenShrinksAway() =>
        Assert.Equal(new[] { 1, 1.25f, 1.5f, 1.75f, 2, 2, 1.5f, 1, 0.5f, 0 }, Enumerable.Range(0, 10).Select(Banners.SpentIcon));

    [Fact]
    public void TheLabelSettlesAndLeaves()
    {
        Assert.True(Banners.LabelIn(4).Scale > 1);
        Assert.Equal((1f, 1f), Banners.LabelIn(6));
        Assert.Equal(0, Banners.LabelOut(Banners.LabelLeaves + 1).Alpha);
        Assert.Equal((0f, 0f), Banners.AlarmIn(0));
        Assert.True(Banners.AlarmIn(18).Add > Banners.AlarmIn(12).Add);
    }
}
