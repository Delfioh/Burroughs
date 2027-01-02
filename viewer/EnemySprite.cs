using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>Un nemico: legge il suo NKDW così com'è e disegna la posa del momento. L'origine del nodo è il punto a terra.</summary>
public partial class EnemySprite : Node2D
{
    /// <summary>Battiti al secondo: il gioco ne conta due a ogni fotogramma (0x001DFB60), e ne fa trenta al secondo.</summary>
    public double TicksPerSecond = 60;

    /// <summary>Quanto è alto sopra il punto a terra, in pixel del 3DS, nella prima posa.</summary>
    public float Height => _file.Poses[_file.At(0, 0).Pose] is { Length: > 0 } parts ? _file.Ground.Y - parts.Min(p => p.Y) : 0;

    /// <summary>Anche le figure perdono i bit che lo schermo del gioco non ha: la stessa perdita media dei fondali.</summary>
    private const string Dims = "COLOR.rgb = max(COLOR.rgb + veil - vec3(3.5, 1.5, 3.5) / 255.0, 0.0); }";
    private static readonly ShaderMaterial Squared = new() { Shader = new Shader { Code = "shader_type canvas_item;\nuniform float veil = 0.0;\nvoid fragment() { " + Dims } };
    private static readonly Lazy<ShaderMaterial> Redrawn = new(() => new()
    {
        Shader = new Shader { Code = "shader_type canvas_item;\nuniform float veil = 0.0;\n" + Upscale.Function + Upscale.Tinted + "void fragment() { COLOR = tint * redrawn(TEXTURE, UV); " + Dims },
    });
    private static ShaderMaterial Screen => Options.Redraws ? Redrawn.Value : Squared;

    private float _veil;
    /// <summary>Quanto bianco si somma ai suoi colori: è il lampeggio di chi viene mirato. Il materiale è di tutti, quindi chi lampeggia ne ha uno suo.</summary>
    public float Veil
    {
        set
        {
            if (value == _veil) return;
            _veil = value;
            if (value == 0) { Material = Screen; return; }
            if (Material == Screen) Material = new ShaderMaterial { Shader = Screen.Shader };
            ((ShaderMaterial)Material).SetShaderParameter("veil", value);
        }
    }

    /// <summary>Il numero del disegno, quello nel nome del file: più demoni possono avere lo stesso.</summary>
    public int Number { get; private init; }

    /// <summary>Il punto a terra, nelle coordinate del file.</summary>
    public int Chest => _file.Heights.Chest;
    public int Feet => _file.Heights.Feet;
    public Vector2 Ground => new(_file.Ground.X, _file.Ground.Y);

    /// <summary>Il riquadro della figura, senza la sua ombra.</summary>
    public Rect2 Frame => new(_file.Frame.X, _file.Frame.Y, _file.Frame.Width, _file.Frame.Height);

    /// <summary>La posa del momento in un'immagine quadrata, come i modelli delle morti se l'aspettano (0x0023ABD4), e dov'è il quadrato nelle coordinate del file: chi ne esce è tagliato.</summary>
    public (Texture2D Picture, Rect2 Square) Portrait(Vector2 corner, int side)
    {
        var square = new Rect2(corner, side, side);
        var from = _texture.GetImage();
        from.Convert(Image.Format.Rgba8);
        int times = Math.Max(1, from.GetWidth() / (int)_texture.GetSize().X); // a large picture: one point in so many is taken
        var to = Image.CreateEmpty(side, side, false, Image.Format.Rgba8);
        foreach (var p in _file.Poses[_file.At(0, _ticks).Pose])
        {
            if (p.Shadow) continue;
            // i pezzi sono pochi e grandi quanto il loro ritaglio: si copiano punto per punto, ognuno sopra i precedenti
            for (int y = 0; y < p.Height; y++)
                for (int x = 0; x < p.Width; x++)
                {
                    var at = (Vector2I)(new Vector2(p.X + x, p.Y + y) - square.Position).Round();
                    if (at.X < 0 || at.Y < 0 || at.X >= side || at.Y >= side) continue;
                    var on = new Vector2I((int)((p.U + (x + 0.5f) * p.SourceWidth / p.Width) * times), (int)((p.V + (y + 0.5f) * p.SourceHeight / p.Height) * times));
                    if (on.X < 0 || on.Y < 0 || on.X >= from.GetWidth() || on.Y >= from.GetHeight()) continue;
                    var over = from.GetPixelv(on);
                    over.A *= p.Alpha / 100f;
                    if (over.A > 0) to.SetPixelv(at, to.GetPixelv(at).Blend(over));
                }
        }
        return (ImageTexture.CreateFromImage(to), square);
    }

