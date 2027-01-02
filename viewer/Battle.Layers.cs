using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// What goes over what. The effects are laid over the glow: measured in the original, where the red veils of the breath do not spread. They also go over every enemy, even
/// those nearer than them: the game draws them without testing the depth (0x001AA204, 0x001AADE4; see <see cref="Burroughs.Formats.EffectLayer.Sinks"/>).
/// </summary>
public partial class Battle
{
    private readonly BackBufferCopy _under = new() { CopyMode = BackBufferCopy.CopyModeEnum.Viewport, ZIndex = (int)RenderingServer.CanvasItemZMax, Visible = false };

    private void PrepareLayers()
    {
        _glow.AddSibling(_under);
        _glow.AddSibling(_ahead = new Node2D { ZIndex = _glow.ZIndex });
        _under.AddSibling(_scene = new EffectBoard { ZIndex = _glow.ZIndex });
    }
}
