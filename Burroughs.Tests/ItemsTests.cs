using System;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Items and equipment. Rows and pieces are made up; the rules are those measured in the game.</summary>
public class ItemsTests
{
    private static readonly Item Plain = new(1, "prova", 0, 0, 0, 0, 0, 0, false, true, false, 50, 100);
    private static readonly System.Collections.Generic.Dictionary<int, Passive> None = new();

    private static Fighter One(bool enemy = false) => new() { Enemy = enemy, Hp = 10, MaxHp = 200, Mp = 5, MaxMp = 99, Stats = new[] { 8, 8, 8, 8, 8 } };
    private static BattleRules Rules(uint seed = 1) => new(new GameRandom(seed), BattleNumbers.Guess);
    private static Passive Of(int element, int effect, int protects = 0) => new(1, element, effect, 0, protects, -1, 0, 0, 0);

    private static Gear Piece(GearKind kind, int hp = 0, int mp = 0, int skill = 0, params (int Slot, int Kind, int Percent)[] resist)
    {
        var all = new Resistance[Resistance.Count];
        foreach (var (slot, k, percent) in resist) all[slot] = new Resistance(k, percent);
        return new Gear(100 + (int)kind, "pezzo", kind, new int[5], hp, mp, skill, Strike.Plain, all, 0);
    }

    [Theory]
    [InlineData(50, 0, 50, 0)]
    [InlineData(500, 0, 500, 0)] // never beyond the maximum, but the number states it whole (measured in the original)
    [InlineData(50, 25, 50, 0)] // with the percentage the fixed amount does not count
    [InlineData(0, 100, 200, 0)]
    [InlineData(50, 0, 1, 1 << 3)] // with ailment 3 a single point
    public void QuantoCura(int hp, int percent, int told, int ailments)
    {
        var f = One();
        f.Ailments = ailments;
        var hit = Rules().Use(f, Plain with { Hp = hp, HpPercent = percent }, null, new[] { f }).Hits.Single();
        Assert.Equal((told, Math.Min(200, 10 + told)), (hit.Hp, f.Hp));
    }

    [Fact]
    public void ITuoiPmTornano()
    {
        var f = One();
        Assert.Equal(24, Rules().Use(f, Plain with { MpPercent = 25 }, null, new[] { f }).Hits[0].Mp); // 24.75
        Assert.Equal(29, f.Mp);
    }

    [Theory]
    [InlineData(12, 0x3E0)]
    [InlineData(17, 0x3E2)]
    [InlineData(18, 0x1C0)]
    [InlineData(21, 0x220)]
    [InlineData(9, 0x200)]
    [InlineData(1, 2)]
    [InlineData(0, 0)]
    public void StatiCurati(int code, int mask) => Assert.Equal(mask, Cure.Mask(code));

    [Fact]
    public void ServeSoloSeMancaQualcosa()
    {
        var f = One();
        f.Ailments = 0x260;
        var antidote = Plain with { Cures = Cure.Mask(21) };
        Assert.True(BattleRules.Helps(antidote, f));
        Rules().Use(f, antidote, null, new[] { f });
        Assert.Equal(0x40, f.Ailments);
        Assert.False(BattleRules.Helps(antidote, f));
        Assert.True(BattleRules.Helps(Plain with { Hp = 5 }, f));
        f.Hp = f.MaxHp;
        Assert.False(BattleRules.Helps(Plain with { Hp = 5 }, f));
        var bead = Plain with { HpPercent = 50, Cures = Cure.Death };
        Assert.False(BattleRules.Helps(bead, f));
        f.Hp = 0;
        Assert.True(BattleRules.Helps(bead, f));
        Assert.False(BattleRules.Helps(Plain with { Hp = 5 }, f));
        Rules().Use(f, bead, null, new[] { f });
        Assert.Equal(100, f.Hp);
    }

    [Fact]
    public void LaPietraLanciaSenzaPm()
    {
        var who = One();
        var fire = new Skill(1, "fuoco", 40, 1, Reach.OneFoe, 2, 80, 200, 0, 0);
        var target = One(true);
        target.Hp = target.MaxHp;
        var hit = Rules().Use(who, Plain with { Skill = 1 }, fire, new[] { target }).Hits.Single();
        Assert.True(hit.Hp < 0);
        Assert.Equal(5, who.Mp);
    }

