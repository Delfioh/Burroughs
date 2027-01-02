using System;
using System.IO;
using System.Linq;

namespace Burroughs.Probe;

/// <summary>
/// The formats needed for battle and Naraku that nobody has documented: how many files there are, how large and how they start. With three headers side by side it
/// is clear which numbers are sizes and which are positions.
/// </summary>
internal static class UnknownProbe
{
    private const int HeadBytes = 96;

    private static readonly (string What, Func<string, bool> Is)[] Kinds =
    {
        ("battle arrangements, .earg", n => n.StartsWith("battle/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".earg", StringComparison.OrdinalIgnoreCase)),
        ("cameras, .bccam", n => n.EndsWith(".bccam", StringComparison.OrdinalIgnoreCase)),
        ("effects, .epl", n => n.EndsWith(".epl", StringComparison.OrdinalIgnoreCase)),
        ("effects, .eft", n => n.EndsWith(".eft", StringComparison.OrdinalIgnoreCase)),
        ("separate animations, .bcanim", n => n.EndsWith(".bcanim", StringComparison.OrdinalIgnoreCase)),
        ("binary battle tables, .bin", n => n.StartsWith("battle/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) && !n.StartsWith("battle/devil/en", StringComparison.OrdinalIgnoreCase)),
    };

    public static void Run(Report report, (string Full, string Name)[] files)
    {
        report.Line("What the battle folders hold (extension: how many):");
        foreach (var folder in files.Where(f => f.Name.StartsWith("battle/")).GroupBy(f => string.Join('/', f.Name.Split('/').SkipLast(1).Take(2))))
            report.Line($"  {folder.Key}: " + string.Join(", ", folder.GroupBy(f => Path.GetExtension(f.Name).ToLowerInvariant())
                .OrderByDescending(g => g.Count()).Select(g => $"{(g.Key == "" ? "(none)" : g.Key)}: {g.Count()}")));

        foreach (var (what, matches) in Kinds)
        {
            var found = files.Where(f => matches(f.Name)).Select(f => (f.Name, f.Full, Size: new FileInfo(f.Full).Length)).ToArray();
            report.Line($"{what}: {found.Length} file" + (found.Length > 0 ? $", from {found.Min(f => f.Size)} to {found.Max(f => f.Size)} bytes" : ""));
            // A small one, a medium one, a large one.
            var bySize = found.Where(f => f.Size > 0).OrderBy(f => f.Size).ThenBy(f => f.Name, StringComparer.Ordinal).ToArray();
            foreach (var f in new[] { 0, bySize.Length / 2, bySize.Length - 1 }.Where(i => i >= 0 && i < bySize.Length).Distinct().Select(i => bySize[i]))
            {
                using var stream = File.OpenRead(f.Full);
                var head = new byte[(int)Math.Min(HeadBytes, f.Size)];
                stream.ReadExactly(head);
                report.Line($"  {f.Name}, {f.Size} bytes, \"{Report.Printable(head, 16)}\"");
                foreach (var row in head.Chunk(32))
                    report.Line("    " + string.Join(' ', row.Chunk(4).Select(Convert.ToHexString)));
            }
        }
    }
}
