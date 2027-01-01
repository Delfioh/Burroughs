using Burroughs.Events;
using Xunit;

namespace Burroughs.Tests;

public class CreditsTests
{
    [Fact]
    public void The_tables_climb_one_point_a_step_and_rest_at_the_end()
    {
        var credits = new Credits(100, seen: false);
        int steps = 0;
        while (credits.Phase != Credits.Phases.Gone && steps < 1000) { credits.Press(); credits.Step(); steps++; }
        Assert.Equal(101, credits.Risen); // the first time a button does nothing
        Assert.InRange(steps, 60 + 101 + 165 + 60, 60 + 101 + 165 + 60 + 3);
        Assert.Equal(1, credits.Dark);
    }

    [Fact]
    public void A_key_closes_them_from_the_second_time()
    {
        var credits = new Credits(100, seen: true);
        credits.Press();
        Assert.Equal((Credits.Phases.Lighting, 1f), (credits.Phase, credits.Dark)); // not while they are fading in
        for (int i = 0; i < 70; i++) credits.Step();
        Assert.Equal((Credits.Phases.Rolling, 10f), (credits.Phase, credits.Risen));
        credits.Press();
        Assert.Equal(Credits.Phases.Dimming, credits.Phase);
    }
}
