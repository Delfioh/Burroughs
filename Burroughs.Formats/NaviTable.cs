using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Burroughs.Formats;

/// <summary>Una zona sulla mappina: dove comincia, quanto è grande, e dove sta nel disegno del luogo intero (map/all/MapNaviTable.tbb, tabella 0, 20 byte).</summary>
/// <param name="Id">Il numero con cui la chiamano segni, passaggi e ciò che si è scoperto. Una zona a più piani ne ha più d'uno.</param>
/// <param name="Brush">Quanto largo si scopre attorno a Flynn (<see cref="NaviTable.Brushes"/>).</param>
/// <param name="X0">Il primo e l'ultimo quadretto, da 500 unità, contati dall'origine della zona.</param>
/// <param name="Low">Fra quali altezze vale, in centinaia di unità: il gioco non lo guarda mai, il piano lo dicono i punti d'arrivo e le rampe.</param>
/// <param name="At">Dove cade l'origine della zona nel disegno, a 12 pixel per quadretto.</param>
public sealed record NaviFloor(int Map, int Zone, int Id, int Brush, int X0, int Z0, int X1, int Z1, int Low, int High, Vector2 At)
{
    /// <summary>Le caselle che si scoprono: due quadretti per lato (0x002F5898).</summary>
    public int Across => Half(X1 - X0 + 1);
    public int Down => Half(Z1 - Z0 + 1);
    private static int Half(int v) => (v + (v < 0 ? 1 : 0)) >> 1;
}

/// <summary>Che cos'è un segno. Dal quinto in su sono i puntini sulla mappa del mondo.</summary>
public enum NaviKind { Piece = 0, Line = 1, Way = 2, Third = 3, Room = 4, DotA = 5, DotB = 6 }

/// <summary>Qualcosa da disegnare sulla mappina (tabella 1, 20 byte).</summary>
/// <param name="Number">Quale segno della zona: 0 è la zona stessa.</param>
/// <param name="Level">Il piano. Si disegna solo quello su cui si è.</param>
/// <param name="After">Le bandiere: dopo questa, e finché non si accende l'altra. 0 se non importa.</param>
/// <param name="Big">Il ritaglio grande e quello piccolo, a mille per texture.</param>
/// <param name="Nudge">Di quanto spostare il piccolo, che sta a metà di <paramref name="At"/>.</param>
public sealed record NaviMark(int Map, int Floor, int Number, int Level, int After, int Until, NaviKind Kind, int Big, int Small, Vector2 At, Vector2 Nudge)
{
    public bool Holds(Func<int, bool> flag) => (After == 0 || flag(After)) && (Until == 0 || !flag(Until));
}

/// <summary>Caselle che si scoprono solo stando in un certo rettangolo (tabella 2, 16 byte): dove due strade si passano accanto con un muro in mezzo.</summary>
public sealed record NaviGuard(int Floor, int X0, int Y0, int X1, int Y1, Vector2 Low, Vector2 High)
{
    public bool Bars(int across, int down, Vector2 foot) =>
        across >= X0 && down >= Y0 && across <= X1 && down <= Y1 && !(foot.X >= Low.X && foot.Y >= Low.Y && foot.X <= High.X && foot.Y <= High.Y);
}

/// <summary>Un riquadro che copre un pezzo di zona finché non se n'è scoperto un segno (tabella 3, 12 byte; 0x0039EC80). Ce n'è solo nella mappa 23.</summary>
public sealed record NaviPatch(int Map, int Floor, int[] Until, Vector2 At, Vector2 Size);

/// <summary>
/// Il disegno di un mondo (tex/stex/mapnavi/big_map00N): a riquadri da 64 pixel, cinque per sette, che si scoprono intorno a Flynn (0x00399F28).
/// </summary>
/// <param name="Picture">Il numero del ritaglio.</param>
/// <param name="Corner">Quale punto del mondo sta nell'angolo in alto a sinistra.</param>
/// <param name="Scale">Pixel per unità.</param>
public sealed record WorldSheet(int Picture, Vector2 Corner, Vector2 Scale)
{
    public const int Tile = 64, Across = 5, Down = 7;
    private static readonly WorldSheet[] All =
    {
        new(6000, new(-25500, -18500), new(317 / 29500f, 400 / 38000f)), new(7000, new(-17000, -18000), new(317 / 31000f, 400 / 37000f)), new(8000, new(-17000, -19000), new(317 / 30000f, 400 / 37000f)),
    };
    public static WorldSheet? Of(int map) => map is >= 101 and <= 103 ? All[map - 101] : null;

    public Vector2 Foot(Vector2 at) => (at - Corner) * Scale;

