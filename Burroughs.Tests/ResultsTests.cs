using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Play;
using Xunit;

namespace Burroughs.Tests;

public class ResultsTests
{
    private static long Costs(int level) => level >= 9 ? 0 : level * 60;

    private static void Walk(ResultCard card, int steps) { for (int i = 0; i < steps; i++) card.Step(); }

    [Fact]
    public void Il_conto_dura_sempre_sessanta_passi_piu_il_resto()
    {
        foreach (int gain in new[] { 1, 16, 59 })
        {
            var card = new ResultCard(1, 0, gain, Costs);
            Walk(card, ResultCard.CountFrom - 1);
            Assert.Equal((60L, false), (card.Left, card.Done));
            Walk(card, 60);
            Assert.False(card.Done);
            card.Step();
            Assert.Equal((60L - gain, true, 1, -1), (card.Left, card.Done, card.Level, card.Flash));
        }
    }

    [Fact]
    public void Un_livello_ferma_il_conto_mentre_dura_il_lampo_e_l_avanzo_torna_da_contare()
    {
        var card = new ResultCard(1, 50, 60, Costs);
        Walk(card, ResultCard.CountFrom + 9);
        Assert.Equal((2, 0, 0L, 1f), (card.Level, card.Flash, card.Left, card.Filled));
        for (int i = 0; i < ResultCard.FlashLasts - 1; i++) { card.Step(); Assert.Equal(0, card.Left); }
        card.Step();
        Assert.Equal(120, card.Left);
        for (int i = 0; i < 50; i++) { Assert.False(card.Done); card.Step(); }
        Assert.Equal((true, 70L, 1f, 0f), (card.Done, card.Left, card.Light, card.Sweep.Alpha));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(55)]
    [InlineData(70)]
    public void Il_tasto_porta_dove_si_arriverebbe_comunque(int after)
    {
        ResultCard slow = new(1, 50, 400, Costs), fast = new(1, 50, 400, Costs);
        for (int i = 0; i < 2000 && !slow.Done; i++) slow.Step();
        for (int i = 0; i < after; i++) fast.Step();
        fast.Hurry();
        Assert.True(fast.Done);
        Assert.Equal((4, 150L), (slow.Level, slow.Left)); // 450 = 60 + 120 + 180 e ne avanzano 90 su 240
        Assert.Equal((slow.Level, slow.Left), (fast.Level, fast.Left));
    }

    [Fact]
    public void La_carta_finisce_dove_finisce_la_crescita()
    {
        var rules = GrowthTests.Rules;
        for (int level = 1; level < 98; level += 7)
            foreach (int? born in new int?[] { null, 1, level, 60 })
                foreach (int gain in new[] { 1, 99, 4321 })
                {
                    var card = new ResultCard(level, 5, gain, rules.Price(level, born));
                    card.Hurry();
                    var (reached, left) = rules.Rise(level, 5, gain, born);
                    Assert.Equal((reached, Math.Max(0, rules.Price(level, born)(reached) - left)), (card.Level, card.Left));
                }
    }

    [Fact]
    public void In_cima_non_si_sale_piu()
    {
        var card = new ResultCard(9, 0, 500, Costs);
        card.Hurry();
        Assert.Equal((9, 0L, 1f, true), (card.Level, card.Left, card.Filled, card.Done));
    }

    [Fact]
    public void La_cifra_del_guadagno_cresce_torna_giusta_e_sparisce_prima_del_conto()
    {
        var card = new ResultCard(1, 0, 16, Costs);
        var seen = new List<(float Scale, float Alpha)> { default };
        for (int i = 0; i < 60; i++) { card.Step(); seen.Add(card.GainAt()); }
        Assert.Equal(0, seen[16].Alpha);
        Assert.Equal((0.75f, 0.5f), seen[18]);
        Assert.Equal(new[] { (1.5f, 1f), (1.5f, 1f), (1.375f, 1f) }, seen.Skip(20).Take(3));
        Assert.Equal(new[] { (1f, 1f), (1f, 1f), (1f, 0.875f) }, new[] { seen[25], seen[40], seen[41] });
        Assert.Equal(0, seen[48].Alpha);
        var none = new ResultCard(1, 0, 0, Costs);
        Walk(none, 30);
        Assert.Equal(0, none.GainAt().Alpha);
    }

