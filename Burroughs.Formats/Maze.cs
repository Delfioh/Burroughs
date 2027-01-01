using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

public enum MazeCell : byte { Open, Solid, Marked, Goal }

/// <summary>Dove poggia un varco: a 100 dal fondo cieco della cella, girato verso chi arriva.</summary>
public readonly record struct MazeGate(Vector3 At, float Facing);

/// <summary>Un pezzo di corridoio da posare al centro di una cella: quale modello (da 1) e di quanti gradi va girato.</summary>
public readonly record struct MazePiece(int Model, Vector3 At, float Facing);

/// <summary>
/// La pianta di un Dominio, il labirinto a celle da 500 dietro una barriera. Il gioco ne ha undici nel programma
/// (0x00447F40, 68 byte: pianta larga 15, misure, arrivo, i due varchi, dove si esce); quando il numero è
/// zero ne tira a sorte uno, e quello qui non c'è. Chi li monta è 0x001ABA94, i muri li fa 0x002CE434.
/// </summary>
public sealed class Maze
{
    /// <summary>0x001BFFD4: si combatte qui, qualunque cosa dica la tabella degli incontri; in quelli a caso il fondale è un altro.</summary>
    public string BackdropName => Number == 0 ? "b001_07" : "b001_11";
    /// <summary>Quale delle arie di SKY024 (0x001B8718): verde scuro in quelli a caso, ocra negli altri.</summary>
    public int Air => Number == 0 ? 1 : 2;

    public const float Cell = 500, Skirt = 40, Height = 300;
    private const int Base = 0x100000, Rows = 0x447F40, Row = 68, Stride = 15, Shapes = 0x447F20;
    /// <summary>Quanti sono quelli con la pianta già scritta.</summary>
    public const int Count = 11;

    public int Number { get; private init; }
    public int Width { get; private init; }
    public int Depth { get; private init; }
    public (int X, int Z) Start { get; private init; }
    public float Facing { get; private init; }
    /// <summary>Le celle dei due varchi, che il gioco chiama PREV e NEXT. (0, 0) se manca.</summary>
    public (int X, int Z) Back { get; private init; }
    public (int X, int Z) Onward { get; private init; }
    /// <summary>Dove si torna: mappa, zona, posto.</summary>
    public (int Map, int Part, int Place) Outside { get; private init; }

    /// <summary>
    /// Il 5 e l'11 non hanno una barriera, li apre la storia: oltre i varchi c'è una scena (la riga a 0x00447F40, +0x1C e +0x34). Quella del varco PREV prende il posto della
    /// domanda; quella del NEXT nel 5 parte da sola arrivandoci (tipo 0x3B, ma con una scatola da 300 × 120 e non una linea, 0x00285448), nell'11 premendo A (0x0C, 0x002853AC).
    /// </summary>
    public string? Behind => Number == 5 ? "e515_01" : null;
    private static readonly (int Number, DoorwayKind Kind, string Script)[] Scenes = { (5, DoorwayKind.Passing, "e163_01"), (11, DoorwayKind.Talk, "e146_01") };
    public DoorwayKind Beyond => Scenes.FirstOrDefault(s => s.Number == Number) is { Script: not null } scene ? scene.Kind : DoorwayKind.MazeOnward;
    /// <summary>Il numero del varco NEXT (0x00284F74): nel gioco è uno solo, qui uno per Dominio, così ognuno ha la sua riga fra le regole delle porte.</summary>
    public uint Next => Beyond == DoorwayKind.MazeOnward ? 0 : 0x02400002 | (uint)Number << 8;
    public static IEnumerable<DoorwayRule> Rules => Scenes.Select(s => new DoorwayRule(0x02400002 | (uint)s.Number << 8, 0, 0, s.Script));
    /// <summary>Da quale mappa e zona vengono gli incontri, se non c'è una barriera a dirlo (+0x10).</summary>
    public (int Map, int Part)? Grounds => _grounds ?? Number switch { 5 => (24, 10), 11 => (17, 6), _ => null };
    private (int, int)? _grounds;

