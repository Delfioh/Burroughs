using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Se la scheda video di un telefono rifiuta uno shader, il motore disegna con quello di sempre e lo scrive solo nel registro, che chi gioca non vede: qui si tiene a mente, e lo dice il contatore dei fotogrammi.
/// </summary>
public sealed partial class Watch : Logger
{
    private static volatile int _refused;
    private static volatile string _first;

    /// <summary>La scheda video non ha dato i fogli su cui disegnare con meno punti: da lì in poi si disegna a punti interi, che non ne chiede.</summary>
    public static bool Cramped { get; private set; }

    public static void Begin() => OS.AddLogger(new Watch());

    /// <summary>Vuoto finché va tutto bene.</summary>
    public static string Refused => _refused == 0 ? "" : $", la scheda video ha rifiutato {_refused} cose: {_first}";

    // arriva da qualunque filo: niente nodi, e niente che possa scrivere un altro errore
    public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
    {
        string said = string.IsNullOrEmpty(rationale) ? code : rationale;
        if (said.Contains("Could not create 3D internal")) Cramped = true;
        else if (errorType != (int)ErrorType.Shader && !(file ?? "").Contains("shader") || said.Contains("never freed")) return;
        _first ??= said.ReplaceLineEndings(" ") is { Length: > 160 } much ? much[..160] : said.ReplaceLineEndings(" ");
        _refused++;
    }
}
