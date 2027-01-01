using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class SurveyTests
{
    private static readonly HashSet<int> None = new(), Tsukiji = new() { 8 };

    [Theory]
    [InlineData(8, true, true)]     // the Gauntlet scans it on arrival
    [InlineData(10, true, false)]   // Naraku: e029 says it
    [InlineData(36, false, false)]  // the dream is not scanned
    [InlineData(24, false, false)]  // Domains have a name of their own
    [InlineData(27, true, false)]   // in ruined Tokyo the names come later
    public void Places_have_no_name_until_surveyed(int map, bool unknown, bool due) =>
        Assert.Equal((unknown, due), (Survey.Unknown(map, None), Survey.Due(map, None, _ => false)));

    [Fact]
    public void Once_surveyed_it_is_over()
    {
        Assert.False(Survey.Unknown(8, Tsukiji) || Survey.Due(8, Tsukiji, _ => false));
        Assert.Equal((true, false, true, false), (Survey.Nameless(102, _ => false), Survey.Nameless(102, f => f == 324), Survey.Nameless(33, f => f == 324), Survey.Nameless(33, f => f == 346)));
        Assert.True(Survey.Due(27, None, f => f == 324));
    }

    /// <summary>0x0039F6E0 and 0x001B8ED8.</summary>
    [Fact]
    public void The_mapper_fails_in_a_few_places()
    {
        bool Fails(int map, int zone, bool stray = false, params int[] up) => Survey.Baffles(map, zone, stray, Array.AsReadOnly(up).Contains);
        Assert.Equal(new[] { 6, 7, 8 }, Enumerable.Range(1, 14).Where(z => Fails(19, z)));
        Assert.Equal((true, false, true, false), (Fails(24, 0, true), Fails(24, 2), Fails(25, 1), Fails(25, 1, false, 324)));
        Assert.Equal(((10, 11), (17, 5), null), (Burroughs.Field.Mapper.Host(1), Burroughs.Field.Mapper.Host(Maze.Count), Burroughs.Field.Mapper.Host(0)));
    }

    [Fact]
    public void The_unknown_has_its_own_music()
    {
        var zone = new ZoneName(8, 1, 0x100001C, "x") { Other = 5, Veiled = 0x100007D };
        Assert.Equal((0x100007Du, 5u), (zone.Plays(_ => false, unknown: true), zone.Plays(_ => false)));
        Assert.Equal(1u, new ZoneName(8, 2, 1, "x").Plays(_ => false, unknown: true));
    }

    [Fact]
    public void Domain_names_are_wide_letters()
    {
        var code = new byte[0x3475C0];
        for (int i = 0; i < 26; i++) BitConverter.GetBytes(0x100010).CopyTo(code, 0x347550 + i * 4 + (i >= 11 ? 4 : 0));
        BitConverter.GetBytes(0x100010).CopyTo(code, 0x347550 + 11 * 4);
        new byte[] { 0x82, 0x72, 0x82, 0x94, 0x81, 0x44, 0x81, 0x40, 0x81, 0x66, 0x82, 0x50, 0 }.CopyTo(code, 0x10);
        var names = DomainNames.Read(code)!;
        Assert.Equal(("St. '1", 11, 14), (names.Numbered[1], names.Numbered.Count, names.Stray.Count));
        var text = new StringWriter();
        names.Save(text);
        Assert.Equal(names.Stray, DomainNames.Load(new StringReader(text.ToString())).Stray);
        Assert.Null(DomainNames.Read(new byte[10]));
    }
}
