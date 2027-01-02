using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Field;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// Il protagonista a piedi: uno scheletro con le sue animazioni, e addosso i pezzi dei vestiti che porta. Le tre luci sono sue, il
/// fondale ne ha altre.
/// </summary>
public partial class Hero : Node3D
{
    private const string Bones = "pl01_00";
    /// <summary>La divisa dei Samurai: elmo, busto e gambe con cui comincia Naraku.</summary>
    internal static readonly int[] Uniform = { 420, 540, 660 };
    /// <summary>Quanto ci mette a passare da un'animazione all'altra: 5 passi (letto in memoria, +0x58).</summary>
    private const float Blend = 5 / 30f;

    /// <summary>La spada in pugno. Le altre tre armi (arm01, 02, 03) hanno animazioni loro: quale arma porti quale non è ancora letto.</summary>
    /// <summary>
    /// L'arma in mano sulla mappa (player_arms/armNN): spada, lama di energia, lancia o mazza, secondo quella che porta (MapSystemTable, tabella 0, 4 byte; 0x0020D9AC).
    /// </summary>
    private static int Hand(string folder, IEnumerable<int> worn)
    {
        string file = Path.Combine(folder, "MapSystemTable.tbb");
        if (GameFiles.Exists(file) && TbcrFile.Parse(GameFiles.ReadAllBytes(file)).Tables[0] is var arms)
            for (int i = 0; i < arms.RowCount; i++)
                if (worn.Contains(BitConverter.ToInt16(arms.Row(i)))) return Math.Clamp((int)BitConverter.ToInt16(arms.Row(i)[2..]), 0, 3);
        return 0;
    }

    /// <summary>Quale delle quattro armi ha in mano: vedi <see cref="Burroughs.Field.Swing"/>.</summary>
    public int Arm { get; private set; }
    private string Stroke => Clip(Burroughs.Field.Swing.All[Arm].Clip);
    /// <summary>Quanto ci mette ad alzarla: 3 passi, e solo allora la spada compare.</summary>
    private const float Draws = 3 / 30f;

    private AnimationPlayer _player, _swing;
    private Node3D _sword;
    private StageMotion _trail;
    private double _swung;
    private FieldLook _look;
    private string _playing;

    /// <param name="folder">La cartella "luoghi" scritta dalla sonda.</param>
    public void Dress(string folder, IEnumerable<int> worn, FieldLook look)
    {
        string wardrobe = Path.Combine(folder, "vestiti");
        var body = Bare(folder);
        AddChild(body);
        var skeleton = GlbScene.Skeletons(body).First();
        _player = GlbScene.Player(body);
        _player.PlaybackDefaultBlendTime = Blend;
        _player.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        foreach (string clip in new[] { Clip(0), Clip(2) }) _player.GetAnimation(clip).LoopMode = Animation.LoopModeEnum.Linear;

        foreach (string piece in Pieces(folder, worn)) Put(folder, piece, skeleton);
        Arm = Hand(folder, worn);
        _sword = Load(wardrobe, $"arm{Arm:00}");
        AddChild(_sword); // ha un'animazione sua, già con i piedi della figura per origine: non va appesa alla mano
        _swing = GlbScene.Player(_sword);
        _trail = _sword.FindChildren("*", owned: false).OfType<StageMotion>().FirstOrDefault();
        _swing.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        _look = look;
        Lamps(this, look.Figures, true);
        Walk(false);
        _player.Advance(0);
    }

    /// <summary>Lo scheletro da solo.</summary>
    internal static Node3D Bare(string folder)
    {
        var body = Load(Path.Combine(folder, "vestiti"), Bones);
        // Il file ha anche tre pezzi di prova senza disegno: nel gioco non si vedono mai.
        foreach (var mesh in GlbScene.Meshes(body).ToArray()) mesh.QueueFree();
        return body;
    }

    /// <summary>Appende un pezzo allo scheletro. Ogni pezzo ne porta una copia: si tiene la carne e la si butta.</summary>
    internal static MeshInstance3D[] Put(string folder, string piece, Skeleton3D skeleton)
    {
        var part = Load(Path.Combine(folder, "vestiti"), piece);
        var meshes = GlbScene.Meshes(part).ToArray();
        foreach (var mesh in meshes)
        {
            mesh.GetParent().RemoveChild(mesh);
            mesh.Owner = null;
            skeleton.AddChild(mesh);
            mesh.Skeleton = "..";
        }
        part.Free();
        return meshes;
    }

