using System;
using System.Linq;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class GuestVoicesTests
{
    private static byte[] Row(int guest, int ward, params int[] voices)
    {
        var row = new byte[80];
        BitConverter.GetBytes(guest).CopyTo(row, 0);
        BitConverter.GetBytes(ward).CopyTo(row, 4);
        for (int i = 0; i < voices.Length; i++) BitConverter.GetBytes(voices[i]).CopyTo(row, 8 + i * 4);
        return row;
    }

    /// <summary>La tabella vera dichiara righe da 76 byte e ne usa 80.</summary>
    [Fact]
    public void Never_the_same_voice_twice_in_a_row()
    {
        byte[] all = Row(4, 0, 10, 11, 12, 0, 0, 0, 20).Concat(Row(0, 672, 30)).ToArray();
        var voices = GuestVoices.Read(TbcrFile.Parse(Fake.Tbcr((40, all))));
        Assert.Equal(new[] { 10, 11, 12, 20, 30 }, voices.Numbers.OrderBy(v => v));
        int asked = -1;
        int Say(int guest, bool ward, int kind, int drawn) => voices.Pick(guest, ward, kind, n => { asked = n; return drawn; });
        Assert.Equal((11, 2), (Say(4, false, GuestVoices.Greets, 1), asked));
        Assert.Equal((12, 1), (Say(4, false, GuestVoices.Greets, 1), asked));
        Assert.Equal(new[] { 20, 0, 20 }, Enumerable.Range(0, 3).Select(_ => Say(4, false, GuestVoices.Acts, 0)));
        Assert.Equal(0, Say(4, false, GuestVoices.Raised, 0));
        Assert.Equal(30, Say(672, true, GuestVoices.Greets, 0));
        Assert.Equal(0, Say(672, false, GuestVoices.Greets, 0));
    }
}