    /// <summary>Il numero 0: una pianta a caso, dietro uno degli ingressi di <see cref="StrayMaze"/>. Si parte dal varco d'ingresso, voltati verso il corridoio (0x00223644).</summary>
    public static Maze Dig(StrayMaze den, Maze like, Func<int, int> upTo)
    {
        int size = Math.Clamp(den.Size | 1, 9, Stride);
        var (open, back, onward, chest) = MazeDigger.Dig(size, upTo);
        var cells = new byte[size * size];
        for (int z = 0; z < size; z++) for (int x = 0; x < size; x++) cells[z * size + x] = (byte)(open[x, z] ? MazeCell.Open : MazeCell.Solid);
        float facing = open[back.X + 1, back.Z] ? 90 : open[back.X - 1, back.Z] ? 270 : open[back.X, back.Z + 1] ? 0 : 180;
        return Hollow(den, like, size, cells, facing, back, onward, chest);
    }

    private static Maze Hollow(StrayMaze den, Maze like, int size, byte[] cells, float facing, (int X, int Z) back, (int X, int Z) onward, (int X, int Z)? chest) =>
        new() { Number = 0, Width = size, Depth = size, Start = back, Facing = facing, Back = back, Onward = onward, Chest = chest, _grounds = den.Area, _cells = cells, _shapes = like._shapes };

    /// <summary>Una pianta scavata a caso, da tenere nel salvataggio: nel gioco sta nel blocco della partita (+0xA8C0) e caricando non si riscava (0x00316E2C).</summary>
    public int[] Plan() => new[] { Width, (int)Facing, Back.X, Back.Z, Onward.X, Onward.Z, Chest?.X ?? -1, Chest?.Z ?? -1 }.Concat(_cells.Select(c => (int)c)).ToArray();

    /// <returns>Nullo se quei numeri non sono una pianta.</returns>
    public static Maze? Rebuild(StrayMaze den, Maze like, int[] plan)
    {
        if (plan.Length < 8 || plan[0] is < 3 or > Stride || plan.Length != 8 + plan[0] * plan[0]) return null;
        return Hollow(den, like, plan[0], plan.Skip(8).Select(c => (byte)c).ToArray(), plan[1], (plan[2], plan[3]), (plan[4], plan[5]), plan[6] < 0 ? null : (plan[6], plan[7]));
    }
    /// <summary>La cella col forziere, in quelli a caso.</summary>
    public (int X, int Z)? Chest { get; private init; }

    private byte[] _cells = Array.Empty<byte>();
    /// <summary>Per ogni combinazione di lati chiusi: pezzo e giri, poi (dal 16) contro quale lato sta un varco.</summary>
    private byte[] _shapes = Array.Empty<byte>();

    public MazeCell this[int x, int z] => x < 0 || z < 0 || x >= Width || z >= Depth ? MazeCell.Solid : (MazeCell)_cells[z * Width + x];
    public bool Solid(int x, int z) => this[x, z] == MazeCell.Solid;
    public static Vector3 Middle(int x, int z) => new((x + 0.5f) * Cell, 0, (z + 0.5f) * Cell);

    public static IReadOnlyList<Maze> Read(ReadOnlySpan<byte> code)
    {
        var all = new List<Maze>();
        for (int n = 1; n <= Count; n++)
        {
            int at = Rows - Base + n * Row;
            if (at + Row > code.Length) break;
            var r = code.Slice(at, Row);
            int plan = (int)BinaryPrimitives.ReadUInt32LittleEndian(r) - Base, width = r[6], depth = r[7];
            if (plan < 0 || width is 0 or > Stride || depth is 0 or > Stride || plan + Stride * depth > code.Length) break;
            var cells = new byte[width * depth];
            for (int z = 0; z < depth; z++) code.Slice(plan + z * Stride, width).CopyTo(cells.AsSpan(z * width));
            all.Add(new Maze
            {
                Number = n, Width = width, Depth = depth,
                Start = (r[8], r[9]), Facing = BinaryPrimitives.ReadInt16LittleEndian(r[10..]),
                Back = (r[12], r[13]), Onward = (r[14], r[15]), Outside = (r[0x15], r[0x16], r[0x17]),
                _cells = cells, _shapes = code.Slice(Shapes - Base, 32).ToArray(),
            });
        }
        return all;
    }

