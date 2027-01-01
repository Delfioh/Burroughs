using System.Linq;
using Burroughs.Events;
using Xunit;

namespace Burroughs.Tests;

/// <summary>The beats, against what is read on the screen of the original step by step.</summary>
public class BeatsTests
{
    /// <summary>Walter's turn and the candle, in the original: the light below step by step, and where the portrait is.</summary>
    [Fact]
    public void MentreToccaAllOspiteLoSchermoDiSottoSiSpegne()
    {
        Assert.Equal(new[] { 1, 0.87f, 0.75f, 0.62f, 0.49f, 0.49f }, new[] { 0, 1, 2, 3, 4, 5 }.Select(s => System.MathF.Round(1 - Beats.Hush(s), 2)));
        Assert.Equal(new[] { 0.49f, 0.62f, 0.75f, 0.87f, 1, 1 }, new[] { 39, 40, 41, 42, 43, 80 }.Select(s => System.MathF.Round(1 - Beats.Hush(s), 2)));
        Assert.Null(Beats.Bust(4));
        Assert.Equal(new[] { 95, 65, 40, 20, 5, 0, 0, 0, -80, -160 }, new[] { 5, 6, 7, 8, 9, 10, 11, 39, 40, 41 }.Select(s => Beats.Bust(s)!.Value.Away));
        Assert.Null(Beats.Bust(45));
    }

    [Fact]
    public void The_chosen_button_rises_like_on_screen()
    {
        // Camp menu in the original, from the step where it is at the bottom: by how many pixels it has risen.
        Assert.Equal(new[] { 0, 1, 1, 2, 2, 3, 3, 3, 3, 3, 3, 2, 2, 2, 1, 1, 1 }, Enumerable.Range(0, 17).Select(Beats.Lift));
        Assert.Equal(Beats.Lift(3), Beats.Lift(3 + 17 * 5));
    }

    [Fact]
    public void Its_light_takes_sixty_two_steps()
    {
        Assert.Equal(0, Beats.Lit(0));
        Assert.Equal(0.8f, Beats.Lit(20), 3);
        Assert.Equal(0.8f, Beats.Lit(21), 3);
        Assert.Equal(0, Beats.Lit(61), 3);
        Assert.Equal(Beats.Lit(7), Beats.Lit(7 + 62));
    }

    [Fact]
    public void The_cursor_never_goes_under_half()
    {
        Assert.Equal(1, Beats.Cursor(0));
        Assert.Equal(0.5f, Enumerable.Range(0, 200).Min(Beats.Cursor));
    }

    [Fact]
    public void The_shine_runs_from_right_to_left()
    {
        Assert.Equal((300, 291, -60, 300), (Beats.Shine(0), Beats.Shine(1), Beats.Shine(40), Beats.Shine(41)));
    }

    [Fact]
    public void Turn_icons_change_pose_every_nine_steps()
    {
        Assert.Equal(new[] { 0, 0, 1, 1, 0 }, new[] { 0, 8, 9, 17, 18 }.Select(Beats.Pose));
        Assert.Equal((0f, 0f), Beats.HalfRing(0));
        Assert.Equal((0.9f, 1f), Beats.HalfRing(1));
        Assert.Equal((2f, 0f), Beats.HalfRing(21));
        Assert.Equal((0f, 0f), Beats.HalfRing(22));
    }

    [Fact]
    public void The_bottom_buttons_come_back_from_below_and_overshoot_by_three()
    {
        Assert.Equal(new[] { 18, 11, 4, -3, 0, 0 }, Enumerable.Range(0, 6).Select(i => Beats.Keyed(i).Low));
        Assert.Equal(new[] { 0, 0.25f, 0.5f, 0.75f, 1, 1 }, Enumerable.Range(0, 6).Select(i => Beats.Keyed(i).Seen));
    }

    [Fact]
    public void Aiming_tells_nothing_about_who_is_unknown()
    {
        Assert.Equal((115, null), Beats.Aim(false, 2, false, false, true, 0));
        Assert.Equal((114, null), Beats.Aim(true, 2, false, false, false, 16));
        Assert.Equal((122, null), Beats.Aim(true, 2, false, true, false, 0));
        Assert.Equal((117, 119), Beats.Aim(true, 1, false, false, false, 0));
        Assert.Equal((124, 121), Beats.Aim(true, 4, true, false, false, 0));
        Assert.Equal((117, 120), Beats.Aim(true, 3, true, false, false, 0)); // whoever repels also stops whoever pierces
        Assert.Equal((51, null), Beats.Aim(true, 5, false, false, false, 0));
        Assert.Equal((52, null), Beats.Aim(true, 0, false, false, true, 0));
        Assert.Equal(new[] { 0f, 0, 1.5f, 3, 1.5f, 0 }, new[] { 0, 4, 14, 24, 34, 44 }.Select(Beats.Sway));
    }

