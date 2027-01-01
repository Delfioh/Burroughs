using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Burroughs.Probe;

/// <summary>
///   burroughs-sonda &lt;cartella di smt4-extract&gt; [--uscita cartella] [--modello testo] [--quanti n] [--solo testo]
/// Prove sul proprio dump: tabelle, script, modelli, e uno sguardo ai formati ancora ignoti.
/// </summary>
public static class Program
{
    private const string Usage = """
        usage: Burroughs.Probe <smt4-extract folder> [--uscita <folder>] [--modello <text>] [--quanti <n>] [--ffmpeg <path>] [--solo <text>]

          --uscita    where to write report, CSV and models (default: ./uscita)
          --modello   converts only the models with this text in their path
          --quanti    how many models to convert (default: 12)
          --ffmpeg    where ffmpeg is, to convert the movies: without it they are skipped
          --solo      runs a single check, the one with this text in its title (luoghi, battaglia...)
        """;

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        string? from = null, to = "uscita", only = null, single = null, films = null;
        int many = 12;
        for (int i = 0; i < args.Length; i++)
        {
            bool more = i + 1 < args.Length;
            if (args[i] is "-h" or "--help") { Console.WriteLine(Usage); return 0; }
            if (args[i] == "--uscita" && more) to = args[++i];
            else if (args[i] == "--modello" && more) only = args[++i];
            else if (args[i] == "--solo" && more) single = args[++i];
            else if (args[i] == "--ffmpeg" && more) films = args[++i];
            else if (args[i] == "--quanti" && more && int.TryParse(args[i + 1], out int n) && n >= 0) { many = n; i++; }
            else if (from == null && !args[i].StartsWith("--")) from = args[i];
            else { Console.Error.WriteLine($"I do not understand \"{args[i]}\".\n\n{Usage}"); return 2; }
        }
        if (from == null) { Console.Error.WriteLine(Usage); return 2; }

        string root = Directory.Exists(Path.Combine(from, "romfs")) ? Path.Combine(from, "romfs") : from;
        if (!Directory.Exists(Path.Combine(root, "battle")))
        {
            Console.Error.WriteLine($"No battle folder in {root}.\n" +
                "First run: smt4-extract <rom> <folder> --only raw");
            return 1;
        }

        Directory.CreateDirectory(to);
        var report = new Report();
        report.Line("SMT IV probe, checks for the C# version");
        report.Line("Counts, file names and, at the end, the header of a few files: no pictures, texts or sounds of the game.");
        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(f => (Full: f, Name: Path.GetRelativePath(root, f).Replace('\\', '/')))
            .OrderBy(f => f.Name, StringComparer.Ordinal).ToArray();
        report.Line($"Files in the RomFS: {files.Length}");

        // Una prova che va storta non deve togliere le altre.
        Run("1. TABELLE", () => TableProbe.Run(report, files, root, to));
        Run("2. SCRIPT", () => ScriptProbe.Run(report, files, to));
        Run("3. MODELLI", () => ModelProbe.Run(report, files, to, only, many));
        Run("4. BATTAGLIA", () => BattleProbe.Run(report, root, files, to));
        Run("4b. TRATTATIVE", () => ParleyProbe.Run(report, files, root, to));
        Run("5. IA DEI NEMICI", () => MindProbe.Run(report, files, to));
        Run("6. INTERFACCIA", () => InterfaceProbe.Run(report, files, root, to));
        Run("7. LUOGHI", () => PlaceProbe.Run(report, files, root, to));
        Run("7b. MAPPA DEL MONDO", () => WorldProbe.Run(report, files, root, to));
        Run("8. TITOLO", () => TitleProbe.Run(report, files, to));
        Run("8b. RITO", () => RiteProbe.Run(report, files, to));
        Run("9. EVENTI", () => EventProbe.Run(report, files, root, to));
        Run("10. CITTÀ", () => CityProbe.Run(report, files, to));
        Run("10b. TERMINALI", () => CityProbe.Terminals(report, files, root, to));
        Run("11. SUONI E FILMATI", () => SoundProbe.Run(report, files, to, films));
        Run("12. FORMATI DA CAPIRE", () => UnknownProbe.Run(report, files));

        string path = Path.Combine(to, single == null ? "rapporto.txt" : "rapporto-parte.txt");
        File.WriteAllText(path, report.ToString(), new UTF8Encoding(true));
        Console.WriteLine($"\nReport: {Path.GetFullPath(path)}");
        return 0;

        void Run(string title, Action probe)
        {
            if (single != null && !title.Contains(single, StringComparison.OrdinalIgnoreCase)) return;
            report.Title(title);
            try { probe(); }
            catch (Exception e) { report.Line($"CHECK INTERRUPTED: {e.GetType().Name}: {e.Message}"); }
        }
    }
}

internal sealed class Report
{
    private readonly StringBuilder _text = new();
    public void Title(string s) => Line($"\n== {s}");
    public void Line(string s) { _text.AppendLine(s); Console.WriteLine(s); }
    public override string ToString() => _text.ToString();

    public static string Printable(ReadOnlySpan<byte> data, int count)
    {
        var text = new StringBuilder();
        foreach (byte b in data[..Math.Min(count, data.Length)]) text.Append(b is >= 32 and < 127 ? (char)b : '.');
        return text.ToString();
    }
}