    internal static string[] Pieces(string folder, IEnumerable<int> worn)
    {
        var all = Gear.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(folder, "ItemTable.tbb"))));
        var on = worn.Where(all.ContainsKey).Select(i => all[i]).ToArray();
        Gear Worn(GearKind kind) => on.FirstOrDefault(g => g.Kind == kind) ?? throw new InvalidDataException($"--vesti: {kind} is missing");
        string fits = Path.Combine(folder, "vesti.txt");
        var outfit = new Outfit();
        if (GameFiles.Exists(fits)) using (var file = new StreamReader(GameFiles.At(fits))) outfit = Outfit.Load(file);
        return outfit.Pieces(Worn(GearKind.Head), Worn(GearKind.Body), Worn(GearKind.Legs));
    }

    private static Node3D Load(string wardrobe, string name) =>
        GlbScene.Copy(Path.Combine(wardrobe, name + ".glb"), out var error) ?? throw new InvalidDataException($"{name}.glb: {error}");

    internal static string Clip(int number) => $"{Bones}_{number:000}";

    /// <summary>Fermo è l'animazione 0, che dura quattro secondi; la corsa è la 2, un passo e l'altro in 18 fotogrammi.</summary>
    public void Walk(bool moving)
    {
        string clip = Clip(moving ? 2 : 0);
        _sword.Visible = false;
        if (_playing != clip) _player.Play(_playing = clip);
    }

    /// <summary>L'animazione chiesta da uno script, e in quanti passi ci si arriva.</summary>
    public void Take(int number, float blend)
    {
        _sword.Visible = false;
        string clip = Clip(number);
        if (_playing != clip && _player.HasAnimation(clip)) _player.Play(_playing = clip, blend / 30);
    }

    /// <summary>I gesti di chi passa da un punto all'altro: porte, cunicoli, salti.</summary>
    /// <summary>In quanti passi un gesto prende il posto di quello di prima: il numero che ogni stato scrive accanto al gesto (da 0x0027154C a 0x002EA864).</summary>
    private static int Melts(Gesture gesture) => gesture switch
    {
        Gesture.Ascend or Gesture.Descend or Gesture.Rise or Gesture.Land => 0,
        Gesture.LookUp or Gesture.LookDown => 2,
        Gesture.Jump or Gesture.Swept or Gesture.Leap => 3,
        _ => 5,
    };

    public void Act(Gesture gesture)
    {
        _sword.Visible = false;
        string clip = Clip((int)gesture);
        if (_playing != clip) _player.Play(_playing = clip, Melts(gesture) / 30.0);
    }

    /// <summary>Il colpo, con il gesto dell'arma che si ha in mano. La spada si vede solo adesso, con la sua scia.</summary>
    /// <param name="again">Un altro colpo attaccato a questo: il gesto riparte.</param>
    public void Slash(bool again)
    {
        string clip = Stroke;
        if (_playing == clip && !again) return;
        _player.Play(_playing = clip, Draws);
        if (again) _player.Seek(0);
        _swing.Play(_swing.GetAnimationList()[0]);
        GlbScene.Set(_sword, "ambient", Vector3.One); // qui, perché il luogo dà la sua luce a tutta la figura
        _swung = 0;
    }

    public bool Slashing => _playing == Stroke;

    public void Advance(double seconds)
    {
        _player.Advance(seconds);
        if (_playing != Stroke) return;
        // L'animazione della spada comincia tre passi dopo quella del corpo: con quello scarto l'elsa segue la mano.
        _swung += seconds;
        _sword.Visible = _swung > Draws - 0.001;
        double at = Math.Clamp(_swung - Draws, 0, _swing.CurrentAnimationLength);
        _swing.Seek(at, true);
        if (_trail != null) _trail.Pinned = at;
    }

    /// <summary>I colori delle tre luci delle figure.</summary>
    /// <param name="third">Falso dove la terza l'ha presa il luogo per il suo pavimento.</param>
    public static void Lamps(Node3D on, FigureLights look, bool third)
    {
        var fill = third ? look.Fill : new FigureLight(default, default, 0);
        GlbScene.Set(on, "lamp_diffuse", new[] { To(look.Key.Diffuse), To(look.Rim.Diffuse), To(fill.Diffuse) });
        GlbScene.Set(on, "lamp_gloss", new[] { To(look.Key.Gloss), To(look.Rim.Gloss), To(fill.Gloss) });
        GlbScene.Set(on, "lamp_sheen", new[] { look.Key.Sheen, look.Rim.Sheen, fill.Sheen });
    }

    /// <summary>Le luci seguono la telecamera: vanno rimesse a posto a ogni fotogramma. Rende dove sta la terza.</summary>
    public Vector4 Light(Vector3 eye, Vector3 look, IEnumerable<Node3D> others)
    {
        static System.Numerics.Vector3 Back(Vector3 v) => new(v.X, v.Y, v.Z);
        var (rim, fill) = FieldLook.Lamps(Back(eye), Back(look), Position.Y);
        var at = new[] { new Vector4(_look.ToKey.X, _look.ToKey.Y, _look.ToKey.Z, 0), new Vector4(rim.X, rim.Y, rim.Z, 1), new Vector4(fill.X, fill.Y, fill.Z, 1) };
        foreach (var one in others.Prepend(this)) GlbScene.Set(one, "lamp_at", at);
        return new Vector4(fill.X, fill.Y, fill.Z, 1);
    }

    private static Vector3 To(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
}
