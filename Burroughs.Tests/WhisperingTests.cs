using System.Linq;
using Burroughs.Play;
using Xunit;

namespace Burroughs.Tests;

public class WhisperingTests
{
    private static Whispering Flynn(int[] own, int room, params int[] theirs) => new(own, room, theirs, s => s < 90);

    [Fact]
    public void CioCheSaGiaSaleDaSolo()
    {
        var w = Flynn(new[] { 10 }, 4, 10, 81, 95);
        Assert.True(w.Grows(0) && w.Given(10) && !w.Offers(10));
        Assert.True(w.Offers(81) && !w.Offers(95)); // 95 cannot be taught
        Assert.False(w.Undoes);
        Assert.Equal(new[] { (10, 2) }, w.Outcome(_ => 1, _ => 9));
        Assert.Equal(new[] { (10, 9) }, w.Outcome(_ => 9, _ => 9));
    }

    [Fact]
    public void SiMetteNellaPrimaVuotaESiDisfa()
    {
        var w = Flynn(new[] { 10 }, 4, 81, 28);
        Assert.Equal(1, w.StartAt(3));
        w.Place(81, 1);
        w.Place(28, 0);
        Assert.Equal(new[] { 28, 81, 0, 0 }, w.Shown);
        Assert.Equal(new[] { (28, 1), (81, 1) }, w.Outcome(_ => 5, _ => 9));
        Assert.Equal(0, w.Undo());
        Assert.Equal(1, w.Undo());
        Assert.Equal(new[] { 10, 0, 0, 0 }, w.Shown);
        Assert.False(w.Undoes);
    }

    [Fact]
    public void UnaNuovaSopraUnAltraNuovaTornaAQuellaDiFlynn()
    {
        var w = Flynn(new[] { 1, 2, 3, 4 }, 4, 81, 28);
        Assert.Equal(2, w.StartAt(2)); // all full: it stays where it was
        w.Place(81, 2);
        w.Place(28, 2);
        Assert.True(w.Offers(81));
        w.Undo();
        Assert.Equal(new[] { 1, 2, 3, 4 }, w.Shown);
        Assert.False(w.Undoes);
    }

    [Fact]
    public void ChiSpostaUnAbilitaCheSaLaRitrovaPiuForte()
    {
        var w = Flynn(new[] { 10, 2 }, 2, 10, 81);
        w.Place(81, 0); // 10 goes away, since the demon can give it again
        Assert.True(w.Offers(10));
        w.Place(10, 1);
        Assert.True(w.Grows(1));
        Assert.Equal(new[] { (81, 1), (10, 4) }, w.Outcome(_ => 3, _ => 9));
        w.Undo();
        Assert.Equal(new[] { 81, 2 }, w.Shown);
        w.Undo();
        Assert.Equal(new[] { 10, 2 }, w.Shown);
    }

    [Fact]
    public void DisfareUnaCasellaRimetteAPostoAncheLaltra()
    {
        var w = Flynn(new[] { 10, 2, 3 }, 3, 10, 81, 28);
        w.Place(81, 0);
        w.Place(10, 1);
        w.Place(28, 0); // 28 in place of 81: the last one is slot 0
        Assert.Equal(0, w.Undo()); // 10 returns to slot 0, and 1 goes back to slot 2
        Assert.Equal(new[] { 10, 2, 3 }, w.Shown);
        Assert.False(w.Undoes);
    }
}
