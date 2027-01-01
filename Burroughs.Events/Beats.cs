using System;

namespace Burroughs.Events;

/// <summary>
/// The beats of the screens: what rises, falls or lights up, and in how many steps. In the game they are tables inside the code, one
/// per screen, which 0x002C32F8 picks and 0x002BF9F0 advances; <c>attrezzi/moti.py</c> prints them all. A stretch of N steps
/// takes N+1: the last value is seen, and the following stretch starts again from its first.
/// </summary>
public static class Beats
{
    /// <summary>A companion falls: the cross and the dark portrait arrive 33 steps after the hit, 25 if the life is taken by whoever is negotiating (0x002508C0).</summary>
    public const int CrossComes = 33, CrossSoon = 25;
    private const int SeatFades = 20, EmptyComes = 5;
    /// <summary>
    /// Swap, Sabbatma and Invitation, counting from the label: whoever leaves the seat goes down after 23 steps and the circle opens 21 later; on an already empty seat it opens after 12.
    /// From the circle, the turn passes after 32; from a seat left empty after 12. The icon is spent at the fourth. Measured in the original, function not found.
    /// </summary>
    public const int SeatLeaves = 23, CircleFollows = 21, CircleOpens = 12, TurnFollows = 32, TurnAfterReturn = 12, SwapSpends = 4;
    /// <summary>
    /// A fusion in mid-battle, counting from when the seat was chosen (measured in the original; the circle starts at the eighth in 0x001C7620): the icon is spent, the panel
    /// leaves, the parents start to fade, the child's seat goes down, and the circle opens after the "Summon" label. If the child stays in the stock the turn passes at MeltLeft.
    /// </summary>
    public const int MeltLabel = 2, MeltCircle = 8, MeltSpends = 13, MeltCloses = 45, ParentsFade = 47, SeatSinks = 78, SinkCircle = 18, MeltLeft = 94;
    /// <summary>The green circle, two layers: how visible they are, and how big the first is (0x00402AA0, motions 3 and 4). The other grows and stays as it is.</summary>
    public static (float Seen, float First, float Second) Melting(int step) => step < 0 || step > 33 ? (0, 0, 0)
        : step <= 8 ? (step / 8f, step / 8f, step / 8f) : (1 - (step - 9) / 24f, 1 + 0.5f * (step - 9) / 24f, 1);
    /// <summary>How dark the panel gets meanwhile (measured).</summary>
    public static float MeltDark(int step) => Math.Min(Math.Clamp((step - 2) / 10f, 0, 1), Math.Clamp((MeltCloses - step) / 9f, 0, 1));
    private const int Rises = 7, EmptyBack = 7;
    /// <summary>A panel going down: how far, in parts of its height, and how visible. Six steps, one seventh each.</summary>
    public static (float Down, float Seen) SeatDown(int step) => step < 0 ? (0, 1) : step > 5 ? (1, 0) : ((step + 1) / 7f, step switch { < 3 => 1, 3 => 0.6f, 4 => 0.3f, _ => 0.1f });
    /// <summary>And one rising inside the circle: the same backwards, from two steps after it has opened.</summary>
    public static (float Down, float Seen) SeatUp(int step) => SeatDown(Rises - step);
    /// <summary>EMPTY taking the place of whoever went back to the stock: it goes down to its place, and is still right after.</summary>
    public static (float Down, float Seen) SeatEmpties(int step) => step < EmptyBack ? SeatDown(step) : (0, 1);
    public static bool SeatStill(int step) => step > Rises;
    /// <summary>How visible the panel of a fallen one is, counting from the cross: it goes in twenty steps. Measured in the original; Flynn's stays instead.</summary>
    public static float Fallen(int step) => Math.Clamp(1 - step / (float)SeatFades, 0, 1);
    /// <summary>And how visible the EMPTY text that takes its place is.</summary>
    public static float Emptied(int step) => Math.Clamp((step - SeatFades) / (float)EmptyComes, 0, 1);

    /// <summary>Like <see cref="Wave"/>, but only once: before, it stays at the start, after, it stays at the end.</summary>
    public static float Once(int step, params (float From, float To, int Steps)[] legs)
    {
        int round = -1;
        foreach (var leg in legs) round += leg.Steps + 1;
        return Wave(Math.Clamp(step, 0, round), legs);
    }

