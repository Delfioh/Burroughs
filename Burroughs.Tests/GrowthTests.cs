using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Made-up numbers: the real ones are in the player's own dump.</summary>
public class GrowthTests
{
    internal static readonly Growth Rules = Make();

    private static Growth Make()
    {
        var steps = new uint[98];
        for (int i = 0; i < steps.Length; i++) steps[i] = (uint)(10 * (i + 1));
        var raised = new ushort[10];
        for (int i = 0; i < 10; i++) raised[i] = (ushort)(100 + 10 * i);
        var gaps = new ushort[21];
        for (int i = 0; i < 21; i++) gaps[i] = (ushort)(200 - 10 * i);
        return new Growth(steps, raised, gaps);
    }

    private static Demon Pupil(params (int, int)[] lessons) => new(7, 1, 2, 40, 20, 5, 10, new[] { 5, 5, 5, 5, 5 }, new int[8], new Resistance[Resistance.Count]) { Lessons = lessons };

    [Fact]
    public void ImparaSoloFraIlLivelloVecchioEIlNuovo()
    {
        var one = Pupil((3, 28), (5, 413));
        Assert.Equal(new[] { 28 }, one.Learned(2, 4, new[] { 81 }));
        Assert.Equal(new[] { 28, 413 }, one.Learned(2, 6, new[] { 81 }));
        Assert.Empty(one.Learned(3, 4, new[] { 81, 28 }));
    }

    [Fact]
    public void UnaGiaSaputaFaArrivarePrimaLaSuccessiva()
    {
        Assert.Equal(new[] { 413 }, Pupil((3, 28), (5, 413)).Learned(2, 3, new[] { 81, 28 }));
        Assert.Empty(Pupil((3, 28), (5, 413)).Learned(3, 4, new[] { 81, 28 })); // level 3 is past: nothing to inherit
    }

    [Fact]
    public void ConLeCasellePieneDecideChiGioca()
    {
        var f = Fighter.From(Pupil((3, 28), (4, 29), (5, 30)), "Imp");
        f.Skills = new[] { 1, 2, 3 };
        f.Rise(5, Rules, new GameRandom(1));
        Assert.Equal(new[] { 1, 2, 3, 28 }, f.Skills);
        Assert.Equal(new[] { 29, 30 }, f.Waiting);
        f.Learn(29, 0);
        f.Learn(30); // declines
        Assert.Equal(new[] { 29, 2, 3, 28 }, f.Skills);
        Assert.Empty(f.Waiting);
    }

    [Fact]
    public void ScartataUnaPassivaTornaLaDebolezza()
    {
        var passives = new Dictionary<int, Passive> { [50] = new Passive(50, 2, 1, 0, 0, 0, 0, 0, 0) };
        var born = Enumerable.Repeat(new Resistance(0, 100), Resistance.Count).ToArray();
        born[2] = new Resistance(2, 125);
        var f = Fighter.From(Pupil((3, 28)) with { Resistances = born, Skills = new[] { 50, 1, 2, 3 } }, "Imp").Knowing(passives);
        Assert.NotEqual(2, f.Resistances[2].Kind);
        f.Rise(3, Rules, new GameRandom(1));
        f.Learn(28, 0);
        Assert.Equal(2, f.Resistances[2].Kind);
    }

    [Fact]
    public void IPuntiDelProtagonistaVannoDoveVuole()
    {
        var hero = new Fighter { Hero = true, Level = 1, Hp = 10, MaxHp = 10, Stats = new[] { 5, 5, 5, 5, 5 } };
        Assert.False(hero.Spend(0));
        hero.Rise(3, Rules, new GameRandom(1));
        for (int i = 0; i < 9; i++) Assert.True(hero.Spend(0));
        Assert.True(hero.Spend(4));
        Assert.False(hero.Spend(4));
        Assert.Equal(new[] { 14, 5, 5, 5, 6 }, hero.Stats);
    }

    [Fact]
    public void AllaPariSiPrendeUnQuarto() => Assert.Equal(25, Rules.Share(100, 5, 5));

    [Fact]
    public void UnNemicoPiuForteRendeDiPiuFinoAUnLimite()
    {
        Assert.Equal(50, Rules.Share(100, 15, 5));
        Assert.Equal(50, Rules.Share(100, 90, 5));
        Assert.Equal(1, Rules.Share(100, 1, 90)); // the correction reaches zero, the gain does not
    }