    /// <summary>51 + 31 = 82, plus 10% = 90.2. An increase is never completely lost.</summary>
    [Theory]
    [InlineData(51, 31, 10, 90)]
    [InlineData(5, 0, 10, 6)]
    [InlineData(5, 0, 0, 5)]
    public void PvConIPezzi(int naked, int gear, int percent, int total)
    {
        var grows = Of(0, 0) with { HpPercent = percent };
        var f = new Fighter { MaxHp = naked, MaxMp = 10, Skills = Array.Empty<int>() }
            .Dress(new[] { Piece(GearKind.Accessory, gear, 0, 7) }, new System.Collections.Generic.Dictionary<int, Passive> { [7] = grows });
        Assert.Equal((total, total), (f.Hp, f.MaxHp));
    }

    [Fact]
    public void ResistenzeDeiPezzi()
    {
        Resistance[] Worn(params Gear[] gear) => new Fighter { MaxHp = 1, MaxMp = 1 }.Dress(gear, None).Resistances;
        var body = Piece(GearKind.Body, 0, 0, 0, (2, 2, 50), (3, 2, 25), (4, 5, 0), (5, 1, 0));
        var ring = Piece(GearKind.Accessory, 0, 0, 0, (2, 5, -50), (4, 2, 50), (5, 5, 0));
        var both = Worn(body, ring);
        Assert.Equal(new Resistance(5, 50), both[2]);  // the weakness gives way
        Assert.Equal(new Resistance(2, 125), both[3]); // but not to one that says nothing
        Assert.Equal(new Resistance(5, 100), both[4]); // and it does not drive out a resistance
        Assert.Equal(new Resistance(1, 100), both[5]);
        Assert.Equal(new Resistance(1, 100), both[6]); // Light does nothing to the protagonist
        Assert.Equal(2, Worn(Piece(GearKind.Body, 0, 0, 0, (6, 2, 0)))[6].Kind);
    }

    [Fact]
    public void LePassiveDeiNostriToglionoLaDebolezza()
    {
        var table = Enumerable.Repeat(new Resistance(2, 150), Resistance.Count).ToArray();
        var known = new System.Collections.Generic.Dictionary<int, Passive> { [5] = Of(3, 1, 1 << 12 | 1 << 9) };
        Fighter Learn(bool enemy) => new Fighter { Enemy = enemy, Skills = new[] { 5 }, Resistances = table }.Knowing(known);
        Assert.Equal(new Resistance(5, 150), Learn(false).Resistances[3]);
        Assert.Equal(new Resistance(1, 150), Learn(false).Resistances[12]);
        Assert.Equal(new Resistance(2, 150), Learn(false).Resistances[9]); // the game does not write this protection
        Assert.Equal(new Resistance(2, 150), Learn(true).Resistances[3]);
        Assert.Equal(new Resistance(2, 150), table[3]);
    }

    [Fact]
    public void PistolaEProiettili()
    {
        var gun = Piece(GearKind.Gun) with { Strike = new Strike(1, 2, 3, 120, 100, 30) { Gun = true } };
        var bullets = Piece(GearKind.Bullets) with { Strike = new Strike(2, 1, 1, 90, 100, 12) { Ailment = 7, AilmentChance = 20, Critical = 4 } };
        Assert.Equal(new Strike(2, 2, 3, 90, 100, 42) { Ailment = 7, AilmentChance = 20, Critical = 4, Gun = true }, gun.With(bullets));
        Assert.Equal(gun.Strike, gun.With(null));
        // Dexterity counts even if the hit is fire: (30 + 60) / 3 = 30
        var who = new Fighter { Hp = 1, MaxHp = 1, Stats = new[] { 1, 60, 1, 99, 1 }, Strike = new Strike(0, 1, 1, 200, 100, 0), Gun = new Strike(2, 1, 1, 200, 100, 30) { Gun = true } };
        var target = One(true);
        target.Hp = target.MaxHp;
        BattleRules rules = Rules();
        Assert.InRange(-rules.Perform(who, null, new[] { target }, gun: true).Hits[0].Hp, 30, 45);
        Assert.Equal(0, who.Strike.Element);
    }

    [Theory]
    [InlineData(255, 0x20)]
    [InlineData(0, 0)]
    public void LoStatoDellArma(int chance, int ailments)
    {
        var who = One();
        who.Strike = new Strike(0, 1, 1, 200, 100, 1) { Ailment = 5, AilmentChance = chance };
        var target = One(true);
        (target.Hp, target.MaxHp) = (900, 900);
        for (uint seed = 1; target.Hp == 900; seed++) Rules(seed).Perform(who, null, new[] { target });
        Assert.Equal(ailments, target.Ailments);
    }

