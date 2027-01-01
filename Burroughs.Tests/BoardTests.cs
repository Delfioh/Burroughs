using System;
using System.Linq;
using System.Numerics;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class BoardTests
{
    private static Board Sign(int figure = 9, float facing = 90, string script = "ms10_kan_A") => new(4, 10, 2, figure, new(100, 20, 300), facing, 20, script);

    [Fact]
    public void Si_legge_da_60_davanti_e_il_numero_viene_dalla_riga()
    {
        var point = Sign().Point!;
        Assert.Equal((0x1004u, 0x1004, DoorwayKind.Board, (200f, 200f, 100f)), (point.Id, point.Row, point.Kind, point.Extent));
        Assert.True((point.At - new Vector3(160, 20, 300)).Length() < 0.01f);
        Assert.True(point.Speaks && !point.Calls);
        Assert.Equal((point.Id, "ms10_kan_A"), (Sign().Rule.Id, Sign().Rule.Script));
    }

    [Theory]
    [InlineData(9, "0")]
    [InlineData(2, "ms10_kan_A")]
    public void Senza_testo_o_con_un_altra_figura_non_si_legge(int figure, string script) => Assert.Null(Sign(figure, script: script).Point);

    [Fact]
    public void Si_tocca_solo_guardandolo()
    {
        var doors = new Doorways(new[] { Sign().Point! });
        var at = new Vector3(170, 20, 300);
        Assert.NotNull(doors.Touched(at, at, 270));
        Assert.Null(doors.Touched(at, at, 90));
        Assert.Null(doors.Touched(new(230, 20, 300), at, 270));
    }

    [Fact]
    public void Il_muro_gli_sta_attorno_ed_e_girato_con_lui()
    {
        var (foot, height) = Sign().Wall!.Value;
        Assert.Equal(300, height);
        Assert.Equal((57.5, 107.5, 225, 375), (Math.Round(foot.Min(p => p.X), 2), Math.Round(foot.Max(p => p.X), 2), Math.Round(foot.Min(p => p.Z), 2), Math.Round(foot.Max(p => p.Z), 2)));
        Assert.Null(Sign(5).Wall);
    }

    private static MapPerson? Near(MapPerson[] all, Vector3 at, float facing) =>
        Passerby.Heard(all.Select(p => new Passerby(p, Array.Empty<Vector3[]>())), at, facing) is { Who: { Talks: true } who } ? who : null;

    private static MapPerson Person(float x, float z, string script = "ms_npc_003_01_01") => new(3, 1, 0, 0, script, new(x, 0, z), 0, 10);

    [Theory]
    [InlineData(0, 80, 0, true)]
    [InlineData(0, 95, 0, false)]
    [InlineData(0, 80, 65, true)]
    [InlineData(0, 80, 75, false)]
    [InlineData(0, -80, 180, true)]
    [InlineData(0, -80, -175, true)]
    public void Si_parla_a_chi_sta_entro_90_e_davanti(float x, float z, float facing, bool found) =>
        Assert.Equal(found, Near(new[] { Person(x, z) }, Vector3.Zero, facing) != null);

    [Fact]
    public void Fra_due_risponde_il_piu_vicino_anche_se_non_ha_niente_da_dire()
    {
        Assert.Equal(40, Near(new[] { Person(0, 80), Person(0, 40) }, Vector3.Zero, 0)!.At.Z);
        Assert.Null(Near(new[] { Person(0, 80), Person(0, 40, "0") }, Vector3.Zero, 0));
    }

    [Fact]
    public void Burroughs_avverte_di_chi_c_e_dietro_secondo_le_bandiere_e_l_incarico()
    {
        var peril = new Peril(7, 50, 60, 121);
        bool Warns(int quest, params int[] raised) => peril.Holds(raised.Contains, i => i == quest);
        Assert.True(Warns(121, 50));
        Assert.False(Warns(121));
        Assert.False(Warns(121, 50, 60));
        Assert.False(Warns(1, 50));
    }
}
