using System;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// La voce Status in battaglia (Y, con l'App Demon Analyze): i propri si guardano nel pannello di Status, i nemici in una finestra con le loro figurine. Non si tocca niente, e B torna ai
/// comandi com'erano. Misurato in Pocky un tasto alla volta.
/// </summary>
/// <remarks>Le funzioni del gioco: 0x002F150C la finestra, 0x00198FCC i posti, 0x003009C0 chi è scelto.</remarks>
public partial class CampMenu
{
    /// <param name="Look">Che cosa se ne sa, e il suo ritratto.</param>
    /// <param name="Faces">Le cinque facce, se è una schiera.</param>
    public sealed record Watched(Fighter Who, string Race, StatusSheet.Foe Look, int[] Faces, (float X, float Z) At);

    // Ritagli di "battlelow": carta, righe, testata e croce; la luce di chi è scelto; la striscia di una schiera (gruppo 9)
    private const int WindowTitle = 284, WindowLine = 302, FaceGlow = 292, StripGlow = 413;
    private static readonly int[] WindowParts = { 272, 273, 274, 275, 276, 277, 278, 279, 280, 281, 282, 283, WindowTitle, 285, 289 }, HordeStrip = { 410, 411, 412 };
    private static readonly Color WindowInk = new(0x72E027FF);
    /// <summary>In Status sui posti vuoti: "Select a demon to analyze." in battaglia, "Select whose status to view." sul campo (visti in Pocky).</summary>
    private const int NoneThere = 7, NoneWatched = 6;

    private SpriteSheet _low;
    private Node2D _shine;
    private Watched[] _foes = Array.Empty<Watched>();
    private FoeWindow.Place[] _spots = Array.Empty<FoeWindow.Place>();
    /// <summary>Siamo in battaglia e si guarda soltanto.</summary>
    private bool _watches;

    /// <summary>Il nemico che si sta guardando: in campo lampeggia come quando si mira.</summary>
    public Fighter Spied => Visible && _page == Page.Foes ? Foe?.Who : null;
    private Watched Foe => _page == Page.Foes && _row < _foes.Length ? _foes[_row] : null;

    private void ReadWindow(string folder)
    {
        if (!System.IO.Directory.Exists(System.IO.Path.Combine(folder, "battlelow"))) return;
        _low = new SpriteSheet(System.IO.Path.Combine(folder, "battlelow"));
        AddChild(_shine = new Node2D { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } });
        _shine.Draw += DrawShine;
    }

    /// <summary>"Demon": Party e Stock interi, sempre a partire da Flynn, chiunque stia per agire.</summary>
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

    /// <summary>La luce si somma alla figurina, e va e viene col passo dei cursori.</summary>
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
