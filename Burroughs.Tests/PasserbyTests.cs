using System;
using System.Linq;
using System.Numerics;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class PasserbyTests
{
    private static MapPerson Who(int? route = null, string script = "ms_npc_001_11_01") => new(1, 11, 0, 0, script, new(100, 0, 0), 90, 15, route);

    [Fact]
    public void ChiCamminaRicominciaDallInizio()
    {
        var one = new Passerby(Who(1), new[] { Array.Empty<Vector3>(), new Vector3[] { new(0, 0, 0), new(0, 0, 10), new(10, 0, 10) } });
        Assert.Equal(Vector3.Zero, one.At);
        one.Step();
        Assert.Equal(new Vector3(0, 0, 4), one.At);
        one.Step(); one.Step(); // ne mancano due: si salta al punto
        Assert.Equal(new Vector3(0, 0, 10), one.At);
        one.Step();
        Assert.Equal((4, 15), (one.At.X, one.Facing)); // un sesto di 90 gradi per passo
        one.Step(); one.Step();
        Assert.Equal(Vector3.Zero, one.At);
    }

    [Fact]
    public void IlGiroFinisceSullAngoloEsatto()
    {
        var one = new Passerby(Who(1), new[] { Array.Empty<Vector3>(), new Vector3[] { new(0, 0, 0), new(400, 0, 3) } });
        for (int i = 0; i < 60; i++) one.Step();
        Assert.Equal(MathF.Atan2(400, 3) * Turn.Degrees, one.Facing, 0.1f); // non quello troncato a gradi interi
    }

    [Theory]
    [InlineData(15, 0, 100, true)]
    [InlineData(15, 90, 100, false)] // più in là di 85
    [InlineData(15, 0, 260, false)] // la telecamera è troppo in alto
    [InlineData(5, 0, 170, false)] // le figure 5 e 6 sono basse
    [InlineData(5, 0, 120, true)]
    [InlineData(15, 0, -10, false)]
    public void ChiStaAddossoAllaTelecameraNonSiDisegna(int model, float aside, float above, bool covers)
    {
        var one = new Passerby(Who() with { Model = model }, Array.Empty<Vector3[]>());
        Vector3 eye = new(100 + aside, above, 0);
        Assert.Equal(covers, one.Covers(eye));
    }

    [Fact]
    public void ChiSiVede()
    {
        Passerby At(float x, float z, int model = 1) => new(Who() with { At = new(x, 0, z), Model = model }, Array.Empty<Vector3[]>());
        var all = new[] { At(0, 900), At(900, 900), At(1200, 900), At(0, -900, 16), At(300, 3000) };
        Vector3 eye = new(0, 170, 0), look = new(0, 150, 420);
        Assert.Equal(new[] { all[0], all[1], all[4] }, all.Where(Passerby.Seen(all, null, false, false, default, eye, look).Drawn.Contains)); // entro 50 gradi
        Assert.Equal(new[] { all[0], all[1], all[3] }, all.Where(Passerby.Seen(all, null, false, true, default, eye, look).Drawn.Contains)); // nel mondo i tre più vicini
        Assert.Equal(new[] { all[3] }, all.Where(Passerby.Seen(all, null, true, false, default, eye, look).Drawn.Contains)); // con la telecamera di uno script solo gli arredi
        Assert.Equal(new[] { all[2] }, all.Where(Passerby.Seen(all, all[2], false, false, default, eye, look).Drawn.Contains)); // chi parla
    }

    [Fact]
    public void NonCiSiPassaAttraverso()
    {
        var still = new Passerby(Who(), Array.Empty<Vector3[]>());
        Assert.Equal(new Vector3(30, 5, 0), still.Push(new(60, 5, 0)));
        Assert.Equal(new Vector3(20, 5, 0), still.Push(new(20, 5, 0)));
    }

    [Fact]
    public void SiParlaAChiSiHaDavanti()
    {
        var all = new[] { new Passerby(Who(), Array.Empty<Vector3[]>()) };
        Assert.Same(all[0], Passerby.Heard(all, new(20, 0, 0), 90));
        Assert.Null(Passerby.Heard(all, new(20, 0, 0), 0)); // di fianco
        Assert.Null(Passerby.Heard(all, new(0, 0, 0), 90)); // troppo lontano, ma sulla mappa del mondo basta
        Assert.Same(all[0], Passerby.Heard(all, new(0, 0, 0), 0, world: true));
    }

    [Fact]
    public void LeStradeDiUnaZona()
    {
        int[] rows = { 1, 11, 0, 5, 0, 6, 7, 0, 8, 999998, 0, 0, 2, 7, 0, 1, 1, 1, 999998, 0, 0, 1, 11, 1, 9, 0, 9, 999998, 0, 0, 999999, 0, 0 };
        var table = TbcrFile.Parse(Fake.Tbcr((52, new byte[52]), (12, rows.SelectMany(BitConverter.GetBytes).ToArray())));
        var ways = MapPerson.Routes(table, 1, 11).ToArray();
        Assert.Equal(2, ways.Length);
        Assert.Equal(new Vector3[] { new(5, 0, 6), new(7, 0, 8) }, ways[0]);
        Assert.Equal(new Vector3(9, 0, 9), Assert.Single(ways[1]));
    }
}
