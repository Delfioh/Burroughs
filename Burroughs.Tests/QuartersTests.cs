using System;
using System.Numerics;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class QuartersTests
{
    private static byte[] Row(byte part, short left, short back, short right, short front, short name)
    {
        var r = new byte[20];
        (r[0], r[1], r[2]) = (101, part, 6);
        void Put(int at, short v) => BitConverter.GetBytes(v).CopyTo(r, at);
        Put(4, left); Put(8, back); Put(10, right); Put(12, front); Put(0x12, name);
        return r;
    }

    [Fact]
    public void The_first_box_wins_and_outside_the_last_name_stays()
    {
        var names = new byte[3 * 32];
        "Ueno"u8.CopyTo(names.AsSpan(32));
        "Kan'eiji"u8.CopyTo(names.AsSpan(64));
        byte[] rows = [.. Row(1, 0, 0, 10, 10, 2), .. Row(1, -100, -100, 100, 100, 1), .. Row(2, -900, -900, 900, 900, 2)];
        var quarters = Quarters.Of(TbcrFile.Parse(Fake.Tbcr((20, rows), (20, Array.Empty<byte>()), (32, names))), 101);
        Assert.Equal("Kan'eiji", quarters.Name(1, new Vector3(5, 0, 5)));
        Assert.Equal("Ueno", quarters.Name(1, new Vector3(50, 0, 50)));
        Assert.Equal("Ueno", quarters.Name(1, new Vector3(500, 0, 50)));
    }
}
