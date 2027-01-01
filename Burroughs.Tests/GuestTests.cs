using System;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>L'ospite: chi può colpirlo, quando agisce, che cosa succede se cade.</summary>
public class GuestTests
{
    private static Fighter One(bool enemy = false, bool guest = false) => new() { Enemy = enemy, Guest = guest, Icons = guest ? 0 : 1, Hp = 500, MaxHp = 500, Stats = new[] { 8, 8, 8, 8, 0 } };
    private static Skill Blow(Reach reach) => new(1, "colpo", 0, 0, reach, 0, 10, 100, 0, 0);

    private static (Battlefield Field, Fighter Hero, Fighter Guest, Fighter Foe) Four()
    {
        var field = new Battlefield(9);
        Fighter hero = One(), guest = One(guest: true), foe = One(true);
        hero.Hero = true;
        field.Join(new[] { hero, foe, guest });
        return (field, hero, guest, foe);
    }

    [Fact]
    public void Scheda()
    {
        var row = new byte[0x5C];
        BitConverter.GetBytes(7u | 1u << 11 | 2u << 14 | 5u << 17).CopyTo(row, 8);
        (row[0x0C], row[0x10], row[0x12], row[0x14], row[0x16], row[0x18], row[0x20]) = (90, 100, 12, 124, 88, 11, 15);
        "guestPROVA"u8.CopyTo(row.AsSpan(0x48));
        var empty = new byte[0x5C];
        var file = TbcrFile.Parse(Fake.Tbcr((0x54, empty), (0x54, empty.Concat(row).ToArray())));
        var g = GuestSheet.Find(file, 4, 7)!;
        Assert.Equal((124, 88, 11, 15, "guestPROVA"), (g.Hp, g.Mp, g.Stats[0], g.Stats[4], g.Script));
        Assert.Equal((5, 1, 2, 90, 100, 12), (g.Strike.Element, g.Strike.MinHits, g.Strike.MaxHits, g.Strike.Accuracy, g.Strike.Percent, g.Strike.Power));
        Assert.Null(GuestSheet.Find(file, 4, 8));
        var last = TbcrFile.Parse(Fake.Tbcr((0x54, empty), (0x54, empty), (0x54, empty), (0x54, row), (0x54, row)));
        Assert.Equal((124, 124), (GuestSheet.Find(last, GuestSheet.Lucifer, 80)!.Hp, GuestSheet.Find(last, GuestSheet.Merkabah, 12)!.Hp)); // una riga sola, a ogni livello
        Assert.True(Fighter.From(g, "Prova") is { Guest: true, Icons: 0, Enemy: false });
    }

    [Theory]
    [InlineData(Reach.OneFoe, true)]
    [InlineData(Reach.AllFoes, false)]
    [InlineData(Reach.RandomFoes, false)]
    [InlineData(Reach.Everyone, true)]
    public void ChiLoColpisce(Reach reach, bool can)
    {
        var (field, _, guest, foe) = Four();
        var script = Flw0File.Parse(Fake.Flw0("p", (Op.PushIS, 1, 0), (Op.Comm, 0x14B, 0), (Op.Comm, 0x1D2, 0), (Op.End, 0, 0)));
        Assert.Equal(can, Enumerable.Range(0, 60).Any(_ => new EnemyMind(field, foe, _ => Blow(reach)).Decide(script).Targets.Contains(guest)));
    }

    [Fact]
    public void AgisceDopoLaSquadra()
    {
        var (field, hero, guest, foe) = Four();
        guest.Tetrakarn = true;
        var rounds = new Rounds(field.Random);
        rounds.Begin(field.Side(false));
        Assert.True(guest.Tetrakarn);
        for (int i = 0; i < 3; i++) { Assert.Same(hero, rounds.Current(field.Side(false))); rounds.Done(hero, field); }
        Assert.Same(guest, rounds.Guest(field));
        guest.Ailments = 1 << (int)Ailment.Poison;
        Assert.InRange(rounds.Done(guest, field), 62, 62);
        foe.Hp = 0;
        Assert.Null(rounds.Guest(field));
    }

    [Fact]
    public void DaSoloNonBasta()
    {
        var (field, hero, guest, _) = Four();
        hero.Hp = 0;
        Assert.Contains(guest, field.Side(false));
        Assert.Empty(field.Team(false));
        Assert.Null(new Rounds(field.Random).Guest(field));
    }
}
