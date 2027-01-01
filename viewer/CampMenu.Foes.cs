using System;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// The Status entry in battle (Y, with the Demon Analyze App): one's own are viewed in the Status panel, the enemies in a window with their sprites. Nothing is changed, and B returns to the
/// commands as they were. Measured in the original one button at a time.
/// </summary>
/// <remarks>The game's functions: 0x002F150C the window, 0x00198FCC the places, 0x003009C0 who is chosen.</remarks>
public partial class CampMenu
{
    /// <param name="Look">What is known about it, and its portrait.</param>
    /// <param name="Faces">The five faces, if it is a horde.</param>
    public sealed record Watched(Fighter Who, string Race, StatusSheet.Foe Look, int[] Faces, (float X, float Z) At);

    // Clips of "battlelow": paper, lines, header and cross; the light of the chosen one; the strip of a horde (group 9)
    private const int WindowTitle = 284, WindowLine = 302, FaceGlow = 292, StripGlow = 413;
    private static readonly int[] WindowParts = { 272, 273, 274, 275, 276, 277, 278, 279, 280, 281, 282, 283, WindowTitle, 285, 289 }, HordeStrip = { 410, 411, 412 };
    private static readonly Color WindowInk = new(0x72E027FF);
    /// <summary>In Status on the empty slots: one help line in battle asks for a demon to analyze, another on the field asks whose status to view (seen in the original).</summary>
    private const int NoneThere = 7, NoneWatched = 6;

    private SpriteSheet _low;
    private Node2D _shine;
    private Watched[] _foes = Array.Empty<Watched>();
    private FoeWindow.Place[] _spots = Array.Empty<FoeWindow.Place>();
    /// <summary>We are in battle and only looking.</summary>
    private bool _watches;

    /// <summary>The enemy being looked at: on the field it blinks as when it is targeted.</summary>
    public Fighter Spied => Visible && _page == Page.Foes ? Foe?.Who : null;
    private Watched Foe => _page == Page.Foes && _row < _foes.Length ? _foes[_row] : null;

    private void ReadWindow(string folder)
    {
        if (!System.IO.Directory.Exists(System.IO.Path.Combine(folder, "battlelow"))) return;
        _low = new SpriteSheet(System.IO.Path.Combine(folder, "battlelow"));
        AddChild(_shine = new Node2D { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } });
        _shine.Draw += DrawShine;
    }

    /// <summary>"Demon": the whole Party and Stock, always starting from Flynn, whoever is about to act.</summary>
    public void Examine()
    {
        Open(false);
        OpenStatus();
        (_watches, _seat) = (true, 0);
    }

    /// <summary>"Enemy".</summary>
    public void Examine(Watched[] foes)
    {
        if (_low == null || foes.Length == 0) return;
        Open(false);
        (_foes, _spots) = (foes, FoeWindow.Places(foes.Select(f => f.At).ToArray()));
        (_watches, _page, _row, _leafed, _line, _over) = (true, Page.Foes, 0, All, 0, 0);
    }

    private void DrawWindow()
    {
        foreach (int part in WindowParts) _low.Draw(this, part, Vector2.Zero);
        const string said = "Analyze";
        var head = _low.Place(WindowTitle);
        _text.Draw(this, said, new Vector2(head.Position.X + (int)((head.Size.X - _text.Width(said)) / 2), _low.Place(WindowLine).Position.Y), WindowInk);
        foreach (var spot in _spots)
        {
            if (_foes[spot.Who] is { Faces: { Length: > 0 } faces })
            {
                foreach (int part in HordeStrip) _low.Draw(this, part, _low.Place(spot.Strip).Position);
                for (int i = 0; i < faces.Length; i++) DrawPicture(faces[i], _low.Place(spot.Faces + i).Position);
            }
            else DrawFace(false, _foes[spot.Who].Who.Demon, true, _low.Place(spot.Spot).Position);
        }
    }

    /// <summary>The light is added to the sprite, and comes and goes with the cursor rhythm.</summary>
    private void DrawShine()
    {
        if (_page != Page.Foes || _leafed != All) return;
        float pixel = GetViewportRect().Size.Y / 240;
        _shine.DrawSetTransform(new Vector2(4, 79.5f) * pixel, 0, new Vector2(pixel, pixel) * 0.625f);
        var light = new Color(1, 1, 1, Fluent.Of(Beats.Cursor, Clock));
        foreach (var spot in _spots.Where(s => s.Who == _row))
        {
            if (_foes[spot.Who].Faces is not { Length: > 0 } faces) { _low.Draw(_shine, FaceGlow, _low.Place(spot.Spot).Position, light); continue; }
            _low.Draw(_shine, StripGlow, _low.Place(spot.Strip).Position, light);
            for (int i = 0; i < faces.Length; i++) _low.Draw(_shine, FaceGlow, _low.Place(spot.Faces + i).Position, light);
        }
    }
}
