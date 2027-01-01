using System;
using System.Linq;
using System.Numerics;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class TerrainTests
{
    private static byte[] Row(int map, int part, int type, int kind, params short[] box)
    {
        var r = new byte[20];
        (r[0], r[1], r[2]) = ((byte)map, (byte)part, (byte)type);
        void Put(int at, int v) => BitConverter.GetBytes((short)v).CopyTo(r, at);
        Put(4, box[0]); Put(8, box[1]); Put(0xA, box[2]); Put(0xC, box[3]); Put(0x12, kind);
        return r;
    }

    [Fact]
    public void The_ground_says_where_one_fights_and_what_poisons()
    {
        var table = TbcrFile.Parse(Fake.Tbcr((20, Row(101, 3, 7, 4, 0, 0, 100, 100).Concat(Row(101, 3, 7, 2, 50, 0, 200, 100)).Concat(Row(101, 3, 6, 9, 300, 0, 400, 100)).ToArray())));
        var land = Terrain.Of(table, 101);
        Assert.Equal("b005_31", land.Backdrop(3, new(60, 0, 50)));
        Assert.Equal("b005_29", land.Backdrop(3, new(150, 0, 50)));
        Assert.Equal("b001_06", land.Backdrop(3, new(350, 0, 50)));
        Assert.Equal("b001_06", land.Backdrop(4, new(60, 0, 50)));
        Assert.Equal("b005_38", Terrain.Of(table, 103).Backdrop(1, default));
        Assert.True(land.Hurts(3, new(60, 0, 50)));
        Assert.False(land.Hurts(3, new(150, 0, 50)));
        Assert.False(land.Hurts(4, new(60, 0, 50)));
    }

    /// <summary>Quindici passi di tremito sempre più debole, poi si torna a camminare, al proprio posto.</summary>
    [Fact]
    public void The_token_trembles_and_settles()
    {
        var token = new Token { Chance = () => 1 };
        token.Be(Token.Mood.Hurt);
        token.Step();
        Assert.Equal(Vector3.Zero, token.Shake);
        token.Step();
        Assert.Equal(new Vector3(16, 40, 16), token.Shake);
        for (int i = 0; i < 14; i++) token.Step();
        Assert.Equal(Token.Mood.Hurt, token.Now);
        Assert.True(MathF.Abs(token.Shake.Y) < 20);
        token.Step();
        Assert.Equal((Token.Mood.Walking, Vector3.Zero), (token.Now, token.Shake));
    }
}
