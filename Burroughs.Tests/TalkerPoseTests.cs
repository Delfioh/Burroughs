using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Numerics;
using Burroughs.Events;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class TalkerPoseTests
{
    private static readonly MotionPack.Spot Small = new(0x00100010, 24, 24, 12, 28 * 7);

    /// <summary>Three fake motions: appearing, fading out, floating.</summary>
    private static byte[] Pack()
    {
        var d = new byte[Small.Size];
        void S(int at, params short[] v) { for (int i = 0; i < v.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(at + i * 2), v[i]); }
        void F(int at, float a, float b, short steps) { BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(at), a); BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(at + 4), b); S(at + 8, steps); }
        S(0, 0, 0, 0, 4, 2); S(12, 0, 4, 0, 0, 2);
        F(24, 0, 1, 2); F(36, 1, 0, 2); F(48, 1, 2, 2);
        int row = 60;
        void Beat(int place, int seen, int scale)
        {
            BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(row), place);
            BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(row + 12), seen);
            BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(row + 20), scale);
            row += 28;
        }
        Beat(-3, 0, -3); Beat(-1, -1, -1);
        Beat(-3, 1, -3); Beat(-1, -1, -1);
        Beat(0, -3, -3); Beat(1, -3, -3); Beat(-2, -3, -3);
        return d;
    }

    private static byte[] Whole()
    {
        var d = Pack();
        var more = new byte[d.Length + 28];
        d.CopyTo(more, 0);
        more.AsSpan(d.Length).Fill(0xFF);
        return more;
    }
    private static readonly MotionPack.Spot Spot = Small with { Beats = 28 * 8 };

    [Fact]
    public void A_pack_is_cut_out_of_the_program_only_if_it_is_there()
    {
        var code = new byte[0x10 + Spot.Size];
        Whole().CopyTo(code, 0x10);
        Assert.Equal(Whole(), MotionPack.Cut(code, Spot));
        Assert.Equal(3, MotionPack.Parse(Whole(), Spot).Moves.Length);
        BinaryPrimitives.WriteInt32LittleEndian(code.AsSpan(0x10 + 60 + 12), 99);
        Assert.Null(MotionPack.Cut(code, Spot));
        Assert.Null(MotionPack.Cut(new byte[8], Spot));
        Assert.Throws<InvalidDataException>(() => MotionPack.Parse(new byte[8], Spot));
    }

    [Fact]
    public void Whoever_talks_appears_then_floats_and_fades_alone()
    {
        var pose = new TalkerPose(0, 1, Sheet(), MotionPack.Parse(Whole(), Spot), _ => 0);
        float Seen() => pose.Pieces().Single().Seen;
        float Down() => pose.Pieces().Single().At.Y;
        Assert.Equal(0, Seen());
        for (int i = 0; i < 3; i++) pose.Step(); // two for the way, and one to notice it has arrived
        Assert.True(pose.Here);
        Assert.Equal(1, Seen());
        var path = Enumerable.Range(0, 7).Select(_ => { pose.Step(); return Down(); }).ToArray();
        Assert.Equal(new float[] { 2, 4, 4, 2, 0, 0, 2 }, path);
        pose.Leaves();
        for (int i = 0; i < 2; i++) pose.Step();
        Assert.Equal(0, Seen());
        Assert.False(pose.Here);
    }

    /// <summary>0x002BEF70: four pixels in three steps are 1.33, 2.67 and 4, but they are drawn at 1, 2 and 4; going back at 2, 1 and 0.</summary>
    [Fact]
    public void Whoever_floats_moves_by_whole_points()
    {
        var d = Whole();
        d[8] = 3; d[20] = 3; // the steps of the two position legs
        var move = new SpriteMover(MotionPack.Parse(d, Spot));
        move.Plays(2);
        Assert.Equal(new float[] { 1, 2, 4, 4, 2, 1, 0 }, Enumerable.Range(0, 7).Select(_ => { move.Step(); return move.At.Y; }).ToArray());
    }

    /// <summary>A single drawing, without pieces.</summary>
    private static SpriteTable Sheet() => new();
}