    /// <summary>Where a cycle of stretches is, which starts over from the beginning.</summary>
    public static float Wave(int step, params (float From, float To, int Steps)[] legs)
    {
        int round = 0;
        foreach (var leg in legs) round += leg.Steps + 1;
        step = (step % round + round) % round;
        foreach (var (from, to, steps) in legs)
        {
            if (step <= steps) return from + (to - from) * step / steps;
            step -= steps + 1;
        }
        return legs[^1].To;
    }

    /// <summary>The cursor, on all screens: from full to half in 20 steps, and back in 40 (0x0028A688, group 2; the same in eight other tables).</summary>
    public static float Cursor(int step) => Wave(step, (1, 0.5f, 20), (0.5f, 1, 40));

    /// <summary>The bottom screen goes dark while it is the turn of the partner, and when the candle being escorted burns out: a black that comes down in four steps, stays and goes back up. It lasts the same in both cases (measured in the original, function not found).</summary>
    public const int HushLasts = 39;
    public static float Hush(int step) => 0.507f * Math.Clamp(Math.Min(step, HushLasts + 4 - step), 0, 4) / 4;

    private static readonly int[] _strides = { 95, 65, 40, 20, 5, 0 };
    /// <summary>The partner's portrait, during the partner's turn: how far it is from its place. It comes in from the right slowing down (measured in the original) and leaves to the left by 80 points per step (motion 6 of 0x003AD98C). Null if it is not there.</summary>
    public static (int Away, float Seen)? Bust(int step) => step switch
    {
        < 5 or > HushLasts + 5 => null,
        > HushLasts => (-80 * (step - HushLasts), 1 - (step - HushLasts) / 5f),
        _ => (_strides[Math.Min(step - 5, _strides.Length - 1)], 1),
    };

    /// <summary>The light of the chosen button in a strip: it is added to its color (0x0028A688, group 1).</summary>
    public static float Lit(int step) => Wave(step, (0, 0.8f, 20), (0.8f, 0, 40));

    /// <summary>
    /// How many pixels the chosen button has risen: three in 6 steps, and back down in 9 (same group). The game counts in
    /// 4096ths and truncates: redone the same way, because like this the pixels fall on the same steps.
    /// </summary>
    public static int Lift(int step)
    {
        step = (step % 17 + 17) % 17;
        return -(step <= 6 ? step * (-3 * 4096 / 6) : -3 * 4096 + (step - 7) * (3 * 4096 / 9)) switch { var up => up + 4095 >> 12 };
    }

    /// <summary>
    /// Where the light running under the chosen row is: from 300 to -60 in 40 steps, from right to left (0x0028A688, position 8;
    /// the same in 0x0026A02C). Outside the row it is not visible.
    /// </summary>
    public static int Shine(int step) => 300 - 9 * ((step % 41 + 41) % 41);

    /// <summary>Like <see cref="Shine"/>, where the row is half as wide (0x002D931C, position 5).</summary>
    public static int ShortShine(int step) => 180 - 6 * ((step % 41 + 41) % 41);

    /// <summary>The same light in the battle lists: from 230 to 0 (0x00199A94, position 6). Its clip starts 57 pixels further left.</summary>
    public static int BattleShine(int step) => 230 - (int)(5.75f * ((step % 41 + 41) % 41));

    /// <summary>
    /// The battle buttons come in from the right, with the timing of the message windows: first their band, then one per
    /// step (0x00199A94, group 0: 320 pixels in eight steps; the offsets and the delay measured in the original). 0: it is in its place.
    /// </summary>
    public static int Enters(int step, int button) => StageChoice.Comes[Math.Clamp(step - 1 - button, 0, StageChoice.Comes.Length - 1)];

    /// <summary>After how many steps all have come in, and the first one lights up.</summary>
    public static int Entered(int buttons) => StageChoice.Comes.Length - 1 + buttons;

    /// <summary>A list row appearing: four steps, and each starts one after the one above (same table, opacity 1; delay measured).</summary>
    public static float Row(int step, int row) => Math.Clamp((step - row) / 4f, 0, 1);

    /// <summary>After how many steps the list is all visible: only then is a row shown as chosen, and the buttons respond.</summary>
    public static int Listed(int rows) => 4 + Math.Max(0, rows - 1);

