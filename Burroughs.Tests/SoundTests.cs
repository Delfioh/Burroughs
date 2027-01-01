using System;
using System.IO;
using System.Linq;
using System.Text;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class SoundTests
{
    private static byte[] Words(params object[] parts)
    {
        var to = new MemoryStream();
        var w = new BinaryWriter(to);
        foreach (var p in parts)
            switch (p)
            {
                case int i: w.Write(i); break;
                case short s: w.Write(s); break;
                case byte b: w.Write(b); break;
                case string t: w.Write(Encoding.ASCII.GetBytes(t)); break;
                case byte[] a: w.Write(a); break;
            }
        return to.ToArray();
    }

    /// <summary>One ADPCM channel: second pair of coefficients 1 and 0 (each sample starts from the one before), scale 1.</summary>
    private static byte[] Wave(int frames, params byte[] data) => Words(
        "CWAV", (short)-2, (short)64, 0, 0, (short)2, (short)0, 0x7000, 64, 108, 0x7001, 172, 8 + data.Length, new byte[20],
        "INFO", 108, (byte)2, (byte)1, (short)0, 22050, 3, frames, 0, 1, 0x7100, 12, 0x1F00, 0, 0x0300, 20, 0,
        (short)0, (short)0, (short)2048, (short)0, new byte[24], (short)0, (short)0, (short)0, new byte[10],
        "DATA", 8 + data.Length, data);

    [Fact]
    public void Adpcm_adds_each_step_to_the_sample_before()
    {
        var wave = CtrWave.Parse(Wave(5, 0x10, 0x12, 0x3F, 0x10, 0, 0, 0, 0));
        Assert.Equal((22050, true, 3), (wave.Rate, wave.Loops, wave.LoopStart));
        Assert.Equal(new short[] { 1, 3, 6, 5, 6 }, wave.Channels.Single());
    }

    [Fact]
    public void A_new_group_of_fourteen_keeps_the_memory_and_changes_the_scale()
    {
        var wave = CtrWave.Parse(Wave(16, 0x10, 0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x12, 0x12, 0, 0, 0, 0, 0, 0));
        Assert.Equal(new short[] { 13, 14, 18, 26 }, wave.Channels[0][12..]);
    }

    /// <summary>Two 16-bit PCM channels, blocks of two samples and the last of one, with a trailing gap that is not read.</summary>
    [Fact]
    public void A_track_puts_its_interleaved_blocks_back_in_line()
    {
        var info = Words((byte)1, (byte)0, (byte)2, (byte)0, 32000, 0, 3, 2, 4, 2, 2, 1, 4, 0, 0, 0x1F00, 0);
        var channels = Words(2, 0x4102, 20, 0x4102, 20);
        var file = Words("CSTM", (short)-2, (short)64, 0, 0, (short)2, (short)0, 0x4000, 64, 8 + 24 + info.Length + channels.Length, 0x4002, 64 + 8 + 24 + info.Length + channels.Length, 24, new byte[20],
            "INFO", 0, 0x4100, 24, 0, -1, 0x0101, 24 + info.Length, info, channels,
            "DATA", 0, (short)1, (short)2, (short)10, (short)20, (short)3, (short)99, (short)30, (short)99);
        var wave = CtrWave.Parse(file);
        Assert.Equal(new short[] { 1, 2, 3 }, wave.Channels[0]);
        Assert.Equal(new short[] { 10, 20, 30 }, wave.Channels[1]);
        Assert.False(wave.Loops);
    }

    [Fact]
    public void Broken_sounds_say_so()
    {
        Assert.Throws<InvalidDataException>(() => CtrWave.Parse("RIFF"u8));
        Assert.Throws<InvalidDataException>(() => CtrWave.Parse(Wave(5, 0x10)));
        Assert.Throws<InvalidDataException>(() => CtrWave.Parse(Wave(5, new byte[8])[..40]));
        Assert.Throws<InvalidDataException>(() => SoundArchive.Read(new byte[64]));
        Assert.Throws<InvalidDataException>(() => SoundArchive.Read(Words("CSAR", new byte[60])));
    }
}
