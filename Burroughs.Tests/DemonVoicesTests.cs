using System;
using System.Buffers.Binary;
using System.Linq;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class DemonVoicesTests
{
    private static DemonVoices Some()
    {
        var row = new byte[100];
        row[0] = 26;
        void Put(int at, params int[] v) { for (int i = 0; i < v.Length; i++) BinaryPrimitives.WriteInt32LittleEndian(row.AsSpan(at + i * 4), v[i]); }
        Put(0x04, 10, 11, 12); Put(0x24, 20, 0, 22); Put(0x58, 40);
        return DemonVoices.Read(TbcrFile.Parse(Fake.Tbcr((100, row))));
    }

    /// <summary>The game rolls between the first slot and the last filled one; a gap in the middle stays silent.</summary>
    [Theory]
    [InlineData(0, 2, 2, 12)]
    [InlineData(1, 1, 2, 0)]
    [InlineData(1, 2, 2, 22)]
    [InlineData(3, 0, 0, 40)]
    [InlineData(2, 0, -1, 0)]
    [InlineData(4, 0, -1, 0)]
    public void One_of_the_voices_of_that_race(int kind, int drawn, int upTo, int voice)
    {
        int asked = -1;
        Assert.Equal(voice, Some().Pick(26, kind, n => { asked = n; return drawn; }));
        Assert.Equal(upTo, asked);
        Assert.Equal(0, Some().Pick(27, kind, _ => 0));
    }

    [Fact]
    public void Every_file_is_named_once() => Assert.Equal(new[] { 10, 11, 12, 20, 22, 40 }, Some().Numbers.OrderBy(n => n));
}
