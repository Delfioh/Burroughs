using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// What can be looked at in mid-turn without spending it: X what everyone has on them, Y the sheets, with the Demon Analyze App (0x0019AA60: keys 9 and 10, tried in the original). They work on the
/// command strip and in the lists, not while aiming.
/// </summary>
public partial class Battle
{
    private const int DemonAnalyze = 127;

    private EffectsPanel _worn;
    private StatusChoice _status;

    /// <summary>L, R, X and Y respond.</summary>
    private bool Spare => _auto == AutoMode.Off && _menu is { Ready: true, Now: BattleMenu.Page.Commands or BattleMenu.Page.Skills };

    private bool Studies(InputEvent e)
    {
        if (_worn is { Visible: true })
        {
            if (_worn.Open && e.IsActionPressed("ui_cancel")) { _sounds?.Play(BattleMenu.Leaves); _worn.Leave(); }
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (_status is { Visible: true })
        {
            GetViewport().SetInputAsHandled();
            int down = e.IsActionPressed("ui_down") ? 1 : e.IsActionPressed("ui_up") ? -1 : 0;
            if (down != 0) { if (_status.Move(down)) _sounds?.Play(BattleMenu.Shifts); }
            else if (e.IsActionPressed("ui_cancel")) { _sounds?.Play(BattleMenu.Leaves); _status.Visible = false; }
            else if (e.IsActionPressed("ui_accept") && _status.Pick() is { } foes) { _status.Visible = false; Study(foes); }
            return true;
        }
        if (!Spare) return false;
        if (Fingers.Sorts(e)) Reveal();
        else if (Fingers.Compares(e) && Party.Active(DemonAnalyze) && _status != null) { _sounds?.Play(BattleMenu.Decides); _status.Open(); }
        else return false;
        GetViewport().SetInputAsHandled();
        return true;
    }

    private void Reveal()
    {
        if (_worn == null) return;
        _sounds?.Play(BattleMenu.Decides);
        _worn.Show(_party.Where(f => f != null), _battle.Team(true).Where(f => f.Standing).Select(f => (f, _field.FirstOrDefault(s => s.Who == f)?.At.X ?? 0)));
    }

    private void Study(bool foes)
    {
        if (_bench == null) return;
        _sounds?.Play(BattleMenu.Decides);
        if (!foes) { _bench.Examine(); return; }
        _bench.Examine(_battle.Team(true).Where(f => f.Standing).Select(f =>
        {
            var at = _field.FirstOrDefault(s => s.Who == f)?.At ?? Vector3.Zero;
            bool horde = f.Demon >= 0 && f.Demon < _hordes.Length && _hordes[f.Demon] != null;
            return new CampMenu.Watched(f, _menu.RaceOf(f), new StatusSheet.Foe(_menu.PortraitOf(f), _menu.Known(f)) { Listed = f.Demon < _sheets.Length && _sheets[f.Demon].Listed }, horde ? FoeWindow.Faces(ArtsOf(f.Demon)) : Array.Empty<int>(), (at.X, at.Z));
        }).ToArray());
    }

    /// <summary>The drawings of a horde, in the order in which its file lists them.</summary>
    private IEnumerable<int> ArtsOf(int demon) => Path.Combine(_placeFolder, "..", "schiere", _hordes[demon]) is var file && File.Exists(file) ? Horde.Parse(File.ReadAllBytes(file)).Select(f => f.Art) : Array.Empty<int>();
}

/// <summary>The "Status" window of Y: the enemies or our own. It is the Sort one, with another title (rows 10 and 9 of SortMenuTable).</summary>
public partial class StatusChoice : Node2D
{
    private static readonly SortKey[] Keys = { SortKey.Enemy, SortKey.Demon };
    private readonly SortPanel _panel;
    private readonly GameText _text;
    private readonly Vector2 _said;
    private SortMenu _menu;
    private double _time;

    public StatusChoice() { }
    public StatusChoice(string folder)
    {
        GameText Font(int size) => new(System.IO.Path.Combine(folder, "caratteri", $"rodin_{size}_{size}.bcfnt"));
        (_panel, _text) = (new SortPanel(folder, Font(14), Font(12)), Font(14));
        _said = new SpriteSheet(System.IO.Path.Combine(folder, "buttonhelp")).Place(29).Position;
        TextureFilter = TextureFilterEnum.Nearest;
        Visible = false;
    }

    public void Open() => (_menu, _time, Visible) = (new SortMenu(Keys, new Dictionary<int, int>(), 0), 0, true);
    public bool Move(int by) => _menu.Move(by);
    /// <summary>True the enemies, false our own; null if it is still opening.</summary>
    public bool? Pick() => _menu.Ready ? _menu.Keys[_menu.Row] == SortKey.Enemy : null;

    public override void _Process(double delta)
    {
        if (!Visible) return;
        for (_time += delta; _time >= 1 / 30.0; _time -= 1 / 30.0) _menu.Step();
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_menu == null) return;
        var view = GetViewportRect().Size;
        float zoom = view.Y / 240;
        DrawRect(new Rect2(Vector2.Zero, view), new Color(0, 0, 0, 0.6f)); // the sheet's veil is as wide as the bottom screen: here it covers everything
        DrawSetTransform(new Vector2((view.X - 320 * zoom) / 2, 0), 0, new Vector2(zoom, zoom));
        _panel.Draw(this, _menu, 0, true);
        _text.Draw(this, _panel.HelpOf(_menu), _said, Colors.White, Colors.Black);
    }
}
