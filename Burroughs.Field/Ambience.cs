using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>
/// A sound placed on a map: torches, water, wind (map/all/MapObjTable.tbb, table 4, 12 bytes). With <see cref="Near"/> it plays only when you get close;
/// the others start with the area (0x001B48C0).
/// </summary>
public sealed record Murmur(int Map, int Part, Vector3 At, int Sound, bool Near)
{
    private const int First = 0x260;

    public static IEnumerable<Murmur> ReadAll(TbcrFile table)
    {
        var rows = table.Tables[4];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i).ToArray();
            if (r[0] == 0xFF) continue;
            int sound = BitConverter.ToInt32(r, 8);
            yield return new Murmur(r[0], r[1], new Vector3(BitConverter.ToInt16(r, 2), BitConverter.ToInt16(r, 4), BitConverter.ToInt16(r, 6)), First + sound, sound != 0);
        }
        // The game has these five written in the code, not in the table: Naraku, area 5.
        yield return new Murmur(10, 5, new Vector3(330, -400, 2650), 0x264, true);
        yield return new Murmur(10, 5, new Vector3(-1500, -400, 2750), 0x264, true);
        yield return new Murmur(10, 5, new Vector3(1600, -400, 900), 0x263, true);
        yield return new Murmur(10, 5, new Vector3(-4700, -400, 1600), 0x263, true);
        yield return new Murmur(10, 5, new Vector3(-800, 0, -2100), 0x263, true);
    }

    /// <summary>Within what distance it starts, sound by sound (0x00448C38).</summary>
    private static readonly float[] Reaches = { 2000, 2500, 1500, 3000, 2000, 1500, 2500, 2500 };
    public float Reach => Sound - First is >= 0 and var i && i < Reaches.Length ? Reaches[i] : 0;
}

/// <summary>The sounds of the area you are in (0x001D35D0, one pass per step). Whoever plays them is elsewhere: here only which ones is decided.</summary>
public sealed class Ambience
{
    /// <summary>How many the list holds, how many play together, how much farther out they fade off, and after how many steps of silence they start again.</summary>
    public const int Most = 32, Voices = 16, Beyond = 50, Silence = 8;
    /// <summary>Full up to 200, then halved every 800: 0x00105EA0, with the rule of the sound archive (curve 1, ratio 0.5).</summary>
    public const float Full = 200, Halves = 800;

    private sealed class Place { public Murmur What = null!; public bool On; public int Still; }
    private readonly Place[] _all;
    private bool _hushed;

    public Ambience(IEnumerable<Murmur> here) => _all = here.Take(Most).Select(m => new Place { What = m }).ToArray();

    public Murmur this[int i] => _all[i].What;

    public static float Loudness(float distance) => distance <= Full ? 1 : MathF.Pow(0.5f, (distance - Full) / Halves);

    /// <summary>Within what distance a sound moves toward the center, and how far at most it goes to one side (0x00105EA0, 0x003773BC).</summary>
    public const float Inside = 250, Width = 0.9f;
    /// <summary>The front speakers at 30 degrees, the rear ones at 120 (0x003772D4). Past the latter the sound goes back toward the center.</summary>
    private const float Front = MathF.PI / 6, Rear = MathF.PI * 2 / 3;

    /// <summary>
    /// The side, from -1 to 1, of a sound as seen by the listener: <paramref name="right"/> to the right, <paramref name="ahead"/> in front, <paramref name="up"/> above
    /// (0x00377638 and 0x00377860). The angle counts, not how far off to the side it is: at 30 degrees it is already all on one side. What is above or below goes back to the center.
    /// </summary>
    public static float Side(float right, float up, float ahead)
    {
        float flat = MathF.Sqrt(right * right + ahead * ahead), away = MathF.Sqrt(flat * flat + up * up);
        if (flat == 0) return 0;
        float angle = MathF.Abs(MathF.Atan2(right, ahead));
        float side = angle < Front ? angle / Front : angle < Rear ? 1 : (MathF.PI - angle) / (MathF.PI - Rear);
        return MathF.CopySign(side * Width * flat * MathF.Min(flat, Inside) / (away * Inside), right);
    }

    /// <summary>How much comes out of each side for a sound in the center: all those of the archive, music included (0x0015C000), and the voices (0x001082D8).</summary>
    public const float Middle = 0.70710677f;

    /// <summary>How loud it is on the left and on the right, with the side from -1 to 1: the square root, in 256 steps (0x002A1884, table 0x00412D8C).</summary>
    public static (float Left, float Right) Sides(float side)
    {
        static float Part(float of) => MathF.Sqrt(1 - (int)((of + 1) / 2 * 256 + 0.5f) / 256f);
        side = Math.Clamp(side, -1, 1);
        return (Part(side), Part(-side));
    }

    /// <summary>One step: who must start (true) and who must stop.</summary>
    public IEnumerable<(int Which, bool Starts)> Step(Vector3 ear, bool hushed, Func<int, bool> sounding)
    {
        if (hushed)
        {
            if (!_hushed) for (int i = 0; i < _all.Length; i++) if (_all[i].On) { (_all[i].On, _all[i].Still) = (false, 0); yield return (i, false); }
            _hushed = true;
            yield break;
        }
        _hushed = false;
        for (int i = 0; i < _all.Length; i++)
        {
            var one = _all[i];
            float away = Vector3.Distance(ear, one.What.At);
            if (!one.On)
            {
                if (one.What.Near && away >= one.What.Reach || _all.Count(p => p.On) >= Voices) continue;
                (one.On, one.Still) = (true, 0);
                yield return (i, true);
            }
            else if (one.What.Near && away > one.What.Reach + Beyond) { (one.On, one.Still) = (false, 0); yield return (i, false); }
            else if (sounding(i)) one.Still = 0;
            else if (one.What.Near && ++one.Still > Silence) { (one.On, one.Still) = (false, 0); yield return (i, false); }
        }
    }
}
