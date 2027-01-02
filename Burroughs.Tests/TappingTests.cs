using Burroughs.Events;
using Xunit;

public class TappingTests
{
    private static Tapping At(double step) { var t = new Tapping(); t.Press(100, 50, step); return t; }

    [Fact]
    public void A_short_touch_decides()
    {
        var t = At(5);
        Assert.False(t.Slide(106, 50, 9));
        Assert.True(t.Lift(14.9));
        Assert.False(t.Down);
        Assert.False(t.Lift(15));
    }

    [Fact]
    public void Ten_steps_and_eight_points_and_something_still_decide()
    {
        var t = At(5);
        Assert.False(t.Slide(108, 54, 15)); // 8.9 pixels: the game counts 8
        Assert.True(t.Lift(15));
        t = At(5);
        Assert.True(t.Slide(100, 50, 15.5));
        Assert.False(t.Lift(15.5));
    }

    [Theory]
    [InlineData(109, 50, 6)]
    [InlineData(100, 50, 16)]
    public void Dragged_or_held_only_moves(float x, float y, double step)
    {
        var t = At(5);
        Assert.True(t.Slide(x, y, step));
        Assert.True(t.Slide(100, 50, step));
        Assert.False(t.Lift(step));
    }

    [Fact]
    public void A_held_arrow_scrolls_one_row_at_every_step_from_the_tenth()
    {
        var t = At(0);
        Assert.Equal(0, t.Beats(0)); // a tap moves it when the finger is lifted
        Assert.Equal(0, t.Beats(9));
        Assert.Equal(1, t.Beats(10));
        Assert.Equal(0, t.Beats(10.4));
        Assert.Equal(3, t.Beats(13));
        t.Forget();
        Assert.Equal(0, t.Beats(40));
    }

    [Fact]
    public void A_finger_dragged_onto_an_arrow_does_not_wait()
    {
        var t = At(0);
        Assert.Equal(0, t.Beats(3));
        Assert.True(t.Slide(1000, 0, 4));
        Assert.Equal(1, t.Beats(4));
        Assert.Equal(2, t.Beats(6));
    }
}