    [Fact]
    public void The_smirk_darkens_arrives_bursts_and_ends_up_as_a_sign()
    {
        // Measured in the original step by step on the first panel.
        Assert.Equal((0.125f, 1f), (SmirkMark.Dark(1), SmirkMark.Dark(8)));
        Assert.Equal(new[] { 0, 3.25f, 2.5f, 1.75f, 1, 1 }, new[] { 8, 9, 10, 11, 12, 40 }.Select(s => SmirkMark.Word(s, false).Scale));
        Assert.Equal((1.125f, 0.25f), (SmirkMark.Burst(17, false).Scale, SmirkMark.Burst(17, false).Light));
        Assert.Equal((2f, 1f), (SmirkMark.Burst(24, false).Scale, SmirkMark.Burst(24, false).Light));
        Assert.Equal(default, SmirkMark.Burst(41, false));
        Assert.Equal((0f, 0f), (SmirkMark.Word(46, false).Scale, SmirkMark.Dark(46)));
        Assert.False(SmirkMark.Signed(43));
        Assert.True(SmirkMark.Signed(44));
        Assert.Equal(0, SmirkMark.Glow(46));
        Assert.Equal(new[] { 0.4f, 1, 0.4f }, new[] { 47, 62, 77 }.Select(s => (float)System.Math.Round(SmirkMark.Glow(s), 3)));
        // An enemy starts from the words, without the dark.
        Assert.Equal(3.25f, SmirkMark.Word(1, true).Scale);
        Assert.Equal(0, SmirkMark.Word(SmirkMark.Over, true).Light);
        Assert.Equal(new[] { 0, 0, 1, 0 }, new[] { 0, 23, 24, 48 }.Select(s => SmirkMark.Shift(s, 2)));
    }

    [Fact]
    public void The_target_tag_unrolls_in_four_steps() =>
        Assert.Equal(new[] { 0.25f, 0.5f, 0.75f, 1f, 1f }, Enumerable.Range(0, 5).Select(Beats.TagShown));

    [Fact]
    public void A_shield_glows_at_both_ends_of_its_round()
    {
        Assert.Equal((1f, 0), Beats.Shield(0));
        Assert.Equal((0f, 180), Beats.Shield(15));
        Assert.Equal((1f, 0), Beats.Shield(30));
    }

    [Fact]
    public void The_effects_panel_rises_while_the_turn_icons_leave()
    {
        Assert.Equal((0f, 80, 0f), (EffectsMotion.Aside(0), EffectsMotion.Rise(0), EffectsMotion.In(0)));
        Assert.Equal((1f, 60), (EffectsMotion.Aside(5), EffectsMotion.Rise(6)));
        Assert.Equal((1f, 0, 1f), (EffectsMotion.Dark(9), EffectsMotion.Rise(9), EffectsMotion.In(13)));
        Assert.Equal(new[] { 30, 24, 0 }, new[] { 5, 6, 13 }.Select(s => (int)EffectsMotion.Slide(s))); // in the original the first step where it is visible is 24 pixels to the right
        Assert.Equal((1f, 0f), (EffectsMotion.Out(0), EffectsMotion.Out(EffectsMotion.Goes)));
    }

    [Fact]
    public void Two_states_or_more_take_turns()
    {
        Assert.Equal(new[] { (0, 0, 0, 1f) }, EffectsMotion.States(500, 1));
        Assert.Equal(new[] { (0, 0, 0, 1f), (1, 1, 0, 1f), (2, 2, 0, 1f) }, EffectsMotion.States(32, 5));
        Assert.Equal(new[] { (0, 0, 3, 0.75f), (1, 1, 3, 1f), (2, 2, 3, 1f), (3, 3, 3, 0.25f) }, EffectsMotion.States(34, 5));
        Assert.Equal(new[] { (0, 0, 6, 0.5f), (1, 1, 6, 1f), (0, 2, 6, 0.5f) }, EffectsMotion.States(35, 2));
        Assert.Equal(new[] { (1, 0, 0, 1f), (0, 1, 0, 1f) }, EffectsMotion.States(37, 2));
        Assert.Equal((0, 1, 0), (EffectsMotion.First(36, 2), EffectsMotion.First(37, 2), EffectsMotion.First(61, 2)));
    }

