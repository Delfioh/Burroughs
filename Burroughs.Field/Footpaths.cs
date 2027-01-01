using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>
/// Where you can get on foot from a point, and by which way: eight directions are tried from every place reached, with the same steps and the same pushes as
/// <see cref="Walker"/>. It is not part of the game: it serves the automatic player that plays it to test it.
/// </summary>
public sealed class Footpaths
{
    /// <summary>The cells the map is divided into, and how many steps are enough to get out of one. On the world map the step is longer and the ground rougher.</summary>
    private readonly float _wide = 80, _high = 150;
    private readonly int _longest = 7;
    private readonly Dictionary<(int, int, int), Vector3> _at = new();
    private readonly Dictionary<(int, int, int), List<(int, int, int)>> _next = new();

    private (int, int, int) Cell(Vector3 p) => ((int)MathF.Floor(p.X / _wide), (int)MathF.Floor(p.Y / _high), (int)MathF.Floor(p.Z / _wide));

    /// <summary>The largest area of the game has half as many: beyond this, you are walking in the void.</summary>
    private const int Most = 40000;
    public int Count => _at.Count;
    /// <summary>Any point among those you can reach, for whoever wanders about.</summary>
    public Vector3 Some(int number) => _at.Values.ElementAt(number % _at.Count);

    /// <param name="shut">Points not to touch.</param>
    public Footpaths(Ground ground, Vector3 from, Doorways? shut = null, bool world = false)
    {
        if (world) (_wide, _high, _longest) = (180, 400, 12);
        var open = new Queue<(int, int, int)>();
        // On the world map you can arrive a bit raised, and nothing there pulls you down: start from where the ground touches.
        for (int down = 0; world && down <= 60; down += 5)
        {
            var low = from - new Vector3(0, down, 0);
            if (!ground.Settle(ref low).Floor) continue;
            from = low;
            break;
        }
        void Reach((int, int, int) cell, Vector3 at) { if (_at.TryAdd(cell, at)) open.Enqueue(cell); }
        Reach(Cell(from), from);
        while (_at.Count < Most && open.TryDequeue(out var here))
        {
            var next = _next[here] = new();
            for (int heading = 0; heading < 360; heading += 45)
            {
                var one = new Walker(_at[here], heading, world);
                var stick = new Vector2(MathF.Sin(-heading * Turn.Radians), MathF.Cos(heading * Turn.Radians));
                for (int i = 0; i < _longest; i++)
                {
                    var before = one.Body;
                    one.Step(ground, stick, 0);
                    if (shut?.Touched(one.Body, before, one.Facing) != null) break;
                    // Going downhill on the world map, for a few steps you do not touch the ground. Past the edge, though, you never find it again, and you would walk there forever.
                    if (!one.Standing) { if (world) continue; break; }
                    // A tiny step straddling two heights is not a new place: counting it makes you bounce between the two and the descent never begins.
                    bool Moved((int X, int, int Z) to) => to != here && (to.X != here.Item1 || to.Z != here.Item3 || MathF.Abs(one.Body.Y - _at[here].Y) > _high / 2f);
                    if (!Moved(Cell(one.Body))) continue;
                    // Past an edge you fall: it counts if there is ground a little below.
                    for (float high = float.MaxValue; one.Body.Y < high - 0.5f && one.Body.Y > _at[here].Y - 200; one.Step(ground, default, 0)) high = one.Body.Y;
                    if (one.Body.Y <= _at[here].Y - 200) break;
                    var there = Cell(one.Body);
                    if (!Moved(there)) continue;
                    next.Add(there);
                    Reach(there, one.Body);
                    break;
                }
            }
        }
    }

    private (int, int, int)? Nearest(Vector3 to, float within)
    {
        var best = _at.Select(p => (p.Key, Far: Vector3.Distance(p.Value, to))).MinBy(p => p.Far);
        return best.Far <= within ? best.Key : null;
    }

    /// <summary>The points to touch, up to the one closest to <paramref name="to"/>; null if you cannot get closer than <paramref name="within"/>.</summary>
    public IReadOnlyList<Vector3>? Route(Vector3 from, Vector3 to, float within = 200)
    {
        if (Nearest(from, 400) is not { } start || Nearest(to, within) is not { } goal) return null;
        var cost = new Dictionary<(int, int, int), float> { [start] = 0 };
        var back = new Dictionary<(int, int, int), (int, int, int)>();
        var open = new PriorityQueue<(int, int, int), float>();
        open.Enqueue(start, 0);
        while (open.TryDequeue(out var here, out float so) && here != goal)
        {
            if (so > cost[here]) continue;
            foreach (var there in _next.GetValueOrDefault(here) ?? new())
            {
                float far = so + Vector3.Distance(_at[here], _at[there]);
                if (cost.TryGetValue(there, out float known) && known <= far) continue;
                (cost[there], back[there]) = (far, here);
                open.Enqueue(there, far);
            }
        }
        if (start != goal && !back.ContainsKey(goal)) return null;
        var way = new List<Vector3>();
        for (var at = goal; at != start; at = back[at]) way.Add(_at[at]);
        way.Reverse();
        return way;
    }
}
