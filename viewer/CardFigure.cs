using Burroughs.Formats;
using System.IO;
using Burroughs.Battle;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// La figurina di battaglia nella scheda di un demone, al posto del ritratto: la chiama Start (0x001900D8), e resta per tutte le schede finché il menu è aperto (misurato).
/// Il suo riquadro comincia a 48 dall'alto, col piede a 300 da sinistra (0x001A375C).
/// </summary>
public partial class CardFigure : SubViewport
{
    private static readonly Vector2 Whole = new(400, 240);
    private const int Foot = 300, Top = 48;
    private readonly string _folder;
    private EnemySprite _sprite;
    private int _art;
    private ulong _drawn;

    /// <summary>Se la si è chiesta.</summary>
    public bool Asked { get; private set; }
    /// <summary>C'è davanti una scheda, con la figurina o col ritratto: Start vale.</summary>
    public bool Faces => Engine.GetProcessFrames() - _drawn <= 1;
    public void Swap() => Asked = !Asked;
    public void Forget() => Asked = false;

    public CardFigure() { }
    /// <param name="all">I dati scritti dalla sonda.</param>
    public CardFigure(string all) => (_folder, TransparentBg, RenderTargetUpdateMode) = (Path.Combine(all, "battaglia", "nemici"), true, UpdateMode.Disabled);

    /// <returns>Falso se ci va il ritratto.</returns>
    /// <param name="wide">Quanto è largo lo schermo, in pixel del 3DS.</param>
    /// <param name="pixel">Quanti pixel nostri fa uno del 3DS.</param>
    public bool Draw(CanvasItem on, Fighter who, float wide, float pixel, Color? tint)
    {
        _drawn = Engine.GetProcessFrames();
        var figure = Party.FigurineOf(who);
        if (!figure.Shows(Asked) || !Take(figure.Art)) return false;
        var size = (Vector2I)(Whole * pixel).Round();
        if (Size != size) Size = size;
        (_sprite.Scale, _sprite.Position) = (new Vector2(pixel, pixel), new Vector2(Foot, Top + _sprite.Ground.Y) * pixel);
        RenderTargetUpdateMode = UpdateMode.Once;
        on.DrawTextureRect(GetTexture(), new Rect2(wide - Whole.X, 0, Whole), false, tint);
        return true;
    }

    private bool Take(int art)
    {
        if (art == _art) return _sprite != null;
        _sprite?.QueueFree();
        (_art, _sprite) = (art, null);
        string file = Path.Combine(_folder, $"en{art:000}.bin");
        if (Viewer.Blind || !GameFiles.Exists(file)) return false;
        AddChild(_sprite = EnemySprite.Load(file));
        return true;
    }
}
