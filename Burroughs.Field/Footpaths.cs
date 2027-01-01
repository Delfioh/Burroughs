using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>
/// Dove si arriva a piedi da un punto, e per dove: si provano otto direzioni da ogni posto raggiunto, con gli stessi passi e le stesse spinte di
/// <see cref="Walker"/>. Non è del gioco: serve a chi lo gioca da solo per provarlo.
/// </summary>
public sealed class Footpaths
{
    /// <summary>I quadretti in cui si divide la mappa, e quanti passi bastano per uscire da uno. Sulla mappa del mondo il passo è più lungo e il suolo più mosso.</summary>
    private readonly float _wide = 80, _high = 150;
    private readonly int _longest = 7;
    private readonly Dictionary<(int, int, int), Vector3> _at = new();
    private readonly Dictionary<(int, int, int), List<(int, int, int)>> _next = new();

    private (int, int, int) Cell(Vector3 p) => ((int)MathF.Floor(p.X / _wide), (int)MathF.Floor(p.Y / _high), (int)MathF.Floor(p.Z / _wide));

    /// <summary>La zona più grande del gioco ne ha la metà: oltre, si sta camminando nel vuoto.</summary>
    private const int Most = 40000;
    public int Count => _at.Count;
    /// <summary>Un punto qualunque fra quelli in cui si arriva, per chi va a zonzo.</summary>
    public Vector3 Some(int number) => _at.Values.ElementAt(number % _at.Count);

    /// <param name="shut">Punti da non toccare.</param>
    public Footpaths(Ground ground, Vector3 from, Doorways? shut = null, bool world = false)
    {
        if (world) (_wide, _high, _longest) = (180, 400, 12);
        var open = new Queue<(int, int, int)>();
        // Sulla mappa del mondo si può arrivare un po' sollevati, e lì niente tira giù: si comincia da dove il suolo tocca.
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
                    // In discesa sul mondo per qualche passo non si tocca terra. Oltre il bordo invece non la si ritrova più, e ci si camminerebbe per sempre.
                    if (!one.Standing) { if (world) continue; break; }
                    // Un gradino di niente a cavallo di due altezze non è un posto nuovo: contarlo fa rimbalzare fra i due e la discesa non comincia mai.
                    bool Moved((int X, int, int Z) to) => to != here && (to.X != here.Item1 || to.Z != here.Item3 || MathF.Abs(one.Body.Y - _at[here].Y) > _high / 2f);
                    if (!Moved(Cell(one.Body))) continue;
                    // Passato un bordo si cade: vale se poco sotto c'è terra.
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

    /// <summary>I punti da toccare, fino al più vicino a <paramref name="to"/>; null se non ci si arriva a meno di <paramref name="within"/>.</summary>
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