    [Fact]
    public void ChiNonValeNienteNonDaNiente() => Assert.Equal(0, Rules.Share(0, 5, 5));

    [Fact]
    public void InPanchinaSiPrendeMeno()
    {
        Assert.Equal(30, Rules.Share(400, 5, 5, bench: true));
        Assert.Equal(1, Rules.Share(4, 5, 5, bench: true));
    }

    [Fact]
    public void LePassiveSiMoltiplicano() => Assert.Equal(225, Rules.Share(400, 5, 5, new[] { 150, 0, 150 }));

    [Fact]
    public void SiSaleDiPiuLivelliEIlRestoRimane()
    {
        Assert.Equal((4, 1L), Rules.Rise(1, 0, 10 + 20 + 30 + 1));
        Assert.Equal((2, 0L), Rules.Rise(1, 3, 7)); // it is enough to arrive exactly
        Assert.Equal((1, 9L), Rules.Rise(1, 0, 9));
    }

    [Fact]
    public void InCimaCiSiFerma()
    {
        Assert.Equal((99, 5000L), Rules.Rise(99, 0, 5000));
        Assert.Equal(0, Rules.Next(99));
    }

    [Fact]
    public void UnDemoneCresciutoCostaDiPiu()
    {
        Assert.Equal(50, Rules.Next(5, 5));
        Assert.Equal(60 * 110 / 100, Rules.Next(6, 5));
        Assert.Equal(300 * 190 / 100, Rules.Next(30, 5)); // from the tenth on it does not grow any more
    }

    [Fact]
    public void LaSchedaDelNemicoDiceQuantoVale()
    {
        var row = new byte[0xA8];
        row[2] = 5; row[0x6C] = 0x39; row[0x6D] = 0x30;
        Assert.Equal(12345, EnemySheet.Read(1, row).Experience);
    }

    [Fact]
    public void IlRincaroDiUnDemoneEQuelloDaCuiParte()
    {
        // from 1 to 4 with the surcharge of the first level (100%), not that of each one
        Assert.Equal((4, 0L), Rules.Rise(1, 0, 10 + 20 + 30, born: 1));
        Assert.Equal((3, 32L), Rules.Rise(2, 0, 54, born: 1)); // 110% of 20 = 22
    }

    private static Fighter Imp(int level = 2, params int[] skills) =>
        Fighter.From(new Demon(7, 1, level, 40, 20, 5, 10, new[] { 5, 5, 5, 5, 5 }, skills, new Resistance[Resistance.Count]) { Leanings = new[] { 0, 3, 0, 1, 0 } }, "Imp");

    private static Fighter Hero() => new() { Name = "Eroe", Hero = true, Level = 5, Hp = 50, MaxHp = 50, Mp = 20, MaxMp = 20 };

    [Fact]
    public void UnDemoneCheSaleGuarisceECresce()
    {
        var imp = Imp();
        (imp.Hp, imp.Mp, imp.Ailments) = (3, 0, 1 << (int)Ailment.Poison);
        imp.Rise(4, Rules, new GameRandom(1));
        Assert.Equal((4, 60, 60, 27, 27, 0), (imp.Level, imp.Hp, imp.MaxHp, imp.Mp, imp.MaxMp, imp.Ailments));
        Assert.Equal(25 + 2 * Growth.PointsPerLevel, imp.Stats.Sum());
        Assert.Equal((5, 5, 5), (imp.Stats[0], imp.Stats[2], imp.Stats[4])); // without an inclination, no points
    }

    [Fact]
    public void LePassiveDiCrescitaValgonoAncheDopo()
    {
        var more = new Passive(9, 0, 0, 0, 0, -1, 0, 0, 0) { HpPercent = 10, Stats = new[] { 2, 0, 0, 0, 0 } };
        var imp = Imp(2, 9).Knowing(new Dictionary<int, Passive> { [9] = more });
        Assert.Equal((55, 55, 7), (imp.Hp, imp.MaxHp, imp.Stats[0]));
        imp.Rise(4, Rules, new GameRandom(1));
        Assert.Equal((66, 7), (imp.MaxHp, imp.Stats[0])); // only once, not twice
    }

