using System;
using System.Numerics;

namespace Burroughs.Models;

/// <summary>
/// La nebbia scritta in un ambiente (.bcenv, blocco CFOG), che SPICA salta. In battaglia e a piedi il gioco la sostituisce con quella delle
/// sue tabelle; il titolo la usa com'è. Contando dalla sigla: colore a 0xB0, poi a 0x38C tipo (1 cresce dritta), inizio, fine, densità.
/// </summary>
public sealed record StageFog(Vector3 Color, float Start, float End)
{
    private const int ColorAt = 0xB0, KindAt = 0x38C, Straight = 1;

    /// <summary>Null se non c'è, o se è di un tipo che non sappiamo stendere.</summary>
    public static StageFog? Read(ReadOnlySpan<byte> file)
    {
        int at = file.IndexOf("CFOG"u8);
        if (at < 0 || at + KindAt + 12 > file.Length || BitConverter.ToInt32(file[(at + KindAt)..]) != Straight) return null;
        var d = file[at..];
        float F(ReadOnlySpan<byte> d, int i) => BitConverter.ToSingle(d[i..]);
        return new StageFog(new Vector3(F(d, ColorAt), F(d, ColorAt + 4), F(d, ColorAt + 8)), F(d, KindAt + 4), F(d, KindAt + 8));
    }
}
