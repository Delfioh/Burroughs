using System;
using System.Numerics;
using Burroughs.Field;
using Burroughs.Models;
using SPICA.Formats.CtrH3D;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Shadows: the material says who casts them and who receives them, and the light is where the game puts it.</summary>
public class ShadeLightTests
{
    [Fact]
    public void DaSoloLaLuceStaATrecento()
    {
        Assert.Equal((new Vector3(450, -320, -500), 300f), ShadeLight.Of(new(450, -300, -500), 420, new[] { new Vector3(1360, -300, 2220) }));
        Assert.Equal(200, ShadeLight.Of(new(1360, -300, 2900), 153, new[] { new Vector3(1360, -300, 2220) }).Away);
    }

    [Fact]
    public void ConQualcunoVicinoIlCentroVaInMezzo()
    {
        // Read in the original while running: map 6 area 5 and map 2 area 7.
        var (middle, away) = ShadeLight.Of(new(0, 0, 350), 420, new[] { new Vector3(-698, 0, -100), new Vector3(-698, 0, -30) });
        Assert.Equal(850, away, 1f);
        Assert.InRange(Vector3.Distance(middle, new(-343.8f, -4.9f, 145.6f)), 0, 0.2f);
        Assert.Equal(710.192f, ShadeLight.Of(new(1360, -300, 1700), 420, new[] { new Vector3(1360, -300, 2220) }).Away, 0.01f);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void LOmbraLaRiceveChiLoHaScritto(int? kind, bool takes)
    {
        var m = Fake.Arm().Models[0].Materials[0];
        if (kind is { } k) (m.MaterialParams.MetaData = new H3DMetaData()).Add(new H3DMetaDataValue("shadow", k));
        Assert.Equal(kind, StageShader.Shadowed(m));
        Assert.Equal(takes, StageShader.Write(m, new[] { 1, 0, 0 }).Contains("shaded(place)"));
    }
}