    private NkdwFile _file;
    private Texture2D _texture;
    private double _ticks;
    private NkdwKey _shown;
    /// <summary>Fra una posa e l'altra si disegna la via di mezzo (<see cref="NkdwFile.Tween"/>).</summary>
    private bool _smooth;
    private readonly List<NkdwPart> _parts = new();

    /// <summary>I disegni letti da poco, e quelli che si stanno leggendo in sottofondo: aprire il file è il grosso del tempo, e in battaglia i nemici sono quasi sempre gli stessi.</summary>
    private static readonly List<(string Path, Task<(Image Image, NkdwFile File, int Width, int Height)> Making)> Coming = new();
    private static readonly List<(string Path, NkdwFile File, Texture2D Texture)> Known = new();
    private const int Most = 32;
    /// <summary>Quanti disegni aspettano di servire: lo dice la riga della memoria.</summary>
    public static int Awaited => Coming.Count;

    /// <summary>The next ones are read from scratch: the pack of large pictures has changed.</summary>
    internal static void Forget() { Coming.Clear(); Known.Clear(); }

    private static (Image Image, NkdwFile File, int Width, int Height) Read(string nkdw)
    {
        var (image, file) = (Image.LoadFromFile(Path.ChangeExtension(nkdw, ".png")), NkdwFile.Parse(File.ReadAllBytes(nkdw)));
        if (!Options.Fluid && !Options.Redraws) return (image, file, image.GetWidth(), image.GetHeight());
        // With our enhancements on, large bodies are put back in one piece, or they come apart where the game cut them.
        if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
        var (whole, dots, width, height) = NkdwJoin.Join(file, image.GetData(), image.GetWidth(), image.GetHeight(), out var layout);
        if (Options.Fluid) Task.Run(() => whole.Study(0, dots, width, height)); // the midways arrive when they are ready
        if (HdPack.Large(Path.ChangeExtension(nkdw, ".png")) is { } large && large.GetWidth() / image.GetWidth() is > 1 and var times && large.GetWidth() == image.GetWidth() * times && large.GetHeight() == image.GetHeight() * times)
        {
            if (large.GetFormat() != Image.Format.Rgba8) large.Convert(Image.Format.Rgba8);
            return (Image.CreateFromData(width * times, height * times, false, Image.Format.Rgba8, layout.Enlarged(large.GetData(), times)), whole, width, height);
        }
        return (Image.CreateFromData(width, height, false, Image.Format.Rgba8, dots), whole, width, height);
    }

    /// <summary>
    /// Comincia a leggere un disegno che servirà fra poco. Va chiamata dal filo principale, come Load. Chi si annuncia e poi non si incontra lascia il posto ai nuovi: se no dopo
    /// qualche zona i posti erano tutti presi, e da lì in poi ogni battaglia rileggeva i disegni entrando.
    /// </summary>
    public static void Begin(string nkdw)
    {
        int at = Coming.FindIndex(c => c.Path == nkdw);
        if (at >= 0) { var again = Coming[at]; Coming.RemoveAt(at); Coming.Add(again); return; }
        if (Known.Exists(k => k.Path == nkdw) || !File.Exists(nkdw)) return;
        if (Coming.Count >= Most) Coming.RemoveAt(0);
        Coming.Add((nkdw, Task.Run(() => Read(nkdw))));
    }

    public static EnemySprite Load(string nkdw)
    {
        int at = Known.FindIndex(k => k.Path == nkdw);
        var one = at >= 0 ? Known[at] : default;
        if (at >= 0) Known.RemoveAt(at);
        else
        {
            int ahead = Coming.FindIndex(c => c.Path == nkdw);
            var making = ahead >= 0 ? Coming[ahead].Making : null;
            if (ahead >= 0) Coming.RemoveAt(ahead);
            var (image, read, width, height) = making?.GetAwaiter().GetResult() ?? Read(nkdw);
            one = (nkdw, read, image.GetWidth() > width ? HdPack.Texture(image, width, height) : ImageTexture.CreateFromImage(image));
        }
        Known.Add(one);
        if (Known.Count > Most) Known.RemoveAt(0);
        return new EnemySprite
        {
            Name = Path.GetFileNameWithoutExtension(nkdw), _file = one.File,
            Number = int.TryParse(Path.GetFileNameWithoutExtension(nkdw)[2..], out int number) ? number : 0,
            _ticks = GD.Randf() * one.File.Duration(0), // come nel gioco: due nemici uguali non si muovono insieme
            _texture = one.Texture, TextureFilter = HdPack.Filter, Material = Screen,
        };
    }

    public override void _Process(double delta)
    {
        _ticks += delta * TicksPerSecond;
        if (_smooth = Options.Fluid)
        {
            _shown = _file.Tween(0, _ticks, _parts);
            QueueRedraw();
            return;
        }
        var key = _file.At(0, _ticks);
        if (key == _shown) return;
        _shown = key;
        QueueRedraw();
    }

