using Burroughs.Formats;
using System;
using System.IO;
using System.Linq;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Burroughs parla sulla mappa senza fermare nessuno (0x0019DB00): la voce parte subito, all'ottavo passo sale la striscia "info", con la scritta che entra da destra, e dopo tre secondi se ne va. Dice qualcosa a chi sta fermo
/// a lungo, e quando ha preparato un'App nuova.
/// </summary>
public partial class Remarks : BattleBanner
{
    private const int Waits = 8;
    private const string List = "burroughs.txt", Counts = "contati.txt";
    private readonly string[] _counts = Array.Empty<string>();
    private readonly (int Voice, string Text)[] _lines;
    private readonly Action<int> _say;
    private readonly Action _hush;
    private string _text;
    private int _ahead;
    private double _part;

    public Remarks() { }
    /// <param name="folder">La cartella "interfaccia", dove la sonda mette le frasi.</param>
    public Remarks(string folder, Action<int> say, Action hush) : base(folder)
    {
        (_say, _hush) = (say, hush);
        _lines = GameFiles.ReadAllLines(Path.Combine(folder, List)).Select(l => l.Split(' ', 2)).Select(l => (int.Parse(l[0]), l[1])).ToArray();
        if (Path.Combine(folder, Counts) is var counts && GameFiles.Exists(counts)) _counts = GameFiles.ReadAllLines(counts);
    }

    public static bool Fits(string folder) => GameFiles.Exists(Path.Combine(folder, List));

    /// <summary>Se sta parlando, o lo si legge ancora.</summary>
    public bool Busy => _text != null || Speaks;
    /// <summary>La striscia è sua.</summary>
    public bool Speaking => _text == null && Speaks;

    /// <summary>L'avviso di un'App nuova.</summary>
    public void Offer() => Say(0);
    /// <summary>Quanto manca a un incarico: la striscia sale insieme alla voce (0x002E862C).</summary>
    public void Count(Burroughs.Events.Tally tally, Func<int, string> demon, Func<int, string> item)
    {
        if (_counts.Length <= (int)tally.Kind) return;
        _text = null;
        string text = tally.Text(_counts, demon, item);
        GD.Print($"[burroughs] {tally.Voice} {text}");
        _say(tally.Voice);
        Tell(text);
    }
    /// <summary>Una delle frasi a chi sta fermo.</summary>
    public void Idle(int line) => Say(line + 1);

    private void Say(int line)
    {
        if (line >= _lines.Length) return;
        (_text, _ahead, _part) = (_lines[line].Text, Waits, 0);
        GD.Print($"[burroughs] {_lines[line].Voice}");
        _say(_lines[line].Voice);
    }

    /// <summary>Un evento, il menu, una porta: si interrompe (0x0020D4CC).</summary>
    public void Cut()
    {
        if (!Busy) return;
        _text = null;
        Clear();
        _hush();
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        if (_text == null) return;
        for (_part += delta; _part >= 1 / 30.0 && _ahead > 0; _part -= 1 / 30.0) _ahead--;
        if (_ahead > 0) return;
        Tell(_text);
        _text = null;
    }
}
