using System;
using System.IO;
using System.Linq;

namespace Burroughs.Probe;

/// <summary>
/// I formati che servono per la battaglia e per Naraku e che nessuno ha documentato: quanti file sono, quanto pesano e
/// come cominciano. Con tre intestazioni affiancate si capisce quali numeri sono misure e quali posizioni.
/// </summary>
internal static class UnknownProbe
{
    private const int HeadBytes = 96;

    private static readonly (string What, Func<string, bool> Is)[] Kinds =
    {
        ("disposizioni in battaglia, .earg", n => n.StartsWith("battle/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".earg", StringComparison.OrdinalIgnoreCase)),
        ("telecamere, .bccam", n => n.EndsWith(".bccam", StringComparison.OrdinalIgnoreCase)),
        ("effetti, .epl", n => n.EndsWith(".epl", StringComparison.OrdinalIgnoreCase)),
        ("effetti, .eft", n => n.EndsWith(".eft", StringComparison.OrdinalIgnoreCase)),
        ("animazioni separate, .bcanim", n => n.EndsWith(".bcanim", StringComparison.OrdinalIgnoreCase)),
        ("tabelle binarie della battaglia, .bin", n => n.StartsWith("battle/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) && !n.StartsWith("battle/devil/en", StringComparison.OrdinalIgnoreCase)),
    };

    public static void Run(Report report, (string Full, string Name)[] files)
    {
        report.Line("Che cosa c'è nelle cartelle di battaglia (estensione: quanti):");
        foreach (var folder in files.Where(f => f.Name.StartsWith("battle/")).GroupBy(f => string.Join('/', f.Name.Split('/').SkipLast(1).Take(2))))
            report.Line($"  {folder.Key}: " + string.Join(", ", folder.GroupBy(f => Path.GetExtension(f.Name).ToLowerInvariant())
                .OrderByDescending(g => g.Count()).Select(g => $"{(g.Key == "" ? "(nessuna)" : g.Key)}: {g.Count()}")));

        foreach (var (what, matches) in Kinds)
        {
            var found = files.Where(f => matches(f.Name)).Select(f => (f.Name, f.Full, Size: new FileInfo(f.Full).Length)).ToArray();
            report.Line($"{what}: {found.Length} file" + (found.Length > 0 ? $", da {found.Min(f => f.Size)} a {found.Max(f => f.Size)} byte" : ""));
            // Uno piccolo, uno medio, uno grande.
            var bySize = found.Where(f => f.Size > 0).OrderBy(f => f.Size).ThenBy(f => f.Name, StringComparer.Ordinal).ToArray();
            foreach (var f in new[] { 0, bySize.Length / 2, bySize.Length - 1 }.Where(i => i >= 0 && i < bySize.Length).Distinct().Select(i => bySize[i]))
            {
                using var stream = File.OpenRead(f.Full);
                var head = new byte[(int)Math.Min(HeadBytes, f.Size)];
                stream.ReadExactly(head);
                report.Line($"  {f.Name}, {f.Size} byte, \"{Report.Printable(head, 16)}\"");
                foreach (var row in head.Chunk(32))
                    report.Line("    " + string.Join(' ', row.Chunk(4).Select(Convert.ToHexString)));
            }
        }
    }
}
