using System;
using System.Buffers.Binary;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>
/// CityHash64, version 1.1: the number by which 3DS emulators name the textures of a pack. Rewritten in C# from the algorithm by Geoff Pike and Jyrki Alakuijala (Google, 2011,
/// MIT license: see THIRD-PARTY.md).
/// </summary>
public static class CityHash
{
    private const ulong K0 = 0xc3a5c85c97cb3127, K1 = 0xb492b66fbe98f273, K2 = 0x9ae16a3b2f90404f;

    private static ulong F64(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadUInt64LittleEndian(s[at..]);
    private static ulong F32(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadUInt32LittleEndian(s[at..]);
    private static ulong Rot(ulong v, int by) => BitOperations.RotateRight(v, by);
    private static ulong Mix(ulong v) => v ^ (v >> 47);
    private static ulong Swap(ulong v) => BinaryPrimitives.ReverseEndianness(v);

    private static ulong Len16(ulong u, ulong v, ulong mul)
    {
        ulong a = (u ^ v) * mul;
        a ^= a >> 47;
        ulong b = (v ^ a) * mul;
        b ^= b >> 47;
        return b * mul;
    }

    private static ulong Len16(ulong u, ulong v) => Len16(u, v, 0x9ddfea08eb382d69);

    private static ulong To16(ReadOnlySpan<byte> s)
    {
        int n = s.Length;
        if (n >= 8)
        {
            ulong mul = K2 + (ulong)n * 2, a = F64(s, 0) + K2, b = F64(s, n - 8);
            return Len16(Rot(b, 37) * mul + a, (Rot(a, 25) + b) * mul, mul);
        }
        if (n >= 4)
        {
            ulong mul = K2 + (ulong)n * 2;
            return Len16((ulong)n + (F32(s, 0) << 3), F32(s, n - 4), mul);
        }
        if (n == 0) return K2;
        uint y = s[0] + ((uint)s[n >> 1] << 8), z = (uint)n + ((uint)s[n - 1] << 2);
        return Mix(y * K2 ^ z * K0) * K2;
    }

    private static ulong To32(ReadOnlySpan<byte> s)
    {
        int n = s.Length;
        ulong mul = K2 + (ulong)n * 2, a = F64(s, 0) * K1, b = F64(s, 8), c = F64(s, n - 8) * mul, d = F64(s, n - 16) * K2;
        return Len16(Rot(a + b, 43) + Rot(c, 30) + d, a + Rot(b + K2, 18) + c, mul);
    }

    private static ulong To64(ReadOnlySpan<byte> s)
    {
        int n = s.Length;
        ulong mul = K2 + (ulong)n * 2;
        ulong a = F64(s, 0) * K2, b = F64(s, 8), c = F64(s, n - 24), d = F64(s, n - 32), e = F64(s, 16) * K2, f = F64(s, 24) * 9, g = F64(s, n - 8), h = F64(s, n - 16) * mul;
        ulong u = Rot(a + g, 43) + (Rot(b, 30) + c) * 9, v = ((a + g) ^ d) + f + 1, w = Swap((u + v) * mul) + h, x = Rot(e + f, 42) + c, y = (Swap((v + w) * mul) + g) * mul, z = e + f + c;
        a = Swap((x + z) * mul + y) + b;
        b = Mix((z + a) * mul + d + h) * mul;
        return b + x;
    }

    private static (ulong, ulong) Weak(ReadOnlySpan<byte> s, int at, ulong a, ulong b)
    {
        ulong w = F64(s, at), x = F64(s, at + 8), y = F64(s, at + 16), z = F64(s, at + 24);
        a += w;
        b = Rot(b + a + z, 21);
        ulong c = a;
        a += x + y;
        b += Rot(a, 44);
        return (a + z, b + c);
    }

    public static ulong Of(ReadOnlySpan<byte> s)
    {
        int n = s.Length;
        if (n <= 16) return To16(s);
        if (n <= 32) return To32(s);
        if (n <= 64) return To64(s);
        ulong x = F64(s, n - 40), y = F64(s, n - 16) + F64(s, n - 56), z = Len16(F64(s, n - 48) + (ulong)n, F64(s, n - 24));
        var v = Weak(s, n - 64, (ulong)n, z);
        var w = Weak(s, n - 32, y + K1, x);
        x = x * K1 + F64(s, 0);
        for (int at = 0, left = (n - 1) & ~63; left > 0; at += 64, left -= 64)
        {
            x = Rot(x + y + v.Item1 + F64(s, at + 8), 37) * K1;
            y = Rot(y + v.Item2 + F64(s, at + 48), 42) * K1;
            x ^= w.Item2;
            y += v.Item1 + F64(s, at + 40);
            z = Rot(z + w.Item1, 33) * K1;
            v = Weak(s, at, v.Item2 * K1, x + w.Item1);
            w = Weak(s, at + 32, z + w.Item2, y + F64(s, at + 16));
            (z, x) = (x, z);
        }
        return Len16(Len16(v.Item1, w.Item1) + Mix(y) * K1 + z, Len16(v.Item2, w.Item2) + x);
    }
}
