using System.Collections.Generic;
using Burroughs.Field;
using Xunit;

namespace Burroughs.Tests;

public class SharpnessTests
{
    private const double Aim = 1 / 60.0;

    /// <summary>A phone that spends a lot on the processor and a lot on the pixels.</summary>
    private static List<float> Play(double processor, double picture, int groups)
    {
        var (one, seen) = (new Sharpness(), new List<float>());
        for (int i = 0; i < groups; i++)
        {
            double took = processor + picture * one.Size * one.Size;
            seen.Add(one.Next(took < Aim ? Aim : took, Aim)); // the screen cannot go faster than this
        }
        return seen;
    }

    [Fact]
    public void If_going_down_is_enough_it_goes_down_as_much_as_needed()
    {
        var seen = Play(0.008, 0.016, 60);
        Assert.Equal(0.7f, seen[^1]); // 8 + 7.8 ms; at 0.85 they would be 19.6
        Assert.DoesNotContain(0.5f, seen);
    }

    [Fact]
    public void If_the_points_do_not_fit_they_all_stay()
    {
        var seen = Play(0.030, 0.0002, 60);
        Assert.Equal(1, seen[^1]);
        Assert.True(seen.FindAll(s => s < 1).Count <= 5); // every so often it tries again
    }

    [Fact]
    public void When_the_scene_gets_lighter_resolution_rises_again()
    {
        var one = new Sharpness();
        for (int i = 0; i < 6; i++) one.Next(0.008 + 0.030 * one.Size * one.Size, Aim);
        Assert.True(one.Size < 0.7f);
        for (int i = 0; i < 120; i++) one.Next(Aim, Aim);
        Assert.Equal(1, one.Size);
    }

    [Fact]
    public void A_comfortable_frame_time_changes_nothing() => Assert.All(Play(0.004, 0.006, 40), s => Assert.Equal(1, s));

    [Fact]
    public void It_starts_from_what_held_last_time()
    {
        Assert.Equal(0.6f, new Sharpness(0.6f).Size);
        Assert.Equal(1, new Sharpness().Size);
        Assert.Equal(1, new Sharpness(3).Size);
    }

    [Fact]
    public void If_the_display_says_nothing_is_left_over_it_does_not_try_to_rise()
    {
        var one = new Sharpness(0.6f);
        for (int i = 0; i < 100; i++) one.Next(Aim * 0.98, Aim, plain: true);
        Assert.Equal(0.6f, one.Size);
        for (int i = 0; i < 12; i++) one.Next(Aim * 0.7, Aim, plain: true);
        Assert.Equal(0.7f, one.Size);
    }

    /// <summary>As when entering a battle: it goes down, and meanwhile the menu opens and everything costs more.</summary>
    [Fact]
    public void A_scene_getting_heavier_does_not_make_lowering_look_useless()
    {
        var one = new Sharpness();
        for (int i = 0; i < 40; i++) one.Next((i < 1 ? 0.006 : 0.012) + 0.012 * one.Size * one.Size, Aim);
        Assert.Equal(0.6f, one.Size);
    }

    [Fact]
    public void At_the_bottom_full_resolution_is_tried_only_once()
    {
        var seen = Play(0.016, 0.010, 100);
        Assert.Equal(0.5f, seen[^1]);
        Assert.Single(seen.FindAll(s => s == 1));
    }
}