    private static readonly Vector2[] Near = { new(0, 0), new(-8, 0), new(8, 0), new(0, -8), new(0, 8) }, Wide = { new(0, 0), new(-14, 0), new(14, 0), new(0, -14), new(0, 14), new(-14, 14) };
    /// <summary>A quanti pixel da Flynn si guarda quale riquadro scoprire: ogni mondo ha i suoi, e in certe parti qualcuno in più.</summary>
    public IEnumerable<Vector2> Reach(Vector2 at)
    {
        var all = (Picture == 7000 ? Wide : Near).AsEnumerable();
        if (Picture == 7000 && at.X > 5000) all = all.Append(new(32, -32)).Append(new(32, 14));
        if (Picture == 7000 && at.Y > -5000) all = all.Append(new(-28, -32)).Append(new(24, -32));
        if (Picture == 7000 && at.Y > 8000) all = all.Append(new(0, 32));
        if (Picture == 8000 && at.Y > 3000) all = all.Append(new(0, 16));
        return all;
    }
}

/// <summary>La mappina dei luoghi (App Mapper): MapNaviTable.tbb, letta come fa 0x0039D8B8.</summary>
public sealed class NaviTable
{
    /// <summary>Un quadretto, in unità, e una casella che si scopre.</summary>
    public const float Square = 500, Cell = 1000;
    /// <summary>I pixel di un'unità sulla mappina grande; la piccola è la metà (0x0039D8B8).</summary>
    public const float Scale = 0.024f;

    /// <summary>I nove punti attorno a Flynn in cui si scopre la casella, quattro misure (0x00404BD0).</summary>
    public static readonly IReadOnlyList<Vector2[]> Brushes = new[] { Ring(-500, 500), Ring(-100, 100), Ring(-700, 700), Ring(-300, 100, 300) };
    private static Vector2[] Ring(float low, float high, float down = 0)
    {
        float last = down == 0 ? high : down;
        return new[] { low, 0, last }.SelectMany(z => new[] { low, 0, high }.Select(x => new Vector2(x, z))).ToArray();
    }

    public IReadOnlyList<NaviFloor> Floors { get; private init; } = Array.Empty<NaviFloor>();
    public IReadOnlyList<NaviMark> Marks { get; private init; } = Array.Empty<NaviMark>();
    public IReadOnlyList<NaviGuard> Guards { get; private init; } = Array.Empty<NaviGuard>();
    public IReadOnlyList<NaviPatch> Patches { get; private init; } = Array.Empty<NaviPatch>();

    public static NaviTable Read(TbcrFile file)
    {
        if (file.Tables.Count < 4) throw new InvalidDataException("MapNaviTable ha quattro tabelle.");
        return new NaviTable
        {
            Floors = Rows(file.Tables[0], 20, r => S16(r, 0) == -1 ? null
                : new NaviFloor(S16(r, 0), S16(r, 2), r[4], r[5], S8(r, 6), S8(r, 7), S8(r, 8), S8(r, 9), S8(r, 10), S8(r, 11), new(S16(r, 12) + S16(r, 16), S16(r, 14) + S16(r, 18)))),
            Marks = Rows(file.Tables[1], 20, r => r[0] == 0xFF ? null
                : new NaviMark(r[0], r[1], r[2], S8(r, 3), S16(r, 4), S16(r, 6), (NaviKind)S16(r, 8), S16(r, 10), S16(r, 12), new(S16(r, 14), S16(r, 16)), new(S8(r, 18), S8(r, 19)))),
            Guards = Rows(file.Tables[2], 16, r => S16(r, 0) == -1 ? null
                : new NaviGuard(S16(r, 0), S8(r, 4), S8(r, 5), S8(r, 6), S8(r, 7), new(S16(r, 8), S16(r, 10)), new(S16(r, 12), S16(r, 14)))),
            Patches = Rows(file.Tables[3], 12, r => S16(r, 0) == -1 ? null
                : new NaviPatch(S16(r, 0), r[2], new[] { (int)r[3], r[4], r[5] }.Where((n, i) => i == 0 || n != 0).ToArray(), new(S16(r, 6), S16(r, 8)), new(r[10], r[11]))),
        };
    }

    private delegate T? Reader<T>(byte[] row) where T : class;
    /// <summary>Le righe fino a quella che chiude la tabella.</summary>
    private static T[] Rows<T>(TblTable table, int size, Reader<T> read) where T : class
    {
        var all = new List<T>();
        for (int i = 0; i < table.RowCount; i++)
        {
            var row = table.Row(i).ToArray();
            if (row.Length < size) throw new InvalidDataException($"Riga da {row.Length} byte invece di {size}.");
            if (read(row) is not { } one) break;
            all.Add(one);
        }
        return all.ToArray();
    }
    private static int S16(byte[] r, int at) => BitConverter.ToInt16(r, at);
    private static int S8(byte[] r, int at) => (sbyte)r[at];
}
