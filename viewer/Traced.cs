using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Burroughs.Events;
using Script = Burroughs.Events.Script;

namespace Burroughs.Viewer;

/// <summary>
/// Scrive nel registro ogni comando degli script, quando comincia e quando finisce, contando i passi: le stesse righe che Pocky scrive con
/// MIKADO_REGISTRO (ramo registro), così i tempi si confrontano comando per comando. Si accende con --traccia=1.
/// </summary>
internal sealed class Traced : ICommands
{
    private readonly ICommands _inner;
    private readonly System.Func<int> _now;
    private readonly System.Collections.Generic.IReadOnlyDictionary<int, int> _takes;
    private (int Index, int Since) _open = (-1, 0);

    public Traced(ICommands inner, System.Func<int> now, System.Collections.Generic.IReadOnlyDictionary<int, int> takes) => (_inner, _now, _takes) = (inner, now, takes);

    public static bool Wanted => Viewer.Argument("traccia") != null;
    /// <summary>I comandi eseguiti, per il giro delle scene (<see cref="SceneTour"/>): si contano senza scriverli.</summary>
    internal static HashSet<(string Procedure, int Index)> Seen;

    /// <summary>Al penultimo passo di ogni attesa lunga la scena è ferma e si può fotografare (<see cref="SceneTour"/>, --scatti): quale comando, la quante volte, e a che passo.</summary>
    internal static (int Index, int Time, int At)? Still;
    private const int StillFrom = 6;
    private readonly Dictionary<int, int> _waited = new();

    public bool Run(int command, Script script)
    {
        if (Seen != null) { Seen.Add((script.Name, script.Index)); if (!Wanted) return _inner.Run(command, script); }
        if (_open.Index != script.Index)
        {
            _open = (script.Index, _now());
            var given = Enumerable.Range(0, _takes.GetValueOrDefault(command)).Select(i => script.Text(i) is { } text ? $"\"{text}\"" : script.Float(i).ToString("G6", CultureInfo.InvariantCulture));
            GD.Print($"[traccia] {_now()} > {command:X3} {script.Name} {script.Index} {string.Join(' ', given)} f={Engine.GetProcessFrames()}");
            if (command == 0x00C && script.Int(0) >= StillFrom) Still = (script.Index, _waited[script.Index] = _waited.GetValueOrDefault(script.Index) + 1, _now() + script.Int(0) - 2);
        }
        if (!_inner.Run(command, script)) return false;
        GD.Print($"[traccia] {_now()} < {command:X3} {script.Name} {script.Index} attese {_now() - _open.Since} f={Engine.GetProcessFrames()}");
        _open.Index = -1;
        return true;
    }

    /// <summary>In battaglia non c'è uno script che conti i passi: vale il fotogramma (con --fixed-fps 30 è la stessa cosa).</summary>
    public static void Note(string what) => Note((int)Engine.GetProcessFrames(), what);
    public static void Note(int now, string what) { if (Wanted) GD.Print($"[traccia] {now} = {what} f={Engine.GetProcessFrames()}"); }
}
