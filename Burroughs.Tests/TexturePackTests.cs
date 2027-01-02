using System;
using System.Linq;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class TexturePackTests
{
    /// <summary>Values from Google's own implementation.</summary>
    [Theory]
    [InlineData(0, 0x9ae16a3b2f90404f)]
    [InlineData(3, 0x40b4412e33eefd64)]
    [InlineData(5, 0x156112f7c93e5cb3)]
    [InlineData(12, 0x07e11fa045e761bc)]
    [InlineData(20, 0x7dab3f979fd30094)]
    [InlineData(40, 0x9ff6339213d1f513)]
    [InlineData(64, 0x1ccefea99389ae75)]
    [InlineData(65, 0xacf6a69f1f078342)]
    [InlineData(128, 0x899e1a09acbba491)]
    [InlineData(200, 0x6099c264b552b496)]
    [InlineData(1000, 0x94a5db893804c92e)]
    public void The_hash_is_the_one_of_the_emulators(int length, ulong hash) => Assert.Equal(hash, CityHash.Of(Enumerable.Range(0, length).Select(i => (byte)(i * 7 + 3)).ToArray()));

    [Theory]
    [InlineData("tex1_256x128_23AE0D92F50CAC2E_5.png", 256, 128, 5)]
    [InlineData("tex1_64x64_23AE0D92F50CAC2E_13_mip0.png", 64, 64, 13)]
    public void A_name_says_size_and_format(string name, int width, int height, int format) => Assert.Equal((width, height, format, 0x23AE0D92F50CAC2Eul), TexturePack.Parse(name));

    [Theory]
    [InlineData("tex1_256x128_23AE0D92F50CAC2E_5_mip1.png")]
    [InlineData("tex1_256x128_23AE0D92F50CAC2E_5.norm.png")]
    [InlineData("tex1_256_23AE0D92F50CAC2E_5.png")]
    [InlineData("Mask.png")]
    public void Other_names_do_not_count(string name) => Assert.Null(TexturePack.Parse(name));

    [Theory]
    [InlineData(0), InlineData(1), InlineData(2), InlineData(3), InlineData(4), InlineData(5), InlineData(13)]
    public void A_picture_finds_its_replacement_whatever_its_format(int format)
    {
        // colors that every format can hold: all bits on or off
        var dots = Enumerable.Range(0, 8 * 8 * 4).Select(i => i % 4 == 3 || i / 4 % (i % 4 + 2) == 0 ? (byte)255 : (byte)0).ToArray();
        ulong hash = CityHash.Of(TexturePack.Stored(dots, 8, 8, format));
        string name = $"UI/Text/tex1_8x8_{hash:X16}_{format}_mip0.png";
        var pack = new TexturePack(new[] { "readme.txt", name });
        Assert.Equal(1, pack.Count);
        Assert.Equal(name, pack.Find(dots, 8, 8));
        dots[0] ^= 255;
        Assert.Null(pack.Find(dots, 8, 8));
        Assert.False(pack.May(16, 8));
    }

    [Fact]
    public void Colors_under_the_transparent_points_come_from_the_original()
    {
        byte[] small = { 9, 8, 7, 0, 1, 2, 3, 255 }, large = { 0, 0, 0, 0, 4, 5, 6, 250 };
        Assert.True(TexturePack.Hides(small));
        Assert.False(TexturePack.Hides(large));
        Assert.Equal(new byte[] { 9, 8, 7, 0, 4, 5, 6, 250 }, TexturePack.Under(large, small));
    }

    [Fact]
    public void A_pack_of_ours_goes_by_path()
    {
        var pack = new TexturePack(new[] { "My pack/interfaccia/status/status_up001.png", "eventi\\fondali\\153.png" });
        Assert.Equal("My pack/interfaccia/status/status_up001.png", pack.At("interfaccia/status/status_up001.png"));
        Assert.Equal("eventi\\fondali\\153.png", pack.At("eventi/fondali/153.png"));
        Assert.Null(pack.At("fondali/15.png"));
    }
}
