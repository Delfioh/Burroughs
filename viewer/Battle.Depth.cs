using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Chi copre chi. Nel gioco effetti e nemici stanno nella stessa scena e la profondità la prova la GPU; qui sono disegni in fila, quindi ogni rettangolo guarda le sagome di chi è più
/// vicino e lì non si disegna. Gli effetti si posano sopra il bagliore: misurato in Pocky, dove i veli rossi del soffio non si allargano.
/// </summary>
public partial class Battle
{
    private readonly SubViewport _cover = new() { TransparentBg = true, Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
    private readonly BackBufferCopy _under = new() { CopyMode = BackBufferCopy.CopyModeEnum.Viewport, ZIndex = (int)RenderingServer.CanvasItemZMax, Visible = false };
    private readonly List<EnemySprite.Cutout> _cutouts = new();

    private void PrepareDepth()
    {
        AddChild(_cover);
        _glow.AddSibling(_under);
        _glow.AddSibling(_ahead = new Node2D { ZIndex = _glow.ZIndex });
        _under.AddSibling(_scene = new EffectBoard { ZIndex = _glow.ZIndex, Cover = _cover.GetTexture() });
    }

    /// <summary>Chi non è ancora arrivato non copre niente. Quanti nemici ha dietro un rettangolo; null se nessuno gli sta davanti, e allora non serve guardare.</summary>
    private Func<EffectQuad, int?> Behind()
    {
        float Away(Vector3 at) => -_camera.ToLocal(at).Z;
        var standing = _plays.Any(p => p.Seat == InScene) ? _field.Where(e => e.Sprite.Visible && e.Sprite.Modulate.A > 0).Select(e => (Away: Away(e.At), e.Sprite)).OrderByDescending(e => e.Away).ToArray() : [];
        for (int i = 0; i < Math.Max(standing.Length, _cutouts.Count); i++)
        {
            if (i == _cutouts.Count) { _cutouts.Add(new EnemySprite.Cutout()); _cover.AddChild(_cutouts[i]); }
            if (i < standing.Length) _cutouts[i].Follow(standing[i].Sprite, i + 1); else _cutouts[i].Visible = false;
        }
        _cover.Size = (Vector2I)GetViewport().GetVisibleRect().Size;
        _cover.RenderTargetUpdateMode = standing.Length > 0 ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        return q =>
        {
            var at = (q.TopLeft + q.BottomRight) / 2;
            float away = Away(new Vector3(at.X, at.Y, at.Z));
            int farther = standing.Count(e => e.Away >= away);
            return q.Over || farther == standing.Length ? null : farther;
        };
    }
}
