using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class FormatTests
{
    private static NkdwPart Piece(int layer, float x, float u, int alpha = 100) => new(x, 0, 10, 10, u, 0, 10, 10, 0, alpha, layer, false);

    /// <summary>Between two poses: whoever keeps the drawing moves; whoever is redrawn is swapped, and in between one of the two is always whole.</summary>
    [Fact]
    public void Between_two_poses_the_pieces_move_and_the_redrawn_ones_trade_places()
    {
        var (from, to) = (new NkdwKey(0, 0, 0, 0, 100, 100), new NkdwKey(1, 10, 4, 0, 100, 120));
        NkdwPart[] old = { Piece(0, 0, 0), Piece(1, 50, 20), Piece(2, 80, 40) }, next = { Piece(0, 8, 0), Piece(1, 52, 60), Piece(3, 90, 70) };
        (NkdwKey Key, List<NkdwPart> Parts) At(float t) { var parts = new List<NkdwPart>(); return (NkdwFile.Tween(from, to, old, next, t, parts), parts); }

        Assert.Equal(from, At(0).Key);
        Assert.Equal(old, At(0).Parts);
        Assert.Equal((2f, 110f), (At(0.5f).Key.X, At(0.5f).Key.ScaleY));
        Assert.Equal(4, At(0.5f).Parts[0].X);
        Assert.Equal(new[] { 0f, 20, 40 }, At(0.4f).Parts.Select(p => p.U)); // the redrawn one has not entered yet
        for (float t = 0.02f; t < 1; t += 0.02f) Assert.Equal(100, At(t).Parts.Where(p => p.Layer == 1).Max(p => p.Alpha));
        Assert.InRange(At(0.99f).Parts.Single(p => p.Layer == 2).Alpha, 0, 5);
        Assert.InRange(At(0.99f).Parts.Single(p => p.Layer == 3).Alpha, 95, 100);
    }

    /// <summary>A same drawing put back much farther away does not cross the screen.</summary>
    [Fact]
    public void A_piece_put_back_far_away_does_not_fly_there()
    {
        var parts = new List<NkdwPart>();
        NkdwFile.Tween(new(0, 0, 0, 0, 100, 100), new(1, 10, 0, 0, 100, 100), new[] { Piece(0, 0, 0) }, new[] { Piece(0, 100, 0) }, 0.6f, parts);
        Assert.Equal(new[] { 0f, 100 }, parts.Select(p => p.X));
    }

    [Fact]
    public void ITestiSonoInShiftJis() => Assert.Equal("5％", GameTables.TextOf(new byte[] { 0x35, 0x81, 0x93, 0, 0x41 }));

    [Fact]
    public void TbcrDivideLeRighe()
    {
        var file = TbcrFile.Parse(Fake.Tbcr((4, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }), (3, new byte[] { 9, 10, 11 })));
        Assert.Equal(2, file.Tables.Count);
        Assert.Equal((4, 2, 0), (file.Tables[0].RowSize, file.Tables[0].RowCount, file.Tables[0].Leftover));
        Assert.Equal(new byte[] { 5, 6, 7, 8 }, file.Tables[0].Row(1).ToArray());
        Assert.Equal(new byte[] { 9, 10, 11 }, file.Tables[1].Row(0).ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(() => file.Tables[1].Row(1).ToArray());
    }

    [Fact]
    public void FileTagliatiDannoSempreInvalidData()
    {
        var tbb = Fake.Tbcr((4, new byte[8]), (3, new byte[3]));
        for (int n = 0; n < tbb.Length; n++) Assert.Throws<InvalidDataException>(() => TbcrFile.Parse(tbb[..n]));
        var bf = Fake.Flw0("main", (Op.PushI, 0, 7), (Op.Comm, 3, 0), (Op.End, 0, 0));
        for (int n = 0; n < bf.Length; n++) Assert.Throws<InvalidDataException>(() => Flw0File.Parse(bf[..n]));
        var enemy = Fake.Nkdw("en001");
        for (int n = 0; n < enemy.Length; n++) Assert.Throws<InvalidDataException>(() => NkdwFile.Parse(enemy.AsSpan(0, n)));
        var map = Fake.Map4();
        for (int n = 0; n < map.Length; n++) Assert.Throws<InvalidDataException>(() => Map4File.Parse(map.AsSpan(0, n)));
    }

    [Fact]
    public void FileACasoNonFannoAltriErrori()
    {
        var rng = new Random(4);
        foreach (var good in new[] { Fake.Tbcr((4, new byte[8])), Fake.Flw0("main", (Op.PushF, 0, 1), (Op.Comm, 3, 0)), Fake.Nkdw("en001"), Fake.Map4() })
            for (int i = 0; i < 20000; i++)
            {
                var bad = (byte[])good.Clone();
                for (int k = 0; k < 3; k++) bad[rng.Next(bad.Length)] = (byte)rng.Next(256);
                try
                {
                    if (TbcrFile.IsTbcr(good)) TbcrFile.Parse(bad);
                    else if (NkdwFile.IsNkdw(good)) NkdwFile.Parse(bad);
                    else if (Map4File.IsMap4(good)) Map4File.Parse(bad);
                    else Flw0File.Parse(bad);
                }
                catch (InvalidDataException) { }
            }
    }

    [Fact]
    public void ScriptConValoriLunghi()
    {
        // The value of PushI looks like a Comm instruction: it must not be counted.
        var script = Flw0File.Parse(Fake.Flw0("main", (Op.PushI, 0, 0x00050008), (Op.Comm, 12, 0), (Op.PushIS, 9, 0), (Op.End, 0, 0)));
        Assert.Equal("main", script.Procedures.Single().Name);
        Assert.Equal(new[] { Op.PushI, Op.Comm, Op.PushIS, Op.End }, script.Code.Select(i => i.Op));
        Assert.Equal(new[] { 0, 2, 3, 4 }, script.Code.Select(i => i.Index));
        Assert.Equal(0x00050008u, script.Code[0].Wide);
        var census = new ScriptCensus();
        census.Add(script);
        Assert.Equal(12, census.Calls.Keys.Single());
    }

    [Fact]
    public void ScriptBigEndian()
    {
        var little = Fake.Flw0("m", (Op.PushI, 0, 7), (Op.Comm, 300, 0));
        var big = (byte[])little.Clone();
        Swap(big, 0, 8, 4); Swap(big, 12, 20, 4);
        Swap(big, 32, 32 + 5 * 16, 4);
        int labels = 32 + 5 * 16;
        Swap(big, labels + 24, labels + 32, 4);
        Swap(big, labels + 32, labels + 36, 2); Swap(big, labels + 36, labels + 40, 4); Swap(big, labels + 40, big.Length, 2);
        var script = Flw0File.Parse(big);
        Assert.True(script.BigEndian);
        Assert.Equal((7u, (ushort)300), (script.Code[0].Wide, script.Code[1].Operand));

        static void Swap(byte[] b, int from, int to, int size) { for (int i = from; i < to; i += size) Array.Reverse(b, i, size); }
    }

    [Fact]
    public void CensimentoOrdinaIlLavoro()
    {
        var census = new ScriptCensus();
        foreach (var commands in new[] { new[] { 1, 2, 3 }, new[] { 1 }, new[] { 1, 2 }, new[] { 9, 8, 7, 6 }, Array.Empty<int>() })
            census.Add(Flw0File.Parse(Fake.Flw0("p", commands.Select(c => (Op.Comm, (ushort)c, 0u)).ToArray())));
        Assert.Equal(new[] { (0, 1), (1, 2), (2, 3), (3, 4), (7, 5) }, census.Path());
        Assert.Equal((1, 3, 3), census.ByUse().First());
    }

    [Fact]
    public void NemicoConPoseETempi()
    {
        var enemy = NkdwFile.Parse(Fake.Nkdw("en001"));
        Assert.Equal("en001", enemy.Textures.Single());
        Assert.Equal((128, 143), enemy.Ground);
        var shadow = enemy.Poses[0].Single();
        Assert.True(shadow.Shadow);
        Assert.Equal((10f, -20f, 40, 0), (shadow.X, shadow.Y, shadow.Alpha, shadow.Layer));
        Assert.False(enemy.Poses[1].Single().Shadow);
        // 1 up to 10, 0 up to 30, and at 30 it starts over.
        Assert.Equal(new[] { 1, 1, 0, 0, 1, 0 }, new[] { 0, 9.9, 10, 29.9, 30, 41 }.Select(t => enemy.At(0, t).Pose));
    }

    [Fact]
    public void CollisioniConTriangoli()
    {
        var map = Map4File.Parse(Fake.Map4());
        Assert.Equal(new[] { true, false }, map.Floors.Select(f => f.IsTriangle));
        Assert.Equal((0, 1, 4, 4), (map.Walls[0].A, map.Walls[0].B, map.Walls[0].C, map.Walls[0].D));
        Assert.Equal(1f, map.Normals[map.Floors[0].Normal].Y);
        Assert.Equal(0x101u, map.Floors[1].Flags);
    }

    [Fact]
    public void NomiEGruppi()
    {
        var names = new byte[64];
        "0"u8.CopyTo(names);
        "Napaea"u8.CopyTo(names.AsSpan(32));
        var index = TbcrFile.Parse(Fake.Tbcr((40, new byte[40]), (32, names), (4, new byte[8]), (4, new byte[] { 0, 0, 0, 0, 0x63, 1, 0, 0 })));
        Assert.Equal(new[] { new DemonName("0", 0), new DemonName("Napaea", 355) }, GameTables.Names(index));
        var row = new byte[28];
        row[12] = 249;
        row[14] = 1;
        row[24] = 5; // what comes after is not an enemy
        Assert.Equal(new[] { 249, 1 }, Formation.Read(7, row).Demons);
    }

    [Fact]
    public void Zone()
    {
        var area = new byte[160];
        (area[0], area[1], area[2], area[3], area[14]) = (10, 3, 5, 1, 1);
        var list = new byte[120];
        (list[60], list[62], list[64], list[66]) = (131, 70, 132, 30);
        var one = Assert.Single(EncounterArea.ReadAll(TbcrFile.Parse(Fake.Tbcr((160, area), (60, list)))));
        Assert.Equal((10, 3, "b005_01"), (one.Map, one.Part, one.BackdropName));
        Assert.Equal(new[] { (131, 70), (132, 30) }, one.Groups);
    }

    [Fact]
    public void Posizioni()
    {
        var f = new byte[16 + 0x118 + 2 * 24];
        "EARG1100"u8.CopyTo(f);
        f[8] = 16;
        f[10] = 1;
        BitConverter.GetBytes(f.Length - 16).CopyTo(f, 12);
        BitConverter.GetBytes(1.5f).CopyTo(f, 16);
        BitConverter.GetBytes(36f).CopyTo(f, 16 + 16);
        Assert.Equal(120, Arrangement.Parse(f).Slides);
        BitConverter.GetBytes(150).CopyTo(f, 16 + 24);
        BitConverter.GetBytes((short)265).CopyTo(f, 16 + 0x118 + 4);
        BitConverter.GetBytes(-7f).CopyTo(f, 16 + 0x118 + 12);
        BitConverter.GetBytes(7f).CopyTo(f, 16 + 0x118 + 24 + 12);
        var one = Arrangement.Parse(f);
        Assert.Equal((1100, 1.5f, 36f, 2), (one.Version, one.OpeningShift.X, one.CameraShift.Y, one.Places.Count));
        Assert.Equal(150, one.Slides);
        Assert.Equal((265, -7f, 7f), (one.Places[0].Demon, one.Places[0].Position.X, one.Places[1].Position.X));
        Assert.Throws<InvalidDataException>(() => Arrangement.Parse(f.AsSpan(0, 200)));
        // one pixel of the enemy is one pixel of the screen: 240 cover the whole framed height
        Assert.Equal(2 * 44.5 * Math.Tan(17.5 * Math.PI / 180), 240 * BattleCamera.UnitsPerPixel(0), 3);
    }

    [Fact]
    public void Resistenze()
    {
        Assert.Equal(new Resistance(2, 125), Resistance.Decode((2 << 10) | 125));
        Assert.Equal("riflette 100", Resistance.Decode((3 << 10) | 100).ToString());
        Assert.False(Resistance.Decode(0xFFFF).Plausible);
    }
}
