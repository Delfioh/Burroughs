using System.Linq;

namespace Burroughs.Formats;

/// <summary>Nome del criterio e che cosa dice la guida in basso (0x001DDA3C: righe di 0x72 byte, il nome a +2, la guida a +0x18).</summary>
public sealed record SortLabel(string Name, string Help)
{
    public static SortLabel[] ReadAll(TbcrFile file) => CityTable.Rows(file.Tables[0], 0x72).Select(r => new SortLabel(CityTable.Text(r, 2, 0x16), CityTable.Text(r, 0x18, 0x5A))).ToArray();
}
