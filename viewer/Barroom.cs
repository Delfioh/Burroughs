using Burroughs.Formats;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Events;

namespace Burroughs.Viewer;

/// <summary>
/// Il locale in cui si svolge una scena che non parte dalla città (comando 032, 0x00317F34): quella di Ueno, `e076_02`, comincia sulla mappa. Sta in un mondo suo,
/// davanti a quello in cui si cammina. Quando si entra per ordinare qualcosa ci pensa <see cref="City"/>.
/// </summary>
public partial class Barroom : SubViewportContainer
{
    private readonly string _folder;
    private readonly EventStage _stage;
    private readonly SubViewport _world;
    private readonly Camera3D _camera;
    private FilmedScene _pub;
    private Drinkers _drinkers;
    private string _built;
    private double _time;

    public Barroom() { }

    public Barroom(string all, EventStage stage)
    {
        (_folder, _stage, Stretch, MouseFilter, Visible) = (Path.Combine(all, "taverna"), stage, true, MouseFilterEnum.Ignore, false);
        AddChild(_world = new SubViewport { OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible });
        _world.AddChild(_camera = new Camera3D { KeepAspect = Camera3D.KeepAspectEnum.Height });
        _world.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black } });
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    public override void _Process(double delta)
    {
        Visible = _stage?.Inside is > 0 && !Viewer.Blind && Built(_stage.Inside.Value);
        if (!Visible) return;
        _time += delta;
        double now = _time * 30;
        _drinkers.Pose(now);
        _pub.At(0, _camera);
        _pub.Pose(now % _pub.Steps);
    }

    private bool Built(int hall)
    {
        string name = Tavern.SceneOf(hall);
        if (_built == name) return _pub != null;
        if (_pub != null) { _pub.Model.QueueFree(); _drinkers.Free(); }
        (_built, _pub) = (name, null);
        if (!GameFiles.Exists(Path.Combine(_folder, name + ".glb"))) { GD.Print($"scene {name} is missing: run the probe again"); return false; }
        _pub = new FilmedScene(_world, _folder, name, name + "_0");
        _drinkers = new Drinkers(_world, _folder, name, _pub);
        _drinkers.Cast(System.Array.Empty<Burroughs.Formats.Patron>(), new System.Random((int)Viewer.Luck).Next);
        _pub.Model.Visible = true;
        _drinkers.Show(true);
        return true;
    }
}
