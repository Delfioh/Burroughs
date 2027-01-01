using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Field;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>I blocchi sospesi della mappa 22, che spuntano sotto i piedi: vedi <see cref="Isles"/>.</summary>
public partial class Field
{
    private Isles _isles;
    private bool _afloat;
    /// <summary>I modelli che si passano di mano: gli appoggi, poi le scale. Di ognuno, l'animazione che sta facendo.</summary>
    private readonly List<(Node3D Model, AnimationPlayer Player, string Name)> _stones = new();

    private void Float(string folder, System.Action<Node3D> dress)
    {
        _isles = null;
        _stones.Clear();
        string floors = Path.Combine(folder, "MapYukaTable.tbb");
        if (_maze != null || Wide || !File.Exists(floors)) return;
        var isles = new Isles(Isle.ReadAll(TbcrFile.Parse(File.ReadAllBytes(floors))), _map, _zone);
        if (isles.All.Count == 0) return;
        for (int i = 0; i < Isles.Footholds + Isles.Stairways; i++)
        {
            string name = $"m{_map:000}_blk{(i < Isles.Footholds ? 1 : 2):00}", file = Path.Combine(folder, "oggetti", name + ".glb");
            if (!File.Exists(file) || GlbScene.Load(file, out _) is not { } model) { GD.Print($"{name} is missing: run the probe again"); return; }
            _things.AddChild(model);
            dress(model);
            model.Visible = false;
            _stones.Add((model, GlbScene.Player(model), name));
        }
        _isles = isles;
        _afloat = false;
        Moor();
    }

    /// <summary>Entrando ci sono già quelli attorno a dove si arriva: la zona si monta prima di sapere dove, quindi si riguarda ogni volta che ci si mette in un punto, finché non si comincia a camminare.</summary>
    private void Moor()
    {
        if (_isles == null || _afloat) return;
        _isles.Enter(_zones?.Cell(_walker.Body) ?? 0, _walker.Body);
        Place();
    }

    /// <summary>A ogni passo: quali ci sono, e quali spuntano adesso.</summary>
    private void Bob()
    {
        if (_isles == null) return;
        _afloat = true;
        foreach (var b in _isles.Step(_zones?.Cell(_walker.Body) ?? 0, _walker.Body))
            if (_sounds?.At(Isles.Rises) is { } source) { _cries.Add((source, To(b.What.At))); AddChild(source); }
        Place();
    }

    private void Place()
    {
        var used = new HashSet<int>();
        foreach (var b in _isles.All.Where(b => b.Model >= 0))
        {
            int at = b.Model + (b.What.Stairs ? Isles.Footholds : 0);
            used.Add(at);
            var (model, player, name) = _stones[at];
            (model.Position, model.Rotation) = (To(b.What.At), new Vector3(0, Mathf.DegToRad(b.What.Facing), 0));
            string clip = $"{name}_{b.Clip:00}";
            if (player?.HasAnimation(clip) == true && (!model.Visible || player.AssignedAnimation != clip))
            {
                player.GetAnimation(clip).LoopMode = b.Clip == 1 ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
                player.Play(clip);
                player.Seek(0, true);
            }
            model.Visible = true;
        }
        for (int i = 0; i < _stones.Count; i++) if (!used.Contains(i)) _stones[i].Model.Visible = false;
    }

    private void Bob(double seconds) { foreach (var (model, player, _) in _stones) if (model.Visible) player?.Advance(seconds); }
}
