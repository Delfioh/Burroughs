using System;
using System.IO;
using System.Threading.Tasks;
using Burroughs.Play;
using Godot;

namespace Burroughs.Viewer;

/// <summary>La luce di chi si trasforma, sopra a tutto (0x00216D68; il disegno è a 0x001A1640). I tempi sono di <see cref="Metamorphosis"/>.</summary>
public partial class Becoming : Node2D
{
    private const double Tick = 1 / 30.0;
    private const int Edge = 275, Full = 276, White = 277;
    private readonly SpriteSheet _sheet;
    private readonly Node2D _wave = new() { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } };
    private double _passed;
    private int _step;
    private Action _swaps;
    private TaskCompletionSource _over;

    public Becoming() { }
    public Becoming(string folder)
    {
        _sheet = new SpriteSheet(Path.Combine(folder, "levelupresult"));
        AddChild(_wave);
        _wave.ShowBehindParent = true;
        _wave.Draw += () => { if (_over != null && Metamorphosis.Wave(_step) is { } top) { Lay(_wave, Edge, top, 1); Lay(_wave, Full, top + 240, 1); } };
    }

    /// <param name="swaps">Quando la luce copre tutto, e al posto del vecchio c'è già il nuovo.</param>
    public Task Shine(Action swaps)
    {
        (_step, _passed, _swaps, _over) = (0, 0, swaps, new TaskCompletionSource());
        return _over.Task;
    }

    public override void _Process(double delta)
    {
        if (_over == null) return;
        for (_passed = Math.Min(_passed + delta, Tick * 5); _over != null && _passed >= Tick; _passed -= Tick)
        {
            if (++_step == Metamorphosis.Swaps) _swaps?.Invoke();
            if (_step < Metamorphosis.Lasts) continue;
            var over = _over;
            _over = null;
            over.TrySetResult();
        }
        QueueRedraw();
        _wave.QueueRedraw();
    }

    public override void _Draw()
    {
        if (_over != null && Metamorphosis.White(_step) is > 0 and var seen) Lay(this, White, 0, seen);
    }

    private void Lay(Node2D on, int part, float top, float seen)
    {
        var view = on.GetViewportRect().Size;
        on.DrawSetTransform(Vector2.Zero, 0, Vector2.One * view.Y / 240);
        _sheet.Draw(on, part, new Rect2(0, top, view.X * 240 / view.Y, 240), new Color(1, 1, 1, seen));
    }
}
