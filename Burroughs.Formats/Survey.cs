using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// A place never surveyed has no name, and other music plays in its first zone (0x0027D35C). The Gauntlet surveys it: in some places on arrival (0x001E266C), in
/// the others when a script says so (0E7). The game keeps one byte per map at +0xE14 of the save: 1 unknown, 3 known.
/// </summary>
public static class Survey
{
    public enum How { Never, Arriving, Told }

    /// <summary>How each place is surveyed (0x002705F4). The game tells three more cases apart, which are the same here: they wait for a script.</summary>
    public static How Of(int map) => map switch
    {
        3 or 4 or 7 or 8 or 12 or 13 or 14 or 15 or 20 or 21 or 22 or 24 or 27 or 28 or 32 or 33 or 34 => How.Arriving,
        1 or 2 or 5 or 6 or 9 or 10 or 16 or 17 or 18 or 19 or 23 or 25 or 26 or 29 or 30 or 31 or 35 or 41 => How.Told,
        _ => How.Never,
    };

    /// <summary>The two ruined worlds do not tell their names until the story explains them (0x002891E0).</summary>
    public static bool Nameless(int map, Func<int, bool> flag) => map is >= 25 and <= 30 or 102 && !flag(324) || map is >= 31 and <= 35 or 103 && !flag(346);

    /// <summary>
    /// Where the minimap cannot read the place (0x0039F6E0, 0x001B8ED8): three corridors of Tsukiji, the random Domains, the two ruined worlds. A red box takes its
    /// place.
    /// </summary>
    public static bool Baffles(int map, int zone, bool stray, Func<int, bool> flag) => stray || map == 19 && zone is >= 6 and <= 8 || Nameless(map, flag);
    /// <summary>The text is in the program, in wide characters (0x00404CF0).</summary>
    public const string Baffled = "Mapper Analysis Failed";

    public const string Hidden = "\uFF1F\uFF1F\uFF1F";
    public static bool Unknown(int map, IReadOnlySet<int> surveyed) => map != ZoneName.Domains && Of(map) != How.Never && !surveyed.Contains(map);
    /// <summary>Whether the Gauntlet surveys it by itself on arrival.</summary>
    public static bool Due(int map, IReadOnlySet<int> surveyed, Func<int, bool> flag) => map != ZoneName.Domains && Of(map) == How.Arriving && !surveyed.Contains(map) && !Nameless(map, flag);
}

/// <summary>
/// The names of the Domains, written in the program in wide characters: the numbered ones (0x00447550) by the number of their plan, the random ones (0x00447580) by
/// a number in their row. 0x00250B4C chooses them.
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
