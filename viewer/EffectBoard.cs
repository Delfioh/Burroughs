using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Burroughs.Formats;
using Point3 = System.Numerics.Vector3;

namespace Burroughs.Viewer;

/// <summary>Draws the quads of the effects. Each time the blending changes a new sheet is needed, in the order they come.</summary>
internal sealed partial class EffectBoard : Control
{
    private Vector2 _from;

    public EffectBoard() => (MouseFilter, TextureFilter) = (MouseFilterEnum.Ignore, TextureFilterEnum.Linear);

    /// <summary>Fuori da qui non si disegna: un lampo a tutto schermo resta nel pezzo di schermo di sotto che si vede.</summary>
    public void Within(Rect2 part) => (ClipContents, Position, Size, _from) = (true, part.Position, part.Size, part.Position);

    private readonly List<Sheet> _sheets = new();

    public static readonly Dictionary<EffectBlend, Material> Mixes = new()
    {
        [EffectBlend.Mix] = new CanvasItemMaterial(),
        [EffectBlend.Add] = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
        [EffectBlend.Subtract] = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Sub },
        // il colore moltiplicato per quanto manca al bianco, e quello che c'era sparisce; i punti trasparenti la GPU li scarta (0x001AA19C: passa chi è più di zero)
        [EffectBlend.Invert] = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type canvas_item;
            uniform sampler2D below : hint_screen_texture, filter_nearest;
            void fragment() { if (COLOR.a < 0.002) discard; COLOR = vec4(COLOR.rgb * (1.0 - texture(below, SCREEN_UV).rgb), 1.0); }
            """ } },
    };

    private int _used = -1;

    /// <summary>Qualche foglio legge lo schermo.</summary>
    public bool Reads => _sheets.Take(_used + 1).Any(s => s.Blend == EffectBlend.Invert);

    /// <param name="anew">Si ricomincia da capo; se no si aggiunge a ciò che è già stato detto.</param>
    public void Show(IEnumerable<EffectQuad> quads, Func<Point3, Vector2?> seen, Func<string, Texture2D> pictures, bool anew = true)
    {
        int used = anew ? -1 : _used;
        foreach (var q in quads)
        {
            if (pictures(q.Picture) is not { } picture || seen(q.TopLeft) is not { } a || seen(q.BottomLeft) is not { } b || seen(q.BottomRight) is not { } c || seen(q.TopRight) is not { } d) continue;
            if (used < 0 || _sheets[used].Blend != q.Blend)
            {
                if (++used == _sheets.Count) { _sheets.Add(new Sheet()); AddChild(_sheets[used]); }
                _sheets[used].Take(q.Blend);
            }
            _sheets[used].Quads.Add((new[] { a - _from, b - _from, c - _from, d - _from }, new Color(q.R / 255f, q.G / 255f, q.B / 255f, q.A / 255f), picture));
        }
        _used = used;
        for (int i = 0; i < _sheets.Count; i++)
        {
            if (i > used) _sheets[i].Quads.Clear();
            _sheets[i].QueueRedraw();
        }
    }

    private sealed partial class Sheet : Node2D
    {
        public EffectBlend Blend;
        public readonly List<(Vector2[] At, Color Tint, Texture2D Picture)> Quads = new();
        private static readonly Vector2[] Corners = { Vector2.Zero, new(0, 1), Vector2.One, new(1, 0) };

        public void Take(EffectBlend blend) { (Blend, Material) = (blend, Mixes[blend]); Quads.Clear(); }

        public override void _Draw()
        {
            foreach (var (at, tint, picture) in Quads) DrawPrimitive(at, new[] { tint, tint, tint, tint }, Corners, picture);
        }
    }
}
