using Burroughs.Formats;
using System.IO;
using Burroughs.Battle;
using Burroughs.Play;
using Godot;

namespace Burroughs.Viewer;

/// <summary>Il vortice di un demone che insegna: anelli e veli dietro di lui, le parole davanti (0x0022404C). I conti sono di <see cref="WhisperStorm"/>.</summary>
public sealed partial class Storm
{
    private const double Tick = 1 / 30.0;
    private readonly SpriteSheet _sheet;
    private WhisperStorm _course;
    private double _passed;

    /// <summary>Quanto sta più a destra, come il demone.</summary>
    public float Leans { get; set; }
    public Layer Rings { get; }
    public Layer Veils { get; }
    public Layer Words { get; }

    private Storm(string folder)
    {
        _sheet = new SpriteSheet(folder);
        Rings = new Layer(this, true, on => { for (int i = 0; i < 2; i++) Put(on, _course.Ring(i)); });
        Veils = new Layer(this, false, on => { for (int i = 0; i < 3; i++) Put(on, _course.Veil(i)); });
        Words = new Layer(this, true, on => { for (int i = 0; i < 5; i++) if (_course.Word(i) is { } word) Put(on, word); });
    }

    /// <param name="folder">La cartella "interfaccia"; niente se la sonda non ha ancora estratto il foglio.</param>
    public static Storm Of(string folder) => GameFiles.Exists(Path.Combine(folder, "wisp", "ritagli.ttd")) ? new Storm(Path.Combine(folder, "wisp")) : null;

    public bool Turns => _course != null;
    public void Rise() => (_course, _passed) = (new WhisperStorm(new GameRandom(Viewer.Luck)), 0);
    public void Fall() => _course?.Close();

    public void Pass(double delta)
    {
        if (_course == null) return;
        for (_passed = System.Math.Min(_passed + delta, Tick * 5); _passed >= Tick; _passed -= Tick) _course.Step();
        if (_course.Gone) _course = null;
        Rings.QueueRedraw();
        Veils.QueueRedraw();
        Words.QueueRedraw();
    }

    private void Put(Node2D on, WhisperStorm.Piece piece)
    {
        if (piece.Seen <= 0) return;
        var view = on.GetViewportRect().Size;
        float zoom = view.Y / 240;
        on.DrawSetTransform(new Vector2((view.X - 400 * zoom) / 2 + (piece.X + Leans) * zoom, piece.Y * zoom), piece.Turn, Vector2.One * piece.Scale * zoom);
        var tint = new Color(1, 1, 1, piece.Seen);
        if (piece.Part < 4000) _sheet.DrawSheet(on, piece.Part / 1000, tint); else _sheet.Draw(on, _sheet.Numbered(piece.Part), Vector2.Zero, tint);
    }

    public sealed partial class Layer : Node2D
    {
        private readonly Storm _of;
        private readonly System.Action<Node2D> _draws;
        public Layer() { }
        public Layer(Storm of, bool adds, System.Action<Node2D> draws)
        {
            (_of, _draws) = (of, draws);
            if (adds) Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        }
        public override void _Draw() { if (_of?._course != null) _draws(this); }
    }
}
