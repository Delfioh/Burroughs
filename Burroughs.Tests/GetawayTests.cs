using Burroughs.Battle;
using Xunit;

namespace Burroughs.Tests;

public class GetawayTests
{
    [Fact]
    public void Riuscita()
    {
        Assert.Equal((0f, 0f), Getaway.Camera(15, true));
        Assert.Equal((6f, 8f), Getaway.Camera(65, true));
        Assert.Equal((1f, 0.5f, 0f), (Getaway.Light(20, true), Getaway.Light(25, true), Getaway.Light(40, true)));
        Assert.Equal((1f, 0.5f, 0f), (Getaway.There(30, true), Getaway.There(31, true), Getaway.There(32, true)));
    }

    /// <summary>At 35 the camera starts again from zero and goes forward, farther than it had pulled back; at 43 it is home.</summary>
    [Fact]
    public void Fallita()
    {
        float gone = Getaway.Camera(34.99f, false).Back;
        Assert.InRange(gone, 3.5f, 3.54f);
        Assert.Equal(0, Getaway.Camera(35, false).Back, 3);
        Assert.InRange(Getaway.Camera(41, false).Back, -4.04f, -4f);
        Assert.Equal(0, Getaway.Camera(43, false).Back);
        Assert.Equal(0, Getaway.Camera(43, false).Wider, 3);
        Assert.Equal((0f, 1f, 1f), (Getaway.Light(29.99f, false) > 0.01f ? 1f : 0f, Getaway.Light(35, false), Getaway.There(40, false)));
    }
}
