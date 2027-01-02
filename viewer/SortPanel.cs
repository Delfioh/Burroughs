using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>La finestra "Sort" sopra un elenco (0x001A25D0): tex/sortmenu, sullo schermo basso del 3DS.</summary>
public sealed class SortPanel
{
    private const int Veil = 0, Line = 1, LitLine = 2, Frame = 3, Title = 35, StatusTitle = 36, LineText = 6, FirstRow = 7, LitEdge = 19, Cursor = 20, GreenCursor = 21, LitText = 23, FirstLit = 24;
    private const int FirstPlace = 43, FirstPlaceLit = 53, Places = 10;
    private static readonly Color Ink = Colors.Black, Green = new(0x72E027FF), Shut = new(0x5A5A5AFF), ShutLit = new(0x787878FF);
    private readonly SpriteSheet _sheet;
    private readonly Dictionary<int, SpriteGroup> _groups;
    private readonly SortLabel[] _labels;
    private readonly GameText _large, _small;

    /// <param name="folder">La cartella "interfaccia" dei dati estratti.</param>
    public SortPanel(string folder, GameText large, GameText small)
    {
        (_large, _small) = (large, small);
        _labels = SortLabel.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(folder, "SortMenuTable.tbb"))));
        _sheet = new SpriteSheet(folder = Path.Combine(folder, "sortmenu"));
        _groups = SpriteGroup.ReadAll(GameFiles.ReadAllBytes(Path.Combine(folder, "gruppi.tgd"))).ToDictionary(g => g.Id);
    }

    public string HelpOf(int label) => label > 0 && label < _labels.Length ? _labels[label].Help : "";
    public string HelpOf(SortMenu menu) => menu.Ready ? _labels[(int)menu.Keys[menu.Row]].Help : "";

    /// <param name="under">Dove finisce l'elenco: il velo non copre la guida.</param>
    /// <param name="status">Il titolo è Status, e il velo lo mette chi chiama.</param>
    public void Draw(CanvasItem on, SortMenu menu, float under, bool status = false)
    {
        foreach (int group in status ? new[] { Frame } : new[] { Veil, Frame }) Group(on, group, Vector2.Zero, 1, status ? 240 : under);
        Part(on, status ? StatusTitle : Title, Vector2.Zero, 1);
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < menu.Keys.Count; i++)
            {
                bool lit = menu.Ready && i == menu.Row;
                if (lit == (pass == 1)) Row(on, _sheet.Place((lit ? FirstLit : FirstRow) + i).Position, _labels[(int)menu.Keys[i]].Name, menu.Alpha(i), lit, lit && menu.Green ? Green : lit ? Colors.White : Ink, menu.Green);
            }
    }

    /// <summary>
    /// La stessa finestra al terminale (il terzo modo, 0x001A2704): fino a dieci righe, senza velo né cornice. Sopra il gioco ci scrive
    /// il nome del luogo (ritagli 40-42): da noi, a schermo singolo, lo dice già la barra in alto.
    /// Le voci chiuse sono di due grigi, uno se scelte e uno no.
    /// </summary>
    public void Draw(CanvasItem on, Terminal at)
    {
        int top = Math.Clamp(at.Chosen - Places / 2, 0, Math.Max(0, at.Ways.Count - Places));
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < Places && top + i < at.Ways.Count; i++)
            {
                var way = at.Ways[top + i];
                bool lit = (at.Ready || at.Picked) && top + i == at.Chosen, shut = at.Blocked(way);
                if (lit == (pass == 1)) Row(on, _sheet.Place((lit ? FirstPlaceLit : FirstPlace) + i).Position, way.Name, at.Alpha(i), lit, shut ? lit ? ShutLit : Shut : !lit ? Ink : at.Picked ? Green : Colors.White, at.Picked);
            }
    }

    private void Row(CanvasItem on, Vector2 at, string name, float alpha, bool lit, Color ink, bool green)
    {
        Group(on, lit ? LitLine : Line, at, alpha, 240);
        if (lit) { Part(on, LitEdge, at, 1); Part(on, green ? GreenCursor : Cursor, at, 1); }
        var (font, room) = (lit ? _large : _small, _sheet.Laid(lit ? LitText : LineText));
        font.Draw(on, name, at + room.Position + new Vector2(MathF.Floor((room.Size.X - font.Width(name)) / 2), 0), ink with { A = alpha });
    }

    private void Group(CanvasItem on, int id, Vector2 at, float alpha, float under)
    {
        foreach (var (part, x, y) in _groups[id].Items)
        {
            var to = new Rect2(at + new Vector2(x, y) + _sheet.Laid(part).Position, _sheet.Laid(part).Size);
            if (_sheet[part].Plain && to.End.Y > under) to.Size = new Vector2(to.Size.X, under - to.Position.Y);
            _sheet.Draw(on, part, to, new Color(1, 1, 1, alpha));
        }
    }

    private void Part(CanvasItem on, int id, Vector2 at, float alpha) => _sheet.Draw(on, id, new Rect2(at + _sheet.Laid(id).Position, _sheet.Laid(id).Size), new Color(1, 1, 1, alpha));
}
