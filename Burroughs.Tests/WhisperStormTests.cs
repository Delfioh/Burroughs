using System;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Play;
using Xunit;

namespace Burroughs.Tests;

public class WhisperStormTests
{
    private static WhisperStorm After(int steps)
    {
        var storm = new WhisperStorm(new GameRandom(3));
        for (int i = 0; i < steps; i++) storm.Step();
        return storm;
    }

    [Fact]
    public void IVeliSiAprono()
    {
        Assert.Equal((0.43f, 2.8f), (After(14).Veil(0).Seen, After(14).Veil(0).Scale), Near);
        Assert.Equal((0.9151f, 3f), (After(28).Veil(0).Seen, After(28).Veil(0).Scale), Near);
        Assert.Equal((0.7101f, 3.15f), (After(178).Veil(0).Seen, After(178).Veil(0).Scale), Near);
        Assert.Equal((4.9533f, 5.5f), (After(28).Veil(1).Scale, After(328).Veil(1).Scale), Near);
        Assert.Equal((0.45f, 3.3f), (After(400).Veil(0).Seen, After(400).Veil(0).Scale), Near);
        Assert.Equal((0f, 0.5f), (After(27).Veil(1).Seen, After(28).Veil(1).Seen), Near);
        Assert.Equal((0f, 0.25f), (After(28).Veil(2).Seen, After(34).Veil(2).Seen), Near);
    }

    [Fact]
    public void LeParoleSiAccendonoAlloroMomento()
    {
        Assert.Null(After(18).Word(0));
        Assert.NotNull(After(19).Word(0));
        Assert.Null(After(44).Word(0));
        var at = After(34).Word(0)!.Value;
        Assert.Equal((302f, 67f), (at.X, at.Y), Near);
        Assert.All(Enumerable.Range(1, 400), n => Assert.All(Enumerable.Range(0, 5), i => Assert.InRange(After(n).Word(i)?.Part ?? 4000, 4000, 4022)));
    }

    [Fact]
    public void ChiudendosiSvanisceInTrediciPassi()
    {
        var storm = After(100);
        storm.Close();
        int steps = 0;
        while (!storm.Gone) { storm.Step(); steps++; }
        Assert.Equal(13, steps);
        Assert.Null(storm.Word(0));
    }

    private static bool Near((float, float) a, (float, float) b) => Math.Abs(a.Item1 - b.Item1) < 0.001f && Math.Abs(a.Item2 - b.Item2) < 0.001f;
}
