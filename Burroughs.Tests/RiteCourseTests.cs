using System.Linq;
using Burroughs.Play;
using Xunit;

namespace Burroughs.Tests;

public class RiteCourseTests
{
    [Theory]
    [InlineData(2, false, 0xAA, 654)]
    [InlineData(3, false, 0xAB, 785)]
    [InlineData(4, false, 0xAC, 785)]
    [InlineData(2, true, 0xAA, 800)]
    [InlineData(3, true, 0xAB, 885)]
    public void Each_rite_has_its_sound_and_its_moment(int demons, bool stray, int opening, int birth)
    {
        var rite = new RiteCourse(demons, stray);
        Assert.Equal(opening, rite.Opening);
        Assert.Equal(birth, rite.Birth);
        Assert.False(rite.Shows(birth)); Assert.True(rite.Shows(birth + 1));
        Assert.Equal(0, rite.Flash(birth - 1)); Assert.Equal(1, rite.Flash(birth)); Assert.Equal(1, rite.Flash(birth + 5));
        Assert.Equal(0.5f, rite.Flash(birth + 20), 4); Assert.Equal(0, rite.Flash(birth + 35));
    }

    [Theory]
    [InlineData(2, false, 654, 0xAD)]
    [InlineData(4, false, 785, 0xAD)]
    [InlineData(2, true, 655, 0xAE)]
    [InlineData(3, true, 785, 0xAE)]
    public void One_sound_only_on_the_way(int demons, bool stray, int step, int sound)
    {
        var rite = new RiteCourse(demons, stray);
        Assert.Equal(new[] { (step, sound) }, Enumerable.Range(0, 1200).Select(s => (s, rite.SoundAt(s))).Where(s => s.Item2 != 0));
    }

    [Fact]
    public void Skipping_lands_on_the_flash_and_twice_when_it_goes_astray()
    {
        var plain = new RiteCourse(2, false);
        Assert.Equal((654, 0), plain.Skip(0)); Assert.Equal((654, 0), plain.Skip(653)); Assert.Null(plain.Skip(654));
        var stray = new RiteCourse(3, true);
        Assert.Equal((785, 0), stray.Skip(10)); Assert.Equal((885, 0xAD), stray.Skip(785)); Assert.Null(stray.Skip(885));
    }

    [Fact]
    public void The_hall_goes_round_three_tunes()
    {
        Assert.Equal(new[] { 0x68, 0x69, 0x67 }, new[] { 0x67, 0x68, 0x69 }.Select(RiteCourse.Next));
    }
}
