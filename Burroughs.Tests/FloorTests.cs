using System;
using System.Linq;
using System.Numerics;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class FloorTests
{
    private static byte[] Patch(int map, int part, int kind, int material, params short[] rest)
    {
        var row = new byte[20];
        (row[0], row[1], row[2], row[3]) = ((byte)map, (byte)part, (byte)kind, (byte)material);
        for (int i = 0; i < rest.Length; i++) BitConverter.TryWriteBytes(row.AsSpan(4 + 2 * i), rest[i]);
        return row;
    }

    [Fact]
    public void The_floor_is_the_zones_unless_a_patch_says_otherwise()
    {
        var zone = new byte[20];
        (zone[0], zone[1], zone[2]) = (3, 1, 1);
        byte[] none = new byte[4];
        var system = TbcrFile.Parse(Fake.Tbcr((4, none), (4, none), (4, none), (20, zone)));
        var floors = TbcrFile.Parse(Fake.Tbcr((4, none), (4, none), (4, none), (20, new[]
        {
            Patch(3, 1, 0, 2, 100, 0, 100, 200, 50),      // from 100 to 300 in X, from 50 to 100 in Z
            Patch(3, 1, 0, 3, 250, 0, 100, 200, 50),      // it overlaps: the last one counts
            Patch(3, 1, 1, 4, 100, 300, 100, 200, 50),    // a walkway above the first
            Patch(3, 1, 0, 0, -500, 0, 0, 100, 10, 90),   // rotated: the width goes toward the back
            Patch(3, 2, 0, 4, -9000, 0, 9000, 18000, 18000),
            Patch(0xFF, 0, 0, 0),
        }.SelectMany(r => r).ToArray())));
        var here = FloorTable.Of(system, floors, 3, 1);
        int[] seen = new[] { new Vector3(0, 0, 0), new(150, 900, 80), new(260, 0, 80), new(350, 0, 80), new(150, 320, 80), new(150, 0, 120), new(-505, 0, -50), new(-450, 0, -5) }.Select(here.At).ToArray();
        Assert.Equal(new[] { 1, 2, 3, 3, 4, 1, 0, 1 }, seen);
        Assert.Equal(0x208, here.StepAt(default));
        Assert.Equal(0x203, FloorTable.Of(system, floors, 7, 7).StepAt(default));
        Assert.Equal((0x20C, 0x207), (here.LeaveAt(default), FloorTable.Of(system, floors, 7, 7).LeaveAt(default)));
        here.Burns = true;
        Assert.Equal(0x225, here.LeaveAt(default));
        here.Burns = false;
    }

    private static TbcrFile Zones(params byte[][] rows) => TbcrFile.Parse(Fake.Tbcr((20, rows.SelectMany(r => r).ToArray())));

    [Fact]
    public void The_floor_says_where_it_is_dark_and_the_first_patch_wins()
    {
        var zones = FloorZones.Of(Zones(
            Patch(3, 1, 8, 0, 100, 0, 100, 200, 50, 0, 0, -2),
            Patch(3, 1, 8, 0, 100, 0, 100, 400, 50, 0, 0, 1),
            Patch(3, 2, 8, 0, -9000, 0, 9000, 18000, 18000, 0, 0, -1),
            Patch(0xFF, 0, 0, 0)), 3, 1);
        int[] seen = new[] { new Vector3(200, 0, 80), new(200, 60, 80), new(400, 0, 80), new(200, 0, 124), new(200, 0, 126), new(-500, 0, 0) }.Select(zones.Shade).ToArray();
        Assert.Equal(new[] { -2, 0, 1, -2, 0, 0 }, seen); // beyond the edge it reaches 25, upward 45 minus the five it is raised by
        Assert.Empty(zones.Slants);
    }

    [Fact]
    public void A_slanted_patch_rises_towards_the_back_and_stops_the_eye()
    {
        var slant = Assert.Single(FloorZones.Of(Zones(Patch(3, 1, 3, 0, 0, 0, 0, 200, 100, 0, 30)), 3, 1).Slants);
        Assert.Empty(FloorZones.Of(Zones(Patch(3, 1, 3, 0, 0, 0, 0, 0, 0, 0, 0)), 3, 1).Slants); // an empty row is not a plane
        Assert.Equal(50 + 5 * MathF.Cos(MathF.PI / 6), slant.Corners[2].Y, 3);
        Assert.True(slant.Normal.Y > 0.86f);
        var ground = FieldTests.Room();
        Vector3 eye = new(100, -100, -50), look = new(100, 100, -50);
        Assert.Equal(eye, ground.Shorten(eye, look));
        ground.Slant(new[] { slant });
        var seen = ground.Shorten(eye, look);
        Assert.InRange(slant.Height(seen), 20, 28.01f);
    }

    [Fact]
    public void The_figures_lights_follow_the_shade_a_fifth_at_a_time()
    {
        var full = new FigureLights(new(new(0.5f), new(0.5f), 1), new(new(0.5f), new(0.5f), 0.8f), FieldLook.Fill);
        var dark = full.Under(-2);
        Assert.Equal((0.1f, 0.2f, 0.8f, 0.32f), (dark.Key.Diffuse.X, dark.Key.Sheen, dark.Rim.Sheen, MathF.Round(dark.Fill.Diffuse.X, 4)));
        Assert.Equal(0.42f, full.Toward(dark).Key.Diffuse.X, 5);
        var bright = full.Under(2);
        Assert.Equal((1f, 1f, 1f, 0.8f), (bright.Key.Diffuse.X, bright.Rim.Sheen, bright.Fill.Diffuse.X, MathF.Round(bright.Fill.Sheen, 4)));
        Assert.Same(full, full.Under(0));
    }

    [Fact]
    public void On_the_stairs_the_eye_climbs_with_the_slope_and_stays_as_far()
    {
        var ground = FieldTests.Room();
        var walker = new Walker(new Vector3(0, 0, 0), 0);
        var level = new FieldCamera(ground, walker, 0);
        // A plane that crosses Flynn and rises toward where the camera is.
        ground.Slant(FloorZones.Of(Zones(Patch(3, 1, 3, 0, -200, 0, 100, 400, 200, 0, 20)), 3, 1).Slants);
        float rise = ground.Rise(walker.Shown, new Vector3(0, 0, -420), walker.Body);
        Assert.InRange(rise, 180, 200);
        var up = new FieldCamera(ground, walker, 0);
        Assert.True(up.Eye.Y > level.Eye.Y + 100);
        Assert.Equal((level.Eye - level.Look).Length(), (up.Eye - up.Look).Length(), 1);
        // The body is what stands on the plane, not the figure that follows it (0x0028075C).
        Assert.Equal(0, ground.Rise(walker.Shown, new Vector3(0, 0, -420), new Vector3(5000, 0, 0)));
        ground.Slant(Array.Empty<GroundFace>(), false);
        Assert.Equal(0, ground.Rise(walker.Shown, new Vector3(0, 0, -420), walker.Body));
    }

    // In the original, map 4 area 2: whoever gets burned with the body one step ahead goes back to where the figure is, and stays there.
    [Fact]
    public void Who_gets_burnt_stays_where_he_is_seen()
    {
        var walker = new Walker(new Vector3(0, 0, 0), 180);
        var ground = FieldTests.Room();
        for (int i = 0; i < 3; i++) walker.Step(ground, new Vector2(0, 1), 180);
        Assert.NotEqual(walker.Body, walker.Shown);
        var seen = walker.Shown;
        walker.Halt();
        for (int i = 0; i < 5; i++) walker.Step(ground, Vector2.Zero, 180);
        Assert.Equal(seen.X, walker.Shown.X, 3);
        Assert.Equal(seen.Z, walker.Shown.Z, 3);
        Assert.False(walker.Moving);
    }

    [Fact]
    public void The_slope_is_taken_before_the_step()
    {
        var ground = FieldTests.Room();
        ground.Slant(FloorZones.Of(Zones(Patch(3, 1, 3, 0, -200, 0, 100, 400, 200, 0, 20)), 3, 1).Slants);
        var walker = new Walker(new Vector3(0, 0, 800), 0);
        var camera = new FieldCamera(ground, walker, 0);
        float still = camera.Eye.Y;
        camera.Rotate(ground, walker, 0);
        walker.Carry(new Vector3(0, 0, 0), 0); // the step takes it onto the plane
        camera.Place(ground, walker);
        Assert.Equal(still, camera.Eye.Y, 3);
        camera.Rotate(ground, walker, 0);
        camera.Place(ground, walker);
        Assert.True(camera.Eye.Y > still + 3);
    }

    // The heights measured in the original right after entering the arenas.
    [Theory]
    [InlineData(26, 1, -442, -1306, 296, 296, 187.2f, -370.7f, -10.9f)]
    [InlineData(27, 1, 834, -1336, -425, 90, 134, -390.7f, -425)]
    [InlineData(28, 1, 3738, -685, -62, 358, 3757.2f, 102, -611.7f)]
    public void In_an_arena_the_place_says_how_high_the_eye_is(int map, int part, float x, float y, float z, float angle, float ex, float ey, float ez)
    {
        var ground = FieldTests.Room();
        ground.Frame = PlaceView.Of(map, part);
        var camera = new FieldCamera(ground, new Walker(new Vector3(x, y, z), angle), angle, 2);
        Assert.True((camera.Eye - new Vector3(ex, ey, ez)).Length() < 0.2f, camera.Eye.ToString());
        Assert.Equal(map == 28 ? 55 : 50, camera.Opening);
        var view = camera.View;
        camera.Closer(1);
        Assert.Equal(view, camera.View); // there the d-pad changes nothing
    }

    [Fact]
    public void Elsewhere_the_pad_has_three_distances()
    {
        Assert.Same(PlaceView.Common, PlaceView.Of(10, 2));
        Assert.Equal(200, PlaceView.Of(10, 8).Views[1].Eye);
        Assert.False(PlaceView.Of(25, 2).Arena);
    }

    [Fact]
    public void A_box_starts_from_its_front()
    {
        // 010_08 in the original: the first side in memory goes from (1350, 2872.5) to (1150, 2872.5), whoever looks at 180.
        var foot = Burroughs.Formats.Fixture.Box(new Vector3(1250, 0, 2897.5f), 180, 200, 300, 50).Foot;
        Assert.True((foot[0] - new Vector3(1350, 0, 2872.5f)).Length() < 0.01f && (foot[1] - new Vector3(1150, 0, 2872.5f)).Length() < 0.01f);
    }

    [Fact]
    public void B_puts_the_camera_back_behind_and_the_pad_changes_how_far_it_is()
    {
        var ground = FieldTests.Room();
        var walker = new Walker(new Vector3(0, 0, 0), 90);
        var camera = new FieldCamera(ground, walker, 40);
        void Go(bool grip = false, bool back = false) { camera.Rotate(ground, walker, 0, grip, back); camera.Place(ground, walker); }
        Go(back: true);
        Assert.Equal(40, camera.Angle); // just arrived, it does not listen
        for (int i = 0; i < 9; i++) Go();
        Go(back: true);
        Assert.Equal(52, camera.Angle);
        for (int i = 0; i < 4; i++) Go();
        Assert.Equal(90, camera.Angle);

        var far = new FieldCamera(ground, walker, 270);
        for (int i = 0; i < 10; i++) { far.Rotate(ground, walker, 0); far.Place(ground, walker); }
        far.Rotate(ground, walker, 0, true);
        far.Rotate(ground, walker, 0, true);
        far.Place(ground, walker);
        Assert.True(far.Jumped);
        Assert.InRange(MathF.Abs(Turn.Between(far.Angle, 90)), 32, 34);

        camera.Closer(-1);
        Assert.Equal((2, FieldView.Dungeons[2]), (camera.Zoom, camera.View));
        camera.Closer(1);
        Assert.Equal(0, camera.Zoom);
    }
}
