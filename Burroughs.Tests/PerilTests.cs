using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Battle;
using Burroughs.Field;
using Burroughs.Play;
using Xunit;

namespace Burroughs.Tests;

public class PerilTests
{
    [Fact]
    public void TheFirstStepBurnsThenOneEveryFiveMetres()
    {
        var s = new Scorch();
        Assert.DoesNotContain(true, Enumerable.Range(0, 5).Select(_ => s.Step(true, 20, false))); // the first hundred are free
        var hits = Enumerable.Range(1, 60).Where(_ => s.Step(true, 20, false)).Count();
        Assert.Equal(3, hits); // step 1, 27 and 53: it restarts from 500 and goes below zero
        Assert.False(s.Step(false, 20, false));
        Assert.False(s.Step(true, 20, false)); // stepping out for a moment does not restart the count
        for (int i = 0; i < 40; i++) s.Step(false, 20, false);
        Assert.True(s.Step(true, 20, false)); // after a walk it does
    }

    [Fact]
    public void StandingStillOnItDoesNotHurt()
    {
        var s = new Scorch();
        for (int i = 0; i < 6; i++) s.Step(true, 20, false);
        Assert.DoesNotContain(true, Enumerable.Range(0, 500).Select(_ => s.Step(true, 0, false)));
    }

    private static int StepsOf(Ordeal o, Vector2 stick, bool mash)
    {
        int n = 0;
        while (!o.Over && n < 1000) { n++; o.Step(stick, mash); }
        return n;
    }

    [Fact]
    public void TheSnareHoldsLessThoseWhoStruggle()
    {
        int still = StepsOf(new Ordeal(Harm.Snare), Vector2.Zero, false);
        int leans = StepsOf(new Ordeal(Harm.Snare), new Vector2(1, 0), false);
        int up = StepsOf(new Ordeal(Harm.Snare), new Vector2(0, 1), false);
        int both = StepsOf(new Ordeal(Harm.Snare), new Vector2(1, 0), true);
        Assert.Equal(1 + 21 + 121 + 11, still);
        Assert.Equal(1 + 21 + 41 + 11, leans);
        Assert.Equal(still, up); // straight up does not count, as in the game
        Assert.Equal(1 + 21 + 21 + 11, both);
        Assert.Equal(12, StepsOf(new Ordeal(Harm.Burn), Vector2.Zero, false));
    }

    private static Fighter Demon(string name, int hp, int max, int venom = 0)
    {
        var f = new Fighter { Name = name, Demon = max, Hp = hp, MaxHp = max };
        f.Resistances[11] = new(venom, 100);
        return f;
    }

    [Fact]
    public void TheFloorBurnsWhoIsAfieldAndNeverKills()
    {
        var flynn = new Fighter { Name = "Flynn", Hero = true, Hp = 80, MaxHp = 100 };
        var (weak, dead, gone, proof) = (Demon("uno", 1, 40), Demon("due", 0, 50), Demon("tre", 30, 60), Demon("quattro", 200, 200, 1));
        gone.Ailments = 1 << (int)Ailment.Lost;
        var play = new Playthrough(() => 0, 1) { Squad = new[] { flynn, weak, dead, gone, proof } };
        Assert.Equal(new[] { weak, dead, gone }, play.Posts);
        Assert.Equal(3, play.Scald(3, 100, new GameRandom(1)));
        Assert.Equal((77, 1, 0, 30, 200), (flynn.Hp, weak.Hp, dead.Hp, gone.Hp, proof.Hp));
        Assert.True(flynn.Has((int)Ailment.Poison) && weak.Has((int)Ailment.Poison) && !gone.Has((int)Ailment.Poison));
        Assert.Contains(play.Deeds.Kept(), v => v == 3);
        Assert.True(play.Post(proof, 2)); // in place of the lost one
        play.Scald(5, 100, new GameRandom(1));
        Assert.Equal((72, 190, false), (flynn.Hp, proof.Hp, proof.Has((int)Ailment.Poison))); // it cancels the poison, not the burn
    }

    [Fact]
    public void PoisonHurtsWalkingButLeavesTheLastPoint()
    {
        var flynn = new Fighter { Name = "Flynn", Hero = true, Hp = 80, MaxHp = 100 };
        var sick = Demon("uno", 3, 40);
        var play = new Playthrough(() => 0, 1) { Squad = new[] { flynn, sick } };
        Assert.False(play.Ache(5000, false)); // nobody is poisoned: the count does not move
        sick.Ailments = 1 << (int)Ailment.Poison;
        Assert.DoesNotContain(true, Enumerable.Range(0, 50).Select(_ => play.Ache(20, false))); // the original: the first pain after 1000
        Assert.True(play.Ache(20, false));
        Assert.Equal((80, 1), (flynn.Hp, sick.Hp));
        Assert.Equal(1, Enumerable.Range(0, 51).Count(_ => play.Ache(20, false)));
        Assert.Equal(1, Enumerable.Range(0, 51).Count(_ => play.Ache(20, true)));
        Assert.Equal(0, Enumerable.Range(0, 149).Count(_ => play.Ache(20, true)));
        Assert.Equal(1, sick.Hp);
    }

    [Fact]
    public void ASprungSnareStaysSprungUntilTheCrystalsGrowBack()
    {
        var memory = new HoardMemory();
        memory.Sprung.UnionWith(new[] { 4, 9 });
        memory.Clocks[1] = 5;
        var hoard = new Hoard(Array.Empty<Formats.Treasure>(), Array.Empty<Formats.TreasureLot>(), _ => 0, memory: memory) { SnaresOf = m => m == 1 ? new[] { 4 } : new[] { 9 } };
        hoard.Enter(1);
        Assert.Equal(2, memory.Sprung.Count);
        memory.Pass(5);
        hoard.Enter(1);
        Assert.Equal(new[] { 9 }, memory.Sprung);
    }
}
