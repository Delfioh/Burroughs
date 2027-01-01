using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Burroughs, "Difficulty" (0x0018B878, disegno 0x0018B39C e 0x00196EE0): i gradi in fila, si cambia con destra e sinistra, sotto c'è la frase di quello scelto. A chiede conferma e in ogni caso si
/// resta qui, col grado scelto com'era; esce solo B. "Please select a difficulty level.", che nel gioco sta sullo schermo di sopra finché la pagina è aperta, manca.
/// </summary>
public partial class CampMenu
{
    // Ritagli di "config": il titolo, il riquadro col suo posto, i bottoni e dove stanno, due o tre
    private static readonly int[] LevelTitle = { 0, 1, 2 }, LevelFrame = { 14, 15, 16, 17, 18, 19, 20, 21 }, LevelOff = { 61, 62 }, LevelOn = { 61, 63 };
    private const int LevelBox = 32, LevelGround = 12, LevelHead = 26, LevelWord = 65, OfTwo = 66, OfThree = 68;
    // Messaggi di config.mbm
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
        if (!File.Exists(table) || !File.Exists(texts) || !Directory.Exists(Path.Combine(folder, "config"))) return; // la sonda è di prima: si sceglie e basta
        var tables = TbcrFile.Parse(File.ReadAllBytes(table)).Tables;
        // Tre righe, secondo quali gradi ci sono: la scritta in 30 byte, poi i nomi in dieci l'uno. L'altra tabella è una frase per grado.
        _levelHead = GameTables.TextOf(tables[0].Row(0)[..30]);
        _levelNames = Enumerable.Range(0, tables[0].RowCount).Select(r => Enumerable.Range(0, 3).Select(i => GameTables.TextOf(tables[0].Row(r).Slice(30 + i * 10, 10))).ToArray()).ToArray();
        _levelHelp = Enumerable.Range(0, tables[1].RowCount).Select(r => GameTables.TextOf(tables[1].Row(r))).ToArray();
        _levelLines = MessageFile.Parse(File.ReadAllBytes(texts));
        _levelSheet = new SpriteSheet(Path.Combine(folder, "config"));
        AddChild(_levelGlow = new Node2D { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } }); // il fondo del riquadro si somma a ciò che c'è sotto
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

    /// <summary>Anche se il grado è quello di adesso la conferma si chiede (misurato).</summary>
    private void AcceptLevel()
    {
        int grade = Story.Now.Grades[_level];
        Ask(new[] { new DialoguePage("", _levelLines.GetValueOrDefault(Sure, "").TrimEnd('\n'), 0) }, _levelLines.GetValueOrDefault(SureAnswers, "").Split('\n', StringSplitOptions.RemoveEmptyEntries), 0,
            answer => { if (answer == 0) Story.Now.Grade(grade); }, waits: true);
    }

    /// <summary>Le frasi vanno da Fellow a Master; i gradi si contano da Prentice.</summary>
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
