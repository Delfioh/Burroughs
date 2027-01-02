using System;
using System.Buffers.Binary;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using Burroughs.Formats;
using Burroughs.Models;
using SPICA.Formats.CtrH3D.Model.Material;
using SPICA.Formats.CtrH3D.Texture;
using SPICA.PICA.Commands;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Battle backdrops: fog, glow, skies and the material shader. All the numbers here are made up.</summary>
public class StageTests
{
    private static byte[] Look(short map, short part, short start, short length, byte figures = 100)
    {
        var r = new byte[24];
        BinaryPrimitives.WriteInt16LittleEndian(r, map);
        BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(2), part);
        (r[5], r[6], r[7]) = (51, 102, 204);
        BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(8), start);
        BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(10), length);
        BinaryPrimitives.WriteSingleLittleEndian(r.AsSpan(12), 1);
        (r[16], r[17], r[18], r[19], r[20], r[21], r[22]) = (255, 0, 51, 102, 51, 102, figures);
        return r;
    }

    [Fact]
    public void LaTabellaDellAriaSiFermaAMenoUno()
    {
        var all = StageLook.ReadAll(Look(3, 1, 4900, 500).Concat(Look(0, 0, 0, 0)).Concat(Look(3, 1, 0, 100))
            .Concat(Look(7, 12, 4900, 500, 255)).Concat(Look(-1, 0, 0, 0)).Concat(Look(9, 9, 0, 1)).ToArray());
        Assert.Equal(new[] { "b003_01", "b007_12" }, all.Select(l => l.Backdrop)); // the first right row counts, and zeros are skipped
        Assert.Equal(new Vector3(0.2f, 0.4f, 0.8f), all[0].FogColor);
        Assert.Equal(new Vector4(1, 0, 0.2f, 0.4f), all[0].Glow);
        Assert.Equal((0.2f, 0.4f, 1f), (all[1].Sharp, all[1].Halo, all[1].Figures));
    }

    [Theory]
    [InlineData(4900, 500, 0.247f)]  // (25575.0234 - 25574.9004) / 0.5: floats of this size step by two thousandths
    [InlineData(6000, 500, 0f)]      // it starts beyond the far end: no fog
    [InlineData(0, 500, 1f)]
    [InlineData(4900, 0, 0f)]
    public void QuantaNebbiaInFondo(short start, short length, float expected) =>
        Assert.Equal(expected, StageLook.Read(Look(1, 1, start, length)).FogStrength, 0.005f);

    [Fact]
    public void ICieliDiUnFondale()
    {
        var row = new byte[76];
        (row[0], row[2]) = (4, 5);
        row[4] = (byte)'0'; // "0" means none
        Encoding.ASCII.GetBytes("cielo").CopyTo(row, 40);
        (row[0x22 + 36], row[0x26 + 36]) = (7, 9);
        var sky = Assert.Single(StageSky.ReadAll(TbcrFile.Parse(Fake.Tbcr((76, row)))));
        Assert.Equal("b004_05", sky.Backdrop);
        Assert.Equal(("cielo", new Vector3(7, 0, 9)), Assert.Single(sky.Models));
    }

    private static H3DMaterial Material(bool blend, PICABlendFunc onto = PICABlendFunc.One)
    {
        var m = Fake.Arm().Models[0].Materials[0];
        var p = m.MaterialParams;
        p.ColorOperation.BlendMode = PICABlendMode.Blend;
        p.BlendFunction.ColorSrcFunc = p.BlendFunction.AlphaSrcFunc = blend ? PICABlendFunc.SourceAlpha : PICABlendFunc.One;
        p.BlendFunction.ColorDstFunc = p.BlendFunction.AlphaDstFunc = blend ? onto : PICABlendFunc.Zero;
        p.DepthColorMask.DepthWrite = true; // SPICA always sets yes
        return m;
    }

    [Fact]
    public void ChiSiMescolaNonScriveLaProfondita()
    {
        int[] slots = { 1, 0, 0 };
        string solid = StageShader.Write(Material(false), slots), added = StageShader.Write(Material(true), slots),
            veil = StageShader.Write(Material(true, PICABlendFunc.OneMinusSourceAlpha), slots);
        Assert.Contains("depth_draw_always", solid);
        Assert.DoesNotContain("ALPHA =", solid);
        Assert.Contains("blend_add, depth_draw_never", added);
        Assert.Contains("blend_mix, depth_draw_never", veil);
        Assert.Contains("ALPHA =", veil);
    }

    [Fact]
    public void ChiToglieEChiMoltiplicaNonSiSommano()
    {
        int[] slots = { 1, 0, 0 };
        var red = Material(true);
        red.MaterialParams.BlendFunction.ColorEquation = PICABlendEquation.FuncReverseSubtract;
        Assert.Contains("blend_sub, depth_draw_never", StageShader.Write(red, slots));
        Assert.Contains("now.rgb * now.a", StageShader.Write(red, slots));
        var stain = Material(false);
        stain.MaterialParams.BlendFunction.ColorSrcFunc = PICABlendFunc.DestinationColor;
        Assert.Contains("blend_mul, depth_draw_never", StageShader.Write(stain, slots));
        Assert.Contains("ALPHA =", StageShader.Write(stain, slots));
    }

    [Fact]
    public void LaNebbiaValeSoloPerChiChiedeQuellaCheCe()
    {
        var m = Material(false);
        m.MaterialParams.Flags |= H3DMaterialFlags.IsFogEnabled;
        Assert.Contains("mix(now.rgb, fog_color", StageShader.Write(m, new[] { 1, 0, 0 }));
        m.MaterialParams.FogIndex = 1;
        Assert.DoesNotContain("mix(now.rgb, fog_color", StageShader.Write(m, new[] { 1, 0, 0 }));
    }

    [Fact]
    public void A_shader_with_fog_gets_every_curve_when_it_is_loaded()
    {
        var m = Material(false);
        m.MaterialParams.Flags |= H3DMaterialFlags.IsFogEnabled;
        string written = StageShader.Write(m, new[] { 1, 0, 0 }), loaded = FogCurve.Into(written);
        Assert.DoesNotContain("fog_curve", written);
        Assert.Contains("uniform vec2 fog_curve;", loaded);
        Assert.Contains("1.0 - exp(", loaded);
        Assert.DoesNotContain("return clamp((away", loaded);
        Assert.Equal(loaded, FogCurve.Into(loaded));
    }

    [Fact]
    public void IlColoreDeiVerticiSiTagliaDopoAverloSteso()
    {
        string[] parts = StageShader.Write(Material(false), new[] { 1, 0, 0 }).Split("void fragment");
        Assert.DoesNotContain("primary = clamp", parts[0]);
        Assert.Contains("primary_color = clamp(primary", parts[1]);
    }

    [Fact]
    public void LoSchermoPerdeQualcosaUnaVoltaPerPixel()
    {
        Assert.Contains("- lost", StageShader.Write(Material(false), new[] { 1, 0, 0 }));
        // Whatever is additive finds a background that has already lost its share.
        Assert.DoesNotContain("- lost", StageShader.Write(Material(true), new[] { 1, 0, 0 }));
    }

    [Fact]
    public void DopoIMostriQualcunoRestaSenzaNebbia()
    {
        Assert.Contains("tex02", AfterTheFoes.Clear("b002_10"));
        Assert.DoesNotContain("tex02", AfterTheFoes.Clear("b002_08"));
        Assert.Empty(AfterTheFoes.Clear("b002_02"));
        Assert.Equal(new[] { "eff02" }, AfterTheFoes.OneSided("b005_04"));
        Assert.Empty(AfterTheFoes.OneSided("b002_10"));
        Assert.Contains("sky03", AfterTheFoes.Lit("b005_37"));
        Assert.Contains("sky03", AfterTheFoes.Clear("b005_37"));
        Assert.Empty(AfterTheFoes.Lit("b002_02"));
    }

    [Theory]
    [InlineData(128, 4, 3)] // 128, 64, 32 and 16: the ones the file says
    [InlineData(128, 1, 0)]
    [InlineData(16, 4, 1)] // it does not go below 8 pixels
    public void LeVersioniRidotteSonoQuelleDelFile(int side, int levels, int smaller)
    {
        var full = new H3DTexture { Name = "x", Width = side, Height = side, Format = PICATextureFormat.RGB565, MipmapSize = (byte)levels, RawBuffer = new byte[side * side * 4] };
        full.RawBuffer[side * side * 2] = 7; // the first byte of the second one
        var found = GlbWriter.Smaller(full).ToArray();
        Assert.Equal(smaller, found.Length);
        if (smaller == 0) return;
        Assert.Equal((side / 2, side * side / 2, 7), (found[0].Width, found[0].RawBuffer.Length, found[0].RawBuffer[0]));
    }

    [Fact]
    public void LoShaderSiFermaAllUltimaVersione()
    {
        var m = Material(false);
        Assert.Contains("0.0, 3.0)", StageShader.Write(m, new[] { 4, 0, 0 }).Replace("vec2(textureSize(tex0, 0)), ", ""));
        Assert.DoesNotContain("level(", StageShader.Write(m, new[] { 1, 0, 0 }));
    }

    [Fact]
    public void UnaTextureSenzaVersioniRidotteNonSiSfuma()
    {
        var m = Material(false);
        m.TextureMappers[0].MagFilter = H3DTextureMagFilter.Linear;
        m.TextureMappers[0].LODBias = -2;
        string one = StageShader.Write(m, new[] { 1, 0, 0 }), many = StageShader.Write(m, new[] { 3, 0, 0 });
        Assert.Contains("filter_linear,", one);
        Assert.Contains("filter_linear_mipmap,", many);
        Assert.DoesNotContain("anisotropic", one + many);
        Assert.NotEqual(one.Split("void fragment")[1], many.Split("void fragment")[1]); // the offset counts only if the levels are there
    }

    [Fact]
    public void LeFigureHannoTreLuciEUnRiflesso()
    {
        var m = Material(false);
        var p = m.MaterialParams;
        p.Flags |= H3DMaterialFlags.IsFragmentLightingEnabled;
        var curve = Enumerable.Range(0, 256).Select(i => i / 255f).ToArray();
        string place = StageShader.Write(m, new[] { 1, 0, 0 }), figure = StageShader.Write(m, new[] { 1, 0, 0 }, true, curve), flat = StageShader.Write(m, new[] { 1, 0, 0 }, true);
        Assert.DoesNotContain("lamp_at", place);
        Assert.Contains("gloss_at(half_way)", figure);
        Assert.Contains("spot_at(half_way)", figure);
        Assert.DoesNotContain("gloss_at", flat);
        p.Flags &= ~H3DMaterialFlags.IsFragmentLightingEnabled;
        Assert.DoesNotContain("lamp_at", StageShader.Write(m, new[] { 1, 0, 0 }, true));
    }

    [Fact]
    public void LOmbraVaAncheSuiTrasparenti()
    {
        // It used to be guessed from the fake texture, and only for the solid ones: the game reads a number next to the material, and 473 transparent ones on the maps have it.
        var veil = Material(true, PICABlendFunc.OneMinusSourceAlpha);
        veil.Texture0Name = "dummy";
        Assert.DoesNotContain("shaded(", StageShader.Write(veil, new[] { 1, 1, 0 }));
        (veil.MaterialParams.MetaData = new SPICA.Formats.CtrH3D.H3DMetaData()).Add(new SPICA.Formats.CtrH3D.H3DMetaDataValue("shadow", 0));
        Assert.Contains("shade * shaded(place)", StageShader.Write(veil, new[] { 1, 1, 0 }));
    }

    [Fact]
    public void IlFondaleSiPortaDietroShaderELuci()
    {
        var light = new StageLight(new Vector4(1, 2, 3, 1), new Vector3(0.1f), new Vector3(-0.2f), Vector3.UnitY, default, new Vector3(0.5f));
        JsonNode Json(byte[] glb) => JsonNode.Parse(glb.AsSpan(20, BinaryPrimitives.ReadInt32LittleEndian(glb.AsSpan(12))))!;
        var stage = Json(GlbWriter.Write(Fake.Arm(), stages: true, light: light).Data);
        var extras = stage["materials"]![0]!["extras"]!;
        Assert.StartsWith("shader_type spatial;", (string)extras["shader"]!);
        Assert.Equal(3, extras["images"]!.AsArray().Count);
        var lit = stage["nodes"]!.AsArray().Select(n => n!["extras"]?["light"]).Single(l => l != null)!;
        Assert.Equal(new[] { 1f, 2f, 3f, 1f }, lit["sun"]!.AsArray().Select(x => (float)x!));
        Assert.Equal(-0.2f, (float)lit["sun_diffuse"]![0]!);
        // Demons and objects stay as before.
        Assert.DoesNotContain("shader_type", Json(GlbWriter.Write(Fake.Arm()).Data).ToJsonString());
    }
}
