using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Who covers whom. In the game effects and enemies are in the same scene and the GPU tests depth; here they are drawings in a row, so each rectangle looks at the silhouettes of those
/// nearer and does not draw there. The effects are laid over the glow: measured in the original, where the red veils of the breath do not spread.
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

    /// <summary>Those who have not arrived yet cover nothing. How many enemies a rectangle has behind it; null if nobody is in front of it, and then there is no need to look.</summary>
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