    /// <summary>The frame of the chosen place in the party, in the field menu (0x0028BA60, group 2).</summary>
    public static float Seat(int step) => Wave(step, (0.5f, 1, 10), (1, 0.5f, 20));

    /// <summary>"Fusing", while waiting (0x0028C2A8, group 4). That it is this group is inferred: it is the only one on that screen that comes and goes.</summary>
    public static float Fusing(int step) => Wave(step, (0, 1, 20), (1, 0, 10));

    /// <summary>How much white is added to the targeted enemy: up in 15 steps and down in 15 (measured, function not found: it is not in these tables).</summary>
    public static float Aimed(int step) => 1 - Math.Abs((step % 30 + 30) % 30 - 15) / 15f;

    /// <summary>Which of the two drawings the mark on the targeted enemy has: sixteen steps each (0x002E8294).</summary>
    public static int Sign(int step) => (step % 32 + 32) % 32 / 16;

    /// <summary>The pose of the small figure in the turn icons: two, eight steps each (0x001F4FC4).</summary>
    public static int Pose(int step) => (step % 18 + 18) % 18 / 9;

    /// <summary>A turn icon coming in: the rhombus, the glow that grows and fades, the halo that opens, the small figure and whether it is still held in its third pose.</summary>
    public readonly record struct IconEntry(float Rhomb, float GlowScale, float Glow, float RingScale, float Ring, bool Figure, bool Still);

    /// <summary>How many steps separate one icon from the next, when a turn begins (0x001F54A8).</summary>
    public const int IconEvery = 2;

    /// <summary>
    /// The icons come in one at a time (0x00206204, 0x001F5494): the rhombus from zero in 4 steps (group 2), two steps later the glow (group 5), two more and there is
    /// the small figure, with the halo that doubles and vanishes (groups 1 and 3). Once the halo is over the figure starts to move.
    /// </summary>
    /// <param name="age">1 at the first step in which it is seen.</param>
    public static IconEntry IconEnters(int age)
    {
        int glow = age - 2, ring = age - 4;
        var (light, wide) = glow is < 1 or > 19 ? (0, 0) : (glow <= 2 ? glow / 2f : 1 - (glow - 3) / 16f, glow <= 4 ? glow / 4f : 1 + (glow - 5) / 14f);
        return new(Math.Clamp(age / 4f, 0, 1), wide, light, ring is < 1 or > 3 ? 0 : 1 + ring / 4f, ring is < 1 or > 3 ? 0 : 1 - ring / 4f, ring >= 1, ring <= 4);
    }

    /// <summary>The same between one step and the next. The figure appears and moves at whole steps.</summary>
    public static IconEntry IconEnters(double age)
    {
        int step = (int)Math.Floor(age);
        float share = (float)(age - step);
        var (a, b) = (IconEnters(step), IconEnters(step + 1));
        float Mix(float x, float y) => x + (y - x) * share;
        return a with { Rhomb = Mix(a.Rhomb, b.Rhomb), GlowScale = b.Glow > 0 ? Mix(a.GlowScale, b.GlowScale) : a.GlowScale, Glow = Mix(a.Glow, b.Glow), RingScale = a.Ring > 0 && b.Ring > 0 ? Mix(a.RingScale, b.RingScale) : a.RingScale, Ring = a.Ring > 0 ? Mix(a.Ring, b.Ring) : 0 };
    }

    /// <summary>
    /// How far out, diagonally, the ribbon with the name of whoever is acting is: it comes in in four steps, one after the first icon, and leaves the same way seven
    /// steps before the next one comes in. Measured in the original to the pixel; I did not find the function that moves it (0x001E1000 is the big band).
    /// </summary>
    public const int RibbonLeaves = 7, RibbonTakes = 4;
    public static (float X, float Y) RibbonOut(float steps) => (12.7f * Math.Clamp(steps, 0, RibbonTakes), -13f * Math.Clamp(steps, 0, RibbonTakes));

    /// <summary>
    /// At the end of a talk with the battle under way: after how many steps the menu comes back, or the other turn begins if the icons are used up, and when the strip leaves, which comes back for
    /// that. <c>OpeningMenu</c>: at the opening, from the first icon to the menu. Measured in the original with the Minotaur (encounter 8, Flynn alone); I did not find what counts them.
    /// </summary>
    public const int SceneReturns = 9, SceneTurns = 14, SceneRibbon = 4, OpeningMenu = 4;

