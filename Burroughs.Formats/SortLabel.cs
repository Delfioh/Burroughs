using System.Linq;

namespace Burroughs.Formats;

/// <summary>Name of the criterion and what the help line at the bottom says (0x001DDA3C: 0x72-byte rows, the name at +2, the help at +0x18).</summary>
public sealed record SortLabel(string Name, string Help)
{
    public static SortLabel[] ReadAll(TbcrFile file) => CityTable.Rows(file.Tables[0], 0x72).Select(r => new SortLabel(CityTable.Text(r, 2, 0x16), CityTable.Text(r, 0x18, 0x5A))).ToArray();
}
