using System;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class GapTests
{
    /// <summary>Dove si mette un rinforzo (0x0033AA2C). Figure larghe 100 col punto a metà, un pixel vale 0,1: ne servono 10,25.</summary>
    [Theory]
    [InlineData(new float[] { 0 }, -10.25f)]              // a sinistra di tutti
    [InlineData(new float[] { -6, 6 }, -16.25f)]
    [InlineData(new float[] { -13, -2, 13 }, -12.25f)]    // a sinistra non ci sta: nel vuoto prima del secondo
    [InlineData(new float[] { -13, 0, 13 }, -10.25f)]
    [InlineData(new float[] { -13, 13 }, 0f)]             // il vuoto c'è, ma i valori assoluti sono uguali: in mezzo lo stesso
    [InlineData(new float[] { -12, -5, 5 }, 0f)]          // non c'è posto: sopra gli altri
    public void Finds_the_gap(float[] standing, float then) =>
        Assert.Equal(then, Arrangement.Gap(Array.ConvertAll(standing, x => (x, 50, 0.1f)), 50, 100, 0.1f), 3);

    /// <summary>I posti d'ufficio (0x0023F8F8). I due Preta (36 pixel) sono misurati in Pocky: -2,251 e 2,251 con un pixel da 0,1169.</summary>
    [Theory]
    [InlineData(new[] { 36, 36 }, 0.1169f, 0, new[] { -2.25f, 2.25f }, 0)]
    [InlineData(new[] { 120 }, 0.1f, 0, new[] { 0f }, 0)]
    [InlineData(new[] { 100, 40, 60 }, 0.1f, 0, new[] { -5.25f, 2f, 7.25f }, 0)]    // 20,5 in tutto
    [InlineData(new[] { 200, 200 }, 0.1f, 0, new[] { -7.5f, 12.75f }, 0)]             // non ci stanno in 35: si parte da -17,5
    [InlineData(new[] { 200, 200 }, 0.1f, 1, new[] { 0f, 20.25f }, 15)]
    [InlineData(new[] { 200, 200 }, 0.1f, 2, new[] { -10.125f, 10.125f }, -20)]
    public void Stands_them_abreast(int[] widths, float unit, int row, float[] then, float depth)
    {
        var places = Arrangement.Abreast(Array.ConvertAll(widths, w => (w, unit)), row);
        for (int i = 0; i < then.Length; i++) Assert.Equal(then[i], places[i].X, 2);
        Assert.All(places, p => Assert.Equal((0, depth), (p.Y, p.Z)));
    }
}
