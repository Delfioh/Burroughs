using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class StagingTests
{
    private static byte[] Row(int hit, params (int Slot, string Name, short Step, short Place)[] effects)
    {
        var row = new byte[0x19C];
        foreach (var (slot, name, step, place) in effects)
        {
            Encoding.ASCII.GetBytes(name).CopyTo(row, slot * 0x16);
            BitConverter.GetBytes(step).CopyTo(row, slot * 0x16 + 16);
            BitConverter.GetBytes(place).CopyTo(row, slot * 0x16 + 18);
        }
        BitConverter.GetBytes((short)hit).CopyTo(row, 0x190);
        new byte[] { 9, 0, 2, 2, 7, 0, 0, 0, 0x13, 21, 1, 2 }.CopyTo(row, 0x160); // it gets 7 closer in two steps; what 0x13 does is not known
        return row;
    }

    /// <summary>39 pieces, as in the game: the skill in the first, the plain attacks in the last.</summary>
    private static byte[] Data()
    {
        byte[] spell = Fake.Tbcr((0x19C, Row(24, (1, "cam_zoom", 2, 11), (4, "fuoco_c", 20, 3), (5, "NOT_EFT", 24, 0)).Concat(Row(25, (4, "fuoco", 21, 5), (5, "PANEL", 23, 1))).ToArray()));
        byte[] strikes = Fake.Tbcr((0x19C, Row(14, (4, "taglio", 11, 3))), (0x19C, Row(15)), (0x19C, Row(16)), (0x19C, Row(17)), (0x19C, Row(18)), (0x19C, Row(19)));
        var parts = Enumerable.Range(0, 39).Select(i => i == 38 ? strikes : spell).ToArray();
        var to = new MemoryStream();
        var w = new BinaryWriter(to);
        w.Write("FBIN"u8); w.Write(39); w.Write(12 + 39 * 4);
        foreach (var p in parts) w.Write(p.Length);
        foreach (var p in parts) w.Write(p);
        return to.ToArray();
    }

    private static byte[] Program()
    {
        var code = new byte[0x33DC0C];
        new byte[] { 70, 0, 7, 0, 140, 7, 210, 0, 0 }.CopyTo(code, 0x33DB58); // the first three colors
        BitConverter.GetBytes((short)3).CopyTo(code, 0x335EA0 + 28 * 2); // the third falling sound, the ice one
        BitConverter.GetBytes(0x100018A).CopyTo(code, 0x335EA0 + 28 * 2 + 4);
        BitConverter.GetBytes(0.6f).CopyTo(code, 0x339960 + 12 * 3);
        BitConverter.GetBytes(0.9f).CopyTo(code, 0x339960 + 12 * 3 + 4);
        new byte[] { 12, 0, 17, 0 }.CopyTo(code, 0x339960 + 12 * 3 + 8);
        void Text(int at, string s) => Encoding.ASCII.GetBytes(s).CopyTo(code, at - 0x100000);
        Text(0x439D22, "fiamma"); // table 0, row 0
        Text(0x436028, "fuoco_c");
        int[] sounds = { 0x1000111, 5, 0x1000222, 10, 0 };
        for (int i = 0; i < 5; i++) BitConverter.GetBytes(sounds[i]).CopyTo(code, 0x336028 + 16 + i * 4);
        Text(0x43604C, "taglio");
        BitConverter.GetBytes(0x1000333).CopyTo(code, 0x33604C + 32);
        return code;
    }

    private static StagingBook Kept()
    {
        var book = StagingBook.Read(Program(), Data())!;
        using var text = new StringWriter();
        book.Save(text);
        return StagingBook.Load(new StringReader(text.ToString()));
    }

    [Fact]
    public void Each_side_has_its_own_moment_and_effects()
    {
        var book = Kept();
        var ours = book.Of("fiamma", false)!;
        Assert.Equal(24, ours.Hit);
        Assert.Equal(new[] { new StagedEffect("cam_zoom", 2, EffectPlace.Camera), new StagedEffect("fuoco_c", 20, EffectPlace.Target) }, ours.Effects);
        Assert.Equal((25, new StagedEffect("fuoco", 21, EffectPlace.TargetSeat)), (book.Of("fiamma", true)!.Hit, book.Of("fiamma", true)!.Effects.Single()));
        Assert.Null(book.Of("acqua", false));
    }

    [Fact]
    public void Who_dies_falls_after_the_blow_behind_a_veil()
    {
        var row = Row(24, (4, "fuoco_c", 20, 3), (5, "TONE", 20, 0), (6, "FILTER04", 9, 0), (12, "DEAD", 31, 0), (13, "FILTER00", 38, 0), (14, "DEAD_LEGION", 0, 1), (15, "schizzi", 37, 11));
        row[14 * 0x16 + 20] = 6;
        row[0x192] = 21;
        row[0x194] = 8;
        byte[] spell = Fake.Tbcr((0x19C, row));
        var to = new MemoryStream();
        var w = new BinaryWriter(to);
        w.Write("FBIN"u8); w.Write(1); w.Write(16); w.Write(spell.Length); w.Write(spell);
        using var text = new StringWriter();
        StagingBook.Read(Program(), to.ToArray())!.Save(text);
        var book = StagingBook.Load(new StringReader(text.ToString()));
        var s = book.Of("fiamma", false)!;
        Assert.Equal(new StagedFall(31, 0, 0), s.Falls);
        Assert.Equal(new StagedFall(20, 1, 6), s.Crumbles); // it does not say: with the last effect
        Assert.Equal(new[] { new StagedFilter(4, 9, true), new StagedFilter(0, 38, false) }, s.Filters);
        Assert.Equal((8, "fuoco_c", 20), (s.Every, s.Effects.Single().File, s.Lights));
        Assert.Equal((24, 21), (s.Hit, s.Words));
        Assert.Equal((0, 16), (s.NumberWaits(false, 6, 0), s.NumberWaits(false, 6, 2))); // one at a time: only how many it has already taken counts
        Assert.Equal((8, 14), (s.NumberWaits(true, 0, 2), s.NumberWaits(true, 6, 0))); // with the waits of mode 1 one waits for one's turn
        Assert.Equal(new StagedEffect("schizzi", 37, EffectPlace.Camera), s.Spills.Single());
        Assert.Equal(new DeathLook(0.6f, 0.9f, 12, 17, 0x18A), book.DeathOf(3));
        Assert.Equal(book.DeathOf(0), book.DeathOf(99));
    }

    [Fact]
    public void A_veil_comes_stays_and_goes()
    {
        var ice = new ScreenFilter(1, new Random(1));
        var seen = new List<float>();
        while (!ice.Over) { ice.Step(); seen.Add(ice.Alpha); }
        Assert.Equal(2 + 13 + 4, seen.Count);
        Assert.Equal(new[] { 0.5f, 0.5f }, seen.Take(2));
        Assert.Equal(new[] { 0.5f, 0.25f, 0, 0, 0, 0 }, seen.TakeLast(6)); // it goes out in quarters, but it was not full: the last steps are already at zero
        Assert.Equal((24, true), (ice.Sheets().Single().Triangles.Length, ice.Sheets().Single().Mirrored));

        var cut = new ScreenFilter(8, new Random(1));
        cut.Step();
        var sheet = cut.Sheets().Single();
        Assert.Equal((EffectBlend.Invert, 0.25f), (sheet.Blend, sheet.Triangles[0].Alpha));
        Assert.Equal((-7 * 1.0011f * 1.0011f, 1f), (sheet.Triangles[0].At.X, sheet.Triangles[0].Picture.Y), new Near());

        var bolts = new ScreenFilter(2, new Random(1));
        var first = bolts.Sheets().Single().Triangles.Select(p => p.At).ToArray();
        for (int i = 0; i < 5; i++) bolts.Step();
        var then = bolts.Sheets().Single().Triangles.Select(p => p.At).ToArray();
        Assert.Equal(first[..6], then[..6]); // the second jumps at the fifth step, the first only at the twenty-first
        Assert.NotEqual(first[6..], then[6..]);
        for (int i = 0; i < ScreenFilter.Count; i++) Assert.NotEmpty(new ScreenFilter(i, new Random(1)).Sheets());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScreenFilter(11, new Random(1)));
    }

    private sealed class Near : IEqualityComparer<(float, float)>
    {
        public bool Equals((float, float) a, (float, float) b) => MathF.Abs(a.Item1 - b.Item1) < 1e-4f && MathF.Abs(a.Item2 - b.Item2) < 1e-4f;
        public int GetHashCode((float, float) x) => 0;
    }

    [Fact]
    public void Those_who_fall_together_take_turns()
    {
        var at = new float[] { 30, -30, 0, 10, -10, 20 };
        int[] By(int mode, int by, bool horde = false, params float[] who) => new StagedFall(0, mode, by).Waits(who.Length > 0 ? who : at, horde, new Random(1));
        Assert.Equal(new int[6], By(0, 6));
        Assert.Equal(new[] { 6, 6, 0, 0, 0, 0 }, By(1, 6));
        Assert.Equal(new[] { 0, 6 }, By(1, 6, false, 5, -13));
        Assert.Equal(new[] { 6, 0, 3, 3, 0, 6 }, By(2, 3));
        Assert.Equal(new[] { 0, 6, 3, 3, 6, 0 }, By(3, 3));
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5 }, By(4, 8));
        Assert.Equal(new int[6], By(4, 8, true));
        var random = By(5, 0);
        Assert.Equal((0, 33), (random[0], random[5]));
        Assert.Equal(new[] { 0, 6, 13, 20, 26, 33 }, random.Order());
        Assert.Equal(new[] { 0 }, By(1, 6, false, 4)); // alone it waits for nobody
    }

    [Fact]
    public void The_camera_gathers_speed_and_stops_where_told()
    {
        var move = Kept().Of("fiamma", false)!.Camera.Single();
        Assert.Equal(new CameraMove(CameraMoveKind.Closer, 0, 2, 2, 7), move);
        Assert.Equal(new[] { 0, 0.2929f, 1, 1 }, new[] { 0f, 1, 2, 9 }.Select(t => MathF.Round(move.PartAt(t), 4))); // 44.4497 and 39.5 in the original
    }

    [Fact]
    public void The_camera_turns_its_eyes_without_moving()
    {
        var eye = BattleCamera.Presets[0];
        (Vector3 At, Vector3 To, float Roll) At(float step, params CameraMove[] moves) => eye.During(moves, step, new CameraAim(new Vector3(9, 4, 2)), 1);
        Assert.Equal((eye.Position, new Vector3(0, 0, -44.5f), 0f), At(3));
        var up = new CameraMove(CameraMoveKind.Gazes, 10, 5, 0, 2);
        Assert.Equal(new Vector3(0, 0, -44.5f), At(9, up).To);
        Assert.Equal(new Vector3(0, 9, -44.5f), At(12.5f, up).To);
        Assert.Equal(new Vector3(0, 2, -44.5f), At(40, up, new CameraMove(CameraMoveKind.Gazes, 20, 5, 0, 3)).To); // from where it was, to one row of the table
        var near = At(40, new CameraMove(CameraMoveKind.Closer, 0, 5, 0, 4), up);
        Assert.Equal((40.5f, new Vector3(0, 18, -44.5f)), (near.At.Z, near.To)); // whoever moves forward takes the looked-at point along

        // the breathing: one turns to the left, then sweeps to the right
        var turn = new CameraMove(CameraMoveKind.Turns, 6, 3, 2, 0, 60);
        var left = At(9, turn);
        Assert.Equal((eye.Position, -5.52f, -44.16f), (left.At, MathF.Round(left.To.X, 2), MathF.Round(left.To.Z, 2)));
        var swept = At(43, turn, new CameraMove(CameraMoveKind.Sweeps, 20, 23, 0, 7));
        Assert.Equal((eye.Position, true), (swept.At, swept.To.X > left.To.X));
    }

    [Fact]
    public void The_camera_puts_the_chest_in_the_middle_however_tall_the_boss()
    {
        var eye = BattleCamera.Presets[0];
        CameraMove centre = new(CameraMoveKind.Centers, 0, 0, 0, 0), near = new(CameraMoveKind.Closer, 0, 2, 0, 7);
        (float, float, float) At(Vector3 chest, Vector3 drift, int row = 0, bool horde = false, float step = 9)
        {
            var at = eye.During(new[] { near, centre }, step, new CameraAim(chest, row, horde), 1, drift).At;
            return (MathF.Round(at.X, 2), MathF.Round(at.Y, 2), MathF.Round(at.Z, 2));
        }
        Assert.Equal((0, 10.76f, 46.5f), At(new(0, 10.76f, 2), default, step: 0)); // measured in the original on the Centaur
        Assert.Equal((0, 10.76f, 39.5f), At(new(0, 10.76f, 2), default));
        Assert.Equal((0, 43.5f, 39.5f), At(new(0, 43.5f, 2), new(0, 35, 0))); // the push of the encounter is already there: it is not added to the chest
        Assert.Equal((5, 9, 40), At(new(5, 9, 17), default, 1)); // front row: one advances by only 3.5, and the depth is that of the gaze
        Assert.Equal((5, 9, 38), At(new(5, 9, -18), default, 2)); // at the back: one moves back, up to 76
        Assert.Equal((0, 9, 43.5f), At(new(5, 9, 2), default, 0, true));
    }

    [Fact]
    public void The_camera_stands_beside_whoever_acts()
    {
        var eye = BattleCamera.Presets[0];
        (float, float, float, double, double) From(int seat, int build, float away = 1)
        {
            var (at, to) = BattleCamera.Beside(seat, build, eye.Position, eye.Direction * BattleCamera.Gaze, away);
            to = Vector3.Normalize(to);
            return (at.X, MathF.Round(at.Y, 2), at.Z, Math.Round(Math.Asin(to.X) * 180 / Math.PI, 1), Math.Round(Math.Asin(-to.Y) * 180 / Math.PI, 1));
        }
        Assert.Equal((0, 6.3f, 44.5f, 0, 0), From(-1, 2));
        Assert.Equal((-12, 6.3f, 44.5f, 13.6, 0), From(0, 0)); // Flynn; the three that follow were measured in the original with Mokoi, Napaea and Centaur
        Assert.Equal((-6, 6.3f, 44.5f, 6.9, 0), From(1, 0));
        Assert.Equal((6, 9.3f, 44.5f, -6.9, 3.4), From(2, 2));
        Assert.Equal((12, 9.3f, 44.5f, -13.6, 3.4), From(3, 2));
        Assert.Equal(2.8f, From(1, 1).Item2); // a small one looks from lower down
        Assert.Equal(0, BattleCamera.Leaves(new[] { new CameraMove(CameraMoveKind.Closer, 0, 2, 0, 7), new CameraMove(CameraMoveKind.Centers, 0, 0, 0, 0) }, 0));
        Assert.Equal(1, BattleCamera.Leaves(new[] { new CameraMove(CameraMoveKind.Closer, 0, 2, 0, 7) }, 9));
    }

    [Fact]
    public void A_plain_strike_is_chosen_by_its_weapon_and_its_reach()
    {
        var book = Kept();
        Assert.Equal(14, book.Of(Strike.Plain, false)!.Hit);
        Assert.Equal(15, book.Of(Strike.Plain with { Reach = Reach.AllFoes }, false)!.Hit);
        Assert.Equal(19, book.Of(Strike.Plain with { Reach = Reach.RandomFoes, Style = 1 }, false)!.Hit);
        Assert.Equal(14, book.Of(Strike.Plain with { Style = 9 }, false)!.Hit); // a row that does not exist: the first one counts
    }

    [Fact]
    public void An_effect_brings_its_sounds()
    {
        var book = Kept();
        Assert.Equal(new EffectSounds(0x111, 5, 0x222, 10, 0), book.SoundsOf("fuoco_c"));
        Assert.Equal(0x333, book.SoundsOf("taglio").Hit);
        Assert.Equal(default, book.SoundsOf("ignoto"));
    }

    [Fact]
    public void A_flash_runs_through_three_hues_and_goes_out()
    {
        var book = Kept();
        Assert.Equal(new SeatFlash(23, 1), book.Of("fiamma", true)!.Flash);
        Assert.Null(book.Of("fiamma", false)!.Flash);
        Assert.Equal(new[] { (70, 0, 7), (60, 20, 7), (0, 140, 7), (30, 120, 6), (210, 0, 0), (30, 0, 0), (0, 0, 0) }, new[] { 0, 1, 7, 8, 14, 20, 21 }.Select(s => book.FlashAt(1, s)));
        Assert.Equal((0, 0, 0), book.FlashAt(3, 5)); // empty row
    }

    [Fact]
    public void Another_version_of_the_game_is_refused() => Assert.Null(StagingBook.Read(new byte[0x33A000], Data()));
}
