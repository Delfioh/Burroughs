using Burroughs.Formats;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// L'unico posto che sa dove stanno le cose: i dati estratti, i salvataggi, la disposizione dei menu, gli argomenti. Prima si guarda dove sono nel repo, poi, per
/// un programma esportato o un telefono, accanto all'eseguibile, in Documenti/smt4 e nella cartella dell'app.
///   -- --dati=cartella       la cartella `uscita`, se sta altrove
/// Dove non c'è una riga di comando, gli stessi argomenti si scrivono in un file argomenti.txt accanto a `uscita`, uno per riga.
/// </summary>
public static class Where
{
    private static string _data;
    private static string[] _said;

    private static IEnumerable<string> Bases()
    {
        yield return ProjectSettings.GlobalizePath("res://..");
        if (!OS.HasFeature("editor")) yield return Path.GetDirectoryName(OS.GetExecutablePath()) ?? "";
        yield return Path.Combine(OS.GetSystemDir(OS.SystemDir.Documents), "smt4");
        yield return OS.GetUserDataDir();
    }

    private static bool There(string at) { try { return at != "" && Directory.Exists(Path.Combine(at, "uscita")); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return false; } }

    /// <summary>La cartella `uscita`; se non c'è da nessuna parte, quella dove ce la si aspetta.</summary>
    public static string Data => _data ??= Viewer.Argument("dati") ?? Path.Combine(Bases().FirstOrDefault(There) ?? Bases().First(), "uscita");

    public static bool Missing => !Directory.Exists(Data);

    /// <summary>I dati sono appena arrivati: si guarda di nuovo.</summary>
    public static void Forget() => (_data, _said) = (null, null);

    /// <summary>Una parte dei dati; l'argomento con quel nome la porta altrove.</summary>
    public static string Part(string name) => Viewer.Argument(name) ?? Path.Combine(Data, name);

    /// <summary>Il disegno di chi un evento mette in piedi: una persona, o un demone com'è in battaglia.</summary>
    public static string Figure(Events.StageFigure one) => one.Demon
        ? Path.Combine(Part("battaglia"), "nemici", $"en{Party.PictureOf(one.Number):000}.bin")
        : Path.Combine(Part("eventi"), "figure", $"npc{one.Number:000}.bin");

    public static string Layout => Viewer.Argument("disposizione")
        ?? new[] { ProjectSettings.GlobalizePath("res://../config/hud_layouts.txt"), Path.Combine(Data, "..", "hud_layouts.txt") }.FirstOrDefault(GameFiles.Exists) ?? Path.Combine(Data, "..", "hud_layouts.txt");

    /// <summary>Gli argomenti: quelli della riga di comando e quelli di argomenti.txt.</summary>
    public static IReadOnlyList<string> Said
    {
        get
        {
            if (_said != null) return _said;
            _said = OS.GetCmdlineUserArgs();
            if (Bases().FirstOrDefault(b => There(b) && GameFiles.Exists(Path.Combine(b, "argomenti.txt"))) is { } at)
                _said = _said.Concat(GameFiles.ReadAllLines(Path.Combine(at, "argomenti.txt")).Select(l => l.Trim()).Where(l => l.StartsWith("--"))).ToArray();
#if DEVELOPER
            _said = _own.Concat(_said).ToArray();
#endif
            return _said;
        }
    }

#if DEVELOPER
    private static string[] _own = Array.Empty<string>();
    /// <summary>Arguments chosen in the developer menu: they come before the others.</summary>
    internal static void Ask(IEnumerable<string> own) => (_own, _said) = (own.ToArray(), null);
#endif

    /// <summary>Che cosa dire a chi ha il programma e non i dati.</summary>
    public static string Plea => "The game data is missing: it is not included, and cannot be.\nIt is extracted from your own copy (README.md), and the folder uscita goes in one of these places:\n"
        + string.Join("\n", Bases().Where(b => b != "").Select(b => "  " + Path.GetFullPath(Path.Combine(b, "uscita"))).Distinct());
}
