using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>The Gauntlet screen to be touched, state by state (0x00221214 and 0x002ED5D0).</summary>
public class EngageSheetTests
{
    private const int Tall = 60;

    /// <param name="touched">The steps since the touch; less than zero if nobody has touched it.</param>
    private static StageEngage After(int waits, int touched = -1)
    {
        var glove = new StageEngage();
        for (int i = 0; i < waits; i++) glove.Tick();
        if (touched < 0) return glove;
        Assert.True(glove.Touch());
        for (int i = 0; i < touched; i++) glove.Tick();
        return glove;
    }

    private static EngageSheet.Piece[] Look(StageEngage glove) => EngageSheet.At(glove, _ => Tall).ToArray();
    private static EngageSheet.Piece One(StageEngage glove, int part) => Look(glove).Single(p => p.Part == part);

    [Fact]
    public void It_opens_in_five_beats_of_eight()
    {
        Assert.Empty(Look(After(7)));
        Assert.Equal((30, 15), (One(After(12), 11).High!.Value, One(After(12), 11).Down)); // the band grows from its middle
        Assert.Equal(new[] { 11, 12, 13, 16 }, Look(After(20)).Select(p => p.Part));
        Assert.Equal(0.5f, One(After(28), 14).Alpha);
        Assert.Equal((0.5f, 0.5f), (One(After(36), 17).Alpha, EngageSheet.Prompted(After(36))));
        Assert.Equal((0f, 1f), (EngageSheet.Prompted(After(31)), EngageSheet.Prompted(After(40))));
    }

    [Fact]
    public void The_icon_shakes_and_glows_until_it_is_touched()
    {
        Assert.Equal((0, -3, 0), (One(After(40), 17).Right, One(After(45), 17).Right, One(After(55), 17).Right));
        Assert.Equal(-3, One(After(45), 18).Right);
        Assert.Equal((0f, 0.8f, 0.4f), (One(After(40), 18).Alpha, One(After(60), 18).Alpha, One(After(80), 18).Alpha));
        Assert.DoesNotContain(Look(After(45, 1)), p => p.Part == 18);
        Assert.Equal(0, One(After(45, 1), 17).Right);
    }

    [Fact]
    public void Once_touched_it_works_and_says_it_is_done()
    {
        Assert.Equal((320, 0), (One(After(40, 0), 30).Right, One(After(40, 8), 30).Right));
        Assert.Equal(1, EngageSheet.Prompted(After(40, 8)));
        Assert.Equal(0, EngageSheet.Prompted(After(40, StageEngage.Works)));
        // Nine lit dots in three tints, and the cycle advances every five steps.
        int[] Tints(int since) => Look(After(40, since)).Where(p => p.At is >= 34 and <= 42).Select(p => p.Part).ToArray();
        Assert.Equal(new[] { 32, 33, 31, 31, 32, 33, 31, 31, 31 }, Tints(StageEngage.Works));
        Assert.Equal(new[] { 33, 31, 31, 32, 33, 31, 31, 32, 31 }, Tints(StageEngage.Works + 5));
        var mid = After(40, StageEngage.Turns + 4);
        Assert.Equal((0.5f, 0.5f, 30, 15), (One(mid, 17).Alpha, One(mid, 47).Alpha, One(mid, 47).High!.Value, One(mid, 47).Down));
        Assert.Equal((320, 0), (One(After(40, StageEngage.Ends), 48).Right, One(After(40, StageEngage.Ends + 8), 48).Right));
        Assert.Equal((0f, 1f), (One(After(40, StageEngage.Ends + 8), 49).Alpha, One(After(40, StageEngage.Ends + 14), 49).Alpha));
        Assert.Equal(new[] { 46, 47, 48 }, Look(After(40, StageEngage.Whitens)).Where(p => p.Layer != EngageSheet.Layer.Glow).Select(p => p.Part));
    }
}
