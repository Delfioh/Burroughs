using System;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class PictureTests
{
    [Fact]
    public void IlDisegnoDiUnBossStaNellaSuaScheda()
    {
        var rows = new byte[2 * 168];
        BitConverter.GetBytes((ushort)300).CopyTo(rows, 168 + 0x88);
        BitConverter.GetBytes((ushort)77).CopyTo(rows, 168 + 0xA6); // the small figure: it does not count in battle
        Assert.Equal(new[] { 0, 300 }, GameTables.Pictures(TbcrFile.Parse(Fake.Tbcr((4, new byte[4]), (168, rows)))));
    }

    [Fact]
    public void UnIncontroDellaStoriaHaIlSuoFondale()
    {
        var row = new byte[96];
        (row[13], row[14], row[20]) = (2, 3, 9);
        var one = Formation.ReadEvent(8, row);
        Assert.Equal(("b002_03", "01_0008.earg"), (one.Backdrop, one.PlacesFile));
        Assert.Equal(new[] { 9 }, one.Demons);
        Assert.Equal((Opening.Drawn, false), (one.First, one.CanFlee));
        row[0] = 1 | 8;
        Assert.Equal((Opening.Enemies, true), (Formation.ReadEvent(8, row).First, Formation.ReadEvent(8, row).CanFlee));
        row[0] = 2;
        Assert.Equal(Opening.Party, Formation.ReadEvent(8, row).First);
    }
}
