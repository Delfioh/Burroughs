using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class MindTests
{
    private static Skill Spell(int id, Reach reach) => new(id, $"s{id}", 5, 1, reach, 2, 80, 120, 0, 0);

    private static (Battlefield, Fighter) Field(params int[] party)
    {
        var field = new Battlefield(1);
        var self = new Fighter { Name = "io", Enemy = true, Demon = 249, Hp = 100, MaxHp = 100, Level = 2 };
        field.Fighters.Add(self);
        field.Fighters.AddRange(party.Select((hp, i) => new Fighter { Name = $"P{i}", Hero = i == 0, Hp = hp, MaxHp = 100, Level = 5 }));
        return (field, self);
    }

    [Fact]
    public void NumeriCasualiDelGioco()
    {
        // seed 1: the state becomes 0x41C67EA6, the high 16 bits are 16838
        Assert.Equal(25, new GameRandom(1).UpTo(99));
        Assert.Equal(38, new GameRandom(1).Between(0, 99));
        var r = new GameRandom(7);
        for (int i = 0; i < 1000; i++) { Assert.InRange(r.UpTo(3), 0, 3); Assert.InRange(r.Between(5, 2), 2, 5); }
    }

    [Fact]
    public void LoScriptSaltaEConfronta()
    {
        // if 40 > 30 say 1, otherwise 2: as in the game, the first value is the one on top
        var said = new List<int>();
        var commands = new Dictionary<int, NativeCommand> { [5] = new(1, a => { said.Add(a[0]); return a[0] * 10; }) };
        foreach (ushort dice in new ushort[] { 30, 50 })
            new ScriptRunner(Flw0File.Parse(Fake.Flw0("p", new[] { 8 }, (Op.Proc, 0, 0), (Op.PushIS, 40, 0), (Op.PushIS, dice, 0), (Op.Less, 0, 0), (Op.If, 0, 0),
                (Op.PushIS, 1, 0), (Op.Comm, 5, 0), (Op.End, 0, 0), (Op.PushIS, 2, 0), (Op.Comm, 5, 0), (Op.PushReg, 0, 0), (Op.Comm, 5, 0), (Op.End, 0, 0))), commands).Run();
        Assert.Equal(new[] { 1, 2, 20 }, said);
        Assert.Throws<NotSupportedException>(() => new ScriptRunner(Flw0File.Parse(Fake.Flw0("p", (Op.Comm, 6, 0))), commands).Run());
        Assert.Throws<InvalidDataException>(() => new ScriptRunner(Flw0File.Parse(Fake.Flw0("p", new[] { 0 }, (Op.Goto, 0, 0))), commands).Run());
    }

    /// <summary>Reinforcements: the script says who, then uses skill 141 (GAKI.bf, 0x002F0204).</summary>
    [Fact]
    public void ChiamaUnAltro()
    {
        var (field, self) = Field(80, 20, 50);
        Skill? Find(int id) => Spell(id, Reach.OneAlly);
        Decision Say(params (Op, ushort, uint)[] code) => new EnemyMind(field, self, Find).Decide(Flw0File.Parse(Fake.Flw0("p", code)));
        var called = Say((Op.PushIS, 549, 0), (Op.Comm, 0x14D, 0), (Op.PushIS, 141, 0), (Op.Comm, 0x14B, 0), (Op.End, 0, 0));
        Assert.Equal((ActionKind.Skill, 141, 549, self), (called.Kind, called.Value, called.Calls, called.Targets.Single()));
        Assert.Equal(0, Say((Op.PushIS, 81, 0), (Op.Comm, 0x14B, 0), (Op.Comm, 0x1D3, 0), (Op.End, 0, 0)).Calls);
    }

    [Fact]
    public void CuraChiStaPeggioEColpisceTutti()
    {
        var (field, self) = Field(80, 20, 50);
        var hurt = new Fighter { Name = "ferito", Enemy = true, Hp = 10, MaxHp = 100 };
        field.Fighters.Add(hurt);
        Skill? Find(int id) => id == 81 ? Spell(81, Reach.OneAlly) : id == 7 ? Spell(7, Reach.AllFoes) : null;
        var heal = new EnemyMind(field, self, Find).Decide(Flw0File.Parse(Fake.Flw0("p", (Op.PushIS, 81, 0), (Op.Comm, 0x14B, 0), (Op.Comm, 0x1D3, 0), (Op.End, 0, 0))));
        Assert.Equal((ActionKind.Skill, 81, hurt), (heal.Kind, heal.Value, heal.Targets.Single()));
        var all = new EnemyMind(field, self, Find).Decide(Flw0File.Parse(Fake.Flw0("p", (Op.PushIS, 7, 0), (Op.Comm, 0x14B, 0), (Op.Comm, 0x1D1, 0), (Op.End, 0, 0))));
        Assert.Equal(3, all.Targets.Count);
    }

    [Fact]
    public void LaMiraPreferisceChiStaMeglio()
    {
        var (field, self) = Field(80, 20, 50, 60);
        var attack = Flw0File.Parse(Fake.Flw0("p", (Op.Comm, 0x14A, 0), (Op.Comm, 0x1D1, 0), (Op.End, 0, 0)));
        var hits = Enumerable.Range(0, 20000).GroupBy(_ => new EnemyMind(field, self, _ => null).Decide(attack).Targets.Single().Hp).ToDictionary(g => g.Key, g => g.Count() / 200.0);
        Assert.InRange(hits[80], 33, 37);
        Assert.InRange(hits[60], 33, 37);
        Assert.InRange(hits[50], 28, 32);
        Assert.False(hits.ContainsKey(20));
    }

    [Fact]
    public void LeDomandeDegliScript()
    {
        var (field, self) = Field(80, 20);
        self.Hp = 40;
        self.Ailments = 1 << (int)Ailment.Poison;
        field.Fighters[1].Resistances = new[] { new Resistance(2, 125) }.Concat(Enumerable.Repeat(new Resistance(0, 100), 7)).ToArray();
        field.Turn = 3;
        var ask = new EnemyMind(field, self, _ => null).Commands;
        int Q(int id, params int[] a) => ask[id].Run(a);
        Assert.Equal((1, 0), (Q(0x152, 40), Q(0x152, 39)));       // I have at most 40% of HP
        Assert.Equal((1, 0, 1), (Q(0x194, 3), Q(0x194, 2), Q(0x195, 3)));
        Assert.Equal((1, 0), (Q(0x162, 5), Q(0x162, 6)));         // I am poisoned
        Assert.Equal((1, 1, 0), (Q(0x23D, 5, 0), Q(0x1B8, 249), Q(0x1B8, 248)));
        Assert.Equal((1, 0), (Q(0x189, 0, 0), Q(0x189, 0, -1)));  // the weak one is the protagonist, which −1 excludes
        Assert.Equal((1, 0), (Q(0x15B, 5, 0), Q(0x15B, 6, 0)));   // average level of the opponents
        Q(0x1F9, 3);
        field.Fighters[1].LastSkill = 4;
        var after = new EnemyMind(field, self, id => id == 4 ? Spell(4, Reach.OneFoe) : null).Commands; // fire, element 2
        Assert.Equal((1, 0), (after[0x18C].Run(new[] { 2, 0 }), after[0x18C].Run(new[] { 3, 0 })));
        Assert.Equal((1, 0), (Q(0x1F8, 3), Q(0x1F8, 4)));
    }
}
