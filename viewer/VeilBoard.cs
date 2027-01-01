using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>I veli: triangoli stesi sul campo. Stanno anche sopra i nemici: quello dei fendenti ne rovescia i colori (misurato in Pocky).</summary>
internal sealed partial class VeilBoard : Control
{
    private readonly List<Sheet> _sheets = new();

    public VeilBoard() => MouseFilter = MouseFilterEnum.Ignore;

    public void Show(IEnumerable<FilterSheet> sheets, Func<System.Numerics.Vector2, Vector2> seen, Func<string, Texture2D> pictures)
    {
        int used = 0;
        foreach (var s in sheets)
        {
            if (pictures(s.Picture) is not { } picture) continue;
            if (used == _sheets.Count) { _sheets.Add(new Sheet()); AddChild(_sheets[used]); }
            var on = _sheets[used++];
            on.Material = EffectBoard.Mixes[s.Blend];
            on.TextureRepeat = s.Mirrored ? TextureRepeatEnum.Mirror : TextureRepeatEnum.Enabled;
            on.Picture = picture;
            on.Points = s.Triangles.Select(p => (seen(p.At), new Vector2(p.Picture.X, 1 - p.Picture.Y), new Color(1, 1, 1, p.Alpha))).ToArray();
            on.QueueRedraw();
        }
        for (; used < _sheets.Count; used++) if (_sheets[used].Points.Length > 0) { _sheets[used].Points = Array.Empty<(Vector2, Vector2, Color)>(); _sheets[used].QueueRedraw(); }
    }

    private sealed partial class Sheet : Node2D
    {
        public Texture2D Picture;
        public (Vector2 At, Vector2 On, Color Tint)[] Points = Array.Empty<(Vector2, Vector2, Color)>();

        public override void _Draw()
        {
            for (int i = 0; i + 2 < Points.Length; i += 3)
            {
                var t = Points[i..(i + 3)];
                DrawPrimitive(t.Select(p => p.At).ToArray(), t.Select(p => p.Tint).ToArray(), t.Select(p => p.On).ToArray(), Picture);
            }
        }
    }
}