    /// <summary>I muri intorno a una cella: 1 a sinistra (−x), 2 a destra, 4 sopra (−z), 8 sotto.</summary>
    public int Sides(int x, int z) => (Solid(x - 1, z) ? 1 : 0) | (Solid(x + 1, z) ? 2 : 0) | (Solid(x, z - 1) ? 4 : 0) | (Solid(x, z + 1) ? 8 : 0);

    public IEnumerable<MazePiece> Pieces()
    {
        for (int z = 1; z < Depth - 1; z++)
            for (int x = 1; x < Width - 1; x++)
            {
                if (Solid(x, z)) continue;
                int shape = _shapes[Sides(x, z)];
                yield return new MazePiece((shape >> 4) + 1, Middle(x, z), (shape & 15) * -90);
            }
    }

    /// <summary>I portali disegnati (0x00202588…0x00202744): i due varchi, le celle segnate, e quella del padrone di casa, sempre a 90 gradi.</summary>
    public IEnumerable<MazePiece> Doors()
    {
        for (int z = 1; z < Depth - 1; z++)
            for (int x = 1; x < Width - 1; x++)
                if (this[x, z] is MazeCell.Goal) yield return new(6, Middle(x, z), 90);
                else if (this[x, z] is MazeCell.Marked || (x, z) == Back || (x, z) == Onward)
                    yield return new(6, Middle(x, z), _shapes[16 + Sides(x, z)] switch { 1 => 90, 2 => 270, 4 => 180, _ => 0 });
    }

    /// <summary>0x00284C14: il varco sta contro il lato chiuso del vicolo cieco.</summary>
    public MazeGate? Gate((int X, int Z) cell)
    {
        if (cell.X <= 0 || cell.Z <= 0) return null;
        var middle = Middle(cell.X, cell.Z);
        const float away = Cell / 2 - 100;
        return Sides(cell.X, cell.Z) switch
        {
            13 => new(middle - new Vector3(away, 0, 0), 90),
            14 => new(middle + new Vector3(away, 0, 0), 270),
            7 => new(middle - new Vector3(0, 0, away), 0),
            11 => new(middle + new Vector3(0, 0, away), 180),
            _ => null,
        };
    }

    /// <summary>
    /// 0x001ACA28: dove nascono i nemici. Una cella dispari su due e mezza, a caso, fuori dai varchi: se ne escono meno di cinque
    /// si ripassa, fino a tre volte, e mai più di sedici.
    /// </summary>
    public Vector3[] Lairs(Func<int, int> upTo)
    {
        var lairs = new List<Vector3>();
        for (int round = 0; round < 3 && lairs.Count < 5; round++)
            for (int z = 1; z < Depth - 1; z += 2)
                for (int x = Number == 8 ? 2 : 1; x < Width - 1; x += 2)
                {
                    if (lairs.Count == 16 || Solid(x, z) || (x, z) == Back || (x, z) == Onward || upTo(100) >= 40) continue;
                    if (!lairs.Contains(Middle(x, z))) lairs.Add(Middle(x, z));
                }
        return lairs.ToArray();
    }

