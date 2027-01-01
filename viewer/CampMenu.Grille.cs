using System;
using System.Linq;
using Burroughs.Events;
using Godot;

namespace Burroughs.Viewer;

/// <summary>What is behind the menu, on the 3DS upper screen: the grid over the scene, and the money where there is no card.</summary>
public sealed partial class CampMenu
{
    /// <summary>The pages where the money is shown (seen in the original one by one; on the others there is a card, or nothing as in App and Play Log).</summary>
    private bool ShowsPurse => Curtained && !_alone && _page is Page.Commands or Page.Pockets or Page.Things or Page.Stock or Page.Pieces or Page.Views or Page.Errands or Page.Burroughs;
    /// <summary>Opened from the field, the city or the title. In battle, in the tavern and in the ending we do not place the grid.</summary>
    private bool _veiled;
    private bool Curtained => Visible && _veiled;
    private bool Stages => _rite != null || _hall != null;
    private Grille _grille;
    private readonly GuestPane _company;

    public override void _Ready()
    {
        if (_menu == null) return;
        _grille = new Grille(this, _menu, _bits, _company);
        // Beside and not inside: the menu disappears at once, the grid takes twelve steps.
        Callable.From(() => { GetParent().AddChild(_grille); GetParent().MoveChild(_grille, GetIndex()); }).CallDeferred();
    }

    private sealed partial class Grille : Node2D
    {
        /// <summary>Clips of "commandmenu", counted as in the game: the background, the two drawings, and where each tile goes (0x00275E58).</summary>
        private const int Ground = 2000, Look = 2001, Seat = 2005, Late = 3;
        private readonly CampMenu _menu;
        private readonly SpriteSheet _sheet;
        private readonly WindowBits _bits;
        private readonly Curtain _curtain = new();
        private readonly PurseSlide _purse = new();
        private readonly GuestPane _company;
        private double _time;
        private readonly Between _between = new();
        private float Eased(string what, float now, float most) => Options.Fluid ? _between.Of(this, what, now, most) : now;

        public Grille() { }
        public Grille(CampMenu menu, SpriteSheet sheet, WindowBits bits, GuestPane company)
        {
            (_menu, _sheet, _bits, TextureFilter) = (menu, sheet, bits, TextureFilterEnum.Nearest);
            if ((_company = company) != null) AddChild(company);
        }

        public override void _Process(double delta)
        {
            if (!IsInstanceValid(_menu)) return;
            if (_menu.Curtained != _curtain.Open)
            {
                if (_curtain.Open) { _curtain.Fall(); _menu._sounded(Quits); } else { _curtain.Rise(); _fresh = true; }
                _time = 0;
            }
            for (_time += delta * 30; _time >= 1; _time--)
            {
                _curtain.Step();
                _between.Step();
                if (_curtain.Rings) _menu._sounded(Enters);
                _purse.Step(_menu.ShowsPurse, _fresh ? Late : 0);
                _fresh = false;
            }
            _between.At(_time);
            Visible = _curtain.Drawn && !_menu.Stages;
            if (!Visible) return;
            QueueRedraw();
            _company?.Follow(Story.Now.Ward(), _purse.GuestAway, _purse.GuestSeen);
        }
        private bool _fresh;
        private static readonly string[] Names = Enumerable.Range(0, Curtain.Turns.Length).Select(i => $"casella {i}").ToArray();

        public override void _Draw()
        {
            var view = GetViewportRect().Size;
            float pixel = view.Y / 240, wide = view.X / pixel;
            // The grid is 400 wide: on a wider screen it stretches with it (ours, not in the original).
            DrawSetTransform(Vector2.Zero, 0, new Vector2(view.X / 400, pixel));
            _sheet.Draw(this, _sheet.Numbered(Ground), _sheet.Laid(_sheet.Numbered(Ground)), new Color(1, 1, 1, Eased("fondo", _curtain.Shade, 1)));
            for (int i = 0; i < Curtain.Turns.Length; i++)
            {
                if (Eased(Names[i % Names.Length], _curtain.Tile(i), 1) is not (> 0 and var size)) continue;
                int look = _sheet.Numbered(Look + Curtain.Looks[i]);
                var middle = _sheet.Laid(_sheet.Numbered(Seat + i)).GetCenter();
                var place = _sheet.Laid(look);
                _sheet.Draw(this, look, new Rect2(middle + place.Position * size, place.Size * size));
            }
            if (_bits == null || _purse.Seen <= 0) return;
            DrawSetTransform(Vector2.Zero, 0, new Vector2(pixel, pixel));
            _bits.Macca(this, Story.Now.Macca, wide - 400 + Eased("soldi", _purse.Away, 200), Eased("visti", _purse.Seen, 1));
        }
    }
}
