using System;
using System.IO;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Dalla mappa alla battaglia (0x00109FD4, disegno 0x00113708): l'ultima immagine resta ferma, ci crescono sopra due trame sommate, a righe e a puntini
/// (tex/common, enc_01 ed enc_02), e quando la battaglia è pronta tutto si scioglie, ognuno col suo passo.
/// </summary>
public partial class Melt : CanvasLayer
{
    /// <summary>Passi dal contatto al primo della tinta (misurato in Pocky).</summary>
    private const int Holds = 3;
    /// <summary>A che passo si è quando la vuole uno script: lì la tinta si conta dall'inizio del comando, e l'immagine arriva al primo passo (misurato in Pocky su e213_01).</summary>
    public const int Scripted = Holds + 1;
    private const double Tick = 1 / 30.0;

    private readonly TextureRect _still = new() { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize };
    private readonly Weave _stripes, _dots;
    private int _meltsAt = int.MaxValue;
    private double _time = double.NaN;

    public Melt(Texture2D still, string pictures)
    {
        Layer = 50;
        _still.Texture = still;
        _still.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_still);
        AddChild(_stripes = new Weave(Path.Combine(pictures, "enc_01.png")));
        AddChild(_dots = new Weave(Path.Combine(pictures, "enc_02.png")));
        Draw(0);
    }

    /// <summary>
    /// Uno script che chiude lo schermo e non ferma l'immagine: niente trame, resta il colore, e quando la battaglia è pronta si schiarisce in dieci passi (0x0023F884; misurato in Pocky
    /// togliendo 030 dallo script di un Fiend).
    /// </summary>
    public Melt(Color shut)
    {
        Layer = 50;
        var all = new ColorRect { Color = shut };
        all.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(all);
        _shut = all;
        Go(int.MaxValue);
    }

    private readonly ColorRect _shut;
    private const int Clears = 10;

    /// <summary>Da qui si conta: il tempo di caricare resta fuori.</summary>
    /// <param name="meltsAt">A quanti passi dal contatto la battaglia è pronta.</param>
    /// <param name="from">A che passo si è già.</param>
    public void Go(int meltsAt, int from = 0) => (_meltsAt, _time) = (meltsAt, from * Tick);

    /// <summary>L'immagine, se arriva dopo.</summary>
    public void Freeze(Texture2D still) => _still.Texture = still;

    /// <summary>La battaglia sarà pronta fra tanti passi: lo dice chi l'ha appena aperta, quando la trama cresceva già da prima.</summary>
    public void Yield(int after) => _meltsAt = (int)(_time / Tick + 0.01) + after;

    public override void _Process(double delta)
    {
        if (double.IsNaN(_time)) return;
        _time += delta;
        int step = (int)(_time / Tick + 0.01);
        if (_shut != null)
        {
            int clears = Math.Max(0, step - _meltsAt);
            if (clears >= Clears) QueueFree(); else _shut.Modulate = new Color(1, 1, 1, 1 - clears / (float)Clears);
        }
        else if (Picture(step - _meltsAt) <= 0) QueueFree(); else Draw(Fluent.Step(_time / Tick + 0.01));
    }

    /// <summary>La trama a un passo dato, senza orologio: per le foto di <see cref="SceneTour"/>.</summary>
    public void Hold(int step) => Draw(step);

    private void Draw(float step)
    {
        float melts = Math.Max(0, step - _meltsAt), tints = Math.Min(step, _meltsAt) - Holds;
        _still.Modulate = new Color(1, 1, 1, Picture(melts) / 255f);
        _stripes.Modulate = new Color(1, 1, 1, Math.Max(0, Stripes(tints) - 10 * melts) / 255f);
        _dots.Modulate = new Color(1, 1, 1, Math.Max(0, Dots(tints) - 4 * melts) / 255f);
    }

    private static float Picture(float melts) => 255 - 18 * Math.Max(0, melts);
    private static float Stripes(float n) => Math.Clamp(7 * (n - 6), 0, 255);
    private static float Dots(float n) => n < 8 ? 0 : n >= 48 ? 64 : (float)Fluent.Step(64 * (1 - Math.Cos((n - 8) / 40.0 * Math.PI / 2)));

    /// <summary>Un quadretto ripetuto su tutto lo schermo e sommato: un suo punto è un punto del 3DS.</summary>
    private partial class Weave : Control
    {
        private readonly Texture2D _tile;

        public Weave(string file)
        {
            if (!Viewer.Blind && File.Exists(file)) _tile = ImageTexture.CreateFromImage(Image.LoadFromFile(file));
            SetAnchorsPreset(LayoutPreset.FullRect);
            TextureRepeat = TextureRepeatEnum.Enabled;
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        }

        public override void _Draw()
        {
            if (_tile == null) return;
            float scale = Size.Y / 240;
            DrawSetTransform(Vector2.Zero, 0, new Vector2(scale, scale));
            DrawTextureRect(_tile, new Rect2(Vector2.Zero, Size / scale), true);
        }
    }
}
