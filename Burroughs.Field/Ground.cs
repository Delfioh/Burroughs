using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>
/// Una faccia pronta per le prove: il suo piano e, visto lungo l'asse che le sta più di fronte, i bordi rivolti in dentro.
/// Il gioco la tiene in 168 byte; i numeri qui sono gli stessi, confrontati uno per uno con la memoria.
/// </summary>
public sealed class GroundFace
{
    /// <summary>0 X, 1 Y, 2 Z. I pavimenti sono sempre Y, anche i più ripidi; i muri X o Z.</summary>
    public int Axis { get; }
    public Vector3 Normal { get; }
    public float Distance { get; }
    public IReadOnlyList<Vector3> Corners { get; }
    /// <summary>Una porta aperta o un oggetto tolto non fermano più nessuno.</summary>
    public bool Solid { get; set; } = true;

    private readonly Vector3[] _edges;
    private readonly float[] _from;
    private readonly Vector2 _low, _high;

    public GroundFace(IReadOnlyList<Vector3> corners, Vector3 normal, bool floor)
    {
        Corners = corners;
        Normal = normal;
        Axis = floor ? 1 : MathF.Abs(normal.X) >= MathF.Abs(normal.Z) ? 0 : 2;
        Distance = Vector3.Dot(normal, corners[0]);
        var flat = corners.Select(Flat).ToArray();
        var middle = flat.Aggregate(Vector2.Zero, (a, b) => a + b) / flat.Length;
        _low = flat.Aggregate(Vector2.Min);
        _high = flat.Aggregate(Vector2.Max);
        _edges = new Vector3[flat.Length];
        _from = new float[flat.Length];
        for (int i = 0; i < flat.Length; i++)
        {
            var along = flat[(i + 1) % flat.Length] - flat[i];
            float length = along.Length();
            if (length < 1e-6f) continue; // un quadrilatero con due vertici uguali: quel bordo non toglie niente
            var inward = new Vector2(-along.Y, along.X) / length;
            if (Vector2.Dot(inward, middle - flat[i]) < 0) inward = -inward;
            _edges[i] = Axis switch { 0 => new(0, inward.X, inward.Y), 1 => new(inward.X, 0, inward.Y), _ => new(inward.X, inward.Y, 0) };
            _from[i] = Vector2.Dot(inward, flat[i]);
        }
    }

    private Vector2 Flat(Vector3 p) => Axis switch { 0 => new(p.Y, p.Z), 1 => new(p.X, p.Z), _ => new(p.X, p.Y) };

    public float Height(Vector3 p) => Vector3.Dot(p, Normal) - Distance;

    /// <summary>
    /// 0x0026EE9C: quanto una sfera sporge oltre la faccia vista di fronte. Tutta dentro: il raggio. Oltre un bordo: quel
    /// che ne resta. Fuori: −1. Conta l'ultimo bordo superato, non il più stretto: fa così il gioco.
    /// </summary>
    internal float Reach(Vector3 p, float radius) => Reach(p, radius, false);

    /// <summary>0x0024BD60: la stessa prova per i raggi, senza il trattamento a parte dei pavimenti.</summary>
    internal float ReachOfRay(Vector3 p, float radius) => Reach(p, radius, true);

    private float Reach(Vector3 p, float radius, bool ray)
    {
        float reach = radius;
        var flat = Flat(p);
        for (int i = 0; i < _edges.Length; i++)
        {
            float inside = Vector3.Dot(p, _edges[i]) - _from[i];
            if (inside + radius < 0) return -1;
            if (_edges.Length == 3 && (_low.X - radius > flat.X || _low.Y - radius > flat.Y ||
                                       _high.X + radius < flat.X || _high.Y + radius < flat.Y)) return -1;
            if (inside < 0) reach = !ray && Axis == 1 ? inside + 25 : radius + inside;
        }
        return reach < 0.001f ? -1 : reach;
    }
}

/// <summary>Dove si cammina e contro che cosa si sbatte: le collisioni di una mappa, più ciò che il gioco ci mette sopra.</summary>
public sealed class Ground
{
    private const float FloorRadius = 25, WallRadius = 60, LyingWall = 0.9f;

    /// <summary>Nell'ordine del gioco: pavimenti a triangoli, a quadrilateri, muri a triangoli, a quadrilateri.</summary>
    private readonly List<GroundFace>[] _faces = { new(), new(), new(), new() };

    public Ground(Map4File map)
    {
        void Take(IEnumerable<Map4Face> from, bool floor)
        {
            foreach (var f in from)
            {
                // 0x001C2240: un quadrilatero sdraiato fra i muri non è un muro, e il gioco lo salta. Tenerlo vuol dire un piano senza confini.
                if (!floor && !f.IsTriangle && MathF.Abs(map.Normals[f.Normal].Y) >= LyingWall) continue;
                var corners = f.IsTriangle ? new[] { f.A, f.B, f.C } : new[] { f.A, f.B, f.C, f.D };
                _faces[(floor ? 0 : 2) + (f.IsTriangle ? 0 : 1)].Add(
                    new GroundFace(corners.Select(i => map.Vertices[i]).ToArray(), map.Normals[f.Normal], floor));
            }
        }
        Take(map.Floors, true);
        Take(map.Walls, false);
    }

