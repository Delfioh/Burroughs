using System.Linq;
using Burroughs.Events;
using Xunit;

namespace Burroughs.Tests;

public class SearchWindowTests
{
    [Fact]
    public void Slides_in_then_leaves_only_once_it_is_there()
    {
        var window = new SearchWindow(1);
        Assert.Equal(("Searching...", 320f), (window.Text, window.Aside));
        window.Dismiss();
        for (int i = 0; i < 10; i++) window.Tick();
        Assert.Equal((0f, 1f, false), (window.Aside, window.Alpha, window.Gone));
        for (int i = 0; i < 5; i++) window.Tick();
        Assert.Equal((-330f, 0f, true), (window.Aside, window.Alpha, window.Gone));
    }

    [Fact]
    public void Two_opposite_dots_run_around()
    {
        var window = new SearchWindow(0);
        int[] Bright() => Enumerable.Range(0, 9).Where(i => window.At(i) == SearchWindow.Dot.Bright).ToArray();
        Assert.Equal(new[] { 0, 4 }, Bright());
        for (int i = 0; i < 5; i++) window.Tick();
        Assert.Equal(new[] { 1, 5 }, Bright());
        Assert.Equal(SearchWindow.Dot.Trail, window.At(0));
    }
}
