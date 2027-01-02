using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Burroughs, "Difficulty" (0x0018B878, drawing 0x0018B39C and 0x00196EE0): the difficulty levels in a row, changed with right and left, with the line of the chosen one below. A asks for confirmation and in either case
/// one stays here, with the chosen level as it was; only B leaves. The prompt to select a difficulty, which in the game is on the upper screen while the page is open, is missing.
/// </summary>
public partial class CampMenu
{
    // Clips of "config": the title, the panel with its place, the buttons and where they go, two or three
    private static readonly int[] LevelTitle = { 0, 1, 2 }, LevelFrame = { 14, 15, 16, 17, 18, 19, 20, 21 }, LevelOff = { 61, 62 }, LevelOn = { 61, 63 };
    private const int LevelBox = 32, LevelGround = 12, LevelHead = 26, LevelWord = 65, OfTwo = 66, OfThree = 68;
    // Messages of config.mbm
    private const int Sure = 0, SureAnswers = 1;

    private SpriteSheet _levelSheet;
    private Node2D _levelGlow, _levelFront;
    private Dictionary<int, string> _levelLines = new();
    private string _levelHead = "";
    private string[][] _levelNames = Array.Empty<string[]>();
    private string[] _levelHelp = Array.Empty<string>();
    private int _level;

    private void ReadLevels(string folder)
    {
        string table = Path.Combine(folder, "ConfigTable.tbb"), texts = Path.Combine(folder, "config.mbm");
        if (!GameFiles.Exists(table) || !GameFiles.Exists(texts) || !Directory.Exists(Path.Combine(folder, "config"))) return; // the probe's output is from an older version: the choice is made and nothing else
        var tables = TbcrFile.Parse(GameFiles.ReadAllBytes(table)).Tables;
        // Three rows, according to which difficulty levels there are: the caption in 30 bytes, then the names in ten each. The other table is one line per level.
        _levelHead = GameTables.TextOf(tables[0].Row(0)[..30]);
        _levelNames = Enumerable.Range(0, tables[0].RowCount).Select(r => Enumerable.Range(0, 3).Select(i => GameTables.TextOf(tables[0].Row(r).Slice(30 + i * 10, 10))).ToArray()).ToArray();
        _levelHelp = Enumerable.Range(0, tables[1].RowCount).Select(r => GameTables.TextOf(tables[1].Row(r))).ToArray();
        _levelLines = MessageFile.Parse(GameFiles.ReadAllBytes(texts));
        _levelSheet = new SpriteSheet(Path.Combine(folder, "config"));
        AddChild(_levelGlow = new Node2D { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } }); // the panel background is added to what is under it
        AddChild(_levelFront = new Node2D());
        _levelGlow.Draw += () => { if (_page == Page.Sound) DrawToneGrounds(); else if (_page == Page.Grades) { Settle(_levelGlow); _levelSheet.Draw(_levelGlow, LevelGround, _levelSheet.Place(LevelBox).Position); } };
        _levelFront.Draw += DrawLevels;
    }

    private void OpenLevels()
    {
        int[] grades = Story.Now.Grades;
        if (_levelSheet == null) { Ask("", grades.Select(g => Story.Grades[g]).ToArray(), Array.IndexOf(grades, Story.Difficulty), chosen => Story.Now.Grade(grades[chosen])); return; }
        (_page, _level) = (Page.Grades, Math.Max(0, Array.IndexOf(grades, Story.Difficulty)));
    }

    /// <summary>The confirmation is asked even if the level is the current one (measured).</summary>
    private void AcceptLevel()
    {
        int grade = Story.Now.Grades[_level];
        Ask(new[] { new DialoguePage("", _levelLines.GetValueOrDefault(Sure, "").TrimEnd('\n'), 0) }, _levelLines.GetValueOrDefault(SureAnswers, "").Split('\n', StringSplitOptions.RemoveEmptyEntries), 0,
            answer => { if (answer == 0) Story.Now.Grade(grade); }, waits: true);
    }

    /// <summary>The lines go from Fellow to Master; the levels are counted from Prentice.</summary>
    private string LevelHelp => _levelHelp.ElementAtOrDefault(Story.Now.Grades[_level] switch { 1 => 0, 0 => 1, var g => g });

    private void Settle(Node2D on)
    {
        var view = GetViewportRect().Size;
        float pixel = view.Y / 240;
        float zoom = 0.88f * pixel;
        on.DrawSetTransform(new Vector2(view.X / 2 - 160 * zoom, Low * pixel), 0, new Vector2(zoom, zoom));
    }

    private void DrawLevels()
    {
        if (_page == Page.Sound) DrawTones();
        if (_page != Page.Grades) return;
        Settle(_levelFront);
        foreach (int k in LevelTitle) _levelSheet.Draw(_levelFront, k, Vector2.Zero);
        var box = _levelSheet.Place(LevelBox).Position;
        foreach (int k in LevelFrame) _levelSheet.Draw(_levelFront, k, box);
        _small.Draw(_levelFront, _levelHead, box + _levelSheet.Place(LevelHead).Position, DeedName);
        int[] grades = Story.Now.Grades;
        var names = _levelNames[grades.Length == 3 ? 2 : grades.Contains(1) ? 1 : 0];
        for (int i = 0; i < grades.Length; i++)
        {
            var at = box + _levelSheet.Place((grades.Length == 3 ? OfThree : OfTwo) + i).Position;
            foreach (int k in i == _level ? LevelOn : LevelOff) _levelSheet.Draw(_levelFront, k, at);
            var word = _levelSheet.Place(LevelWord);
            int wide = (int)_small.Width(names[i]);
            _small.Draw(_levelFront, names[i], at + word.Position + new Vector2(((int)word.Size.X - wide) / 2, 0), i == _level ? Colors.Black : Colors.White);
        }
    }
}