    [Fact]
    public void La_fascia_verde_si_apre_in_cinque_passi_e_si_spegne_allargandosi()
    {
        var card = new ResultCard(1, 59, 60, Costs);
        Walk(card, ResultCard.CountFrom);
        Assert.Equal((0, 0f, 0f), (card.Flash, card.Light, card.Sweep.Alpha));
        Walk(card, 4);
        Assert.Equal((0.8f, 0.8f, 0.5f, 12, 4), (card.Sweep.Height, card.Sweep.Alpha, card.Light, card.WordsDrop(), card.WordsDrop(12)));
        Walk(card, 4);
        Assert.Equal((1f, 0), (card.Light, card.WordsDrop()));
        Walk(card, 22);
        Assert.Equal((1.96f, 0.04f), (MathF.Round(card.Sweep.Height, 2), MathF.Round(card.Sweep.Alpha, 2)));
    }

    private static ResultCourse Course(ResultCard[] cards, bool[] items = null, int won = 0) => new(cards, items ?? Array.Empty<bool>(), 450, won);

    [Fact]
    public void Il_pannello_e_la_cassa_entrano_come_in_Pocky_ed_escono_in_quattro_passi()
    {
        var course = Course(new[] { new ResultCard(1, 0, 0, Costs) }, won: 123);
        var panel = new List<int>();
        var purse = new List<int>();
        for (int i = 0; i < 12; i++) { course.Step(); panel.Add(course.Shift); purse.Add(course.PurseAt.Shift); }
        Assert.Equal(new[] { 400, 245, 175, 110, 50, 0, 0 }, panel.Take(7));
        Assert.Equal(new[] { 320, 265, 215, 170, 130, 95, 65, 40, 20, 5, 0, 0 }, purse);
        while (course.Passed < 39) course.Step();
        Assert.Equal((450, 123), (course.Purse.Amount, course.Purse.Total));
        Assert.Equal(new[] { SideTag.Coins }, course.Step());
        Assert.Equal((462, 111), (course.Purse.Amount, course.Purse.Total)); // visto in Pocky
        Assert.Empty(course.Press()); // prima del conto il tasto non fa niente
        while (course.Passed < 50) course.Step();
        Assert.Equal((573, 0, -1), (course.Purse.Amount, course.Purse.Total, course.Left));
        Assert.Equal(new[] { ResultCourse.Accepts }, course.Press());
        for (int i = 1; i <= 4; i++) { course.Step(); Assert.Equal((-100 * i, 1 - i / 4f, false), (course.Shift, course.PurseAt.Seen, course.Gone)); }
        course.Step();
        Assert.True(course.Gone);
    }

    [Fact]
    public void Gli_oggetti_arrivano_uno_dopo_l_altro_e_solo_i_nuovi_lo_dicono()
    {
        var course = Course(new[] { new ResultCard(1, 0, 0, Costs) }, new[] { true, false });
        var rang = new List<int>();
        var shown = new Dictionary<int, ((int, float) Row, (float, float Seen) Flash, float New, float Other)>();
        for (int i = 0; i < 80; i++)
        {
            if (course.Step().Contains(ResultCourse.Arrives)) rang.Add(course.Passed);
            shown[course.Passed] = (course.Row(0), course.Flash(0), course.New(0), course.New(1));
        }
        Assert.Equal(new[] { 27, 37 }, rang);
        Assert.Equal((0f, (360, 0.55f)), (shown[16].Row.Item2, shown[17].Row));
        Assert.Equal((0, 1f), shown[26].Row);
        Assert.Equal((0f, 0.5f, 1f, 1f), (shown[26].Flash.Seen, shown[27].Flash.Seen, shown[28].Flash.Seen, shown[29].Flash.Seen));
        Assert.Equal(0, shown[47].Flash.Seen);
        Assert.Equal((0f, 1 / 16f, 1f), (shown[42].New, shown[43].New, shown[58].New));
        Assert.All(shown.Values, s => Assert.Equal(0, s.Other));
    }

