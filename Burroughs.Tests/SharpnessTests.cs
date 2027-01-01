using System.Collections.Generic;
using Burroughs.Field;
using Xunit;

namespace Burroughs.Tests;

public class SharpnessTests
{
    private const double Aim = 1 / 60.0;

    /// <summary>Un telefono che spende tanto per il processore e tanto per i punti.</summary>
    private static List<float> Play(double processor, double picture, int groups)
    {
        var (one, seen) = (new Sharpness(), new List<float>());
        for (int i = 0; i < groups; i++)
        {
            double took = processor + picture * one.Size * one.Size;
            seen.Add(one.Next(took < Aim ? Aim : took, Aim)); // lo schermo non va più svelto di così
        }
        return seen;
    }

    [Fact]
    public void Se_basta_scendere_si_scende_quanto_basta()
    {
        var seen = Play(0.008, 0.016, 60);
        Assert.Equal(0.7f, seen[^1]); // 8 + 7,8 ms; a 0,85 sarebbero 19,6
        Assert.DoesNotContain(0.5f, seen);
    }

    [Fact]
    public void Se_i_punti_non_c_entrano_restano_tutti()
    {
        var seen = Play(0.030, 0.0002, 60);
        Assert.Equal(1, seen[^1]);
        Assert.True(seen.FindAll(s => s < 1).Count <= 5); // ogni tanto si riprova
    }

    [Fact]
    public void Quando_la_scena_si_alleggerisce_si_risale()
    {
        var one = new Sharpness();
        for (int i = 0; i < 6; i++) one.Next(0.008 + 0.030 * one.Size * one.Size, Aim);
        Assert.True(one.Size < 0.7f);
        for (int i = 0; i < 120; i++) one.Next(Aim, Aim);
        Assert.Equal(1, one.Size);
    }

    [Fact]
    public void Chi_sta_comodo_non_tocca_niente() => Assert.All(Play(0.004, 0.006, 40), s => Assert.Equal(1, s));

    [Fact]
    public void Si_comincia_da_quanto_reggeva_l_ultima_volta()
    {
        Assert.Equal(0.6f, new Sharpness(0.6f).Size);
        Assert.Equal(1, new Sharpness().Size);
        Assert.Equal(1, new Sharpness(3).Size);
    }

    [Fact]
    public void Se_lo_schermo_dice_che_non_avanza_niente_non_si_prova_a_salire()
    {
        var one = new Sharpness(0.6f);
        for (int i = 0; i < 100; i++) one.Next(Aim * 0.98, Aim, plain: true);
        Assert.Equal(0.6f, one.Size);
        for (int i = 0; i < 12; i++) one.Next(Aim * 0.7, Aim, plain: true);
        Assert.Equal(0.7f, one.Size);
    }

    /// <summary>Come entrando in battaglia: si scende, e intanto si apre il menu e tutto costa di più.</summary>
    [Fact]
    public void Una_scena_che_si_appesantisce_non_fa_credere_che_scendere_non_serva()
    {
        var one = new Sharpness();
        for (int i = 0; i < 40; i++) one.Next((i < 1 ? 0.006 : 0.012) + 0.012 * one.Size * one.Size, Aim);
        Assert.Equal(0.6f, one.Size);
    }

    [Fact]
    public void In_fondo_si_prova_il_pieno_una_volta_sola()
    {
        var seen = Play(0.016, 0.010, 100);
        Assert.Equal(0.5f, seen[^1]);
        Assert.Single(seen.FindAll(s => s == 1));
    }
}