    private readonly HashSet<GroundFace> _laid = new();

    /// <summary>
    /// Ciò che la storia mette e toglie: i muri delle cose posate e un secondo file di collisioni (0x0027B524). Ogni volta al posto di quelli di prima.
    /// </summary>
    public void Lay(IEnumerable<(Vector3[] Foot, float Height)> boxes, Map4File? more = null)
    {
        foreach (var faces in _faces) faces.RemoveAll(_laid.Contains);
        _laid.Clear();
        if (more != null)
        {
            var extra = new Ground(more);
            for (int i = 0; i < _faces.Length; i++) { _faces[i].AddRange(extra._faces[i]); _laid.UnionWith(extra._faces[i]); }
        }
        foreach (var (foot, height) in boxes) _laid.UnionWith(AddBox(foot, height));
    }

    private readonly List<GroundFace> _eyeWalls = new();

    /// <summary>Muri che fermano la telecamera e non chi cammina: a Tokyo sono i palazzi più alti, fin sopra i tetti. Prima i triangoli.</summary>
    public void Screen(Map4File map)
    {
        foreach (var f in map.Walls.OrderByDescending(f => f.IsTriangle))
            _eyeWalls.Add(new GroundFace((f.IsTriangle ? new[] { f.A, f.B, f.C } : new[] { f.A, f.B, f.C, f.D }).Select(i => map.Vertices[i]).ToArray(), map.Normals[f.Normal], false));
    }

    private readonly List<GroundFace> _slants = new();

    /// <summary>I riquadri inclinati sopra le scale (<see cref="FloorZones.Slants"/>): fermano solo la telecamera, che così non finisce sotto i gradini.</summary>
    /// <param name="lifts">Falso nei quattro posti dove il gioco non le alza l'occhio.</param>
    public void Slant(IEnumerable<GroundFace> faces, bool lifts = true) { _slants.AddRange(faces); _lifts = lifts; }

    private bool _lifts = true;

    /// <summary>Come si inquadra questo posto.</summary>
    public PlaceView Frame { get; set; } = PlaceView.Common;

    /// <summary>
    /// 0x0021AFF4: standoci sopra, quanto quel piano è più in alto dei piedi nel punto <paramref name="back"/>, dove starebbe l'occhio. Zero sul piano, e sotto
    /// zero in salita. Se ci si è sopra lo dice il corpo (0x0028075C, chiamata con Flynn + 0x28), i piedi sono quelli della figura che si vede, che gli sta dietro.
    /// </summary>
    public float Rise(Vector3 foot, Vector3 back, Vector3 body)
    {
        foreach (var face in _slants)
            if (_lifts && FloorZones.Touches(face, body)) return (face.Distance - face.Normal.X * back.X - face.Normal.Z * back.Z) / face.Normal.Y - foot.Y;
        return 0;
    }

    public IEnumerable<GroundFace> Floors => _faces[0].Concat(_faces[1]);
    public IEnumerable<GroundFace> Walls => _faces[2].Concat(_faces[3]);

    /// <summary>
    /// Un oggetto che ingombra: quattro muri attorno, rivolti in fuori. I quattro punti sono la base, in giro; il gioco li
    /// mette in coda ai muri della mappa.
    /// </summary>
    public IReadOnlyList<GroundFace> AddBox(IReadOnlyList<Vector3> foot, float height)
    {
        if (foot.Count != 4) throw new ArgumentException("La base vuole quattro punti.", nameof(foot));
        var middle = (foot[0] + foot[1] + foot[2] + foot[3]) / 4;
        var up = new Vector3(0, height, 0);
        var added = new List<GroundFace>();
        for (int i = 0; i < 4; i++)
        {
            var (a, b) = (foot[i], foot[(i + 1) % 4]);
            var normal = Vector3.Normalize(new Vector3(b.Z - a.Z, 0, a.X - b.X));
            if (Vector3.Dot(normal, a - middle) < 0) normal = -normal;
            added.Add(new GroundFace(new[] { a, b, b + up, a + up }, normal, false));
        }
        _faces[3].AddRange(added);
        return added;
    }

    /// <summary>
    /// 0x0027F6FC: chi sta in <paramref name="to"/> viene spinto fuori da pavimenti e muri. Vero se sotto c'è un pavimento.
    /// Una sfera a 15 dai piedi: 25 di raggio per terra, 60 contro i muri, che spingono solo dal davanti.
    /// </summary>
    public bool Push(ref Vector3 to, Vector3 from)
    {
        return (to - from).Length() < 0.01f || Settle(ref to).Floor;
    }

