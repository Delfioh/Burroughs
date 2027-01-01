using System;
using Burroughs.Field;
using Xunit;

namespace Burroughs.Tests;

public class TremorTests
{
    private static Tremor New(int seed = 1) { var dice = new Random(seed); return new Tremor(dice.NextSingle); }

    [Fact]
    public void Trema_piu_in_verticale_che_di_lato_e_mai_oltre_la_forza_chiesta()
    {
        var tremor = New();
        tremor.Shake(18000, 50);
        float up = 0, side = 0;
        for (int i = 0; i < 2000; i++) { tremor.Step(); up = MathF.Max(up, MathF.Abs(tremor.Offset.Y)); side = MathF.Max(side, MathF.Abs(tremor.Offset.X)); }
        Assert.InRange(up, 4, 5);
        Assert.InRange(side, 1.5f, 2);
    }

    [Fact]
    public void Finito_il_tempo_si_torna_fermi()
    {
        var tremor = New();
        tremor.Shake(10, 50);
        for (int i = 0; i < 12; i++) tremor.Step();
        Assert.Equal(default, tremor.Offset);
    }

    [Fact]
    public void Uno_di_grado_piu_basso_non_interrompe_e_zero_ferma()
    {
        var tremor = New();
        tremor.Shake(0, 30, 1);
        tremor.Shake(1, 500);
        for (int i = 0; i < 100; i++) { tremor.Step(); Assert.InRange(tremor.Offset.Y, -3, 3); }
        Assert.NotEqual(default, tremor.Offset);
        tremor.Shake(1, 0);
        tremor.Step();
        Assert.Equal(default, tremor.Offset);
    }
}
