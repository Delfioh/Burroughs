using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Healing from the menu.</summary>
public class CampTests
{
    private static Skill Cures(int heal, int cures = 0, int cost = 5) => new(1, "", cost, 3, Reach.OneAlly, 0, 0, 200, 0, 0) { Heal = heal, Cures = cures, Afield = true };
    private static Fighter One(int hp, int ailments = 0) => new() { Hp = hp, MaxHp = 100, Mp = 20, MaxMp = 20, Ailments = ailments };

    [Fact]
    public void A_cure_pays_only_when_it_helps_someone()
    {
        var (who, whole, hurt) = (One(100), One(100), One(40));
        Assert.False(Camp.Cast(who, Cures(30), new[] { whole }));
        Assert.Equal(20, who.Mp);
        Assert.True(Camp.Cast(who, Cures(30), new[] { whole, hurt })); // for everybody: it is paid only once
        Assert.Equal((15, 70, 100), (who.Mp, hurt.Hp, whole.Hp));
        who.Mp = 4;
        Assert.False(Camp.Cast(who, Cures(30), new[] { hurt }));
        Assert.False(Camp.Cast(One(100), Cures(30) with { Afield = false }, new[] { hurt }));
    }

    private static Item Thing(int id, int where, int mark = 0, int study = 0, int points = 0)
    {
        var row = new byte[128];
        (row[0x60], row[0x6D], row[0x6E], row[0x74], row[0x76]) = ((byte)id, (byte)where, (byte)mark, (byte)study, (byte)points);
        return Item.Read(id, row);
    }

    /// <summary>In battle the list is ordered by +0x6F (0x00219510), not by number: the healing water, which is 20, is above the medicine, which is 1.</summary>
    [Fact]
    public void The_place_on_the_shelf_is_its_own_byte()
    {
        var row = new byte[128];
        (row[0x6E], row[0x6F]) = (0x31, 7);
        var thing = Item.Read(20, row);
        Assert.Equal((7, 3), (thing.Shelf, thing.Trade));
    }

    /// <summary>The green part of the bars while choosing (0x00259018, 0x00232CFC): never more than is missing, one point with ailment 3, on a fallen one only from what revives.</summary>
    [Fact]
    public void The_bars_foretell_what_would_come_back()
    {
        (int, int) Of(Skill s, Fighter f) => BattleRules.Gain(One(100), s, null, f);
        Assert.Equal((30, 0), Of(Cures(30), One(40)));
        Assert.Equal((10, 0), Of(Cures(30), One(90)));
        Assert.Equal((0, 0), Of(Cures(30), One(100)));
        Assert.Equal((1, 0), Of(Cures(30), One(40, 1 << (int)Ailment.Third)));
        var down = One(0, Cure.Death);
        Assert.Equal((0, 0), Of(Cures(30), down));
        Assert.Equal((50, 0), Of(Cures(50, Cure.Death), down));
        Assert.Equal((0, 0), Of(Cures(50, Cure.Death), One(40)));
        var row = new byte[128];
        (row[0x64], row[0x66], row[0x6D]) = (50, 5, 3);
        var drink = Item.Read(1, row);
        var tired = One(80); tired.Mp = 10;
        Assert.Equal((20, 5), BattleRules.Gain(One(100), null, drink, tired));
        Assert.Equal((0, 0), BattleRules.Gain(One(100), null, drink with { Skill = 9 }, tired));
    }

    /// <summary>+0x6D says where (0x0028FF04), 0x0031C494 the incenses, 0x002E3380 grimoires and cards.</summary>
    [Fact]
    public void Incenses_books_and_cards_work_from_the_menu_only()
    {
        var growth = new Growth(Enumerable.Range(1, Growth.Top).Select(i => 100u * (uint)i).ToArray(), new ushort[10], new ushort[10]);
        Fighter Hero() { var f = One(100); (f.Hero, f.Level, f.Stats) = (true, 2, new[] { 5, 5, 997, 999, 5 }); return f; }
        bool Helps(Item i, Fighter f, int points = 0) => Camp.Helps(i, f, growth, points);
        var (ma, ag, small, big, card) = (Thing(32, 1, 2), Thing(34, 1, 2), Thing(11, 1, 2, 17), Thing(12, 1, 2, 100), Thing(19, 1, 2, points: 10));
        Assert.False(ma.InBattle);
        Assert.False(Helps(Thing(32, 2, 2), Hero())); // only in battle
        var who = Hero();
        Assert.True(Camp.Use(ma, new[] { who }, growth));
        Assert.Equal((999, false), (who.Stats[2], Helps(ma, who)));
        Assert.False(Helps(ag, who));
        Assert.False(Helps(ma, new Fighter { Hero = true, Hp = 0, MaxHp = 9, Ailments = Cure.Death, Stats = new[] { 5, 5, 5, 5, 5 } }));
        Assert.True(Camp.Use(small, new[] { who }, growth));
        Assert.Equal(34, who.Experience); // 17% of 200
        Assert.True(Camp.Use(big, new[] { who }, growth));
        Assert.Equal((200, 2, false), (who.Experience, who.Level, Helps(big, who))); // full, but the level stays
        Assert.True(Helps(card, who, 9998));
        Assert.False(Helps(card, who, 9999));
        Assert.False(Helps(card, new Fighter { Hp = 5, MaxHp = 9, Stats = new[] { 5, 5, 5, 5, 5 } }));
    }

    [Fact]
    public void Only_what_lifts_death_reaches_the_fallen()
    {
        var fallen = One(0, Cure.Death);
        Assert.False(Camp.Helps(Cures(30), fallen));
        Assert.False(Camp.Helps(Cures(30, Cure.Death), One(40)));
        Assert.True(Camp.Cast(One(100), Cures(30, Cure.Death), new[] { fallen }));
        Assert.Equal((30, true), (fallen.Hp, fallen.Standing));
    }

    [Theory]
    [InlineData(1, 50, 0)] // Life Aid
    [InlineData(2, 40, 1)] // Mana Aid: 7% of 20, truncated
    [InlineData(3, 100, 20)] // Victory Cry
    [InlineData(4, 45, 0)]
    [InlineData(5, 40, 0)] // Light Mana Aid: 0.7 is not enough for a point
    public void Some_passives_give_back_after_a_victory(int respite, int hp, int mp)
    {
        Fighter Tired(int now) => new() { Hp = now, MaxHp = 100, Mp = 0, MaxMp = 20, Passives = new[] { new Passive(1, 0, 0, 0, 0, 0, 0, 0, 0) { Respite = respite } } };
        var (up, down) = (Tired(40), Tired(0));
        Camp.Respite(new[] { up, down });
        Assert.Equal((hp, mp, 0, 0), (up.Hp, up.Mp, down.Hp, down.Mp));
    }

    [Fact]
    public void The_third_state_gives_back_one_point_at_a_time()
    {
        var bound = One(40, 1 << 3);
        Assert.True(Camp.Cast(One(100), Cures(30), new[] { bound }));
        Assert.Equal(41, bound.Hp);
    }
}
