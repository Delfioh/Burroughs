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
    public void The_count_always_lasts_sixty_steps_plus_the_remainder()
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
    public void A_level_stops_the_count_during_the_flash_and_the_remainder_is_counted_afterwards()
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
    public void The_button_leads_where_one_would_get_anyway(int after)
    {
        ResultCard slow = new(1, 50, 400, Costs), fast = new(1, 50, 400, Costs);
        for (int i = 0; i < 2000 && !slow.Done; i++) slow.Step();
        for (int i = 0; i < after; i++) fast.Step();
        fast.Hurry();
        Assert.True(fast.Done);
        Assert.Equal((4, 150L), (slow.Level, slow.Left)); // 450 = 60 + 120 + 180 and 90 out of 240 are left over
        Assert.Equal((slow.Level, slow.Left), (fast.Level, fast.Left));
    }

    [Fact]
    public void The_card_ends_where_the_growth_ends()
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
    public void At_the_top_it_rises_no_further()
    {
        var card = new ResultCard(9, 0, 500, Costs);
        card.Hurry();
        Assert.Equal((9, 0L, 1f, true), (card.Level, card.Left, card.Filled, card.Done));
    }

    [Fact]
    public void The_gain_figure_grows_returns_to_size_and_disappears_before_the_count()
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
    public void The_green_band_opens_in_five_steps_and_fades_while_widening()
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
    public void The_panel_and_the_box_come_in_as_in_the_original_and_leave_in_four_steps()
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
        Assert.Equal((462, 111), (course.Purse.Amount, course.Purse.Total)); // seen in the original
        Assert.Empty(course.Press()); // before the count the button does nothing
        while (course.Passed < 50) course.Step();
        Assert.Equal((573, 0, -1), (course.Purse.Amount, course.Purse.Total, course.Left));
        Assert.Equal(new[] { ResultCourse.Accepts }, course.Press());
        for (int i = 1; i <= 4; i++) { course.Step(); Assert.Equal((-100 * i, 1 - i / 4f, false), (course.Shift, course.PurseAt.Seen, course.Gone)); }
        course.Step();
        Assert.True(course.Gone);
    }

    [Fact]
    public void Items_arrive_one_after_the_other_and_only_new_ones_say_so()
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
    public void Level_ups_are_announced_in_turn_and_the_last_one_stays()
    {
        // the third levels up at the first step of the count, the first one afterwards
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
        Assert.Equal(new[] { 50 }, rang); // the flash of the other one covers the second
        Assert.Equal(new[] { (50, 2), (50 + 9 + 90 + 5, 0) }, told); // it rises in nine steps, stays ninety, goes down in five (seen in the original: 402 and 610)
        Assert.Equal((true, 0), (course.Strip.Open, course.Strip.Drop));
        Assert.Equal(new[] { ResultCourse.Accepts }, course.Press());
        course.Step();
        Assert.Equal(16, course.Strip.Drop);
    }

    [Fact]
    public void Skipping_plays_the_level_up_sound_once_and_shows_no_announcement()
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
        while (late.Passed < 90) late.Step(); // the first has already risen, and has already rung
        Assert.Empty(late.Press());
    }

    [Fact]
    public void The_strip_lasts_a_second_and_a_half()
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
    public void When_Burroughs_speaks_the_text_enters_from_the_right_and_stays_three_seconds()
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
    public void An_item_used_up_does_not_become_new_again()
    {
        var game = new Playthrough();
        Assert.True(game.Fresh(41));
        game.Give(41, 1);
        game.Give(41, -1);
        Assert.False(game.Fresh(41));
    }

    [Fact]
    public void Points_are_placed_and_taken_back()
    {
        var a = new Allotment(new[] { 12, 7, 7, 998, 7 }, 5);
        Assert.False(a.Add(-1)); // the earlier ones are not touched
        a.Move(-1);
        Assert.Equal(4, a.Row);
        Assert.True(a.Add(1) && a.Add(1) && a.Add(-1));
        Assert.Equal((8, 4), (a.Now(4), a.Left));
        a.Move(-1);
        Assert.True(a.Add(1));
        Assert.False(a.Add(1)); // 999 is the maximum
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
