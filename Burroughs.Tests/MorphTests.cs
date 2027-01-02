using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class MorphTests
{
    private const int Side = 128;

    /// <summary>A 40 by 8 bar, half red and half blue, rotated by a given amount around the center of a 48 clip.</summary>
    private static void Bar(byte[] to, int left, double turn)
    {
        for (int y = 0; y < 48; y++)
            for (int x = 0; x < 48; x++)
            {
                double u = x - 23.5, v = y - 23.5, along = u * Math.Cos(turn) + v * Math.Sin(turn), across = v * Math.Cos(turn) - u * Math.Sin(turn);
                if (Math.Abs(along) > 20 || Math.Abs(across) > 4) continue;
                int at = (y * Side + left + x) * 4;
                (to[at + (along < 0 ? 0 : 2)], to[at + 3]) = (255, 255);
            }
    }

    private static NkdwPart Part(int u, int layer = 0) => new(100, 50, 48, 48, u, 0, 48, 48, 0, 100, layer, false);

    [Fact]
    public void A_turned_arm_bends_as_far_as_it_has_got()
    {
        var dots = new byte[Side * Side * 4];
        Bar(dots, 0, 0); Bar(dots, 64, 0.5);
        var step = NkdwFile.Pair(new[] { Part(0) }, new[] { Part(64) }, dots, Side, Side);
        Assert.Equal(0, step.To[0]);
        var (there, _) = Assert.NotNull(step.Ways[0]);
        // in the middle of the right piece: toward the tip the colors are all the same and the exact place cannot be known
        int i = (int)Math.Round(35.5 / 48 * (there.Across - 1)), j = (there.Down - 1) / 2, n = j * there.Across + i;
        double x = i * 48.0 / (there.Across - 1) - 23.5, y = j * 48.0 / (there.Down - 1) - 23.5;
        Assert.InRange(there.X[n] - (x * Math.Cos(0.5) - y * Math.Sin(0.5) - x), -2, 2);
        Assert.InRange(there.Y[n] - (x * Math.Sin(0.5) + y * Math.Cos(0.5) - y), -2, 2);
    }

    [Fact]
    public void The_layer_alone_does_not_tell_who_is_who()
    {
        var dots = new byte[Side * Side * 4];
        Bar(dots, 0, 0); Bar(dots, 64, 0.3);
        // in the second pose the layers are swapped, but one keeps its drawing
        var (still, moved) = (Part(0) with { X = 300 }, Part(0));
        var step = NkdwFile.Pair(new[] { still with { Layer = 1 }, moved with { Layer = 2 } }, new[] { Part(64, 1), still with { Layer = 2 } }, dots, Side, Side);
        Assert.Equal(new[] { 1, 0 }, step.To);
        Assert.Null(step.Ways[0]);
        Assert.NotNull(step.Ways[1]);
    }

    [Fact]
    public void In_the_middle_both_drawings_are_bent_and_at_the_ends_they_are_not()
    {
        var dots = new byte[Side * Side * 4];
        Bar(dots, 0, 0); Bar(dots, 64, 0.5);
        NkdwPart[] old = { Part(0) }, next = { Part(64) };
        var step = NkdwFile.Pair(old, next, dots, Side, Side);
        var parts = new List<NkdwPart>();
        NkdwFile.Tween(default, default, old, next, 0, parts, step);
        Assert.Equal(old, parts);
        parts.Clear();
        NkdwFile.Tween(default, default, old, next, 0.5f, parts, step);
        Assert.Equal(new[] { 0.5f, 0.5f }, parts.Select(p => p.Bent));
        Assert.All(parts, p => Assert.NotNull(p.Bend));
        Assert.Equal(100, parts[0].Alpha); // until the new one covers it, the old one is fully visible
    }

    [Fact]
    public void The_turn_band_matches_the_game_on_whole_steps()
    {
        for (int step = -1; step < 60; step++) Assert.Equal(Banners.BandAt(step), Banners.BandBetween(step, 0));
        Assert.Equal(200, Banners.BandBetween(10, 0.5f).Value.Words.Shift); // the words arrive all at once
        Assert.InRange(Banners.BandBetween(3, 0.5f).Value.Height, Banners.BandAt(3).Value.Height + 0.01f, Banners.BandAt(4).Value.Height - 0.01f);
    }

    /// <summary>A figure of two poses, as it is in the file: 40 bytes of header, one texture, the pieces, the poses, two keys and one animation.</summary>
    private static NkdwFile Figure(params NkdwPart[][] poses)
    {
        var (to, count) = (new List<byte>(), poses.Sum(p => p.Length));
        void Short(int v) { to.Add((byte)v); to.Add((byte)(v >> 8)); }
        to.AddRange("NKDW"u8.ToArray()); Short(1); Short(poses.Length); Short(count); Short(0); Short(poses.Length); Short(1);
        while (to.Count < 40 + 32) to.Add(0);
        foreach (var p in poses.SelectMany(p => p))
        {
            foreach (float v in new[] { p.X, p.Y, p.Width, p.Height, p.U, p.V, p.SourceWidth, p.SourceHeight }) to.AddRange(BitConverter.GetBytes(v));
            Short(0); to.Add((byte)p.Alpha); to.Add((byte)p.Layer); to.AddRange(new byte[4]);
        }
        for (int i = 0, at = 0; i < poses.Length; at += poses[i++].Length) { Short(at); Short(poses[i].Length); }
        for (int i = 0; i < poses.Length; i++) { Short(i); Short(0); Short(i * 10); Short(0); foreach (float v in new[] { 0f, 0, 100, 100 }) to.AddRange(BitConverter.GetBytes(v)); }
        Short(0); Short(poses.Length);
        return NkdwFile.Parse(to.ToArray());
    }

    private static NkdwPart Tile(float x, float y, float w, float h, int u, int v, int layer = 3) => new(x, y, w, h, u, v, w, h, 0, 100, layer, false);

    [Fact]
    public void A_body_cut_in_tiles_becomes_one_piece_whose_margin_is_empty_except_where_another_begins()
    {
        var dots = new byte[Side * Side * 4];
        new Random(7).NextBytes(dots);
        // above, two tiles that are side by side in the picture too; below, one that is elsewhere; then a hand of another layer that touches them
        var file = Figure(new[] { Tile(10, 20, 30, 40, 0, 0), Tile(40, 20, 20, 40, 30, 0), Tile(10, 60, 50, 10, 64, 64), Tile(60, 20, 8, 8, 100, 0, 4) });
        var (whole, to, width, height) = NkdwJoin.Join(file, dots, Side, Side);
        var (body, hand) = (whole.Poses[0][0], whole.Poses[0][1]);
        Assert.Equal(2, whole.Poses[0].Length);
        Assert.Equal((10f, 20f, 50f, 50f, 50f, 50f), (body.X, body.Y, body.Width, body.Height, body.SourceWidth, body.SourceHeight));
        Assert.Equal((60f, 8f, 4), (hand.X, hand.Width, hand.Layer));
        uint Was(int u, int v) => BitConverter.ToUInt32(dots, (v * Side + u) * 4);
        uint Is(NkdwPart p, int x, int y) => BitConverter.ToUInt32(to, (((int)p.V + y) * width + (int)p.U + x) * 4);
        Assert.Equal((Was(29, 5), Was(30, 5), Was(64, 64), Was(113, 73), Was(107, 7)), (Is(body, 29, 5), Is(body, 30, 5), Is(body, 0, 40), Is(body, 49, 49), Is(hand, 7, 7)));
        for (int i = -1; i <= 50; i++) Assert.Equal((0u, 0u, 0u, i is >= 0 and < 8 ? Is(hand, 0, i) : 0u), (Is(body, i, -1), Is(body, i, 50), Is(body, -1, i), Is(body, 50, i)));
        for (int i = 0; i < 8; i++) Assert.Equal((Is(body, 49, i), 0u), (Is(hand, -1, i), Is(hand, 8, i)));
    }

    /// <summary>A wing with a step in its lower edge: the one below begins at the step, inside the rectangle of the other, and may stick out there all the same.</summary>
    [Fact]
    public void Pieces_that_touch_at_a_step_know_it()
    {
        var dots = new byte[Side * Side * 4];
        for (int y = 0; y < 40; y++)
            for (int x = 0; x < 60; x++) BitConverter.TryWriteBytes(dots.AsSpan((y * Side + x) * 4), 0xFF00FF00 + (uint)y);
        // the upper one is 20 wide and 10 high, with 8 points more on its right half; the lower one begins where its left half ends
        var file = Figure(new[] { Tile(10, 30, 10, 20, 40, 0, 1), Tile(10, 20, 20, 10, 0, 0, 2), Tile(20, 30, 10, 8, 10, 10, 2) });
        var pose = NkdwJoin.Join(file, dots, Side, Side).File.Poses[0];
        Assert.Equal(2, pose.Length);
        Assert.True(pose[0].Meets.HasFlag(NkdwSides.Top));
        Assert.Equal(pose[0].Y - 1, pose[0].Reaching(1).Y);
    }

    /// <summary>A wing behind a head, cut along a slant: the one below goes on for two points, and only where the other hides it.</summary>
    [Fact]
    public void The_piece_below_goes_on_a_little_under_the_one_above()
    {
        var dots = new byte[Side * Side * 4];
        void Dot(int u, int v, uint color) => BitConverter.TryWriteBytes(dots.AsSpan((v * Side + u) * 4), color);
        for (int y = 0; y < 20; y++)
            for (int x = 0; x < 20; x++)
                if (x < y) Dot(x, y, 0xFF0000FF); else if (y < 15) Dot(x + 40, y, 0xFF00FF00); // below the fifteenth row nobody covers
        var file = Figure(new[] { Tile(10, 20, 20, 20, 0, 0, 3), Tile(10, 20, 20, 20, 40, 0, 4) });
        var (whole, to, width, _) = NkdwJoin.Join(file, dots, Side, Side);
        var (below, above) = (whole.Poses[0][0], whole.Poses[0][1]);
        uint Is(NkdwPart p, int x, int y) => BitConverter.ToUInt32(to, (((int)p.V + y) * width + (int)p.U + x) * 4);
        Assert.Equal((0xFF0000FFu, 0xFF0000FFu, 0xFF0000FFu, 0u), (Is(below, 9, 10), Is(below, 10, 10), Is(below, 13, 10), Is(below, 14, 10)));
        Assert.Equal((0xFF0000FFu, 0u), (Is(below, 15, 16), Is(below, 16, 16)));
        Assert.Equal((0u, 0xFF00FF00u), (Is(above, 9, 10), Is(above, 10, 10))); // the one above stays as it was
    }

    /// <summary>A body that fades toward the ground is cut in bands, each with its own transparency: they bend together all the same.</summary>
    [Fact]
    public void Bands_that_fade_one_after_the_other_become_one_piece()
    {
        var dots = new byte[Side * Side * 4];
        Array.Fill(dots, (byte)200);
        var file = Figure(new[] { Tile(0, 0, 20, 10, 0, 0) with { Alpha = 80 }, Tile(0, 10, 20, 10, 0, 10) with { Alpha = 40 } });
        var (whole, to, width, _) = NkdwJoin.Join(file, dots, Side, Side);
        var body = Assert.Single(whole.Poses[0]);
        Assert.Equal((20f, 80), (body.Height, body.Alpha));
        int Alpha(int y) => to[(((int)body.V + y) * width + (int)body.U) * 4 + 3];
        Assert.Equal((200, 200, 100, 100), (Alpha(0), Alpha(9), Alpha(10), Alpha(19)));
    }

    [Fact]
    public void Tiles_cut_elsewhere_in_the_next_pose_still_move_as_one()
    {
        var dots = new byte[Side * Side * 4];
        for (int y = 0; y < 48; y++) for (int x = 0; x < 48; x++) for (int k = 0; k < 2; k++)
            { int at = (y * Side + x + k * 64) * 4; (dots[at], dots[at + 1], dots[at + 2], dots[at + 3]) = ((byte)(x * 5), (byte)(y * 5), (byte)((x / 8 + y / 8) % 2 * 200), 255); }
        var file = Figure(new[] { Tile(0, 0, 24, 48, 0, 0), Tile(24, 0, 24, 48, 24, 0) }, new[] { Tile(3, 0, 30, 48, 64, 0), Tile(33, 0, 18, 48, 94, 0) });
        var (whole, to, width, height) = NkdwJoin.Join(file, dots, Side, Side);
        var step = NkdwFile.Pair(whole.Poses[0], whole.Poses[1], to, width, height);
        Assert.Equal(new[] { 0 }, step.To);
        Assert.NotNull(step.Ways[0]);
    }

    [Fact]
    public void A_swapped_piece_goes_along_with_what_is_under_it()
    {
        var dots = new byte[Side * Side * 4];
        new Random(3).NextBytes(dots);
        NkdwPart body = Tile(0, 0, 40, 40, 0, 0, 1), jewel = Tile(10, 10, 8, 8, 64, 0, 2), other = Tile(10, 14, 8, 8, 64, 64, 2);
        var (old, next) = (new[] { body, jewel }, new[] { body with { Y = 4 }, other });
        var step = NkdwFile.Pair(old, next, dots, Side, Side);
        Assert.Equal((0f, 4f), step.Out[1]);
        var parts = new List<NkdwPart>();
        NkdwFile.Tween(default, default, old, next, 0.25f, parts, step);
        Assert.Equal(new[] { 1f, 11f }, parts.Select(p => p.Y));
        parts.Clear();
        NkdwFile.Tween(default, default, old, next, 0.75f, parts, step);
        Assert.Equal(new[] { 3f, 13f, 13f }, parts.Select(p => p.Y));
    }

    /// <summary>An arm that bends above a leg that only slides, in another layer: where they touch they stay together halfway.</summary>
    [Fact]
    public void Pieces_of_different_layers_that_touch_do_not_part_halfway()
    {
        var dots = new byte[Side * Side * 4];
        for (int y = 0; y < 48; y++) for (int x = 0; x < 48; x++) foreach (int left in new[] { 0, 64 })
        {
            int at = (y * Side + left + x) * 4;
            (dots[at], dots[at + 1], dots[at + 3]) = ((byte)(x * 5), (byte)((left == 0 ? y : Math.Max(0, y - 3)) * 5), 255); // the second is drawn three points lower
            int low = ((y + 64) * Side + x) * 4;
            (dots[low + 2], dots[low + 3]) = (255, 255);
        }
        var leg = new NkdwPart(100, 98, 48, 48, 0, 64, 48, 48, 0, 100, 1, false);
        var step = NkdwFile.Pair(new[] { Part(0), leg }, new[] { Part(64), leg with { X = 104 } }, dots, Side, Side);
        var (there, back) = Assert.NotNull(step.Ways[0]);
        for (int i = 0; i < there.Across; i++)
        {
            int n = (there.Down - 1) * there.Across + i;
            Assert.InRange(there.X[n], 3.5, 4.5); Assert.InRange(there.Y[n], -0.5, 0.5);
            Assert.InRange(back.X[n], -4.5, -3.5); Assert.InRange(back.Y[n], -0.5, 0.5);
        }
    }

    [Fact]
    public void On_the_move_a_piece_sticks_out_only_where_another_begins()
    {
        var piece = new NkdwPart(10, 20, 30, 40, 5, 6, 60, 40, 0, 100, 1, false);
        Assert.Equal(piece, piece.Reaching(1));
        var longer = (piece with { Meets = NkdwSides.Right | NkdwSides.Top }).Reaching(1);
        Assert.Equal((10f, 19f, 31f, 41f), (longer.X, longer.Y, longer.Width, longer.Height));
        Assert.Equal((5f, 5f, 62f, 41f), (longer.U, longer.V, longer.SourceWidth, longer.SourceHeight));
    }
}
