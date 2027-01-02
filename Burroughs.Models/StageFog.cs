using System;
using System.Numerics;

namespace Burroughs.Models;

/// <summary>
/// The fog written in an environment (.bcenv, CFOG block), which SPICA skips. In battle and on foot the game replaces it with the one of its tables; the title uses
/// it as it is. Counting from the signature: color at 0xB0, then at 0x38C kind (1 grows linearly), start, end, density.
/// </summary>
public sealed record StageFog(Vector3 Color, float Start, float End)
{
    private const int ColorAt = 0xB0, KindAt = 0x38C, Straight = 1;

    /// <summary>Null if there is none, or if it is of a kind not handled here.</summary>
    public static StageFog? Read(ReadOnlySpan<byte> file)
    {
        int at = file.IndexOf("CFOG"u8);
        if (at < 0 || at + KindAt + 12 > file.Length || BitConverter.ToInt32(file[(at + KindAt)..]) != Straight) return null;
        var d = file[at..];
        float F(ReadOnlySpan<byte> d, int i) => BitConverter.ToSingle(d[i..]);
        return new StageFog(new Vector3(F(d, ColorAt), F(d, ColorAt + 4), F(d, ColorAt + 8)), F(d, KindAt + 4), F(d, KindAt + 8));
    }
}
