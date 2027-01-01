using System.Linq;
using Burroughs.Play;
using Xunit;

namespace Burroughs.Tests;

/// <summary>0x001E2AF0, 0x001FA840: what Burroughs says to someone standing still.</summary>
public class IdleTalkTests
{
    [Fact]
    public void First_the_rest_then_nine_hundred_steps_standing_still()
    {
        var talk = new IdleTalk();
        int Until(int most, bool moved = false) => Enumerable.Range(1, most).FirstOrDefault(_ => talk.Step(moved));
        Assert.Equal(4500, Until(5000)); // it starts with the rest already loaded
        Assert.Equal(4500, Until(5000)); // and while it lasts, standing still does not count
        Assert.Equal(0, Until(3600, moved: true)); // walking runs it down all the same, but she does not speak
        Assert.Equal(901, Until(2000));
        Until(3600, moved: true);
        Until(900);
        talk.Stir();
        Assert.Equal(901, Until(2000));
    }

    [Fact]
    public void Sentences_rotate_and_some_need_a_reason()
    {
        var talk = new IdleTalk();
        int[] Say(int many, bool alone, int? saved, bool hurt) => Enumerable.Range(0, many).Select(_ => talk.Say(alone, saved, hurt)).ToArray();
        Assert.Equal(new[] { 0, 2, 3, 4, 0 }, Say(5, true, null, false));
        Assert.Equal(1, talk.Next);
        Assert.Equal(new[] { 1, 2, 3, 4, 8, 0 }, Say(6, false, null, true));
        talk.Next = 5;
        Assert.Equal(new[] { 5, 6, 7 }, new[] { 1800, 3600, 7200 }.Select(s => talk.Say(false, s, false)));
        talk.Next = 5;
        Assert.Equal(6, talk.Say(false, 5000, false));
        talk.Next = 5;
        Assert.Equal(0, talk.Say(false, 60, false));
    }
}