    [Fact]
    public void Chi_sale_si_annuncia_a_turno_e_l_ultimo_resta()
    {
        // il terzo sale al primo passo del conto, il primo dopo
        var cards = new[] { new ResultCard(1, 50, 60, Costs), new ResultCard(1, 0, 5, Costs), new ResultCard(1, 59, 60, Costs) };
        var course = Course(cards);
        var rang = new List<int>();
        var told = new List<(int, int)>();
        int last = -1;
        for (int i = 0; i < 400; i++)
        {
            if (course.Step().Contains(ResultCourse.Rises)) rang.Add(course.Passed);
            if (course.Told != last) told.Add((course.Passed, last = course.Told));
        }
        Assert.Equal(new[] { 50 }, rang); // il lampo dell'altro copre il secondo
        Assert.Equal(new[] { (50, 2), (50 + 9 + 90 + 5, 0) }, told); // sale in nove passi, resta novanta, scende in cinque (visto in Pocky: 402 e 610)
        Assert.Equal((true, 0), (course.Strip.Open, course.Strip.Drop));
        Assert.Equal(new[] { ResultCourse.Accepts }, course.Press());
        course.Step();
        Assert.Equal(16, course.Strip.Drop);
    }

    [Fact]
    public void Chi_affretta_sente_una_volta_sola_che_qualcuno_e_salito_e_non_lo_vede_annunciato()
    {
        ResultCourse Fresh() => Course(new[] { new ResultCard(1, 0, 400, Costs), new ResultCard(1, 0, 90, Costs) });
        var course = Fresh();
        while (course.Passed < 50) course.Step();
        Assert.True(course.Counting);
        Assert.Equal(new[] { ResultCourse.Rises }, course.Press());
        Assert.False(course.Counting);
        for (int i = 0; i < 20; i++) Assert.Empty(course.Step());
        Assert.False(course.Strip.Open);
        Assert.Equal(new[] { ResultCourse.Accepts }, course.Press());
        var late = Fresh();
        while (late.Passed < 90) late.Step(); // il primo è già salito, e ha già suonato
        Assert.Empty(late.Press());
    }

    [Fact]
    public void La_striscia_dura_un_secondo_e_mezzo()
    {
        var strip = new InfoStrip();
        strip.Show();
        var seen = new List<int>();
        while (strip.Open) { strip.Step(); seen.Add(strip.Drop); }
        Assert.Equal(45, seen.Count);
        Assert.Equal(new[] { 56, 48, 40, 32, 24, 16, 8, 0, 0 }, seen.Take(9));
        Assert.Equal(new[] { 0, 16, 32, 48, 64, 64 }, seen.TakeLast(6));
    }

    [Fact]
    public void Quando_parla_Burroughs_la_scritta_entra_da_destra_e_resta_tre_secondi()
    {
        var strip = new InfoStrip();
        strip.Speak();
        var seen = new List<(int Drop, int Shift)>();
        while (strip.Open) { strip.Step(); seen.Add((strip.Drop, strip.Shift)); }
        Assert.Equal(new[] { 320, 265, 215, 170, 130, 95, 65, 40, 20, 5, 0, 0 }, seen.Skip(8).Take(12).Select(s => s.Shift));
        Assert.All(seen.Skip(8).Take(82), s => Assert.Equal(0, s.Drop));
        Assert.Equal(new[] { 0, 16, 32, 48, 64, 64 }, seen.Skip(90).Select(s => s.Drop));
    }

    [Fact]
    public void Un_oggetto_finito_non_torna_nuovo()
    {
        var game = new Playthrough();
        Assert.True(game.Fresh(41));
        game.Give(41, 1);
        game.Give(41, -1);
        Assert.False(game.Fresh(41));
    }

    [Fact]
    public void I_punti_si_mettono_e_si_riprendono()
    {
        var a = new Allotment(new[] { 12, 7, 7, 998, 7 }, 5);
        Assert.False(a.Add(-1)); // quelli di prima non si toccano
        a.Move(-1);
        Assert.Equal(4, a.Row);
        Assert.True(a.Add(1) && a.Add(1) && a.Add(-1));
        Assert.Equal((8, 4), (a.Now(4), a.Left));
        a.Move(-1);
        Assert.True(a.Add(1));
        Assert.False(a.Add(1)); // 999 è il massimo
        a.Move(2);
        Assert.Equal(0, a.Row);
        for (int i = 0; i < 3; i++) Assert.True(a.Add(1));
        Assert.False(a.Add(1));
        a.Reset();
        Assert.Equal(5, a.Left);
        a.Add(1);
        a.Even();
        Assert.Equal(new[] { 1, 1, 1, 1, 1 }, a.Added);
        Assert.Equal(0, a.Left);
    }
}
