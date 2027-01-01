using System;
using System.IO;
using System.Linq;
using System.Text;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class InterfaceTests
{
    /// <summary>Two textures, three clips: one mirrored, one color only, one of the second texture.</summary>
    private static byte[] Table()
    {
        using var file = new MemoryStream();
        using var w = new BinaryWriter(file);
        const int paints = 0x30, parts = paints + 0x50, textures = parts + 3 * 20, names = textures + 2 * 16;
        w.Write("201\0"u8); w.Write(Encoding.ASCII.GetBytes("prova".PadRight(16, '\0')));
        foreach (int i in new[] { paints, 1, parts, 3, textures, 2, names }) w.Write(i);
        w.Write((short)77); w.Write((short)39); w.Write(1); w.Write(0.5f); w.Write(0);
        for (int i = 0; i < 16; i++) w.Write(i / 16f);
        void Part(int x, int y, int width, int height, int ox, int oy, int paint) { foreach (int v in new[] { x, y, width, height, ox, oy }) w.Write((short)v); w.Write(paint); w.Write(2); }
        Part(10, 20, 0x8008, 12, -4, 5, -1);
        Part(0, 0, 0, 0, 1, 2, 0);
        Part(3, 4, 5, 6, 0, 0, -1);
        w.Write(0); w.Write(0); w.Write(0); w.Write(2);
        w.Write(2); w.Write(0); w.Write(2); w.Write(1);
        w.Write("a\0b\0"u8);
        return file.ToArray();
    }

    [Fact]
    public void Ritagli()
    {
        var t = SpriteTable.Parse(Table());
        Assert.Equal(("prova", "a", "b"), (t.Name, t.Textures[0], t.Textures[1]));
        Assert.Equal((8, 12, true, false, -4, 0), (t.Parts[0].Width, t.Parts[0].Height, t.Parts[0].FlipX, t.Parts[0].FlipY, t.Parts[0].OffsetX, t.Parts[0].Texture));
        Assert.True(t.Parts[1].Plain);
        Assert.Equal((77, 0.5f, 4 / 16f), (t.Parts[1].Paint!.Width, t.Parts[1].Paint!.Alpha, t.Parts[1].Paint!.Corners[1].R));
        Assert.Equal(1, t.Parts[2].Texture);
        Assert.True((t.Parts[1] with { Width = 256, Height = 256 }).Plain); // tint only, even though it names a whole texture
        // Two sheets that name the same clip: the number stays with the last one, but each finds its own again.
        var twins = Table();
        int row = BitConverter.ToInt32(twins, 0x24) + 16;
        BitConverter.GetBytes(1).CopyTo(twins, row);
        BitConverter.GetBytes(2).CopyTo(twins, row + 12);
        var both = SpriteTable.Parse(twins);
        Assert.Equal((0, 1, 1), (both.Parts[0].Texture, both.Parts[1].Texture, both.Parts[2].Texture));
        Assert.Equal((5, 1, 2, -1, -1), (both.Parts.Count, both.Numbered(1000), both.Numbered(1001), both.Numbered(1002), both.Numbered(2000)));
        Assert.Equal(both.Parts[1] with { Texture = 0 }, both.Parts[both.Numbered(1)]);
        var whole = Table();
        for (int n = 0; n < whole.Length - 4; n++) Assert.Throws<InvalidDataException>(() => SpriteTable.Parse(whole.AsSpan(0, n)));
    }

    [Fact]
    public void DisposizioneDiPocky()
    {
        var kinds = HudLayout.Parse(new StringReader("# commento\nbattle  3 2 76 37   0 0   4 52   0.9  under\nbattle  0 39 320 92  1 1  -4 -33  0.8 over fit # coda\nbattle key BDBEBD 148 188\nother split\n"));
        Assert.Equal(2, kinds["battle"].Count);
        Assert.False(kinds.ContainsKey("other"));
        var list = kinds["battle"][1];
        Assert.Equal((320, 1f, -33f, 0.8f, true, true, false), (list.Width, list.Across, list.MoveY, list.Scale, list.Over, list.Fit, list.Under));
    }

    [Fact]
    public void Testi()
    {
        using var file = new MemoryStream();
        using var w = new BinaryWriter(file);
        // "Ab" at double width, line break, code 7D with 14, "!"
        byte[] body = { 0x82, 0x60, 0x82, 0x82, 0xF8, 0x01, 0xF8, 0x7D, 14, 0, 0x81, 0x49, 0xFF, 0xFF };
        w.Write(0); w.Write("MSG2"u8); w.Write(0x10000); w.Write(0); w.Write(1); w.Write(0x20); w.Write(0L);
        w.Write(7); w.Write(body.Length); w.Write(0x30); w.Write(0);
        w.Write(body);
        Assert.Equal("Ab\n<14>!", MessageFile.Parse(file.ToArray(), (code, what) => code == 0x7D ? $"<{what}>" : "")[7]);
    }

    /// <summary>"*cough*", "# of hits": they used to be question marks. What has no narrow letter keeps the code of the character, never a made-up sign.</summary>
    [Theory]
    [InlineData("*a*", 0x8196, 0x8281, 0x8196)]
    [InlineData("#$@^{}", 0x8194, 0x8190, 0x8197, 0x814F, 0x816F, 0x8170)]
    [InlineData("\u8151\u819C?", 0x8151, 0x819C, 0x8148)]
    public void Every_sign_keeps_its_meaning_or_its_code(string said, params int[] codes)
    {
        using var file = new MemoryStream();
        using var w = new BinaryWriter(file);
        var body = codes.Append(0xFFFF).SelectMany(c => new[] { (byte)(c >> 8), (byte)c }).ToArray();
        w.Write(0); w.Write("MSG2"u8); w.Write(0x10000); w.Write(0); w.Write(1); w.Write(0x20); w.Write(0L);
        w.Write(7); w.Write(body.Length); w.Write(0x30); w.Write(0);
        w.Write(body);
        Assert.Equal(said, MessageFile.Parse(file.ToArray(), (_, _) => "")[7]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NomiNelProgramma(bool addresses)
    {
        var names = new[] { "Agi", "Agilao" }.Concat(Enumerable.Range(3, 298).Select(i => $"Skill {i}")).ToArray();
        var code = new byte[0x20000];
        new Random(1).NextBytes(code);
        int at = 0x5000;
        code[at - 1] = 0;
        for (int i = 0; i < names.Length; i++)
        {
            Encoding.ASCII.GetBytes(names[i] + "\0").CopyTo(code, at);
            if (addresses) { BitConverter.GetBytes(0x100000 + at).CopyTo(code, 0x1000 + i * 4); at += names[i].Length + 1; }
            else { Array.Clear(code, at + names[i].Length, 24 - names[i].Length); at += 24; }
        }
        code[addresses ? 0x1000 + 300 * 4 + 3 : at] = 0xFF;
        Assert.Equal(names, SkillNames.Find(code, 500, out string how).Take(300));
        Assert.Contains(addresses ? "0x00101000" : "0x00105000", how);
        Assert.Empty(SkillNames.Find(new byte[100], 500, out _));
    }
}