    [Fact]
    public void RigheDellaTabella()
    {
        var row = new byte[168];
        void Put(byte[] to, int at, int value) => BitConverter.TryWriteBytes(to.AsSpan(at), (ushort)value);
        row[0] = (byte)'x'; row[0x52] = 7; row[0x58] = 0x31; row[0x61] = 0xFD; row[0x62] = 4; Put(row, 0x66, -3); Put(row, 0x68, 28); Put(row, 0x6A, 461);
        Put(row, 0x54, 90); Put(row, 0x56, 2 << 4); Put(row, 0x74, 2 << 10 | 50); Put(row, 0x76, 5 << 10 | 0x3CE);
        var g = Gear.Read(61, row);
        Assert.Equal((GearKind.Accessory, -3, 28, 461, 90, 2, 1, 3), (g.Kind, g.Hp, g.Mp, g.Skill, g.Strike.Power, g.Strike.Element, g.Strike.MinHits, g.Strike.MaxHits));
        Assert.Equal(new[] { -3, 4, 0, 0, 0 }, g.Stats);
        Assert.Equal((new Resistance(2, 50), new Resistance(5, -50)), (g.Resistances[0], g.Resistances[1]));
        var item = new byte[128];
        Put(item, 0x64, 50); item[0x6A] = 0x80 | 12; item[0x6D] = 2; item[0x6E] = 1; item[0x71] = 50;
        var i = Item.Read(3, item);
        Assert.Equal((3, 50, 0x3E0, true, true, true, 50), (i.Id, i.Hp, i.Cures, i.Everyone, i.InBattle, i.Lasting, i.Most));
    }

    private static Skill Gives(Ward what) => new(1, "prova", 0, 4, Reach.OneAlly, 17, 0, 100, 0, 0) { Grants = what };

    [Theory]
    [InlineData(Ward.Tetrakarn, 0, 0, Outcome.Reflected)]
    [InlineData(Ward.Tetrakarn, 1, 2, Outcome.Normal)]
    [InlineData(Ward.Makarakarn, 1, 2, Outcome.Reflected)]
    [InlineData(Ward.Makarakarn, 1, 17, Outcome.Normal)]
    [InlineData(Ward.Tetraja, 1, 6, Outcome.Blocked)]
    [InlineData(Ward.Tetraja, 1, 2, Outcome.Normal)]
    public void Scudi(Ward ward, int kind, int element, Outcome outcome)
    {
        var target = One(true);
        target.Hp = target.MaxHp = 900;
        Rules().Perform(target, Gives(ward), new[] { target });
        var hit = new Skill(2, "colpo", 0, kind, Reach.OneFoe, element, 10, 200, 0, 0);
        var got = Rules(5).Perform(One(), hit, new[] { target }).Hits[0].Outcome;
        Assert.True(got == outcome || outcome == Outcome.Normal && got is Outcome.Critical, got.ToString());
        Assert.Equal(ward == Ward.Tetraja && element == 2, target.Tetraja); // it is used up when needed
    }

    [Fact]
    public void QuantoDuraUnoScudo()
    {
        var f = One(true);
        f.Tetrakarn = f.Makarakarn = f.Tetraja = f.Charged = true;
        var rounds = new Rounds(new GameRandom(1));
        rounds.Begin(new[] { One() });
        Assert.True(f.Tetrakarn);
        rounds.Begin(new[] { f });
        Assert.Equal((false, false, true, true), (f.Tetrakarn, f.Makarakarn, f.Tetraja, f.Charged));
    }

    [Fact]
    public void LaCaricaValePerUnColpo()
    {
        var who = One();
        Assert.Equal(Outcome.Normal, Rules().Perform(who, Gives(Ward.Charge | Ward.Concentrate), new[] { who }).Outcome);
        Assert.Equal(Outcome.Nothing, Rules().Perform(who, Gives(Ward.Charge), new[] { who }).Outcome);
        Rules().Perform(who, null, new[] { One(true) });
        Assert.Equal((false, true), (who.Charged, who.Concentrated));
    }

    [Fact]
    public void SparareACaso()
    {
        var who = One();
        who.Gun = new Strike(1, 3, 3, 200, 100, 10) { Reach = Reach.RandomFoes };
        var foes = new[] { One(true), One(true) };
        foreach (var f in foes) f.Hp = f.MaxHp = 900;
        var random = new GameRandom(3);
        var hits = new BattleRules(random, BattleNumbers.Guess).Perform(who, null, foes, gun: true).Hits;
        Assert.Equal(3, hits.Count);
    }
}