    [Fact]
    public void AlProtagonistaIPuntiRestanoDaDare()
    {
        var hero = Hero();
        hero.Rise(7, Rules with { Own = (30, 10, 4, 20) }, new GameRandom(1));
        Assert.Equal((58, 58, 67, 10), (hero.Hp, hero.MaxHp, hero.MaxMp, hero.Points));
    }

    [Theory]
    [InlineData(Ailment.Poison, true)]
    [InlineData(Ailment.Sick, true)]
    [InlineData(Ailment.Sleep, false)]
    [InlineData(Ailment.Panic, false)]
    [InlineData(Ailment.Bind, false)]
    [InlineData(Ailment.Smirk, false)]
    public void UscendoRestanoSoloVelenoEMalattia(Ailment which, bool stays)
    {
        var hero = Hero();
        (hero.Hp, hero.Ailments, hero.Charged) = (12, 1 << (int)which, true);
        hero.Boosts[0] = 2;
        hero.Leave();
        Assert.Equal((12, stays, false, 0), (hero.Hp, hero.Has((int)which), hero.Charged, hero.Boosts[0]));
    }

    [Fact]
    public void IlProtagonistaCadutoTornaConUnPuntoEUnDemoneNo()
    {
        Fighter hero = Hero(), down = Imp(), up = Imp(), away = Imp();
        hero.Hp = down.Hp = 0;
        var gains = Rules.Reward(new Spoils(40, 0, 2, new Dictionary<int, int>()), new[] { hero, down, up }, new[] { away }, new GameRandom(1));
        Assert.Equal((1, 0L, 5), (hero.Hp, hero.Experience, hero.Level));
        Assert.Equal((0, 0L), (down.Hp, down.Experience));
        Assert.Equal(new[] { (up, 10), (away, 3) }, gains.Select(g => (g.Who, g.Experience)));
    }

    /// <summary>0x002CDE7C: in full to whoever is on the field, 30% to whoever is off it, nothing to the fallen; passives count only for demons.</summary>
    [Fact]
    public void UnIncaricoPagaTuttiUgualeEMenoChiERimastoFuori()
    {
        Fighter hero = Hero(), up = Imp(), down = Imp(), away = Imp(), keen = Imp();
        down.Hp = 0;
        keen.Passives = new[] { new Passive(1, 0, 0, 0, 0, 0, 0, 0, 0) { Learning = 150 } };
        var gains = Rules.Study(31, new[] { hero, up, down, keen }, new[] { away }, new GameRandom(1));
        Assert.Equal(new[] { (hero, 31), (up, 31), (keen, 46), (away, 9) }, gains.Select(g => (g.Who, g.Experience)));
        Assert.Equal(1, Rules.Study(2, Array.Empty<Fighter>(), new[] { away }, new GameRandom(1))[0].Experience);
        Assert.Empty(Rules.Study(0, new[] { hero }, Array.Empty<Fighter>(), new GameRandom(1)));
    }

    [Fact]
    public void UnOspiteNonPrendeNiente()
    {
        var guest = new Fighter { Guest = true, Hp = 10, MaxHp = 10, Level = 1 };
        Assert.Empty(Rules.Reward(new Spoils(40, 0, 2, new Dictionary<int, int>()), new[] { guest }, Array.Empty<Fighter>(), new GameRandom(1)));
    }

    [Fact]
    public void PiuNemiciSiSommanoEContaIlPiuForte()
    {
        EnemySheet One(int level, int worth, params (int, int)[] drops) =>
            new(1, level, 10, 0, new int[5], Strike.Plain, 1, new Resistance[Resistance.Count]) { Experience = worth, Macca = 5, Drops = drops };
        var all = Spoils.Of(new[] { One(9, 30, (4, 100), (6, 0)), One(3, 31, (4, 100)) }, new GameRandom(1));
        Assert.Equal((61, 10, 9), (all.Experience, all.Macca, all.Level));
        Assert.Equal(new Dictionary<int, int> { [4] = 2 }, all.Items);
    }

