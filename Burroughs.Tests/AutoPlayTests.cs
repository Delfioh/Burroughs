using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>La battaglia che va da sola, e i cambi a metà.</summary>
public class AutoPlayTests
{
    private const int Fire = 2, Ice = 3;
    private static readonly Dictionary<int, Skill> Book = new()
    {
        [1] = new(1, "agi", 5, 1, Reach.OneFoe, Fire, 50, 100, 0, 0),
        [2] = new(2, "bufu", 4, 1, Reach.OneFoe, Ice, 50, 100, 0, 0),
        [3] = new(3, "maragi", 9, 1, Reach.AllFoes, Fire, 50, 100, 0, 0),
        [4] = new(4, "dia", 1, 3, Reach.OneAlly, 9, 0, 100, 0, 0),
    };

    /// <param name="affinities">Coppie elemento, tipo: 1 annulla, 2 debole, 3 riflette, 4 assorbe.</param>
    private static Fighter Foe(string name, int hp, params (int Element, int Kind)[] affinities)
    {
        var table = Enumerable.Repeat(new Resistance(0, 100), Resistance.Count).ToArray();
        foreach (var (element, kind) in affinities) table[element] = new(kind, 100);
        return new() { Name = name, Enemy = true, Hp = hp, MaxHp = hp, Resistances = table };
    }

    /// <summary>Chi ha lo Smirk non ha punti deboli (0x00228CAC).</summary>
    [Fact]
    public void Lo_Smirk_nasconde_il_punto_debole()
    {
        var foe = Foe("a", 50, (Fire, 2));
        Assert.Equal(1, Play(Demon(1, 2), new[] { foe }).Skill?.Id);
        foe.Smirking = true;
        Assert.Null(Play(Demon(1, 2), new[] { foe }).Skill);
    }

    /// <summary>Le abilità si guardano dalla meno cara, ma una passiva in mezzo non la scavalca nessuno (0x002196A4).</summary>
    [Fact]
    public void Una_passiva_in_mezzo_ferma_il_conto_dei_costi()
    {
        var foes = new[] { Foe("a", 50, (Fire, 2), (Ice, 2)) };
        Assert.Equal(2, Play(Demon(1, 2), foes).Skill?.Id);
        Assert.Equal(1, Play(Demon(1, 450, 2), foes).Skill?.Id);
    }

    /// <summary>Chi annulla lo stato che un'abilità dà ferma anche quella, e chi ce l'ha già non la merita (0x002287C4, 0x00227B28).</summary>
    [Fact]
    public void Le_abilita_di_stato_guardano_le_resistenze_agli_stati()
    {
        Book[5] = new(5, "dormina", 3, 2, Reach.OneFoe, 17, 0, 100, 5, 60);
        Fighter One(int kind) => Foe("a", 50, (0, 1), (11, kind));
        Assert.Equal(5, Play(Demon(5), new[] { One(0) }).Skill?.Id);
        Assert.Empty(Play(Demon(5), new[] { One(1) }).Targets);
        var asleep = One(0);
        asleep.Ailments = 1 << 5;
        Assert.Empty(Play(Demon(5), new[] { asleep }).Targets);
    }

    /// <summary>In battaglia la borsa è di Flynn; un demone usa solo gli oggetti della sua abilità, 471 i rimedi e 475 le pietre (0x00394FAC).</summary>
    [Fact]
    public void Un_demone_usa_solo_gli_oggetti_della_sua_abilita()
    {
        Item Of(int trade) => new(1, "", 0, 0, 0, 0, 0, 0, false, true, false, 1, 0) { Trade = trade };
        var medic = new Fighter { Passives = new[] { new Passive(471, 0, 0, 0, 0, -1, 0, 0, 0) { Handles = 1 } } };
        Assert.True(medic.Handles() && medic.Handles(Of(1)) && !medic.Handles(Of(5)) && !medic.Handles(Of(0)));
        Assert.False(Demon(1).Handles());
        Assert.True(new Fighter { Hero = true }.Handles(Of(0)));
    }

    private static Fighter Demon(params int[] skills) => new() { Name = "Imp", Hp = 50, MaxHp = 50, Mp = 20, MaxMp = 20, Skills = skills };
    private static AutoMove Play(Fighter who, IEnumerable<Fighter> foes, AutoMode mode = AutoMode.Pinpoint, Func<Fighter, bool>? knows = null) =>
        AutoPlay.Choose(mode, who, foes, id => Book.GetValueOrDefault(id), knows ?? (_ => true));