    /// <summary>The veil over a half icon (0x001F4FC4, group 6).</summary>
    public static float HalfVeil(int step) => Wave(step, (1, 0.5f, 15), (0.5f, 1, 15));

    /// <summary>Every how many steps a half icon sends out its ring, and for how many the rhombus shows the other drawing (0x001F5CB8).</summary>
    public const int HalfRound = 32, HalfGlows = 15;

    /// <summary>
    /// The flash of an icon turning into a half one: it arrives twelve times as big, in 8 steps, and vanishes in 32 while spinning, fast at first and then
    /// slowly (0x001F4FC4, group 10; the turns in 0x001F5680). At step 14 the icon takes the look of a half one.
    /// </summary>
    public const int HalfStarts = 14;
    public static (float Scale, float Light, float Turn) HalfFlash(int step) => step is < 0 or > 37 ? default
        : (step <= 8 ? 12 - 11 * step / 8f : 1, step <= 4 ? step / 4f : 1 - (step - 5) / 32f, MathF.PI / 16 * Math.Min(step, 9) + MathF.PI / 64 * Math.Max(step - 9, 0));

    /// <summary>The ring of a half icon: it widens from 0.9 to 2 while vanishing, in 20 steps (group 11). With light 0 it is not there.</summary>
    public static (float Scale, float Light) HalfRing(int step)
    {
        int at = (step % HalfRound + HalfRound) % HalfRound - 1;
        return at is < 0 or > 20 ? (0, 0) : (0.9f + 1.1f * at / 20, 1 - at / 20f);
    }

    /// <summary>The steps between the choice and the pointer on the enemy: measured in the original.</summary>
    public const int AimWaits = 6;
    private const int TagOpens = 4;

    /// <summary>A button of the bottom strip coming back in: how much lower it is and how visible. It rises by 21 in three steps, goes down by 3 in the fourth (0x0028DA74, motion 0).</summary>
    public static (int Low, float Seen) Keyed(int step) => step <= 0 ? (18, 0) : (step >= 4 ? 0 : 18 - 7 * step, Math.Min(1, step / 4f));

    /// <summary>The same button when the strip leaves: it rises by 3 for two steps, falls and vanishes. Measured in the original after "Load complete."; how visible it is is by eye.</summary>
    public static (int Low, float Seen) Dropped(int step) => step switch { < 0 => (0, 1), < 2 => (-3, 0.75f), 2 => (4, 0.5f), 3 => (11, 0.25f), _ => (18, 0) };

    /// <summary>How much of the name plate's length is visible, from the body outwards: a quarter per step (0x003429C8).</summary>
    public static float TagShown(int step) => Math.Clamp((step + 1) / (float)TagOpens, 0, 1);

    /// <summary>The target's name plate goes down by 3 pixels and back up, in 40 steps, after the 4 in which it opens (0x00342B54, 0x003428A4).</summary>
    public static float Sway(int step) => step < 4 ? 0 : (step - 4) % 40 is var t && t < 20 ? 3 * t / 20f : 3 - 3 * (t - 20) / 20f;

    /// <summary>
    /// The mark on the body of whoever is targeted (0x00342B54), as clips of buttleup: "?" if not known, "!" if weak (unlit, if it is smirking: it would not
    /// give icons), the cross if it nulls (1), repels (3) or drains (4), grey if the attacker pierces. Otherwise a dot, red below 20% of HP.
    /// With the cross there is also the sign of what it does.
    /// </summary>
    public static (int Mark, int? Word) Aim(bool known, int kind, bool pierced, bool smirking, bool low, int step) => !known ? (115 + Sign(step), null) : kind switch
    {
        2 => ((smirking ? 122 : 113) + Sign(step), null),
        1 => ((pierced ? 124 : 117) + Sign(step), 119),
        3 => (117 + Sign(step), 120),
        4 => ((pierced ? 124 : 117) + Sign(step), 121),
        _ => (low ? 52 : 51, null),
    };

    /// <summary>The ring around whoever, with Tetrakarn or Makarakarn, would reflect the chosen hit (0x0032B72C, advances at 0x003428A4): how visible it is and by how many degrees the wedge of light is turned.</summary>
    public static (float Light, int Turn) Shield(int step) => (Math.Abs(step % 30 - 15) / 15f, step * 12 % 360);
}
