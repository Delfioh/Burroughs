using System;
using System.IO;
using System.Linq;
using System.Text;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>I comandi del menu del campo, letti dalla loro tabella. I testi e le bandiere qui sono inventati.</summary>
public class CampCommandTests
{
    private static byte[] Row(int id, int menu, int opens, string help, int flag = 0, int app = 0)
    {
        var r = new byte[CampCommand.Row];
        (r[0], r[1], r[2]) = ((byte)id, (byte)menu, (byte)opens);
        Encoding.ASCII.GetBytes(help).CopyTo(r, 4);
        BitConverter.GetBytes((ushort)flag).CopyTo(r, 0x56);
        BitConverter.GetBytes((ushort)app).CopyTo(r, 0x58);
        return r;
    }

    private static CampCommand[] Read(params byte[][] rows) => CampCommand.ReadAll(TbcrFile.Parse(Fake.Tbcr((CampCommand.Row, rows.SelectMany(r => r).ToArray()))));

    [Fact]
    public void A_command_says_where_it_is_and_what_it_opens()
    {
        var all = Read(Row(0, 0, 0, "Dummy"), Row(8, 1, 9, "Apri il guanto."), Row(37, 9, 0, "Salva.", flag: 700));
        Assert.Equal(new[] { new CampCommand(8, 1, 9, "Apri il guanto.", 0, 0), new CampCommand(37, 9, 0, "Salva.", 700, 0) }, all); // la prima riga è vuota
    }

    [Fact]
    public void A_command_waits_for_its_flag_and_its_app()
    {
        var all = Read(Row(1, 1, 2, "a"), Row(3, 1, 4, "b", flag: 500), Row(7, 1, 8, "c", app: 24), Row(37, 9, 0, "d"));
        int[] Seen(int flag, int app) => CampCommand.Shown(all, 1, f => f == flag, a => a == app).Select(c => c.Id).ToArray();
        Assert.Equal(new[] { 1 }, Seen(0, 0));
        Assert.Equal(new[] { 1, 3 }, Seen(500, 0));
        Assert.Equal(new[] { 1, 7 }, Seen(0, 24));
        Assert.Equal(new[] { 1, 3, 7 }, Seen(500, 24)); // sempre nell'ordine della tabella
    }

    [Fact]
    public void A_lesson_shuts_the_commands_that_name_it()
    {
        byte[] Shut(byte[] row, params int[] flags) { for (int i = 0; i < flags.Length; i++) BitConverter.GetBytes((ushort)flags[i]).CopyTo(row, 0x5A + 2 * i); return row; }
        var all = Read(Shut(Row(1, 1, 2, "a"), 600, 601, 602, 603, 604), Shut(Row(6, 1, 7, "b"), 600, 601, 0, 603, 604), Row(8, 1, 9, "c"));
        int[] Open(params int[] raised) => all.Where(c => !c.Locked(raised.Contains)).Select(c => c.Id).ToArray();
        Assert.Equal(new[] { 1, 6, 8 }, Open());
        Assert.Equal(new[] { 8 }, Open(601));
        Assert.Equal(new[] { 6, 8 }, Open(602));
        Assert.Equal(new[] { 600, 601, 603, 604 }, all[1].Locks);
    }

    [Fact]
    public void A_short_row_is_not_a_command() =>
        Assert.Throws<InvalidDataException>(() => CampCommand.ReadAll(TbcrFile.Parse(Fake.Tbcr((40, new byte[40])))));

    [Fact]
    public void The_slots_screen_has_its_own_words_although_the_table_hides_its_row_size()
    {
        var rows = new byte[168];
        Encoding.ASCII.GetBytes("Vuoto").CopyTo(rows, 0);
        Encoding.ASCII.GetBytes("Quale apro?").CopyTo(rows, 20);
        Encoding.ASCII.GetBytes("Nuovo").CopyTo(rows, 84);
        Encoding.ASCII.GetBytes("Dove salvo?").CopyTo(rows, 104);
        Assert.Equal(new[] { new SlotText("Vuoto", "Quale apro?"), new SlotText("Nuovo", "Dove salvo?") }, SlotText.ReadAll(TbcrFile.Parse(Fake.Tbcr((0, rows)))));
    }
}
