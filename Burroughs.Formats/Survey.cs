using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// Un luogo mai esaminato non ha nome, e nella sua prima zona si sente un altro brano (0x0027D35C). Lo esamina il Guanto: in certi luoghi appena ci si arriva (0x001E266C),
/// negli altri quando lo dice uno script (0E7). Il gioco tiene un byte per mappa a +0xE14 della partita: 1 ignoto, 3 noto.
/// </summary>
public static class Survey
{
    public enum How { Never, Arriving, Told }

    /// <summary>Come si esamina ogni luogo (0x002705F4). Il gioco ne distingue tre altri casi, che per noi fanno lo stesso: aspettano uno script.</summary>
    public static How Of(int map) => map switch
    {
        3 or 4 or 7 or 8 or 12 or 13 or 14 or 15 or 20 or 21 or 22 or 24 or 27 or 28 or 32 or 33 or 34 => How.Arriving,
        1 or 2 or 5 or 6 or 9 or 10 or 16 or 17 or 18 or 19 or 23 or 25 or 26 or 29 or 30 or 31 or 35 or 41 => How.Told,
        _ => How.Never,
    };

    /// <summary>I due mondi in rovina non dicono i nomi finché la storia non li spiega (0x002891E0).</summary>
    public static bool Nameless(int map, Func<int, bool> flag) => map is >= 25 and <= 30 or 102 && !flag(324) || map is >= 31 and <= 35 or 103 && !flag(346);

    /// <summary>Dove la mappina non riesce a leggere il posto (0x0039F6E0, 0x001B8ED8): tre corridoi di Tsukiji, i Dominii a caso, i due mondi in rovina. Al suo posto un riquadro rosso.</summary>
    public static bool Baffles(int map, int zone, bool stray, Func<int, bool> flag) => stray || map == 19 && zone is >= 6 and <= 8 || Nameless(map, flag);
    /// <summary>La scritta è nel programma, a caratteri larghi (0x00404CF0).</summary>
    public const string Baffled = "Mapper Analysis Failed";

    public const string Hidden = "\uFF1F\uFF1F\uFF1F";
    public static bool Unknown(int map, IReadOnlySet<int> surveyed) => map != ZoneName.Domains && Of(map) != How.Never && !surveyed.Contains(map);
    /// <summary>Se arrivando qui il Guanto lo esamina da sé.</summary>
    public static bool Due(int map, IReadOnlySet<int> surveyed, Func<int, bool> flag) => map != ZoneName.Domains && Of(map) == How.Arriving && !surveyed.Contains(map) && !Nameless(map, flag);
}

/// <summary>
/// I nomi dei Dominii, scritti nel programma a caratteri larghi: quelli numerati (0x00447550) col numero della loro pianta, quelli a caso (0x00447580) con un numero
/// della loro riga. Li sceglie 0x00250B4C.
/// </summary>
public sealed record DomainNames(IReadOnlyList<string> Numbered, IReadOnlyList<string> Stray)
{
    private const int Base = 0x100000, First = 0x447550, Second = 0x447580, Many = 11, Others = 14;

    public static DomainNames? Read(ReadOnlySpan<byte> code)
    {
        if (code.Length < Second - Base + Others * 4) return null;
        var all = new List<string>();
        foreach (var (at, count) in new[] { (First, Many), (Second, Others) })
            for (int i = 0; i < count; i++)
            {
                int from = BitConverter.ToInt32(code[(at - Base + i * 4)..]) - Base;
                if (from <= 0 || from >= code.Length) return null;
                all.Add(Wide(code[from..]));
            }
        return new DomainNames(all.Take(Many).ToArray(), all.Skip(Many).ToArray());
    }

    /// <summary>Lettere, cifre e pochi segni in Shift-JIS largo, come caratteri normali.</summary>
    private static string Wide(ReadOnlySpan<byte> from)
    {
        var text = new System.Text.StringBuilder();
        for (int i = 0; i + 1 < from.Length && from[i] != 0; i += 2)
            text.Append((from[i], from[i + 1]) switch
            {
                (0x82, >= 0x4F and <= 0x58) => (char)('0' + from[i + 1] - 0x4F),
                (0x82, >= 0x60 and <= 0x79) => (char)('A' + from[i + 1] - 0x60),
                (0x82, >= 0x81 and <= 0x9A) => (char)('a' + from[i + 1] - 0x81),
                (0x81, 0x44) => '.', (0x81, 0x66) => '\'', (0x81, 0x7C or 0x5D) => '-', (0x81, 0x40) => ' ',
                _ => '?',
            });
        return text.ToString();
    }

    public void Save(TextWriter to)
    {
        foreach (string name in Numbered) to.WriteLine("0\t" + name);
        foreach (string name in Stray) to.WriteLine("1\t" + name);
    }

    public static DomainNames Load(TextReader from)
    {
        var all = new List<string[]>();
        while (from.ReadLine() is { } line) if (line.Split('\t') is { Length: 2 } pair) all.Add(pair);
        return new DomainNames(all.Where(p => p[0] == "0").Select(p => p[1]).ToArray(), all.Where(p => p[0] == "1").Select(p => p[1]).ToArray());
    }
}
