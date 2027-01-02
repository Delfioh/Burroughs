using Burroughs.Formats;
using System;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>
/// Il rito della fusione, in tre dimensioni: Mido, i demoni dati, e chi ne nasce (camp/jakyou_unionN, 0x001EE99C). Una scena per due, tre e quattro demoni e una per
/// quando va storta; le figure dei demoni sono quelle della battaglia, disegnate in un quadrato di 256 pixel e messe al posto di tx_devil1 e seguenti.
/// </summary>
public partial class Rite : SubViewportContainer
{
    private const int Side = 256;
    /// <summary>Il nuovo nato: quanto sta davanti a ciò che la telecamera guarda, in piano, e a che altezza (0x0032B0BC).</summary>
    private const float Ahead = 20, Height = -7.5f;
    /// <summary>
    /// Quanto lontano è il punto guardato: la telecamera del rito ha solo una direzione, e il gioco la allunga (0x002A0DE8, +0x52C). Quanto, si è misurato sul nuovo nato in
    /// Pocky; chi scrive quel numero non è stato trovato.
    /// </summary>
    private const float Reach = 94;

    private readonly FilmedScene _scene;
    private readonly Camera3D _camera;
    private readonly EnemySprite _child;
    private readonly ColorRect _light;
    private double _time;
    private int _heard = -1, _ring;

    public RiteCourse Course { get; }
    /// <summary>Come si suona e come si ferma un suono.</summary>
    public Func<int, int> Ring { get; init; }
    public Action<int> Silence { get; init; }

    /// <summary>Passi del gioco dall'inizio, e se il rito è finito.</summary>
    public double Step => _time * 30;
    public bool Over => Step >= _scene.StepsOf(0);
    private readonly bool _still;

    private Rite(string folder, string name, RiteCourse course, string[] figures, string child)
    {
        Course = course;
        _still = name.EndsWith("_loop");
        (Stretch, MouseFilter) = (true, MouseFilterEnum.Ignore);
        var world = new SubViewport { OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(world);
        world.AddChild(_camera = new Camera3D { KeepAspect = Camera3D.KeepAspectEnum.Height });
        world.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black } });
        _scene = new FilmedScene(world, folder, name, name);
        _scene.Model.Visible = true;
        for (int i = 0; i < figures.Length; i++)
        {
            if (Viewer.Blind || !GameFiles.Exists(figures[i]) || EnemySprite.Load(figures[i]) is not { } figure) continue;
            var stand = new SubViewport { Size = new Vector2I(Side, Side), TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            world.AddChild(stand); // non qui sotto: il contenitore stira e disegna sullo schermo ogni finestra che ha
            stand.AddChild(figure);
            // In mezzo al quadrato, coi piedi in fondo: la figura si disegna già a partire dai suoi piedi.
            figure.Position = new Vector2(Side / 2f, Side);
            GlbScene.Set(_scene.Model, "tex0", stand.GetTexture(), new[] { $"mat_devil{i + 1}" });
        }
        if (!Viewer.Blind && GameFiles.Exists(child) && EnemySprite.Load(child) is { } born) world.AddChild(_child = born);
        world.AddChild(_light = new ColorRect { Color = _still ? Colors.Transparent : Colors.Black });
        _scene.At(0, _camera);
    }

    /// <summary>Il rito per quei demoni, o null se la sonda non l'ha preparato o il gioco non ne ha uno per così tanti.</summary>
    /// <param name="after">La scena com'è a rito finito, che resta dietro al nuovo nato (0x00329DA4).</param>
    public static Rite For(string all, int[] demons, int child, bool stray, bool after = false, Func<int, int> ring = null, Action<int> silence = null)
    {
        string folder = Path.Combine(all, "rito"), name = (stray ? "jakyou_union2_ac" : $"jakyou_union{demons.Length}") + (after ? "_loop" : "");
        if (!GameFiles.Exists(Path.Combine(folder, name + ".glb")) || !GameFiles.Exists(Path.Combine(folder, name + ".telecamera.json"))) return null;
        string Figure(int demon) => Path.Combine(all, "battaglia", "nemici", $"en{Party.PictureOf(demon):000}.bin");
        try { return new Rite(folder, name, new RiteCourse(demons.Length, stray), demons.Select(Figure).ToArray(), Figure(child)) { Ring = ring, Silence = silence }; }
        catch (Exception e) when (e is IOException or InvalidDataException) { GD.PrintErr($"No ritual: {e.Message}"); return null; }
    }

    public override void _Process(double delta)
    {
        _time += Math.Min(delta, 5 / 30.0);
        Hear();
        Pose();
    }

    private void Hear()
    {
        if (_still) return;
        for (; _heard < (int)Step; )
        {
            _heard++;
            int sound = _heard == 0 ? Course.Opening : Course.SoundAt(_heard);
            if (sound != 0) _ring = Ring?.Invoke(sound) ?? 0;
        }
    }

    /// <summary>Il tasto che salta: porta al lampo, non alla fine (0x00329DA4).</summary>
    public void Skip()
    {
        if (_still || Course.Skip((int)Step) is not var (to, sound)) return;
        (_time, _heard) = (to / 30.0, to - 1);
        if (sound != 0)
        {
            if (_ring != 0) Silence?.Invoke(_ring);
            _ring = Ring?.Invoke(sound) ?? 0;
        }
        Hear();
        Pose();
    }

    private void Pose()
    {
        // Dopo, la telecamera sta ferma e la scena continua a girare.
        if (_still) _scene.Pose(Step % Math.Max(1, _scene.Steps)); else _scene.At(Math.Min(Step, _scene.StepsOf(0) - 1), _camera);
        var size = (Vector2)((SubViewport)_light.GetParent()).Size;
        _light.Size = size;
        if (!_still) _light.Color = Step < RiteCourse.Opens ? new Color(0, 0, 0, 1 - (float)Step / RiteCourse.Opens) : new Color(1, 1, 1, Course.Flash(Step));
        if (_child == null) return;
        _child.Visible = _still ? Step < RiteCourse.Leaves : Course.Shows(Step);
        if (_still) _child.Modulate = new Color(1, 1, 1, Math.Max(0, 1 - (float)Step / RiteCourse.Leaves));
        var (from, to, _) = _scene.Eye(_still ? 0 : Math.Min(Step, _scene.StepsOf(0) - 1));
        var look = from + (to - from).Normalized() * Reach;
        var way = new Vector3(look.X - from.X, 0, look.Z - from.Z).Normalized();
        _child.Position = _camera.UnprojectPosition(new Vector3(look.X, Height, look.Z) + way * Ahead);
        _child.Scale = Vector2.One * size.Y / 240;
    }

    /// <summary>Il nuovo nato se n'è andato, e può parlare da vicino.</summary>
    public bool Empty => _still && Step >= RiteCourse.Leaves;
}
