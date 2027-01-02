using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>A save of the original game brought in from the title. None of this is in the original: the slots, the questions and their sounds are those of saving.</summary>
public partial class CampMenu
{
    /// <summary>How much fits in the window of a notice.</summary>
    private const int NoticeWide = 44, NoticeTall = 2;
    private SavedGame _arrival;
    private ImportReport _report;
    /// <summary>There is one more save to open.</summary>
    public Action Imported { get; init; } = () => { };

    /// <summary>Reads the file, which is never written to, and asks in which slot to keep it. If it cannot be imported it says why, and nothing changes.</summary>
    public void Receive(string file)
    {
        (_arrival, _report, _berths, _saving, _slot) = (null, null, SaveShelf.Slots, true, 0);
        LookAtSlots();
        OpenAlone(Page.Saves);
        try
        {
            if (ImportTables.Open(Where.Data) is not { } tables) throw new SaveRefusedException("The game data is not complete: extract it again.");
            var (game, report) = SaveImport.Read(file, tables);
            Story.Trial(game);
            (_arrival, _report) = (game, report);
            GD.Print($"Import of {Path.GetFileName(file)}");
            foreach (string line in report.Lines) GD.Print($"  {line}");
            _slot = Math.Max(0, Array.FindIndex(_kept, k => k == null)); // the first empty one, if there is one
        }
        catch (Exception e) when (e is SaveRefusedException or IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            GD.PrintErr($"Not imported: {e.Message}");
            Tell(new[] { e.Message }, () => Visible = false);
        }
    }

    /// <summary>It is in the slot: what came and what did not, then the page to load it from.</summary>
    private void Welcomed()
    {
        var (name, report) = (_berths[_slot], _report);
        (_arrival, _report) = (null, null);
        Imported();
        Tell(report.Brought.Append("").Concat(report.Doubts.Select(d => $"Check: {d}.")).Append("").Append("Not imported:").Concat(report.Missing.Select(m => $"- {m}")), () =>
        {
            Reclaim();
            _slot = Math.Max(0, Array.IndexOf(_berths, name));
        });
    }

    /// <summary>A notice as long as needed, a window at a time. An empty line starts a new window.</summary>
    private void Tell(IEnumerable<string> lines, Action then)
    {
        var pages = new List<DialoguePage>();
        var page = new List<string>();
        void Turns() { if (page.Count > 0) pages.Add(new DialoguePage("", string.Join('\n', page), 0)); page.Clear(); }
        foreach (string line in lines)
        {
            if (line == "") { Turns(); continue; }
            var rows = Folded(line).ToArray();
            if (page.Count + rows.Length > NoticeTall) Turns();
            foreach (string row in rows) { if (page.Count == NoticeTall) Turns(); page.Add(row); }
        }
        Turns();
        Ask(pages.ToArray(), Array.Empty<string>(), 0, _ => then());
    }

    private static IEnumerable<string> Folded(string line)
    {
        string row = "";
        foreach (string word in line.Split(' '))
        {
            if (row != "" && row.Length + 1 + word.Length > NoticeWide) { yield return row; row = ""; }
            row = row == "" ? word : $"{row} {word}";
        }
        if (row != "") yield return row;
    }
}
