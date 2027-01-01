using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Field;
using Burroughs.Formats;
using Point = System.Numerics.Vector3;

namespace Burroughs.Viewer;

/// <summary>I mucchi di roba che si abbattono con la spada: vedi <see cref="Barricade"/>.</summary>
public partial class Field
{
    private const int Crash = 0x1FB;
    private Barricade[] _barricades = System.Array.Empty<Barricade>();
    private readonly Dictionary<Barricade, (Node3D Model, AnimationPlayer Player)> _heaps = new();
    /// <summary>Quelli che stanno crollando, e da quanti passi.</summary>
    private readonly Dictionary<Barricade, int> _falling = new();

    private IEnumerable<Barricade> Standing(int zone) => _maze != null || Wide ? Enumerable.Empty<Barricade>()
        : _barricades.Where(b => b.Map == _map && b.Part == zone && (!Story.Now.Broken.Contains(b.Row) || _falling.TryGetValue(b, out int since) && since < Barricade.Opens));

    private void Heap(string folder, System.Action<Node3D> dress)
    {
        _heaps.Clear();
        _falling.Clear();
        _wrongSide.Clear();
        string file = Path.Combine(folder, "oggetti", Barricade.Model + ".glb");
        if (!File.Exists(file)) return;
        foreach (var b in Standing(_zone))
        {
            if (GlbScene.Copy(file, out _) is not { } model) return;
            _things.AddChild(model);
            (model.Position, model.Rotation) = (To(b.At), new Vector3(0, Mathf.DegToRad(b.Facing), 0));
            dress(model);
            var player = GlbScene.Player(model);
            Sway(player, 0);
            _heaps[b] = (model, player);
        }
    }

    private static void Sway(AnimationPlayer player, int number)
    {
        string clip = $"{Barricade.Model}_m{number:00}";
        if (player?.HasAnimation(clip) != true) return;
        player.GetAnimation(clip).LoopMode = number == 1 ? Animation.LoopModeEnum.None : Animation.LoopModeEnum.Linear;
        player.Play(clip);
    }

    /// <summary>A ogni passo: la spada ne ha preso uno? E quelli già colpiti continuano a cadere.</summary>
    private void Topple()
    {
        foreach (var (b, since) in _falling.ToArray())
        {
            int now = _falling[b] = since + 1;
            if (now == Barricade.Shakes) _tremor.Shake(15, 30, 1);
            if (now == Barricade.Opens) { Lay(); _paths = null; _wrongSide.Clear(); }
            if (now < Barricade.Gone) continue;
            if (_heaps.Remove(b, out var heap)) heap.Model.QueueFree();
            _falling.Remove(b);
        }
        if (_walker.Cut is not { } cut) return;
        foreach (var b in Standing(_zone).Where(b => !_falling.ContainsKey(b) && b.Falls(cut)).ToArray())
        {
            Story.Now.Broken.Add(b.Row);
            _falling[b] = 0;
            if (_heaps.TryGetValue(b, out var heap)) Sway(heap.Player, 1);
            if (_sounds?.At(Crash) is { } source) { _cries.Add((source, To(b.At) + Vector3.Up * 100)); AddChild(source); }
            GD.Print($"abbattuto il mucchio {b.Row} in {_map}/{_zone}, Flynn a {_walker.Shown}");
        }
    }

    private void Topple(double seconds) { foreach (var (_, player) in _heaps.Values) player?.Advance(seconds); }

    /// <summary>Per il pilota: le strade di una zona, contando come aperti i mucchi a cui si arriva dal davanti. Uno aperto può farne raggiungere un altro.</summary>
    /// <param name="entering">Le strade di chi ci entrerà da un'altra porta: ciò che da qui è dal lato cieco, da lì può non esserlo.</param>
    private Footpaths Trails(Ground ground, int zone, Point from, Doorways shut, bool entering = false)
    {
        var closed = Standing(zone).ToList();
        if (closed.Count == 0) return new Footpaths(ground, from, shut, Wide);
        ground = new Ground(Map4File.Parse(File.ReadAllBytes(Path.Combine(_folder, $"a{_map:000}_{zone:00}.col"))));
        while (true)
        {
            Lay(ground, zone, closed);
            var paths = new Footpaths(ground, from, shut, Wide);
            if (closed.RemoveAll(b => (entering || !_wrongSide.Contains(b)) && paths.Route(from, b.At + Turn.Forward(b.Facing) * 200, 120) != null) == 0) return paths;
        }
    }

    /// <summary>Quelli che il pilota si è ritrovato davanti dal lato cieco: finché non cadono li conta come muri, e cerca un'altra strada.</summary>
    private readonly HashSet<Barricade> _wrongSide = new();

    /// <summary>Per il pilota: la strada passa per un mucchio, ma da dietro.</summary>
    private void Reconsider()
    {
        if (_way == null || Standing(_zone).FirstOrDefault(b => !_wrongSide.Contains(b) && !b.Before(_walker.Body) && Point.Distance(b.At, _walker.Body) < 330
            && Point.Dot(b.At - _walker.Body, Turn.Forward(_walker.Heading)) > 0 && Point.Dot(Turn.Forward(b.Facing), Turn.Forward(_walker.Heading)) > 0.3f && Crosses(b)) is not { } wrong) return;
        _wrongSide.Add(wrong);
        (_paths, _way, _aim) = (null, null, null);
    }

    /// <summary>Per il pilota: la strada passa per un mucchio ma ci si arriva di fianco, e la spada da lì non lo prende. Gli si gira davanti, contandoli tutti come muri.</summary>
    private void Flank()
    {
        if (_way == null || _held != 45 || Standing(_zone).Where(b => !_falling.ContainsKey(b) && !_wrongSide.Contains(b) && Point.Distance(b.At, _walker.Body) < 420).MinBy(b => Point.Distance(b.At, _walker.Body)) is not { } side) return;
        var ground = new Ground(Map4File.Parse(File.ReadAllBytes(Path.Combine(_folder, $"a{_map:000}_{_zone:00}.col"))));
        Lay(ground, _zone, Standing(_zone));
        if (new Footpaths(ground, _walker.Body, new Doorways(_doors.All.Where(Fenced)), Wide).Route(_walker.Body, side.At + Turn.Forward(side.Facing) * 280, 120) is { } round) { Follow(round.Append(side.At).ToArray(), null); return; }
        _wrongSide.Add(side);
        (_paths, _way, _aim) = (null, null, null);
    }

    /// <summary>Se la strada che resta passa dal lato cieco a quello buono di quel mucchio, vicino a lui.</summary>
    private bool Crosses(Barricade b) => _way.Skip(_step).Prepend(_walker.Body).Zip(_way.Skip(_step)).Any(s =>
    {
        if (b.Before(s.First) || !b.Before(s.Second)) return false;
        var ahead = Turn.Forward(b.Facing);
        float from = Point.Dot(s.First - b.At, ahead), to = Point.Dot(s.Second - b.At, ahead);
        return Point.Distance(Point.Lerp(s.First, s.Second, -from / (to - from)), b.At) < 330;
    });

    /// <summary>Per il pilota: un mucchio davanti, sulla strada. Si colpisce.</summary>
    private bool Blocked => _walker.Slash < 0 && _way != null && Standing(_zone).Any(b => !_falling.ContainsKey(b) && b.Falls(new Blade(_walker.Shown, _walker.Heading)));
}
