using System.Collections.Generic;
using Burroughs.Events;
using Xunit;

namespace Burroughs.Tests;

public class SideTagTests
{
    [Fact]
    public void It_comes_in_like_the_answers_and_leaves_to_the_left()
    {
        var tag = new SideTag(891, 6);
        var seen = new List<int>();
        for (int i = 0; i < 12; i++) { seen.Add(tag.Slide); tag.Tick(); }
        Assert.Equal(new[] { 320, 265, 215, 170, 130, 95, 65, 40, 20, 5, 0, 0 }, seen); // measured in the original, the last seven
        tag.Leave();
        tag.Leave();
        seen.Clear();
        for (int i = 0; i < 5; i++) { seen.Add(tag.Slide); Assert.False(tag.Gone); tag.Tick(); }
        Assert.Equal(new[] { 0, -80, -160, -240, -320 }, seen);
        Assert.True(tag.Gone);
    }

    [Fact]
    public void Money_runs_in_ten_steps_and_the_script_waits_ten_more()
    {
        var tag = new SideTag(null, 450, 305);
        tag.Run(305);
        Assert.Equal(SideTag.Coins, tag.Tick());
        Assert.Equal((480, 275), (tag.Amount, tag.Total)); // one tenth, without the remainders
        for (int i = 1; i < 10; i++) Assert.Equal(0, tag.Tick());
        Assert.Equal((750, 5), (tag.Amount, tag.Total));
        tag.Tick();
        Assert.Equal((755, 0, true), (tag.Amount, tag.Total, tag.Busy));
        for (int i = 0; i < 10; i++) tag.Tick();
        Assert.False(tag.Busy);
    }

    [Fact]
    public void Things_jump_and_never_go_below_zero()
    {
        var tag = new SideTag(891, 2);
        tag.Run(-3);
        tag.Tick();
        Assert.Equal((0, true), (tag.Amount, tag.Busy));
        for (int i = 0; i < 10; i++) tag.Tick();
        Assert.False(tag.Busy);
    }
}
