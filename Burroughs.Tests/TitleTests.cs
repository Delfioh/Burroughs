using System;
using System.Numerics;
using Burroughs.Formats;
using Burroughs.Models;
using SPICA.Formats.CtrH3D;
using SPICA.Formats.CtrH3D.Light;
using SPICA.Math3D;
using Xunit;

namespace Burroughs.Tests;

/// <summary>What is needed to start the game, with made-up data.</summary>
public class TitleTests
{
    private static byte[] FogFile(int kind)
    {
        var file = new byte[0x20 + 0x3A0];
        "CFOG"u8.CopyTo(file.AsSpan(0x20));
        void F(int at, float v) => BitConverter.TryWriteBytes(file.AsSpan(0x20 + at), v);
        F(0xB0, 0.1f); F(0xB4, 0.2f); F(0xB8, 0.3f); F(0x390, 50); F(0x394, 700);
        BitConverter.TryWriteBytes(file.AsSpan(0x20 + 0x38C), kind);
        return file;
    }

    [Fact]
    public void The_fog_of_an_environment_is_read()
    {
        var fog = StageFog.Read(FogFile(1));
        Assert.Equal(new StageFog(new Vector3(0.1f, 0.2f, 0.3f), 50, 700), fog);
    }

    [Fact]
    public void Fog_we_cannot_draw_is_left_out()
    {
        Assert.Null(StageFog.Read(FogFile(2)));
        Assert.Null(StageFog.Read(new byte[64]));
        Assert.Null(StageFog.Read(FogFile(1).AsSpan(0, 0x200)));
    }

    [Fact]
    public void The_menu_is_cut_by_a_length_the_file_does_not_say()
    {
        var rows = new byte[86 * 2];
        "Start"u8.CopyTo(rows); "Begin."u8.CopyTo(rows.AsSpan(22));
        "Stop"u8.CopyTo(rows.AsSpan(86)); "Leave."u8.CopyTo(rows.AsSpan(86 + 22));
        Assert.Equal(new[] { new TitleItem("Start", "Begin."), new TitleItem("Stop", "Leave.") }, TitleItem.ReadAll(TbcrFile.Parse(Fake.Tbcr((0, rows)))));
    }

    private static H3D Lights(bool own)
    {
        var scene = new H3D();
        scene.Lights.Add(new H3DLight { Name = "Light_Bg1", IsEnabled = true, Type = H3DLightType.VertexDir, Content = new H3DVertexLight() });
        for (byte i = 1; i <= 3; i++)
            scene.Lights.Add(new H3DLight
            {
                Name = $"Light_Player{i}", IsEnabled = true, TransformTranslation = new Vector3(i, 0, 0),
                Content = new H3DFragmentLight { AmbientColor = new RGBA(51, 0, 102, 255), DiffuseColor = new RGBA(255, 0, 0, 255), Direction = new Vector3(0, 1, 0) },
            });
        if (own) scene.Lights.Add(new H3DLight { Name = "Light_EFT", IsEnabled = true, Content = new H3DAmbientLight { Color = new RGBA(255, 255, 0, 255) } });
        return scene;
    }

    [Fact]
    public void Without_its_own_ambient_a_place_adds_up_the_three_figure_lights()
    {
        var sum = StageLight.Read(Lights(false))!.Ambient;
        Assert.Equal(0.6f, sum.X, 4); Assert.Equal(0, sum.Y, 4); Assert.Equal(1.2f, sum.Z, 4);
        Assert.Equal(new Vector3(1, 1, 0), StageLight.Read(Lights(true))!.Ambient);
    }

    [Fact]
    public void The_backdrop_ambient_is_added_or_kept_apart_when_the_scene_mixes_the_two_light_sets()
    {
        var scene = Lights(false);
        scene.Lights.Add(new H3DLight { Name = "Light_Bg3", IsEnabled = true, Content = new H3DAmbientLight { Color = new RGBA(51, 51, 51, 255) } });
        scene.Lights["Light_Player1"].IsEnabled = false;
        var together = StageLight.Read(scene, figures: true)!;
        Assert.Equal(0.6f, together.Ambient.X, 4); // two lights on, plus its own
        Assert.Null(together.Around);
        Assert.Equal(Vector3.Zero, together.Lamps![0].Diffuse); // the one that is off stays black in its place
        Assert.Equal(new Vector4(2, 0, 0, 1), together.Lamps[1].At);
        var apart = StageLight.Read(scene, figures: true, split: true)!;
        Assert.Equal(0.6f, apart.Ambient.X, 4);
        Assert.Equal(Vector3.Zero, apart.Around); // measured in the fusion ritual
    }

    [Fact]
    public void With_only_two_figure_lights_the_floor_takes_the_third()
    {
        var scene = Lights(false);
        Assert.False(StageLight.Read(scene)!.Lent);
        scene.Lights.Remove(scene.Lights["Light_Player3"]);
        Assert.False(StageLight.Read(scene)!.Lent); // the light to be replaced is missing too
        scene.Lights.Add(new H3DLight { Name = "Light_Bg2", IsEnabled = true, Content = new H3DFragmentLight { AmbientColor = new RGBA(0, 51, 0, 255), Direction = new Vector3(0, 1, 0) } });
        var light = StageLight.Read(scene)!;
        Assert.True(light.Lent);
        Assert.Equal(0.2f, light.FillAmbient.Y, 4);
    }

    [Fact]
    public void Figure_lights_are_kept_only_when_asked()
    {
        Assert.Null(StageLight.Read(Lights(false))!.Lamps);
        var lamps = StageLight.Read(Lights(false), figures: true)!.Lamps!;
        Assert.Equal(3, lamps.Length);
        Assert.Equal(new Vector4(0, -1, 0, 0), lamps[0].At);
        Assert.Equal(new Vector4(2, 0, 0, 1), lamps[1].At);
    }
}
