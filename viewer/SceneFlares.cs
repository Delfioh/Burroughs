using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Formats;
using Matrix4x4 = System.Numerics.Matrix4x4;
using Point3 = System.Numerics.Vector3;

namespace Burroughs.Viewer;

/// <summary>
/// Gli effetti di battaglia dentro una scena (comandi 0BB, 081, 0BD, 0BE, 0BC; EV_NNN.eft, 0x002F5EC8). Stanno nell'origine e li guarda una telecamera ferma
/// a cinque unità, con sessanta gradi di campo (0x002217D8). Sopra le immagini e chi sta in piedi, sotto i messaggi.
/// </summary>
internal sealed partial class SceneFlares : Control
{
    private const double Step = 1 / 60.0;
    private const float Away = 5, Near = 0.1f;
    private static readonly float Lens = 1 / MathF.Tan(MathF.PI / 6);

    private readonly string _folder;
    private readonly EffectBoard _board = new();
    private readonly List<EffectPlay> _plays = new();
    private readonly Dictionary<string, Texture2D> _pictures = new();
    private double _clock;

    public SceneFlares() { }
    public SceneFlares(string all) => (_folder, MouseFilter) = (Path.Combine(all, "battaglia", "effetti"), MouseFilterEnum.Ignore);

    public override void _Ready() => AddChild(_board);

    /// <summary>Comincia l'effetto, o con 0 li toglie tutti.</summary>
    /// <returns>Quanti trentesimi dura; zero se il file non c'è.</returns>
    public int Play(int number)
    {
        if (number == 0) { _plays.Clear(); return 0; }
        string file = Path.Combine(_folder, $"EV_{number:000}.eft");
        if (!GameFiles.Exists(file)) return 0;
        var read = EffectFile.Parse(GameFiles.ReadAllBytes(file));
        _plays.Add(new EffectPlay(read, Point3.Zero, 1) { Dissolves = Options.Fluid });
        // Quanto dura lo si sa solo facendolo passare: la prova ha i suoi numeri a caso, ma i tempi stanno nel file.
        var trial = new EffectPlay(read, Point3.Zero, 1);
        while (!trial.Over && trial.Age < 3600) trial.Step();
        Traced.Note($"effetto EV_{number:000}, {trial.Age} sessantesimi");
        return (trial.Age + 1) / 2;
    }

    public override void _Process(double delta)
    {
        if (_plays.Count == 0) { if (Visible) { Visible = false; _board.Show(Enumerable.Empty<EffectQuad>(), _ => null, Picture); } return; }
        Visible = true;
        for (_clock += delta; _clock >= Step; _clock -= Step) foreach (var play in _plays) play.Step();
        _plays.RemoveAll(p => p.Over);
        var size = GetViewportRect().Size;
        var camera = Matrix4x4.CreateTranslation(0, 0, Away);
        _board.Show(_plays.SelectMany(p => p.Quads(camera)), p => Away - p.Z < Near ? null : size / 2 + new Vector2(p.X, -p.Y) * (size.Y / 2 * Lens / (Away - p.Z)), Picture);
    }

    private Texture2D Picture(string name)
    {
        if (_pictures.TryGetValue(name, out var known)) return known;
        string file = Path.Combine(_folder, "tex", name + ".tga");
        var image = new Image();
        return _pictures[name] = GameFiles.Exists(file) && image.LoadTgaFromBuffer(GameFiles.ReadAllBytes(file)) == Error.Ok ? ImageTexture.CreateFromImage(image) : null;
    }
}
