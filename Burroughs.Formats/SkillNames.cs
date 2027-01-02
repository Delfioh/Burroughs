using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Burroughs.Formats;

/// <summary>
/// The names of the skills as players see them (Agi, Bufu, Zan…). In the USA version they are in no file: they are in the program. Their place is not known: the
/// first two, Agi and Agilao, are searched for, then what follows is checked.
/// </summary>
public static class SkillNames
{
    private const uint LoadedAt = 0x00100000;

    /// <returns>The names: the first is that of skill 1. Empty if they are not found; <paramref name="how"/> tells where they were.</returns>
    public static string[] Find(byte[] code, int count, out string how)
    {
        foreach (bool wide in new[] { false, true })
        {
            byte[] first = Bytes("Agi", wide), second = Bytes("Agilao", wide);
            foreach (int p in Everywhere(code, second, 1))
            {
                // one row after the other, all of the same width
                for (int stride = first.Length; stride <= 128 && stride <= p; stride++)
                {
                    int start = p - stride;
                    if (!code.AsSpan(start).StartsWith(first)) continue;
                    // a real row starts after a zero; without this, texts joined together look like rows
                    var rows = Collect(code, Enumerable.Range(0, count).Select(i => (long)start + i * (long)stride)
                        .Select(at => at > 0 && at < code.Length && code[at - 1] != 0 ? -1 : at));
                    if (rows.Length < 100) continue;
                    how = $"{rows.Length} in a table at 0x{LoadedAt + start:X8}, rows of {stride} bytes{(wide ? ", double-width characters" : "")}";
                    return rows;
                }
                // or a list of addresses
                var address = new byte[4];
                BinaryPrimitives.WriteUInt32LittleEndian(address, LoadedAt + (uint)p);
                foreach (int q in Everywhere(code, address, 4))
                {
                    int list = q - 4;
                    if (list < 0 || At(code, list) is not (>= 0 and var before) || before >= code.Length || !code.AsSpan((int)before).StartsWith(first)) continue;
                    var rows = Collect(code, Enumerable.Range(0, count).Select(i => At(code, list + i * 4)));
                    if (rows.Length < 100) continue;
                    how = $"{rows.Length} from a list of addresses at 0x{LoadedAt + list:X8}{(wide ? ", double-width characters" : "")}";
                    return rows;
                }
            }
        }
        how = "not found";
        return Array.Empty<string>();
    }

    private static byte[] Bytes(string text, bool wide)
    {
        var to = new List<byte>();
        foreach (char c in text)
        {
            if (wide) { int code = MessageFile.Double(c); to.Add((byte)(code >> 8)); to.Add((byte)code); }
            else to.Add((byte)c);
        }
        to.Add(0);
        return to.ToArray();
    }

    private static IEnumerable<int> Everywhere(byte[] code, byte[] what, int step)
    {
        for (int at = 0; at < code.Length;)
        {
            int found = code.AsSpan(at).IndexOf(what);
            if (found < 0) yield break;
            at += found;
            if (at % step == 0) yield return at;
            at++;
        }
    }

    /// <summary>The address written at that point, as a position in the file; −1 if the point is outside.</summary>
    private static long At(byte[] code, long at) => at >= 0 && at + 4 <= code.Length ? BinaryPrimitives.ReadUInt32LittleEndian(code.AsSpan((int)at)) - (long)LoadedAt : -1;

    /// <summary>The texts at those points, up to the first that is not a text.</summary>
    private static string[] Collect(byte[] code, IEnumerable<long> places)
    {
        var all = new List<string>();
        foreach (long at in places)
        {
            if (at < 0 || at >= code.Length) break;
            var row = code.AsSpan((int)at, (int)Math.Min(64, code.Length - at));
            int end = row.IndexOf((byte)0);
            if (end < 0) break;
            string text = MessageFile.Plain(row[..end]);
            if (text.Any(c => c < ' ' || c > '~')) break;
            all.Add(text);
        }
        return all.ToArray();
    }
}
