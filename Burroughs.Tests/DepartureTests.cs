using System.Linq;
using Burroughs.Events;
using Xunit;

namespace Burroughs.Tests;

public class DepartureTests
{
    /// <summary>The steps measured in the original: the window is gone at step 8 after A, the figure at 9, the card from 10 to 13, the dark from 22 to 33.</summary>
    [Fact]
    public void A_loaded_game_slides_the_card_away_and_then_darkens()
    {
        var leaving = new Departure();
        Assert.True(leaving.Stands);
        var seen = Enumerable.Range(9, 26).Select(step => (Step: step, Opens: leaving.Step(), leaving.Stands, leaving.Away, leaving.Gone, leaving.Dark)).ToArray();
        Assert.DoesNotContain(seen, s => s.Stands);
        Assert.Equal(new[] { 0f, 120, 240, 360 }, seen.Take(4).Select(s => s.Away));
        Assert.Equal(13, seen.First(s => s.Gone).Step);
        Assert.Equal(22, seen.First(s => s.Dark > 0).Step);
        Assert.Equal(33, seen.First(s => s.Dark >= 1).Step);
        Assert.Equal(34, Assert.Single(seen, s => s.Opens).Step);
    }
}
