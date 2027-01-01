using System.Numerics;
using Xunit;
using Burroughs.Field;

namespace Burroughs.Tests;

public class LandmarkTests
{
    private static readonly Vector3 Far = new(0, 0, 2000), Near = new(0, 0, 1100), There = new(0, 0, 50);

    [Fact]
    public void An_unknown_place_shows_up_at_once_from_near_and_then_from_farther()
    {
        var mark = new Landmark(Vector3.Zero, false);
        Assert.Equal(0, mark.Step(Far, false));
        Assert.False(mark.Visible);
        Assert.Equal(Beacon.Studied, mark.Step(Near, false));
        Assert.True(mark.Visible && mark.Learned);
        Assert.Equal(0, mark.Step(Far, false));
        Assert.True(mark.Visible && !mark.Learned);
        mark.Step(new(0, 0, 2600), false);
        Assert.False(mark.Visible);
    }

    [Fact]
    public void Who_arrives_finds_the_known_ones_in_their_place()
    {
        var mark = new Landmark(Vector3.Zero, true);
        mark.Arrive(Far);
        Assert.True(mark.Visible);
        Assert.Equal(200, mark.Height);
        for (int i = 0; i < 200; i++) { mark.Step(Far, false); Assert.InRange(mark.Height, 165, 235); }
    }

    [Fact]
    public void In_front_of_it_the_mark_climbs_and_the_board_unrolls()
    {
        var mark = new Landmark(Vector3.Zero, true);
        mark.Arrive(There);
        Assert.Equal(Beacon.Unrolled, mark.Step(There, true));
        for (int i = 0; i < 4; i++) Assert.Equal(0, mark.Step(There, true));
        Assert.InRange(mark.Height, 465, 535);
        Assert.Equal(0, mark.Unroll);
        for (int i = 0; i < 6; i++) mark.Step(There, true);
        Assert.Equal((1f, -360f), (mark.Unroll, mark.Aside));
        mark.Step(There, true);
        Assert.Equal(Landmark.Phase.Open, mark.Now);
        mark.Step(There, false);
        Assert.Equal((Landmark.Phase.Shown, 0f), (mark.Now, mark.Unroll));
        for (int i = 0; i < 40; i++) mark.Step(There, false);
        Assert.InRange(mark.Half, 119.9f, 120.1f);
    }
}
