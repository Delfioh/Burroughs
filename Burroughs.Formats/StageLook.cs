using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Burroughs.Formats;

/// <summary>
/// L'aria di un fondale di battaglia (battle/battle_map/BTLSTAGEFOG.TBL, righe da 24 byte, lette da 0x003C7F18): la nebbia,
/// il bagliore e quanto sono illuminate le figure dei demoni.
/// </summary>
/// <param name="FogStrength">Quanta nebbia c'è a distanza infinita, da 0 a 1.</param>
/// <param name="Glow">
/// Il bagliore: il gioco copia lo schermo appena disegnato e lo somma a se stesso, tinto (0x001191E8). Questa è la copia
/// ridotta a un ottavo, la più larga; il quarto numero è quanta se ne somma.
/// </param>
/// <param name="Sharp">Quanto torna della copia intera dopo la prima somma: rimette a fuoco.</param>
/// <param name="Halo">Quanto si somma della copia a metà, con la stessa tinta: un alone stretto.</param>
/// <param name="Figures">La luce sulle figure, 255 è piena: il bagliore la riporta su.</param>
public sealed record StageLook(int Map, int Part, Vector3 FogColor, float FogStrength, Vector4 Glow, float Sharp, float Halo, float Figures)
{
    /// <summary>
    /// La distanza che il gioco crede di avere all'infinito quando calcola la tabella della nebbia. Il piano lontano è a
    /// 25420, ma i conti in virgola mobile danno questo, e gli inizi scritti nella tabella (25570 più qualche unità) sono
    /// tarati a occhio su questo errore. Misurato: con 4930 e 4900 la GPU riceve -479 e -629, come viene da qui.
    /// </summary>
    private const float SeenAtInfinity = 25575.0234375f;

    public static StageLook Read(ReadOnlySpan<byte> r)
    {
        // I conti sono in float come nel gioco: a questa grandezza un float salta di due millesimi.
        float start = BinaryPrimitives.ReadInt16LittleEndian(r[8..]) * 0.001f + 25570f;
        float length = BinaryPrimitives.ReadInt16LittleEndian(r[10..]) * 0.001f;
        float strength = length <= 0 ? 0 : Math.Clamp((SeenAtInfinity - start) / length, 0, 1) * BinaryPrimitives.ReadSingleLittleEndian(r[12..]);
        return new StageLook(BinaryPrimitives.ReadInt16LittleEndian(r), BinaryPrimitives.ReadInt16LittleEndian(r[2..]),
            new Vector3(r[5], r[6], r[7]) / 255, strength, new Vector4(r[16], r[17], r[18], r[19]) / 255, r[20] / 255f, r[21] / 255f, r[22] / 255f);
    }

    public string Backdrop => $"b{Map:000}_{Part:00}";

    /// <summary>Il gioco si ferma alla prima riga giusta, o a una che comincia per -1.</summary>
    public static StageLook[] ReadAll(ReadOnlySpan<byte> table)
    {
        var all = new List<StageLook>();
        for (int at = 0; at + 24 <= table.Length && BinaryPrimitives.ReadInt16LittleEndian(table[at..]) != -1; at += 24)
            if (Read(table[at..(at + 24)]) is { Map: > 0 } one && all.All(x => x.Backdrop != one.Backdrop)) all.Add(one);
        return all.ToArray();
    }
}

/// <summary>I cieli dietro un fondale (battle/battle_map/MapAccessory.tbb, 76 byte, letta da 0x00340328): al massimo due modelli.</summary>
/// <param name="At">Dove il gioco li mette. Tutti a zero nella ROM americana.</param>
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
