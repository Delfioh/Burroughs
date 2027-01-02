using System;
using System.IO;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Burroughs.Formats;

/// <summary>
/// A recorded sound: short waves and voices (.bcwav, CWAV) and music in blocks (.bcstm, CSTM). In the game they are all ADPCM of the 3DS sound processor: 14
/// samples in 8 bytes, with eight pairs of coefficients per channel. 8 and 16-bit PCM are read too.
/// </summary>
public sealed class CtrWave
{
    public int Rate { get; }
    public bool Loops { get; }
    public int LoopStart { get; }
    /// <summary>One array per channel, all of the same length.</summary>
    public short[][] Channels { get; }
    public int Length => Channels[0].Length;
    public double Seconds => Length / (double)Rate;

    private CtrWave(int rate, bool loops, int start, short[][] channels) => (Rate, Loops, LoopStart, Channels) = (rate, loops, start, channels);

    public static CtrWave Parse(ReadOnlySpan<byte> d)
    {
        try
        {
            if (d.StartsWith("CWAV"u8)) return Short(d);
            if (d.StartsWith("CSTM"u8)) return Stream(d);
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException) { throw new InvalidDataException("Truncated sound."); }
        throw new InvalidDataException("Not a sound.");
    }

    private static CtrWave Short(ReadOnlySpan<byte> d)
    {
        int info = Block(d, 0x7000), data = Block(d, 0x7001) + 8, list = info + 0x1C;
        int coding = d[info + 8], frames = I32(d, info + 0x14), count = Count(I32(d, list), frames);
        var channels = new short[count][];
        for (int c = 0; c < count; c++)
        {
            int own = list + I32(d, list + 8 + c * 8), at = data + I32(d, own + 4);
            channels[c] = new short[frames];
            var state = coding == 2 ? new Adpcm(d, own + I32(d, own + 12)) : default;
            Decode(d[at..], coding, channels[c], ref state);
        }
        return new CtrWave(I32(d, info + 12), d[info + 9] != 0, I32(d, info + 0x10), channels);
    }

    private static CtrWave Stream(ReadOnlySpan<byte> d)
    {
        int top = Block(d, 0x4000) + 8, info = top + I32(d, top + 4), list = top + I32(d, top + 20);
        int coding = d[info], frames = I32(d, info + 12), count = Count(d[info + 2], frames);
        int blocks = I32(d, info + 16), size = I32(d, info + 20), samples = I32(d, info + 24), last = I32(d, info + 32), lastSize = I32(d, info + 36);
        int data = Block(d, 0x4002) + 8 + I32(d, info + 0x34);
        if (blocks < 1 || (blocks - 1) * (long)samples + last != frames) throw new InvalidDataException("The blocks of the track do not add up.");
        var channels = new short[count][];
        for (int c = 0; c < count; c++)
        {
            int own = list + I32(d, list + 8 + c * 8);
            channels[c] = new short[frames];
            var state = coding == 2 ? new Adpcm(d, own + I32(d, own + 4)) : default;
            for (int b = 0; b < blocks; b++)
            {
                bool end = b == blocks - 1;
                Decode(d[(data + b * size * count + c * (end ? lastSize : size))..], coding, channels[c].AsSpan(b * samples, end ? last : samples), ref state);
            }
        }
        return new CtrWave(I32(d, info + 4), d[info + 1] != 0, I32(d, info + 8), channels);
    }

    private static int Count(int channels, int frames) =>
        channels is >= 1 and <= 8 && frames is > 0 and < 1 << 28 ? channels : throw new InvalidDataException("Sound with impossible numbers.");

    /// <summary>A channel's coefficients and the two previous samples, which carry over from one block to the next.</summary>
    private struct Adpcm
    {
        public readonly short[] Factors;
        public int Before, Earlier;

        public Adpcm(ReadOnlySpan<byte> d, int at)
        {
            Factors = new short[16];
            for (int i = 0; i < 16; i++) Factors[i] = ReadInt16LittleEndian(d[(at + i * 2)..]);
            (Before, Earlier) = (ReadInt16LittleEndian(d[(at + 34)..]), ReadInt16LittleEndian(d[(at + 36)..]));
        }
    }

    private static void Decode(ReadOnlySpan<byte> d, int coding, Span<short> to, ref Adpcm s)
    {
        switch (coding)
        {
            case 0: for (int i = 0; i < to.Length; i++) to[i] = (short)((sbyte)d[i] << 8); return;
            case 1: for (int i = 0; i < to.Length; i++) to[i] = ReadInt16LittleEndian(d[(i * 2)..]); return;
            case not 2: throw new InvalidDataException($"Sound in an unknown encoding ({coding}).");
        }
        for (int i = 0, at = 0; i < to.Length; at += 8)
        {
            int head = d[at], scale = 1 << (head & 15), pair = (head >> 4 & 7) * 2, first = s.Factors[pair], second = s.Factors[pair + 1];
            for (int n = 0; n < 14 && i < to.Length; n++, i++)
            {
                int b = d[at + 1 + n / 2], nibble = (n % 2 == 0 ? b >> 4 : b & 15) << 28 >> 28;
                int value = Math.Clamp((nibble * scale << 11) + 1024 + first * s.Before + second * s.Earlier >> 11, short.MinValue, short.MaxValue);
                (s.Earlier, s.Before) = (s.Before, value);
                to[i] = (short)value;
            }
        }
    }

    private static int Block(ReadOnlySpan<byte> d, int kind)
    {
        for (int i = 0; i < ReadUInt16LittleEndian(d[16..]); i++)
            if (ReadUInt16LittleEndian(d[(20 + i * 12)..]) == kind) return I32(d, 24 + i * 12);
        throw new InvalidDataException("The sound lacks a block.");
    }

    private static int I32(ReadOnlySpan<byte> d, int at) => ReadInt32LittleEndian(d[at..]);
}
