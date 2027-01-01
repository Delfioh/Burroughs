using Burroughs.Play;
using Xunit;

namespace Burroughs.Tests;

public class MetamorphosisTests
{
    [Theory] // passo, bordo dell'onda, bianco
    [InlineData(1, -30f, 0f)]
    [InlineData(8, -240f, 0f)]
    [InlineData(12, -240f, 0.5f)]
    [InlineData(16, null, 1f)]
    [InlineData(26, null, 1f)]
    [InlineData(41, null, 0.5f)]
    [InlineData(57, null, 0f)]
    public void LOndaSaleEIlBiancoLaCopre(int step, float? wave, float white)
    {
        Assert.Equal(wave, Metamorphosis.Wave(step));
        Assert.Equal(white, Metamorphosis.White(step), 3);
    }

    /// <summary>Quando il demone cambia non lo deve vedere nessuno.</summary>
    [Fact]
    public void SiCambiaSottoIlBianco() => Assert.Equal(1, Metamorphosis.White(Metamorphosis.Swaps));
}
