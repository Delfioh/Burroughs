using System;
using System.IO;
using System.Linq;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Una partita nuova comincia da e001_01: gli avvisi, la caduta tra le nuvole con le voci, il nome, il filmato. Qui c'è la caduta; gli
/// script li esegue il <see cref="Director"/>, e quando uno parte per una mappa si passa a <see cref="Field"/>.
///   -- --evento=e001_01          quale procedura (predefinita e001_01)
///   -- --passo=600               salta a quel passo dell'evento, senza suoni
///   -- --premi=1500,1600         passi in cui premere il tasto; "sempre" sfoglia tutto da solo
///   -- --eventi=cartella         dove la sonda ha scritto gli eventi (predefinita ../uscita/eventi)
///   -- --foto=file.png           salva un'immagine e chiude; con --attesa=5 dopo cinque secondi veri
/// </summary>
public partial class Event : Node3D
{
    private const double Tick = 1 / 30.0;
    private const int FallingStart = 1, FallingLoop = 0;

    private Director _director;
    internal Director Director => _director;
    private int _fallen;
    private double _time;
    private FilmedScene _fall;
    private Camera3D _camera;

    public override void _Ready()
    {
        AddChild(_camera = new Camera3D { KeepAspect = Camera3D.KeepAspectEnum.Height });
        AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black } });
        if (Viewer.Argument("giro") is { } which) { AddChild(new SceneTour(which)); SetProcess(false); return; }
        string folder = Where.Part("eventi");
        try
        {
            if (!Story.Playing) Story.Begin();
            Story.Skip();
            AddChild(_director = new Director(Path.Combine(folder, ".."), folder, white: true));
            _fall = new FilmedScene(this, folder, "oc_loop", "oc_loop", "oc_start");
            if (GetViewport().GetVisibleRect().Size is var size && size.X * 3 > size.Y * 5.1f) Stretch(_fall.Model);
            _director.Start(Viewer.Argument("evento") ?? "e001_01");
        }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException)
        {
            GD.PrintErr($"Non trovo gli eventi: {e.Message}\nPrima serve la sonda: dotnet run --project Burroughs.Probe -- <cartella di smt4-extract>");
            SetProcess(false);
            return;
        }
        if (int.TryParse(Viewer.Argument("passo"), out int step)) Skip(step);
        Show();
        if (Viewer.Argument("foto") is { } photo) { SetProcess(Viewer.Argument("attesa") != null); TakePhoto(photo); }
    }

    private readonly bool _always = Viewer.Argument("premi") == "sempre";
    private readonly System.Collections.Generic.HashSet<int> _presses = (Viewer.Argument("premi") is { } p && p != "sempre" ? p : "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToHashSet();

    private void Skip(int steps)
    {
        _director.Silent = true;
        while (_director.Passed < steps && _director.Running)
        {
            Step();
        }
        _director.Silent = false;
        _director.Listen();
    }

    public override void _Process(double delta)
    {
        _time += Pace.Lived(delta);
        while (_time >= Tick && _director.Running) { _time -= Tick; Step(); }
        if (_director.Running) { Show(); return; }
        // Lo script è partito per una mappa o per la città: il resto lo racconta lei.
        var stage = _director.Stage;
        if (stage.TakeTown() is { } town)
        {
            Story.Town = town.Map ?? Story.Town;
            SetProcess(false);
            GetTree().ChangeSceneToFile("res://City.tscn");
            return;
        }
        if (stage.TakeTerminal() is { } terminal && TerminalScene.Open(this, terminal)) { SetProcess(false); return; }
        (Story.Travel, Story.OnArrival) = (stage.TakeTravel(), stage.TakeArrival()?.Procedure);
        SetProcess(false);
        GetTree().ChangeSceneToFile("res://Field.tscn");
    }

    private void Step()
    {
        var stage = _director.Stage;
        bool falling = stage.Scene;
        if (_always ? _director.Passed % 12 == 0 : _presses.Contains(_director.Passed)) _director.Press();
        _director.Step();
        if (stage.Scene && !falling) { _fallen = 0; _fall.Play("oc_start"); }
        else if (stage.Scene && ++_fallen == _fall.StepsOf(FallingStart)) _fall.Play("oc_loop");
    }

    private new void Show()
    {
        bool falls = _fall.Model.Visible = _director.Stage.Scene;
        if (!falls) return;
        int start = _fall.StepsOf(FallingStart);
        bool first = _fallen < start;
        _fall.At((first ? _fallen : (_fallen - start) % _fall.StepsOf(FallingLoop)) + _time / Tick, _camera, first ? FallingStart : FallingLoop);
    }

    /// <summary>
    /// Le nuvole della caduta sono strisce larghe 2559, e quelle lontane finiscono dentro l'inquadratura: fra la fine di una e quella della compagna si vede il buio dietro, un riquadro
    /// scuro che cresce e scappa di lato. Sul 3DS capita sul bordo, su uno schermo largo in piena vista. La trama si ripete ogni 512, quindi una copia per parte continua senza giunture.
    /// </summary>
    private static void Stretch(Node3D clouds)
    {
        foreach (var one in GlbScene.Meshes(clouds))
        {
            if (one.Mesh is not ArrayMesh mesh || mesh.GetSurfaceCount() != 1) continue;
            float wide = mesh.GetAabb().Size.X;
            if (wide > 4600) { one.Scale = new Vector3(1.25f, 1, 1); continue; } // il cielo dietro a tutto: finirebbe poco oltre i 16:9
            if (wide is not (> 2550 and < 2570)) continue;
            var arrays = mesh.SurfaceGetArrays(0);
            var places = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            // Una striscia è un po' inclinata: la copia comincia dove finisce lei, anche in altezza.
            float first = places.Min(p => p.X), last = places.Max(p => p.X);
            var on = new Vector3(last - first, places.Where(p => p.X > last - 3).Average(p => p.Y) - places.Where(p => p.X < first + 3).Average(p => p.Y), 0);
            var wider = new Godot.Collections.Array();
            for (int kind = 0; kind < arrays.Count; kind++)
                wider.Add(arrays[kind].VariantType switch
                {
                    Variant.Type.PackedVector3Array when kind == (int)Mesh.ArrayType.Vertex => new[] { -1, 0, 1 }.SelectMany(by => places.Select(p => p + on * by)).ToArray(),
                    Variant.Type.PackedVector3Array => Thrice(arrays[kind].AsVector3Array()),
                    Variant.Type.PackedVector2Array => Thrice(arrays[kind].AsVector2Array()),
                    Variant.Type.PackedColorArray => Thrice(arrays[kind].AsColorArray()),
                    Variant.Type.PackedFloat32Array => Thrice(arrays[kind].AsFloat32Array()),
                    Variant.Type.PackedInt32Array when kind == (int)Mesh.ArrayType.Index => Enumerable.Range(0, 3).SelectMany(n => arrays[kind].AsInt32Array().Select(i => i + n * places.Length)).Chunk(3)
                        .OrderBy(t => t.Average(i => places[i % places.Length].Z)).SelectMany(t => t).ToArray(), // due file per strato: prima la più lontana, di tutte e tre le copie
                    Variant.Type.PackedInt32Array => Thrice(arrays[kind].AsInt32Array()),
                    _ => arrays[kind],
                });
            var made = new ArrayMesh();
            made.AddSurfaceFromArrays(mesh.SurfaceGetPrimitiveType(0), wider);
            made.SurfaceSetMaterial(0, mesh.SurfaceGetMaterial(0));
            one.Mesh = made;
        }
    }

    private static T[] Thrice<T>(T[] all) => all.Concat(all).Concat(all).ToArray();

    public override void _UnhandledInput(InputEvent e)
    {
        if (!_director.Running || _director.Naming) return;
        if (e.IsActionPressed("ui_accept")) _director.Press();
        else if (e.IsActionPressed("ui_down")) _director.Choose(1);
        else if (e.IsActionPressed("ui_up")) _director.Choose(-1);
        else if (e.IsActionPressed("ui_cancel")) _director.Cancel();
    }

    private async void TakePhoto(string file)
    {
        if (double.TryParse(Viewer.Argument("attesa"), System.Globalization.CultureInfo.InvariantCulture, out double wait)) await ToSignal(GetTree().CreateTimer(wait), SceneTreeTimer.SignalName.Timeout);
        for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(file);
        GD.Print($"{_director.At}, caduta {_fallen}");
        Viewer.Close(GetTree());
    }
}