    /// <summary>
    /// 0x002CE434: un pavimento solo per tutto il labirinto; muri lunghi quanto il corridoio, a 40 dal bordo della cella; gli
    /// spigoli che sporgono sono smussati a 45 gradi.
    /// </summary>
    public Map4File Collisions()
    {
        var points = new List<Vector3>();
        var normals = new List<Vector3>();
        var floors = new List<Map4Face>();
        var walls = new List<Map4Face>();
        void Face(List<Map4Face> to, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            int at = points.Count;
            points.AddRange(new[] { a, b, c, d });
            normals.Add(normal);
            to.Add(new Map4Face(at, at + 1, at + 2, at + 3, normals.Count - 1, 0));
        }
        void Wall(float ax, float az, float bx, float bz, Vector3 normal) =>
            Face(walls, new(ax, 0, az), new(bx, 0, bz), new(bx, Height, bz), new(ax, Height, az), normal);
        const float slant = 0.70710677f;

        Face(floors, new(0, 0, 0), new(Width * Cell, 0, 0), new(Width * Cell, 0, Depth * Cell), new(0, 0, Depth * Cell), Vector3.UnitY);
        foreach (int side in new[] { -1, 1 })
        {
            for (int z = 1; z < Depth - 1; z++)
            {
                float edge = (side < 0 ? z : z + 1) * Cell, line = edge - side * Skirt;
                float? from = null;
                for (int x = 1; x < Width; x++)
                {
                    float at = x * Cell;
                    if (Solid(x, z))
                    {
                        if (from is { } begun) Wall(begun, line, at - Skirt, line, new(0, 0, -side));
                        from = null;
                    }
                    else if (Solid(x, z + side))
                    {
                        if (from != null) continue;
                        from = Solid(x - 1, z) ? at + Skirt : at;
                        if (!Solid(x - 1, z)) Wall(at - Skirt, edge, at, line, new(-slant, 0, -side * slant));
                    }
                    else if (from is { } begun)
                    {
                        Wall(begun, line, at, line, new(0, 0, -side));
                        Wall(at, line, at + Skirt, edge, new(slant, 0, -side * slant));
                        from = null;
                    }
                }
            }
        }
        foreach (int side in new[] { -1, 1 })
        {
            for (int x = 1; x < Width - 1; x++)
            {
                float line = (side < 0 ? x : x + 1) * Cell - side * Skirt;
                float? from = null;
                for (int z = 1; z < Depth; z++)
                {
                    float at = z * Cell;
                    bool solid = Solid(x, z);
                    if (!solid && Solid(x + side, z))
                    {
                        from ??= Solid(x, z - 1) ? at + Skirt : at;
                        continue;
                    }
                    if (from is { } begun) Wall(line, begun, line, solid ? at - Skirt : at, new(-side, 0, 0));
                    from = null;
                }
            }
        }
        // Davanti ai due varchi Flynn si ferma 20 prima che a un muro (misurato: 120 dal bordo della cella e non 100).
        foreach (var cell in new[] { Back, Onward })
            if (Gate(cell) is { } gate)
            {
                float turn = gate.Facing * MathF.PI / 180;
                Vector3 ahead = new(MathF.Round(MathF.Sin(turn)), 0, MathF.Round(MathF.Cos(turn))), across = new(ahead.Z, 0, -ahead.X);
                Vector3 a = gate.At - ahead * 40 - across * 210, b = gate.At - ahead * 40 + across * 210;
                Wall(a.X, a.Z, b.X, b.Z, ahead);
            }
        return Map4File.Of(points, normals, floors, walls);
    }

    public static void Save(IEnumerable<Maze> all, TextWriter to)
    {
        foreach (var m in all)
        {
            to.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{m.Number}\t{m.Width}\t{m.Depth}\t{m.Start.X}\t{m.Start.Z}\t{m.Facing}\t{m.Back.X}\t{m.Back.Z}\t{m.Onward.X}\t{m.Onward.Z}\t{m.Outside.Map}\t{m.Outside.Part}\t{m.Outside.Place}\t{Convert.ToHexString(m._shapes)}\t{Convert.ToHexString(m._cells)}"));
        }
    }

    public static IReadOnlyList<Maze> Load(TextReader from)
    {
        var all = new List<Maze>();
        while (from.ReadLine() is { } line)
        {
            if (line.Split('\t') is not { Length: 15 } w) continue;
            var n = w.Take(13).Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            var (shapes, cells) = (Convert.FromHexString(w[13]), Convert.FromHexString(w[14]));
            if (shapes.Length != 32 || cells.Length != n[1] * n[2]) throw new InvalidDataException($"Domain {n[0]}: floor plan of the wrong size.");
            all.Add(new Maze
            {
                Number = n[0], Width = n[1], Depth = n[2], Start = (n[3], n[4]), Facing = n[5],
                Back = (n[6], n[7]), Onward = (n[8], n[9]), Outside = (n[10], n[11], n[12]), _shapes = shapes, _cells = cells,
            });
        }
        return all;
    }

    /// <summary>Un labirinto disegnato a mano: '#' muro, ogni altra cosa si cammina. Per le prove.</summary>
    public static Maze Draw(params string[] rows) => new()
    {
        Number = 1, Width = rows[0].Length, Depth = rows.Length, _shapes = new byte[32],
        _cells = rows.SelectMany(r => r.Select(c => (byte)(c == '#' ? MazeCell.Solid : MazeCell.Open))).ToArray(),
    };
}
