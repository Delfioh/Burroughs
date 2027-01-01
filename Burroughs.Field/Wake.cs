using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>
/// K-SPHRE (kind 15; 0x0021A610): particles that turn on a sphere and leave a ribbon behind, each with another small effect at its head. In the second flash of the terminals they are white
/// trails edged in red, with two pink sparks per step.
/// </summary>
public sealed class Wake
{
    // The positions in the data: how long the ribbon is, from which step the head starts, the four colors, the size of the head; from here on, the same fields as P-SPHRE.
    private const int Length = 0, Timing = 4, Heart = 8, Rim = 0xC, HeartEnd = 0x10, RimEnd = 0x14, HeadScale = 0x18, Grains = 0x1C;
    /// <summary>The head is a tenth of what the file says (0x0021A9D0).</summary>
    private const float HeadShare = 0.1f;
    /// <summary>The tip that closes the ribbon in front: how far sideways and how far forward, in widths (0x002FA75C).</summary>
    private static readonly (float Side, float Ahead)[] Tip = { (1, 0), (1.3f * 2 / 3, 2 / 3f), (1.7f / 3, 4 / 3f), (0, 1.7f), (-1.7f / 3, 4 / 3f), (-1.3f * 2 / 3, 2 / 3f), (-1, 0) };

    private readonly FlashNode _node;
    private readonly Plume _lead;
    private readonly List<Vector3>[] _trails;
    private readonly Plume?[] _heads;
    private readonly Func<float> _dice;
    private readonly int _long;
    private int _steps;

    public Wake(FlashNode node, Func<float> dice)
    {
        (_node, _dice, _long) = (node, dice, node.Whole(Length));
        _lead = new Plume(PlumeSheet.Read(node with { Kind = FlashKind.Orbit, Data = node.Data[Grains..] }), node.At, dice);
        _trails = Enumerable.Range(0, _lead.Room).Select(_ => new List<Vector3>()).ToArray();
        _heads = new Plume?[_lead.Room];
    }

    public bool Over => _lead.Over;
    public bool Glows => _lead.Sheet.Glows;
    public bool Deep => _lead.Sheet.Deep;
    /// <summary>The heads of those still in flight, with the picture they use.</summary>
    public IEnumerable<(FlashNode Node, Plume Plume)> Heads => _node.Inner == null ? Array.Empty<(FlashNode, Plume)>()
        : _lead.Seen.Select(m => _heads[m.Slot]).OfType<Plume>().Select(h => (_node.Inner, h));

    public void Step(List<FlashPoint> into)
    {
        _lead.Step();
        _steps++;
        foreach (var m in _lead.Seen)
        {
            var trail = _trails[m.Slot];
            // Just born, its position does not count yet (0x0021AAD8).
            if (m.Age == 0) { trail.Clear(); _heads[m.Slot] = null; }
            else trail.Insert(0, m.At);
            if (trail.Count > _long + 1) trail.RemoveAt(_long + 1);
            Ribbon(trail, m, into);
            if (_node.Inner == null || _steps < _node.Whole(Timing)) continue;
            var head = _heads[m.Slot] ??= new Plume(PlumeSheet.Read(_node.Inner), m.At, _dice);
            (head.At, head.Zoom, head.Tint) = (m.At, m.Size * _node.Real(HeadScale) * HeadShare, new Vector4(m.R, m.G, m.B, m.A) / 255);
            head.Step();
        }
    }

    /// <summary>
    /// The ribbon (0x002F9F54): three points per ring, the width always along the world's up axis, narrower toward the tail; the colors go from one end to the other (0x003053C4).
    /// The game could twist it according to a direction, which however always stays zero.
    /// </summary>
    private void Ribbon(List<Vector3> trail, in Mote m, List<FlashPoint> into)
    {
        int n = trail.Count;
        if (n < 2) return;
        var own = new Vector4(m.R, m.G, m.B, m.A) / 255;
        float size = m.Size;
        (Vector4 Heart, Vector4 Rim) Hues(int i)
        {
            float t = i / (float)(_long + 1);
            return (Vector4.Lerp(_node.Colour(Heart), _node.Colour(HeartEnd), t) * own, Vector4.Lerp(_node.Colour(Rim), _node.Colour(RimEnd), t) * own);
        }
        Vector3 Side(int i) => i == n - 1 ? default : Vector3.UnitY * (size * (n - i) / _long);
        void Put(Vector3 at, Vector4 colour) => into.Add(new(at, default, colour));
        for (int i = 0; i < n - 1; i++)
        {
            var (near, far) = (Hues(i), Hues(i + 1));
            foreach (int way in stackalloc[] { 1, -1 })
            {
                Vector3 a = trail[i] + Side(i) * way, b = trail[i + 1] + Side(i + 1) * way;
                Put(trail[i], near.Heart); Put(a, near.Rim); Put(trail[i + 1], far.Heart);
                Put(a, near.Rim); Put(b, far.Rim); Put(trail[i + 1], far.Heart);
            }
        }
        var back = trail[1] - trail[0];
        var ahead = back.Length() > 0 ? Vector3.Normalize(-back) * Side(0).Length() : default;
        var (heart, rim) = Hues(0);
        Vector3 Round(int k) => trail[0] + Side(0) * Tip[k].Side + ahead * Tip[k].Ahead;
        for (int k = 0; k < Tip.Length - 1; k++) { Put(trail[0], heart); Put(Round(k), rim); Put(Round(k + 1), rim); }
    }
}
