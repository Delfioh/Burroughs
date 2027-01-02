using Burroughs.Formats;
using System;
using System.IO;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// La sala di Mido, che nel gioco riempie lo schermo di sopra per tutto il tempo che si sta da lui (camp/jakyou_all e jakyou_all_mido, 0x001F2F58): la telecamera
/// la gira piano, da capo ogni 510 passi, e Mido si muove con lei (0x0026C7E8). A schermo singolo sta dietro alle pagine, e si vede intera quando parla.
/// </summary>
public partial class Hall : SubViewportContainer
{
    private readonly FilmedScene _room, _keeper;
    private readonly Camera3D _camera;
    private double _time;

    private Hall(string folder)
    {
        (Stretch, MouseFilter) = (true, MouseFilterEnum.Ignore);
        var world = new SubViewport { OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(world);
        world.AddChild(_camera = new Camera3D { KeepAspect = Camera3D.KeepAspectEnum.Height });
        world.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black } });
        _room = new FilmedScene(world, folder, Room, Room);
        _keeper = new FilmedScene(world, folder, Keeper);
        (_room.Model.Visible, _keeper.Model.Visible) = (true, true);
        Show(0);
    }

    private const string Room = "jakyou_all", Keeper = "jakyou_all_mido";

    /// <summary>Null se la sonda non l'ha preparata.</summary>
    public static Hall Of(string all)
    {
        string folder = Path.Combine(all, "rito");
        if (Viewer.Blind || !GameFiles.Exists(Path.Combine(folder, Room + ".glb")) || !GameFiles.Exists(Path.Combine(folder, Keeper + ".glb")) || !GameFiles.Exists(Path.Combine(folder, Room + ".telecamera.json"))) return null;
        try { return new Hall(folder); }
        catch (Exception e) when (e is IOException or InvalidDataException) { GD.PrintErr($"No Mido's hall: {e.Message}"); return null; }
    }

    /// <summary>Durante i risultati di una fusione Mido non c'è (visto in Pocky).</summary>
    public bool Kept { set => _keeper.Model.Visible = value; }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        _time += Math.Min(delta, 5 / 30.0);
        Show(_time * 30 % _room.StepsOf(0));
    }

    private void Show(double step)
    {
        _room.At(step, _camera);
        _keeper.Pose(step);
    }
}