    /// <summary>Measured in the original: with 1000 in the negotiation tally Flynn gets 1000, not a quarter (0x00223268). And the level is that of whoever spoke, not of the fallen.</summary>
    [Fact]
    public void ParlandoSiPrendeTutto()
    {
        var imp = Imp();
        int level = imp.Level;
        Assert.Equal((1000, 250), (Rules.Share(1000, 10, 10, whole: true), Rules.Share(1000, 10, 10)));
        Assert.Equal(Rules.Share(40, 3, level) + Rules.Share(9, 12, level, whole: true),
            Rules.Reward(new Spoils(40, 0, 3, new Dictionary<int, int>()) { Talk = 9, TalkLevel = 12 }, new[] { imp }, Array.Empty<Fighter>(), new GameRandom(1)).Single().Experience);
    }

    /// <summary>0x002CE234: in full to everybody, stock included, corrected for the difference from the newborn's level; nothing to whoever is down.</summary>
    [Fact]
    public void UnaFusionePagaTuttaLaSquadra()
    {
        Fighter hero = Hero(), imp = Imp(), away = Imp(), down = Imp();
        down.Hp = 0;
        int For(Fighter who) => Rules.Share(100, 3, who.Level, whole: true);
        var gains = Rules.Bestow(100, 3, new[] { hero, imp, away, down }, new GameRandom(1));
        Assert.Equal(new[] { hero, imp, away }, gains.Select(g => g.Who));
        Assert.Equal(gains[1].Experience, gains[2].Experience); // off the field it is not worth less
        Assert.True(gains[0].Experience < gains[1].Experience); // Flynn is stronger than the newborn
        Assert.Equal(For(Hero()), gains[0].Experience);
        Assert.Empty(Rules.Bestow(0, 3, new[] { hero }, new GameRandom(1)));
    }

    /// <summary>0x001F81EC: the gift of a fusion made in battle is added to the rewards.</summary>
    [Fact]
    public void UnaFusioneInBattagliaSiPagaCoiPremi()
    {
        var spoils = new Spoils(40, 0, 2, new Dictionary<int, int>());
        int Of(params (int, int)[] gifts) => Rules.Reward(spoils, new[] { Imp() }, Array.Empty<Fighter>(), new GameRandom(1), gifts).Single().Experience;
        int gift = Rules.Bestow(50, 3, new[] { Imp() }, new GameRandom(1)).Single().Experience;
        Assert.Equal((10, 10 + gift, 10 + 2 * gift), (Of(), Of((50, 3)), Of((50, 3), (50, 3))));
    }

    /// <summary>From the second wave on, items drop with 50 points more (0x003BEA68).</summary>
    [Fact]
    public void DallaSecondaOndataGliOggettiCadonoDiPiu()
    {
        var one = new EnemySheet(1, 1, 10, 0, new int[5], Strike.Plain, 1, new Resistance[Resistance.Count]) { Drops = new[] { (4, 50) } };
        Assert.Equal(60, Spoils.Of(Enumerable.Repeat(one, 60), new GameRandom(5), first: 0).Items[4]);
        Assert.InRange(Spoils.Of(Enumerable.Repeat(one, 60), new GameRandom(5)).Items[4], 15, 45);
    }

    [Fact]
    public void GliOggettiStannoNellaScheda()
    {
        var row = new byte[0xA8];
        (row[0x58], row[0x5A], row[0x64], row[0x66], row[0x78]) = (4, 100, 7, 15, 9);
        var e = EnemySheet.Read(1, row);
        Assert.Equal(new[] { (4, 100), (7, 15) }, e.Drops);
        Assert.Equal(9, e.Macca);
    }

    /// <summary>0x003C10F8: a fallen enemy gives back what it had been given, six things at most.</summary>
    [Fact]
    public void What_you_gave_comes_back_when_it_falls()
    {
        var foe = new Fighter { Purse = 120 };
        foreach (int item in new[] { 5, 5, 8 }) foe.Accept(item);
        var back = new Spoils(1, 30, 1, new Dictionary<int, int> { [8] = 1 }).Returning(new[] { foe, new Fighter() });
        Assert.Equal((150, 2, 2, 2), (back.Macca, back.Items[8], back.Items[5], back.Items.Count));
        foreach (int item in new[] { 1, 2, 3, 4 }) foe.Accept(item);
        Assert.Equal(new[] { 4, 5, 8, 1, 2, 3 }, foe.Presents);
    }
}
