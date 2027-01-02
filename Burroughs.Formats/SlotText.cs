using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// The texts of the save screen (saveLoadUI/SaveLoadUITable.tbb): the first row for loading, the second for saving.
/// </summary>
/// <param name="Empty">What is written on an empty slot.</param>
/// <param name="Prompt">What it asks to choose.</param>
public sealed record SlotText(string Empty, string Prompt)
{
    /// <summary>The file gives zero as the row size: the game supplies it (0x00214D44).</summary>
    private const int Row = 84, PromptAt = 20;

    public static SlotText[] ReadAll(TbcrFile file)
    {
        var table = file.Tables[0].Cut(Row);
        return Enumerable.Range(0, table.RowCount).Select(i => new SlotText(GameTables.TextOf(table.Row(i)[..PromptAt]), GameTables.TextOf(table.Row(i)[PromptAt..]))).ToArray();
    }
}
