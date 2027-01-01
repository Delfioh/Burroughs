using System.Linq;

namespace Burroughs.Formats;

/// <summary>Le scritte della schermata dei salvataggi (saveLoadUI/SaveLoadUITable.tbb): la prima riga per caricare, la seconda per salvare.</summary>
/// <param name="Empty">Che cosa c'è scritto in un posto vuoto.</param>
/// <param name="Prompt">Che cosa si chiede di scegliere.</param>
public sealed record SlotText(string Empty, string Prompt)
{
    /// <summary>La misura della riga il file la dà per zero: la mette il gioco (0x00214D44).</summary>
    private const int Row = 84, PromptAt = 20;

    public static SlotText[] ReadAll(TbcrFile file)
    {
        var table = file.Tables[0].Cut(Row);
        return Enumerable.Range(0, table.RowCount).Select(i => new SlotText(GameTables.TextOf(table.Row(i)[..PromptAt]), GameTables.TextOf(table.Row(i)[PromptAt..]))).ToArray();
    }
}