    [Fact]
    public void The_foes_cards_stand_as_the_foes_do()
    {
        Assert.Equal(new[] { 162f }, EffectsMotion.Places(new[] { 0f }));
        Assert.Equal(new[] { 200f, 124f }, EffectsMotion.Places(new[] { 9f, -9f }));
        Assert.Equal(new[] { 162f, 86f, 238f }, EffectsMotion.Places(new[] { 0f, -9f, 9f }));
    }

    [Fact]
    public void The_battle_strip_comes_in_from_the_right_one_button_at_a_time()
    {
        // Measured in the original step by step: when the first button is at 130, the second is at 170 and the fourth is not visible.
        Assert.Equal(new[] { 130, 170, 215, 265, 320 }, Enumerable.Range(0, 5).Select(i => Beats.Enters(5, i)));
        Assert.Equal(16, Beats.Entered(6));
        Assert.All(Enumerable.Range(0, 6), i => Assert.Equal(0, Beats.Enters(Beats.Entered(6), i)));
        Assert.NotEqual(0, Beats.Enters(Beats.Entered(6) - 1, 5));
    }

    [Fact]
    public void A_turn_icon_grows_flashes_and_then_shows_its_figure()
    {
        // Measured in the original and read in the tables of 0x00206204: diamond in four steps, glow from the third, small figure from the fifth, still while the halo lasts.
        Assert.Equal(new[] { 0, 0.25f, 0.5f, 0.75f, 1, 1 }, Enumerable.Range(0, 6).Select(a => Beats.IconEnters(a).Rhomb));
        Assert.Equal(new[] { 0, 0.5f, 1, 1 }, Enumerable.Range(2, 4).Select(a => Beats.IconEnters(a).Glow));
        Assert.Equal((false, true), (Beats.IconEnters(4).Figure, Beats.IconEnters(5).Figure));
        Assert.Equal((1.25f, 0.75f), (Beats.IconEnters(5).RingScale, Beats.IconEnters(5).Ring));
        Assert.Equal((true, false), (Beats.IconEnters(8).Still, Beats.IconEnters(9).Still));
        Assert.Equal((1f, 0f, 0f), (Beats.IconEnters(40).Rhomb, Beats.IconEnters(40).Glow, Beats.IconEnters(40).Ring));
        Assert.Equal((0f, 0f), Beats.RibbonOut(-3));
        Assert.Equal(Beats.RibbonOut(4), Beats.RibbonOut(9));
    }

    [Fact]
    public void A_fallen_demon_fades_and_leaves_an_empty_seat()
    {
        // Measured in the original: from the d-pad the panel fades in twenty steps, then EMPTY appears.
        Assert.Equal(new[] { 1, 0.5f, 0 }, new[] { 0, 10, 20 }.Select(Beats.Fallen));
        Assert.Equal(new[] { 0f, 0, 1 }, new[] { 0, 20, 25 }.Select(Beats.Emptied));
    }

    [Fact]
    public void Who_leaves_a_seat_goes_down_and_who_comes_climbs_up()
    {
        // Measured in the original with Swap: six steps, one seventh of the panel each.
        Assert.Equal((0f, 1f), Beats.SeatDown(-1));
        Assert.Equal((1 / 7f, 1f), Beats.SeatDown(0));
        Assert.Equal((6 / 7f, 0.1f), Beats.SeatDown(5));
        Assert.Equal((1f, 0f), Beats.SeatDown(6));
        Assert.Equal((1f, 0f), Beats.SeatUp(1));
        Assert.Equal(Beats.SeatDown(5), Beats.SeatUp(2));
        Assert.Equal((0f, 1f), Beats.SeatUp(8));
        Assert.True(Beats.SeatStill(8) && !Beats.SeatStill(7));
        Assert.Equal((0f, 1f), Beats.SeatEmpties(7));
    }

    [Fact]
    public void The_rows_of_a_list_appear_one_after_the_other()
    {
        Assert.Equal(new[] { 0.75f, 0.5f, 0.25f, 0 }, Enumerable.Range(0, 4).Select(i => Beats.Row(3, i)));
        Assert.Equal(7, Beats.Listed(4));
        Assert.Equal(1, Beats.Row(Beats.Listed(4), 3));
        Assert.True(Beats.Row(Beats.Listed(4) - 1, 3) < 1);
    }
}
