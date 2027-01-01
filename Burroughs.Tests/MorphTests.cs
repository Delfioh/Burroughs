using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class MorphTests
{
    private const int Side = 128;

    /// <summary>Una sbarra di 40 per 8, mezza rossa e mezza blu, girata di tanto attorno al centro di un ritaglio di 48.</summary>
    private static void Bar(byte[] to, int left, double turn)
    {
        for (int y = 0; y < 48; y++)
            for (int x = 0; x < 48; x++)
            {
                double u = x - 23.5, v = y - 23.5, along = u * Math.Cos(turn) + v * Math.Sin(turn), across = v * Math.Cos(turn) - u * Math.Sin(turn);
                if (Math.Abs(along) > 20 || Math.Abs(across) > 4) continue;
                int at = (y * Side + left + x) * 4;
                (to[at + (along < 0 ? 0 : 2)], to[at + 3]) = (255, 255);
            }
    }

    private static NkdwPart Part(int u, int layer = 0) => new(100, 50, 48, 48, u, 0, 48, 48, 0, 100, layer, false);

    [Fact]
    public void Un_braccio_girato_si_piega_fin_dove_e_arrivato()
    {
        var dots = new byte[Side * Side * 4];
        Bar(dots, 0, 0); Bar(dots, 64, 0.5);
        var step = NkdwFile.Pair(new[] { Part(0) }, new[] { Part(64) }, dots, Side, Side);
        Assert.Equal(0, step.To[0]);
        var (there, _) = Assert.NotNull(step.Ways[0]);
        // a metà del pezzo destro: verso la punta i colori sono tutti uguali e il posto esatto non si può sapere
        int i = (int)Math.Round(35.5 / 48 * (there.Across - 1)), j = (there.Down - 1) / 2, n = j * there.Across + i;
        double x = i * 48.0 / (there.Across - 1) - 23.5, y = j * 48.0 / (there.Down - 1) - 23.5;
        Assert.InRange(there.X[n] - (x * Math.Cos(0.5) - y * Math.Sin(0.5) - x), -2, 2);
        Assert.InRange(there.Y[n] - (x * Math.Sin(0.5) + y * Math.Cos(0.5) - y), -2, 2);
    }

    [Fact]
    public void Lo_strato_non_basta_a_dire_chi_e_chi()
    {
        var dots = new byte[Side * Side * 4];
        Bar(dots, 0, 0); Bar(dots, 64, 0.3);
        // nella seconda posa gli strati sono scambiati, ma uno tiene il suo disegno
        var (still, moved) = (Part(0) with { X = 300 }, Part(0));
        var step = NkdwFile.Pair(new[] { still with { Layer = 1 }, moved with { Layer = 2 } }, new[] { Part(64, 1), still with { Layer = 2 } }, dots, Side, Side);
        Assert.Equal(new[] { 1, 0 }, step.To);
        Assert.Null(step.Ways[0]);
        Assert.NotNull(step.Ways[1]);
    }

    [Fact]
    public void In_mezzo_i_due_disegni_sono_piegati_e_ai_capi_no()
    {
        var dots = new byte[Side * Side * 4];
        Bar(dots, 0, 0); Bar(dots, 64, 0.5);
        NkdwPart[] old = { Part(0) }, next = { Part(64) };
        var step = NkdwFile.Pair(old, next, dots, Side, Side);
        var parts = new List<NkdwPart>();
        NkdwFile.Tween(default, default, old, next, 0, parts, step);
        Assert.Equal(old, parts);
        parts.Clear();
        NkdwFile.Tween(default, default, old, next, 0.5f, parts, step);
        Assert.Equal(new[] { 0.5f, 0.5f }, parts.Select(p => p.Bent));
        Assert.All(parts, p => Assert.NotNull(p.Bend));
        Assert.Equal(100, parts[0].Alpha); // finché il nuovo non copre, il vecchio si vede tutto
    }

    [Fact]
    public void La_fascia_del_turno_sui_passi_interi_e_quella_del_gioco()
    {
        for (int step = -1; step < 60; step++) Assert.Equal(Banners.BandAt(step), Banners.BandBetween(step, 0));
        Assert.Equal(200, Banners.BandBetween(10, 0.5f).Value.Words.Shift); // la scritta arriva di colpo
        Assert.InRange(Banners.BandBetween(3, 0.5f).Value.Height, Banners.BandAt(3).Value.Height + 0.01f, Banners.BandAt(4).Value.Height - 0.01f);
    }
}
