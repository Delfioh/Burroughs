using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Quando un'Orda fa sentire le sue voci, nell'ordine di LegionScr.bf.</summary>
public enum HordeWord { Arrives, Discusses, Argues, Struck }

/// <summary>Che cosa dice ogni Orda (battle/Legion/LegionMsgTable.tbb, 12 byte: il demone e quattro frasi di LegionMsg.mbm; 0x00312854).</summary>
public sealed class HordeTalk
{
    /// <summary>A che passo della battaglia parla, e il suono che fa (0x001B5A04, 0x001B5A54).</summary>
    public const int Speaks = 30, Murmur = 0x90;
    public static readonly string[] Procedures = { "LegionTalkEnc", "LegionTalkDis", "LegionTalkQua", "LegionTalkDmg" };
    private readonly Dictionary<int, int[]> _lines;

    public HordeTalk(TbcrFile table) => _lines = Enumerable.Range(0, table.Tables[0].RowCount)
        .Select(i => { var r = table.Tables[0].Row(i).ToArray(); return Enumerable.Range(0, 5).Select(k => (int)BitConverter.ToUInt16(r, k * 2)).ToArray(); })
        .Where(r => r[0] != 0).GroupBy(r => r[0]).ToDictionary(g => g.Key, g => g.First()[1..]);

    /// <returns>Il numero della frase, o -1 se quel demone non è fra quelli che parlano.</returns>
    public int Line(int demon, int word) => _lines.TryGetValue(demon, out var lines) && (uint)word < (uint)lines.Length ? lines[word] : -1;
}