    /// <summary>
    /// 0x002711E0: chi viene posato da qualche parte finisce coi piedi per terra. Si prova una unità più su, poi quindici più giù per volta, cinque volte.
    /// Se un pavimento non c'è il gioco lo lascia in fondo; noi dov'era.
    /// </summary>
    public Vector3 Rest(Vector3 at)
    {
        var (to, from) = (at + Vector3.UnitY, at);
        for (int i = 0; i < 6; i++)
        {
            if (Push(ref to, from)) return to;
            from = to;
            to.Y -= 15;
        }
        return at;
    }

    /// <summary>0x0025387C: la stessa spinta senza guardare da dove si viene. Dice se ha toccato un pavimento e se ha toccato un muro.</summary>
    public (bool Floor, bool Wall) Settle(ref Vector3 to)
    {
        var p = to + new Vector3(0, 15, 0);
        bool standing = false, deep = false, wall = false;
        for (int pass = 0; pass < 4; pass++)
        {
            float radius = pass < 2 ? FloorRadius : WallRadius;
            foreach (var face in _faces[pass])
            {
                if (!face.Solid) continue;
                float height = face.Height(p), away = MathF.Abs(height);
                if (away >= radius) continue;
                float reach = face.Reach(p, radius);
                if (reach < 0) continue;
                var foot = p - face.Normal * height;
                if (face.Axis == 1)
                {
                    if (deep && reach < away) reach = away;
                    standing = true;
                    deep |= reach == radius;
                }
                else
                {
                    if (height < 0) continue;
                    reach = MathF.Max(reach, away);
                    wall = true;
                }
                p = foot + face.Normal * reach;
            }
        }
        to = p - new Vector3(0, 25, 0);
        return (standing, wall);
    }

    /// <summary>0x0025B6E8: c'è un muro fra due punti?</summary>
    public bool Blocked(Vector3 a, Vector3 b) => Blocked(a, b, out _);

    /// <param name="stop">Il punto poco oltre il primo muro trovato, che non è detto sia il più vicino.</param>
    public bool Blocked(Vector3 a, Vector3 b, out Vector3 stop)
    {
        foreach (var face in Walls)
        {
            if (!Crossing(face, a, b, out var at, out float near, out float all)) continue;
            float reach = face.ReachOfRay(at, 10);
            if (reach < 0) continue;
            stop = a + (b - a) * ((near + reach) / all);
            return true;
        }
        stop = b;
        return false;
    }

    /// <summary>
    /// 0x00266E88: dove si ferma l'occhio che da <paramref name="look"/> va verso <paramref name="eye"/>. Ogni muro
    /// attraversato lo riporta più vicino; oltre il muro ne restano 8 di margine, 28 oltre i riquadri inclinati, che si guardano per primi.
    /// </summary>
    public Vector3 Shorten(Vector3 eye, Vector3 look)
    {
        Vector3 at = default;
        bool hit = false;
        foreach (var (faces, margin) in new[] { (_slants, 28f), (_faces[2], 8f), (_faces[3], 8f) })
        {
            if (!hit) at = eye + Vector3.Normalize(eye - look) * margin;
            foreach (var face in faces)
            {
                if (!Crossing(face, at, look, out var where, out float near, out float all)) continue;
                float reach = face.ReachOfRay(where, margin);
                if (reach < 0) continue;
                float share = (near + reach) / all;
                at = share < 1 ? at + (look - at) * share : look - (look - at) * 24;
                hit = true;
            }
        }
        return hit ? at : eye;
    }

    /// <summary>0x002FCA68: la stessa cosa sulla mappa del mondo, dove contano solo i muri di <see cref="Screen"/> e quelli della zona no.</summary>
    public Vector3 Screened(Vector3 eye, Vector3 look)
    {
        var at = eye + Vector3.Normalize(eye - look) * 8;
        bool hit = false;
        foreach (var face in _eyeWalls)
        {
            if (!Crossing(face, at, look, out var where, out float near, out float all)) continue;
            float reach = face.ReachOfRay(where, face.Corners.Count == 3 ? 8 : 5);
            if (reach < 0) continue;
            at += (look - at) * ((near + reach) / all);
            hit = true;
        }
        return hit ? at : eye;
    }

    private static bool Crossing(GroundFace face, Vector3 a, Vector3 b, out Vector3 at, out float near, out float all)
    {
        at = default;
        near = all = 0;
        if (!face.Solid) return false;
        float from = face.Height(a), to = face.Height(b);
        if (from >= 0 == to >= 0) return false;
        near = MathF.Abs(from);
        all = near + MathF.Abs(to);
        at = a + (b - a) * (near / all);
        return true;
    }
}
