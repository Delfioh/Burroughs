using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Burroughs.Formats;

/// <summary>
/// The air of a battle background (battle/battle_map/BTLSTAGEFOG.TBL, 24-byte rows, read by 0x003C7F18): fog, glow and how lit the demons' figures are.
/// </summary>
/// <param name="FogStrength">How much fog there is at infinite distance, from 0 to 1.</param>
/// <param name="Glow"> The glow: the game copies the screen just drawn and adds it to itself, tinted (0x001191E8). This is the copy reduced to an eighth, the
/// widest; the fourth number is how much of it is added. </param>
/// <param name="Sharp">How much of the full copy comes back after the first addition: it restores the focus.</param>
/// <param name="Halo">How much of the half-size copy is added, with the same tint: a narrow halo.</param>
/// <param name="Figures">The light on the figures, 255 is full: the glow brings it back up.</param>
public sealed record StageLook(int Map, int Part, Vector3 FogColor, float FogStrength, Vector4 Glow, float Sharp, float Halo, float Figures)
{
    /// <summary>
    /// The distance that the game thinks it has at infinity when computing the fog table. The far plane is at 25420, but floating-point arithmetic gives this, and
    /// the starts written in the table (25570 plus a few units) were tuned by eye on this error. Measured: with 4930 and 4900 the GPU gets -479 and -629, as comes
    /// out of here.
    /// </summary>
    private const float SeenAtInfinity = 25575.0234375f;

    public static StageLook Read(ReadOnlySpan<byte> r)
    {
        // The arithmetic is in float as in the game: at this magnitude a float skips by two thousandths.
        float start = BinaryPrimitives.ReadInt16LittleEndian(r[8..]) * 0.001f + 25570f;
        float length = BinaryPrimitives.ReadInt16LittleEndian(r[10..]) * 0.001f;
        float strength = length <= 0 ? 0 : Math.Clamp((SeenAtInfinity - start) / length, 0, 1) * BinaryPrimitives.ReadSingleLittleEndian(r[12..]);
        return new StageLook(BinaryPrimitives.ReadInt16LittleEndian(r), BinaryPrimitives.ReadInt16LittleEndian(r[2..]),
            new Vector3(r[5], r[6], r[7]) / 255, strength, new Vector4(r[16], r[17], r[18], r[19]) / 255, r[20] / 255f, r[21] / 255f, r[22] / 255f);
    }

    public string Backdrop => $"b{Map:000}_{Part:00}";

    /// <summary>The game stops at the first matching row, or at one that starts with -1.</summary>
    public static StageLook[] ReadAll(ReadOnlySpan<byte> table)
    {
        var all = new List<StageLook>();
        for (int at = 0; at + 24 <= table.Length && BinaryPrimitives.ReadInt16LittleEndian(table[at..]) != -1; at += 24)
            if (Read(table[at..(at + 24)]) is { Map: > 0 } one && all.All(x => x.Backdrop != one.Backdrop)) all.Add(one);
        return all.ToArray();
    }
}

/// <summary>
/// The skies behind a background (battle/battle_map/MapAccessory.tbb, 76 bytes, read by 0x00340328): two models at most.
/// </summary>
/// <param name="At">Where the game puts them. All zero in the American ROM.</param>
public sealed record StageSky(int Map, int Part, (string Model, Vector3 At)[] Models)
{
    public string Backdrop => $"b{Map:000}_{Part:00}";

    public static StageSky Read(ReadOnlySpan<byte> r)
    {
        var models = new List<(string, Vector3)>();
        for (int i = 0; i < 2; i++)
        {
            var one = r.Slice(i * 36, 40);
            if (one[4] is (byte)'0' or 0) continue; // "0" vuol dire nessuno
            var name = one[4..34];
            int end = name.IndexOf((byte)0);
            models.Add((Encoding.ASCII.GetString(end < 0 ? name : name[..end]),
                new Vector3(GameTables.U16(one, 0x22), GameTables.U16(one, 0x24), GameTables.U16(one, 0x26))));
        }
        return new StageSky(GameTables.U16(r, 0), GameTables.U16(r, 2), models.ToArray());
    }

    public static StageSky[] ReadAll(TbcrFile accessories) =>
        Enumerable.Range(0, accessories.Tables[0].RowCount).Select(i => Read(accessories.Tables[0].Row(i))).ToArray();
}
