using Burroughs.Formats;
using System;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Events;

namespace Burroughs.Viewer;

/// <summary>
/// Il Guanto da toccare, coi ritagli del gioco (tex/event, 0x002ED5D0). Dello schermo basso si vede la fascia di mezzo, sopra la scena, dove la mette Pocky
/// (`engage` in config/hud_layouts.txt): restano fuori il titolo in cima e gli orli della luce.
/// </summary>
public partial class EngageView : Control
{
    private const int First = 84, Top = 56;
    private static readonly Vector2 Window = new(320, 96);
    private readonly EventStage _stage;
    private readonly SpriteSheet _sheet;
    private readonly GameText _text;
    private readonly string _prompt;
    private readonly Node2D[] _layers = new Node2D[4];

    public EngageView() { }
    private EngageView(EventStage stage, SpriteSheet sheet, GameText text, string prompt)
    {
        (_stage, _sheet, _text, _prompt, ClipContents, MouseFilter) = (stage, sheet, text, prompt, true, MouseFilterEnum.Ignore);
        TextureFilter = HdPack.Filter; // col filtro morbido ai bordi si vedono i ritagli vicini
    }

    /// <summary>Niente se la sonda è di prima e i ritagli non ci sono.</summary>
    public static EngageView Of(EventStage stage, GameText text, string interfaces)
    {
        string sheet = Path.Combine(interfaces, "event"), said = Path.Combine(interfaces, "guanto.txt");
        return GameFiles.Exists(Path.Combine(sheet, "ritagli.ttd")) && GameFiles.Exists(said) ? new EngageView(stage, new SpriteSheet(sheet), text, GameFiles.ReadAllText(said).Trim()) : null;
    }

    public override void _Ready()
    {
        for (int i = 0; i < _layers.Length; i++)
        {
            var (layer, node) = ((EngageSheet.Layer)i, new Node2D());
            if (layer is EngageSheet.Layer.Glow or EngageSheet.Layer.Light) node.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
            node.Draw += () => Lay(node, layer);
            AddChild(_layers[i] = node);
        }
    }

    public override void _Process(double delta)
    {
        Visible = _stage?.Engage != null;
        if (!Visible) return;
        var view = GetViewportRect().Size;
        float zoom = view.Y / 240;
        (Position, Size) = (new Vector2((view.X - Window.X * zoom) / 2, Top * zoom), Window * zoom);
        foreach (var layer in _layers) layer.QueueRedraw();
    }

    private void Lay(Node2D on, EngageSheet.Layer layer)
    {
        if (_stage.Engage is not { } glove) return;
        float zoom = Size.Y / Window.Y;
        on.DrawSetTransform(new Vector2(0, -First * zoom), 0, new Vector2(zoom, zoom));
        foreach (var piece in EngageSheet.At(glove, id => (int)_sheet.Laid(id).Size.Y).Where(p => p.Layer == layer))
        {
            var (at, size) = (_sheet.Laid(piece.At ?? piece.Part).Position, _sheet.Laid(piece.Part).Size);
            _sheet.Draw(on, piece.Part, new Rect2(at + new Vector2(piece.Right, piece.Down), size.X, piece.High ?? size.Y), new Color(1, 1, 1, piece.Alpha));
        }
        if (layer != EngageSheet.Layer.Ground || EngageSheet.Prompted(glove) is not (> 0 and var seen)) return;
        _text.Draw(on, _prompt, new Vector2((int)((Window.X - _text.Width(_prompt)) / 2), _sheet.Laid(EngageSheet.Prompt).Position.Y), new Color(1, 1, 1, seen));
    }
}
