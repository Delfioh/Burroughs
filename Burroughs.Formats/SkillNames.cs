using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Burroughs.Formats;

/// <summary>
/// I nomi delle abilità come li vede chi gioca (Agi, Bufu, Zan…). Nella versione USA non sono in nessun file: stanno nel
/// programma. Dove, non si sa: si cercano le prime due, Agi e Agilao, e si guarda come continuano.
/// </summary>
public static class SkillNames
{
    private const uint LoadedAt = 0x00100000;

    /// <returns>I nomi: il primo è quello dell'abilità 1. Vuoto se non si trovano; <paramref name="how"/> racconta dove erano.</returns>
    public static string[] Find(byte[] code, int count, out string how)
    {
        foreach (bool wide in new[] { false, true })
        {
            byte[] first = Bytes("Agi", wide), second = Bytes("Agilao", wide);
            foreach (int p in Everywhere(code, second, 1))
            {
                // una riga dopo l'altra, tutte larghe uguale
                for (int stride = first.Length; stride <= 128 && stride <= p; stride++)
                {
                    int start = p - stride;
                    if (!code.AsSpan(start).StartsWith(first)) continue;
                    // una riga vera comincia dopo uno zero; senza questo, testi attaccati uno all'altro sembrano righe
                    var rows = Collect(code, Enumerable.Range(0, count).Select(i => (long)start + i * (long)stride)
                        .Select(at => at > 0 && at < code.Length && code[at - 1] != 0 ? -1 : at));
                    if (rows.Length < 100) continue;
                    how = $"{rows.Length} in a table at 0x{LoadedAt + start:X8}, rows of {stride} bytes{(wide ? ", double-width characters" : "")}";
                    return rows;
                }
                // oppure un elenco di indirizzi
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

    /// <summary>L'indirizzo scritto in quel punto, come posizione nel file; −1 se il punto è fuori.</summary>
    private static long At(byte[] code, long at) => at >= 0 && at + 4 <= code.Length ? BinaryPrimitives.ReadUInt32LittleEndian(code.AsSpan((int)at)) - (long)LoadedAt : -1;

    /// <summary>I testi in quei punti, fino al primo che non è un testo.</summary>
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