    public override void _Draw() => Paint(this, true);

    private int[] _weave = Array.Empty<int>();
    private Vector2[] _nodes = Array.Empty<Vector2>(), _dots = Array.Empty<Vector2>();
    private Color[] _tints = Array.Empty<Color>();
    private int _corners, _sides;

    /// <summary>
    /// Tutta la figura in un disegno solo: ogni pezzo è una griglia di triangoli, di due se sta com'è, coi nodi spostati di quanto dice <see cref="Morph"/> se si piega. Pezzo per pezzo erano una ventina di disegni a
    /// nemico, ognuno con la sua memoria da chiedere e restituire a ogni fotogramma.
    /// </summary>
    private void Paint(Node2D on, bool shadow)
    {
        on.DrawSetTransform(new Vector2(_shown.X, _shown.Y), 0, new Vector2(_shown.ScaleX, _shown.ScaleY) / 100);
        if (!_smooth) // com'è nel gioco: rettangoli interi, che il motore mette insieme da sé
        {
            foreach (var p in _file.Poses[_shown.Pose])
                if (shadow || !p.Shadow) on.DrawTextureRectRegion(_texture, new Rect2(new Vector2(p.X, p.Y) - Ground, p.Width, p.Height), new Rect2(p.U, p.V, p.SourceWidth, p.SourceHeight), new Color(1, 1, 1, p.Alpha / 100f));
            return;
        }
        (_corners, _sides) = (0, 0);
        var parts = _parts;
        int corners = 0, sides = 0;
        for (int i = 0; i < parts.Count; i++)
            if (shadow || !parts[i].Shadow) (corners, sides) = (corners + (parts[i].Bend is { } b ? b.Across * b.Down : 4), sides + (parts[i].Bend is { } c ? (c.Across - 1) * (c.Down - 1) : 1) * 6);
        if (corners == 0) return;
        // le misure crescono a scatti e non calano: ciò che avanza sono triangoli senza area
        if (corners > _nodes.Length) (_nodes, _dots, _tints) = (new Vector2[corners + 128], new Vector2[corners + 128], new Color[corners + 128]);
        if (sides > _weave.Length) _weave = new int[sides + 600];
        for (int i = 0; i < parts.Count; i++) if (shadow || !parts[i].Shadow) Lay(parts[i]);
        Array.Clear(_weave, _sides, _weave.Length - _sides);
        RenderingServer.CanvasItemAddTriangleArray(on.GetCanvasItem(), _weave, _nodes, _tints, _dots, null, null, _texture.GetRid());
    }

    private void Lay(NkdwPart p)
    {
        var (across, down) = p.Bend is { } bend ? (bend.Across, bend.Down) : (2, 2);
        var (size, ground, tint, first) = (_texture.GetSize(), Ground, new Color(1, 1, 1, p.Alpha / 100f), _corners);
        for (int j = 0, n = 0; j < down; j++)
            for (int i = 0; i < across; i++, n++, _corners++)
            {
                float a = i / (across - 1f), b = j / (down - 1f);
                var at = new Vector2(p.X + a * p.Width, p.Y + b * p.Height) - ground;
                if (p.Bend != null) at += new Vector2(p.Bend.X[n], p.Bend.Y[n]) * p.Bent;
                (_nodes[_corners], _dots[_corners], _tints[_corners]) = (at, new Vector2(p.U + a * p.SourceWidth, p.V + b * p.SourceHeight) / size, tint);
                if (i + 1 == across || j + 1 == down) continue;
                int c = first + n;
                (_weave[_sides], _weave[_sides + 1], _weave[_sides + 2], _weave[_sides + 3], _weave[_sides + 4], _weave[_sides + 5]) = (c, c + 1, c + across, c + 1, c + across + 1, c + across);
                _sides += 6;
            }
    }

    /// <summary>La sagoma di un nemico, piena del numero che dice quanto è vicino: la guarda chi potrebbe finirgli dietro.</summary>
    public sealed partial class Cutout : Node2D
    {
        private static readonly Shader Filled = new() { Code = "shader_type canvas_item;\nuniform float rank;\nvoid fragment() { if (COLOR.a < 0.5) discard; COLOR = vec4(rank / 255.0, 0.0, 0.0, 1.0); }" };
        private EnemySprite _of;

        public Cutout() => (Material, TextureFilter) = (new ShaderMaterial { Shader = Filled }, TextureFilterEnum.Nearest);

        public void Follow(EnemySprite of, int rank)
        {
            (_of, Position, Scale, ZIndex, Visible) = (of, of.Position, of.Scale, rank, true);
            ((ShaderMaterial)Material).SetShaderParameter("rank", rank);
            QueueRedraw();
        }

        public override void _Draw() => _of?.Paint(this, false);
    }
}
