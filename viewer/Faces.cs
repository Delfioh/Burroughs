using System;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Events;

namespace Burroughs.Viewer;

/// <summary>Per prova: i demoni che parlano da vicino, uno dopo l'altro. "--demoni=50,51" (senza, tutti quelli che si muovono in un modo loro), "--foto-in=CARTELLA", "--ai-passi=40,60".</summary>
public partial class Faces : Node2D
{
    private BattleCues _cues = new();
    private int[] _demons, _at;
    private int _which = -1, _step;
    private string _into;

    public override void _Ready()
    {
        _demons = Viewer.Argument("demoni") is { } some ? some.Split(',').Select(int.Parse).ToArray() : Enumerable.Range(1, 1200).Where(d => Party.PoseOf(d) > 1).ToArray();
        _at = (Viewer.Argument("ai-passi") ?? "40").Split(',').Select(int.Parse).ToArray();
        _into = Viewer.Argument("foto-in");
        var back = new ColorRect { Color = new Color(0.25f, 0.3f, 0.35f) };
        back.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(back);
        back.Size = GetViewportRect().Size;
        AddChild(new NearFace(Where.Data, () => _cues, Party.PictureOf));
        Next();
    }

    private void Next()
    {
        if (++_which >= _demons.Length) { GetTree().Quit(); return; }
        (_cues, _step) = (new BattleCues(), 0);
        _cues.Comes(_demons[_which]);
        GD.Print($"demone {_demons[_which]} {Party.NameOf(_demons[_which])}: disegno {Party.PictureOf(_demons[_which])}, modo {Party.PoseOf(_demons[_which])}");
    }

    public override void _Process(double delta)
    {
        _cues.Tick();
        _step++;
        if (_into != null && _at.Contains(_step)) Photo(Path.Combine(_into, $"busto{_demons[_which]:0000}_{_step:000}.png"));
        if (_step > _at[^1] + 2) Next();
    }

    private async void Photo(string to)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(to);
    }
}
