using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Hordes: made-up formations, shaped like the real ones.</summary>
public class HordeTests
{
    private static byte[] File(int version, params (int Art, float X, float Y, float Z, int Row, int Column)[] all)
    {
        int head = (version >= 1300 ? 0xF0 : 0xD8) + (version >= 1100 ? 4 : 0);
        using var to = new MemoryStream();
        using var w = new BinaryWriter(to);
        w.Write("GRAE"u8); w.Write(System.Text.Encoding.ASCII.GetBytes(version.ToString("0000")));
        w.Write((ushort)16); w.Write((ushort)1); w.Write(head + all.Length * 32);
        w.Write(new byte[head]);
        foreach (var f in all)
        {
            w.Write(f.Art); w.Write(7); w.Write(0x336699FFu); w.Write(0.5f); // the opacity is the first byte
            w.Write(f.X); w.Write(f.Y); w.Write(f.Z); w.Write((ushort)f.Row); w.Write((ushort)f.Column);
        }
        return to.ToArray();
    }

    [Fact]
    public void Every_figure_has_its_place()
    {
        var all = Horde.Parse(File(1300, (12, 3, 9, -10, 1, 2), (13, -3, 9, 0, 0, 0)), 15);
        Assert.Equal(new[] { 12, 13 }, all.Select(f => f.Art));
        Assert.Equal(new Vector3(3, 0, 5), all[0].At);
        Assert.Equal((1, 2, 0.5f), (all[0].Row, all[0].Column, all[0].Scale));
        Assert.Equal(new Vector3(0x33, 0x66, 0x99) / 255, all[0].Shade);
        var tall = File(1300, (12, 3, 9, -10, 1, 2));
        BitConverter.GetBytes(4.5f).CopyTo(tall, 16 + 4);
        Assert.Equal(new Vector3(0, 4.5f, 15), Horde.Middle(tall, 15));
        Assert.Null(Horde.Middle(File(1200, (12, 3, 9, -10, 1, 2))));
        Assert.Equal(9, Horde.Parse(File(1000, (12, 3, 9, -10, 1, 2)))[0].At.Y); // in the old versions the height counts
    }

    [Fact]
    public void A_broken_file_is_refused()
    {
        var good = File(1300, (12, 3, 0, 0, 0, 0));
        Assert.Throws<InvalidDataException>(() => Horde.Parse(good.AsSpan(0, good.Length - 1)));
        good[10] = 2;
        Assert.Throws<InvalidDataException>(() => Horde.Parse(good));
    }

    [Fact]
    public void The_far_ones_leave_first()
    {
        // the second row is seven units back: counting the row it is at three, so closer than the one at five
        var all = Horde.Parse(File(1300, (1, 0, 0, 0, 0, 0), (1, 20, 0, 0, 0, 1), (1, 0, 0, -7, 1, 0), (1, -5, 0, 0, 0, 2)));
        Assert.Equal(new[] { 1, 3, 2, 0 }, Horde.Leaving(all));
    }

    /// <summary>The DDS Horde as it is in the file and as it is on the field, read in the original while running.</summary>
    [Fact]
    public void The_leader_steps_in_front_and_leaves_last()
    {
        var file = Horde.Parse(File(1300, (1, 17, 0, -20, 2, 2), (2, 0, 0, -20, 2, 1), (3, -17, 0, -20, 2, 0), (4, 19, 0, -10, 1, 3), (5, 7, 0, -10, 1, 2), (6, -7, 0, -10, 1, 1),
            (7, -19, 0, -10, 1, 0), (8, 19, 0, 0, 0, 2), (9, 0, 0, 0, 0, 1), (10, -19, 0, 0, 0, 0)));
        var field = Horde.Lined(file);
        Assert.Equal(new[] { 9, 2, 3, 4, 5, 6, 7, 1, 8, 10 }, field.Select(f => f.Art));
        Assert.Equal(new[] { 2, 3, 6, 8, 9 }, Horde.Leaving(field).Take(5).OrderBy(i => i)); // the ones it has lost with HP 263 out of 680
        Assert.Equal(0, Horde.Leaving(field)[^1]);
    }

    /// <summary>First the one in the middle; a row behind counts as ten units more (0x0019D6CC).</summary>
    [Fact]
    public void A_horde_comes_from_the_middle_out()
    {
        HordeFigure At(float x, float z, int row) => new(0, Vector3.One, 1, new Vector3(x, 0, z), row, 0);
        Assert.Equal(new[] { 1, 2, 0, 3 }, Horde.Coming(new[] { At(-6, 0, 0), At(1, 0, 0), At(-3, 0, 0), At(0, -2, 1) }));
    }

    /// <summary>The hits seen in the original, with seven and with eighteen figures.</summary>
    [Theory]
    [InlineData(7, 625, 6)] [InlineData(7, 590, 5)] [InlineData(7, 495, 4)] [InlineData(7, 300, 3)] [InlineData(7, 4, 3)]
    [InlineData(18, 819, 17)] [InlineData(18, 749, 15)] [InlineData(18, 719, 15)] [InlineData(18, 689, 14)] [InlineData(18, 619, 12)]
    [InlineData(18, 569, 11)] [InlineData(18, 449, 9)] [InlineData(18, 319, 6)] [InlineData(18, 219, 4)] [InlineData(18, 29, 3)]
    [InlineData(18, 1000, 18)] [InlineData(18, 0, 0)] [InlineData(2, 10, 2)]
    public void A_wounded_horde_thins_out(int figures, int hp, int left) => Assert.Equal(left, Horde.Left(figures, hp, 1000));

    /// <summary>Whoever is not in the table says nothing: -1 is what the script expects (0x00312880).</summary>
    [Fact]
    public void A_horde_has_a_line_for_every_occasion()
    {
        byte[] Row(params int[] all) => all.SelectMany(v => BitConverter.GetBytes((ushort)v)).ToArray();
        var talk = new HordeTalk(TbcrFile.Parse(Fake.Tbcr((12, Row(0, 0, 1, 2, 3, 0).Concat(Row(686, 10, 11, 12, 13, 0)).ToArray()))));
        Assert.Equal(new[] { 10, 11, 12, 13 }, Enum.GetValues<HordeWord>().Select(w => talk.Line(686, (int)w)));
        Assert.Equal((-1, -1, -1), (talk.Line(0, 0), talk.Line(5, 0), talk.Line(686, 4)));
        Assert.Equal(Enum.GetValues<HordeWord>().Length, HordeTalk.Procedures.Length);
    }
}