    [Fact]
    public void Senza_App_un_colpo_normale_a_chi_ha_meno_vita()
    {
        var foes = new[] { Foe("a", 30, (Fire, 2)), Foe("b", 10), Foe("c", 20) };
        var move = Play(Demon(1), foes, AutoMode.Plain);
        Assert.Equal((null, "b"), (move.Skill, move.Targets.Single().Name));
    }

    [Fact]
    public void Col_puntamento_cerca_il_punto_debole_e_spende_il_meno_possibile()
    {
        var foes = new[] { Foe("a", 30, (Fire, 2), (Ice, 2)), Foe("b", 10) };
        var move = Play(Demon(1, 2), foes);
        Assert.Equal(("bufu", "a"), (move.Skill?.Name, move.Targets.Single().Name));
        var poor = Demon(1, 2);
        poor.Mp = 3; // non può permettersi niente: colpo normale
        Assert.Equal((null, "b"), (Play(poor, foes).Skill, Play(poor, foes).Targets.Single().Name));
    }

    [Fact]
    public void Un_colpo_per_tutti_solo_se_nessuno_lo_ferma()
    {
        var weak = Foe("a", 30, (Fire, 2));
        Assert.Equal(2, Play(Demon(3), new[] { weak, Foe("b", 10) }).Targets.Count);
        Assert.Null(Play(Demon(3), new[] { weak, Foe("b", 10, (Fire, 3)) }).Skill);
    }

    [Fact]
    public void Chi_non_si_conosce_non_si_guarda()
    {
        var move = Play(Demon(1), new[] { Foe("a", 30, (Fire, 2)) }, knows: _ => false);
        Assert.Equal((null, 1), (move.Skill, move.Targets.Count));
    }

    [Fact]
    public void Se_niente_funziona_passa()
    {
        Assert.Empty(Play(Demon(4), new[] { Foe("a", 30, (0, 1)) }).Targets);
        Assert.Equal("agi", Play(Demon(1), new[] { Foe("a", 30, (0, 1)) }).Skill?.Name); // l'attacco normale è annullato, il fuoco no
    }

    [Fact]
    public void Chi_entra_prende_il_turno_di_chi_esce()
    {
        var field = new Battlefield(1);
        var (hero, old, fresh) = (new Fighter { Name = "Flynn", Hero = true, Hp = 10, MaxHp = 10, Stats = new[] { 5, 5, 5, 99, 5 } }, Demon(), Demon());
        old.Boosts[0] = 2;
        field.Join(new[] { hero, old, Foe("a", 30) });
        var rounds = new Rounds(field.Random);
        rounds.Begin(field.Side(false));
        Assert.Equal(hero, rounds.Current(field.Side(false)));
        field.Relieve(old, fresh);
        rounds.Relieve(old, fresh);
        rounds.Done(hero, field);
        Assert.Equal(fresh, rounds.Current(field.Side(false)));
        Assert.Equal(0, old.Boosts[0]);
        Assert.Equal(new[] { hero, fresh }, field.Side(false));
    }

    [Fact]
    public void Chi_si_fonde_lascia_il_campo_e_il_giro()
    {
        var field = new Battlefield(1);
        var (hero, gone, stays) = (new Fighter { Name = "Flynn", Hero = true, Hp = 10, MaxHp = 10, Stats = new[] { 1, 1, 1, 99, 1 } }, Demon(), Demon());
        field.Join(new[] { hero, gone, stays, Foe("a", 30) });
        var rounds = new Rounds(field.Random);
        rounds.Begin(field.Side(false));
        rounds.Current(field.Side(false));
        field.Relieve(gone, null);
        rounds.Relieve(gone, null);
        rounds.Done(hero, field);
        Assert.Equal(stays, rounds.Current(field.Side(false)));
        Assert.Equal(new[] { hero, stays }, field.Side(false));
    }

    [Fact]
    public void In_un_posto_vuoto_si_aspetta_il_giro_dopo()
    {
        var field = new Battlefield(1);
        var (hero, fresh) = (new Fighter { Name = "Flynn", Hero = true, Hp = 10, MaxHp = 10 }, Demon());
        field.Join(new[] { hero, Foe("a", 30) });
        var rounds = new Rounds(field.Random);
        rounds.Begin(field.Side(false));
        rounds.Current(field.Side(false));
        field.Relieve(null, fresh);
        rounds.Relieve(null, fresh);
        Assert.Equal(hero, rounds.Current(field.Side(false)));
        rounds.Done(hero, field);
        Assert.Contains(fresh, field.Side(false));
    }
}
