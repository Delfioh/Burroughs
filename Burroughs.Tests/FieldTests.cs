using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>On foot: floors, walls, footstep, camera, air of the area. The room and the numbers of the table are made up.</summary>
public class FieldTests
{
    /// <summary>0x0020DC34, and the timings read in the memory of the original: at step 35 it is at 29, at 37 it has started again.</summary>
    [Fact]
    public void Four_carpets_rise_under_whoever_picks_up()
    {
        Assert.Equal(new[] { 10f, 20, 90, 100, 100 }, Enumerable.Range(1, 5).Select(t => Finding.Carpet(t, false).Half));
        Assert.Equal((0f, 43.5f, 0f, 27f), (Finding.Carpet(6, false).Apart, Finding.Carpet(35, false).Apart, Finding.Carpet(37, false).Apart, Finding.Carpet(55, false).Apart));
        Assert.Equal((160 / 255f, 160 / 255f, 64 / 255f), (Finding.Carpet(1, false).Light, Finding.Carpet(21, false).Light, Finding.Carpet(4, true).Light));
        Assert.True(Finding.Carpet(36, false).Light < 0.01f && Finding.Carpet(28, false).Light is > 0.1f and < 0.4f);
    }

    /// <summary>0x0020F564: straight ahead of the camera, the panel is to the side; up close it is smaller, on the world map in front and above.</summary>
    [Fact]
    public void The_poisoned_have_a_square_beside_them()
    {
        var bane = new Bane();
        bane.Step(0, false, false, default);
        Assert.Equal((50, 101, 0, 13), ((int)MathF.Round(bane.Offset.X), (int)MathF.Round(bane.Offset.Y), (int)MathF.Round(bane.Offset.Z), (int)bane.Half));
        bane.Step(0, true, false, new(0, 10, 0));
        Assert.Equal((23, 156, -19, 8), ((int)MathF.Round(bane.Offset.X), (int)MathF.Round(bane.Offset.Y), (int)MathF.Round(bane.Offset.Z), (int)bane.Half));
        for (int i = 0; i < 10; i++) bane.Step(0, false, true, default);
        Assert.Equal((2, 100, 100), (bane.Picture, (int)MathF.Round(bane.Offset.Z), (int)bane.Half));
        Assert.Equal(new[] { 0xFFFFFFFF, 0xFFF0F0FF, 0xFFC0C0FF, 0xFF4040FF }, new int?[] { null, 0, 1, 12 }.Select(Bane.Tint));
    }

    /// <summary>Floor at zero, 4000 wide and centered, and four walls 600 high facing inward.</summary>
    internal static Ground Room(float half = 2000)
    {
        float h = half;
        var points = new Vector3[] { new(-h, 0, -h), new(h, 0, -h), new(h, 0, h), new(-h, 0, h), new(-h, 600, -h), new(h, 600, -h), new(h, 600, h), new(-h, 600, h) };
        var normals = new Vector3[] { new(0, 1, 0), new(0, 0, 1), new(-1, 0, 0), new(0, 0, -1), new(1, 0, 0) };
        var faces = new (int A, int B, int C, int D, int N)[] { (0, 1, 2, 3, 0), (0, 1, 5, 4, 1), (1, 2, 6, 5, 2), (2, 3, 7, 6, 3), (3, 0, 4, 7, 4) };
        var data = new MemoryStream();
        var w = new BinaryWriter(data);
        w.Write("MAP4"u8);
        w.Write(new byte[12]);
        int at = 0x40;
        foreach (var (count, size) in new[] { (8, 16), (5, 16), (0, 24), (1, 24), (0, 24), (4, 24) }) { w.Write(at); w.Write(count); at += count * size; }
        foreach (var v in points.Concat(normals)) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); w.Write(0f); }
        foreach (var f in faces) { w.Write(f.A); w.Write(f.B); w.Write(f.C); w.Write(f.D); w.Write(f.N); w.Write(0); }
        return new Ground(Map4File.Parse(data.ToArray()));
    }

    /// <summary>The numbers are those read in the memory of the original, step by step, with a swing from standstill.</summary>
    [Fact]
    public void A_sword_stroke_lunges_and_can_be_walked_out_of()
    {
        var ground = Room();
        var walker = new Walker(Vector3.Zero, 0);
        var shown = new List<float>();
        var cuts = new List<int>();
        int steps = 0;
        for (walker.Step(ground, Vector2.Zero, 0, true); walker.Slash >= 0; walker.Step(ground, Vector2.Zero, 0, steps < 20))
        {
            if (walker.Cut != null) cuts.Add(steps);
            shown.Add(walker.Shown.Z);
            steps++;
        }
        Assert.Equal(27, steps);
        Assert.Equal(new[] { 8, 9, 10, 11 }, cuts);
        var real = new[] { 0, 0, 3.89f, 10.06f, 17.8f, 26.8f, 36.36f, 43.38f, 47.61f, 49.49f, 50.33f, 50.7f, 50.87f };
        for (int i = 0; i < real.Length; i++) Assert.Equal(real[i], shown[i], 0.02f);
        Assert.Equal(51, walker.Body.Z, 0.01f);

        walker.Step(ground, Vector2.Zero, 0, true);
        for (steps = 0; walker.Slash >= 0; steps++) walker.Step(ground, new Vector2(0, 1), 0);
        Assert.Equal(17, steps);
        Assert.Equal(122, walker.Body.Z, 0.01f);
    }

    /// <summary>Read in the code, not measured: how far one advances, when it cuts and from when it can be repeated.</summary>
    [Theory]
    [InlineData(1, 46, 6, 9, 21)]
    [InlineData(2, 112, 9, 14, 26)]
    [InlineData(3, 0, 8, 12, 26)]
    public void Every_weapon_has_a_stroke_of_its_own(int arm, float far, int from, int to, int again)
    {
        var walker = new Walker(Vector3.Zero, 0) { Arm = arm };
        var ground = Room();
        var cuts = new List<int>();
        int steps = 0;
        for (walker.Step(ground, Vector2.Zero, 0, true); walker.Slash >= 0; walker.Step(ground, Vector2.Zero, 0), steps++) if (walker.Cut != null) cuts.Add(steps);
        Assert.Equal((27, far, from, to), (steps, MathF.Round(walker.Body.Z), cuts.Min(), cuts.Max()));
        for (steps = 1, walker.Step(ground, Vector2.Zero, 0, true); steps == 1 || walker.Slash != 1; steps++) walker.Step(ground, Vector2.Zero, 0, true);
        Assert.Equal(again + 1, steps);
    }

    private static Walker Go(Ground ground, Walker walker, Vector2 stick, float camera, int steps)
    {
        for (int i = 0; i < steps; i++) walker.Step(ground, stick, camera);
        return walker;
    }

    [Fact]
    public void A_second_swing_can_follow_the_first_from_its_twenty_fourth_step()
    {
        var ground = Room();
        int Second(int pressed)
        {
            var walker = new Walker(Vector3.Zero, 0);
            walker.Step(ground, Vector2.Zero, 0, true);
            for (int step = 1; step < 60; step++)
            {
                walker.Step(ground, Vector2.Zero, 0, step == pressed);
                if (walker.Slash == 1) return step;
            }
            return -1;
        }
        Assert.Equal((-1, 24, 26, 27), (Second(23), Second(24), Second(26), Second(27)));
    }

    [Fact]
    public void The_body_moves_at_once_and_the_figure_catches_up()
    {
        var ground = Room();
        var walker = Go(ground, new Walker(Vector3.Zero, 0), new Vector2(0, 1), 0, 1);
        Assert.Equal(20, walker.Body.Z, 2);
        Assert.Equal(20 / 3f, walker.Shown.Z, 2);
        Go(ground, walker, new Vector2(0, 1), 0, 30);
        Assert.Equal(20 * 31, walker.Body.Z, 1);
        Assert.InRange(walker.Body.Z - walker.Shown.Z, 39, 41);
        var stopped = walker.Body.Z;
        Go(ground, walker, Vector2.Zero, 0, 20);
        Assert.Equal(stopped, walker.Body.Z);
        Assert.Equal(stopped, walker.Shown.Z, 1);
        Assert.False(walker.Moving);
    }

    [Fact]
    public void Half_a_push_is_nothing_and_any_push_is_full_speed()
    {
        var ground = Room();
        Assert.Equal(Vector3.Zero, Go(ground, new Walker(Vector3.Zero, 0), new Vector2(0, 0.49f), 0, 5).Body);
        Assert.Equal(Go(ground, new Walker(Vector3.Zero, 0), new Vector2(0, 1), 0, 5).Body, Go(ground, new Walker(Vector3.Zero, 0), new Vector2(0, 0.6f), 0, 5).Body);
    }

    [Fact]
    public void Forward_is_where_the_camera_looks_in_thirtytwo_directions()
    {
        var walker = Go(Room(), new Walker(Vector3.Zero, 0), new Vector2(0, 1), 94, 20);
        Assert.Equal(0, walker.Heading / 11.25f % 1, 3);
        Assert.InRange(walker.Heading, 88, 100);
        Assert.True(walker.Body.X > 300);
    }

    [Fact]
    public void Walls_stop_and_let_slide()
    {
        var ground = Room(500);
        var into = Go(ground, new Walker(Vector3.Zero, 90), new Vector2(0, 1), 90, 60);
        Assert.Equal(500 - 60, into.Body.X, 1);
        var along = Go(ground, new Walker(new Vector3(0, 0, -400), 45), new Vector2(0, 1), 45, 40);
        Assert.Equal(440, along.Body.X, 0);
        Assert.Equal(-400 + 40 * 20 * MathF.Sqrt(0.5f), along.Body.Z, 0);
    }

    [Fact]
    public void Boxes_push_out_until_they_are_taken_away()
    {
        var ground = Room();
        var box = ground.AddBox(new Vector3[] { new(-50, 0, 300), new(50, 0, 300), new(50, 0, 400), new(-50, 0, 400) }, 100);
        Assert.Equal(4, box.Count);
        Assert.InRange(Go(ground, new Walker(Vector3.Zero, 0), new Vector2(0, 1), 0, 40).Body.Z, 200, 245);
        foreach (var face in box) face.Solid = false;
        Assert.True(Go(ground, new Walker(Vector3.Zero, 0), new Vector2(0, 1), 0, 40).Body.Z > 700);
    }

    [Fact]
    public void One_falls_where_there_is_no_floor()
    {
        var walker = new Walker(new Vector3(0, 300, 0), 0);
        var ground = Room();
        walker.Step(ground, new Vector2(0, 1), 0);
        float first = 300 - walker.Body.Y;
        walker.Step(ground, new Vector2(0, 1), 0);
        Assert.True(300 - walker.Body.Y - first > first);
        Go(ground, walker, new Vector2(0, 1), 0, 40);
        Assert.InRange(walker.Body.Y, -1, 1);
    }

    [Fact]
    public void The_camera_turns_with_the_buttons_and_comes_closer_to_walls()
    {
        var ground = Room();
        var walker = new Walker(Vector3.Zero, 0);
        var camera = new FieldCamera(ground, walker, 180);
        Assert.Equal(420, camera.Eye.Z, 1);
        for (int i = 0; i < 13; i++) { camera.Rotate(ground, walker, -1); camera.Place(ground, walker); }
        Assert.Equal(180 + 1 + 2 + 3 + 4 + 5 + 6 + 7 * 4, camera.Angle, 2);

        var narrow = Room(200);
        var near = new FieldCamera(narrow, walker, 180);
        Assert.InRange(near.Eye.Z, 45, 200);
        Assert.True(narrow.Blocked(new Vector3(0, 100, 0), new Vector3(0, 100, 420)));
        Assert.False(ground.Blocked(new Vector3(0, 100, 0), new Vector3(0, 100, 420)));
    }

    /// <summary>The second stick: it turns as much as it is tilted, gradually, the same way as R.</summary>
    [Fact]
    public void The_right_stick_turns_the_camera_as_far_as_it_leans()
    {
        var (ground, walker) = (Room(20000), new Walker(Vector3.Zero, 0));
        float After(float lean, int steps)
        {
            var camera = new FieldCamera(ground, walker, 180) { Glide = new(lean, 0) };
            for (int i = 0; i < steps; i++) { camera.Rotate(ground, walker, 0); camera.Place(ground, walker); }
            return camera.Angle;
        }
        Assert.InRange(180 - After(1, 1), 0.5f, 3); // it does not start abruptly
        Assert.Equal(5, After(1, 25) - After(1, 26), 1);
        Assert.Equal(2.5, After(0.5f, 25) - After(0.5f, 26), 1);
        Assert.True(After(-1, 10) > 180);
    }

    /// <summary>Up and down the eye turns around what it looks at, between 20 degrees below and 45 above; L and R together straighten it.</summary>
    [Fact]
    public void The_right_stick_tilts_the_camera_within_its_limits()
    {
        var (ground, walker) = (Room(20000), new Walker(Vector3.Zero, 0));
        var camera = new FieldCamera(ground, walker, 0);
        void Go(int steps, float up, bool grip = false) { camera.Glide = new(0, up); for (int i = 0; i < steps; i++) { camera.Rotate(ground, walker, 0, grip); camera.Place(ground, walker); } }
        float Pitch() { var d = camera.Eye - camera.Look; return MathF.Atan2(d.Y, new Vector2(d.X, d.Z).Length()) * 180 / MathF.PI; }
        float plain = Pitch();
        Go(120, -1);
        Assert.InRange(Pitch(), plain + 15, 46);
        Assert.InRange(camera.Eye.Y, 0, 350);
        Go(120, 1);
        Assert.InRange(Pitch(), -25, plain - 5);
        Assert.InRange(camera.Eye.Y, 5, 350);
        Go(60, 0);
        Go(60, 0, grip: true);
        Assert.Equal(0, camera.Tilt);
        Assert.Equal(plain, Pitch(), 1);
    }

    /// <summary>With the stick released, for two seconds the camera does not go back behind by itself; if never touched, it is the game's.</summary>
    [Fact]
    public void After_the_right_stick_the_camera_waits_before_going_behind()
    {
        var (ground, walker) = (Room(20000), new Walker(Vector3.Zero, 0));
        var camera = new FieldCamera(ground, walker, 0) { Glide = new(1, 0) };
        void Go(int steps) { for (int i = 0; i < steps; i++) { camera.Rotate(ground, walker, 0); walker.Step(ground, new Vector2(0, 1), 90); camera.Place(ground, walker); } }
        Go(5);
        camera.Glide = default;
        Go(20);
        float left = camera.Angle;
        Go(35);
        Assert.Equal(left, camera.Angle, 3);
        Go(200);
        Assert.InRange(MathF.Abs(Turn.Between(camera.Angle, walker.Heading)), 0, 1);
    }

    [Fact]
    public void The_camera_ends_up_behind_who_walks_away_sideways()
    {
        var ground = Room(20000);
        var walker = new Walker(Vector3.Zero, 0);
        var camera = new FieldCamera(ground, walker, 0);
        // The direction of the stick stays that of the world: this way the angle to reach does not run away.
        for (int i = 0; i < 200; i++) { camera.Rotate(ground, walker, 0); walker.Step(ground, new Vector2(0, 1), 90); camera.Place(ground, walker); }
        Assert.InRange(MathF.Abs(Turn.Between(camera.Angle, walker.Heading)), 0, 1);
    }

    [Theory]
    [InlineData(10, 350, -20)]
    [InlineData(350, 10, 20)]
    [InlineData(0, 90, 90)]
    public void Turning_takes_the_short_way(float from, float to, float by) => Assert.Equal(by, Turn.Between(from, to));

    [Fact]
    public void Each_zone_finds_its_row_of_the_table()
    {
        var table = new byte[FieldLook.ZonesAt + 3 * 8];
        var row = table.AsSpan(5 * FieldLook.RowSize);
        void Short(Span<byte> to, int at, short v) => BinaryPrimitives.WriteInt16LittleEndian(to[at..], v);
        Short(row, 0, 7);
        Short(row, 4, -204);
        Short(row, 6, 2);
        (row[9], row[10], row[11]) = (51, 102, 204);
        Short(row, 0xC, -3);
        Short(row, 0xE, 40);
        (row[0x28], row[0x2A], row[0x2C], row[0x2D], row[0x2E], row[0x2F]) = (3, 5, 51, 255, 0, 102);
        BinaryPrimitives.WriteInt32LittleEndian(table.AsSpan(FieldLook.ZonesAt + 2 * 8 + 4), 5);

        var look = FieldLook.Of(table, 2);
        Assert.Equal((7, 2), (look.Filter, look.FilterBlend));
        Assert.Equal(0.2f, look.FilterShown, 3);
        Assert.Equal((-300f, 4000f), (look.FogStart, look.FogEnd));
        Assert.Equal(new Vector3(0.2f, 0.4f, 0.8f), look.FogColor);
        Assert.Equal(new Vector4(1, 0, 0.4f, 0.2f), look.Glow);
        Assert.Equal(new Vector2(7, 5), look.GlowSpread);
        Assert.Equal(0, FieldLook.Of(table, 0).Filter);
        Assert.Equal(look, FieldLook.Of(table, 0, 5));

        // The only area with an air that depends on the story (0x0027D700).
        int? Air(int map, int zone, params int[] up) => FieldLook.Instead(map, zone, up.Contains);
        Assert.Equal(new int?[] { null, 6, 6, null, null, null }, new[] { Air(18, 4), Air(18, 4, 0xD2), Air(18, 5, 0xD2), Air(18, 3, 0xD2), Air(17, 4, 0xD2), Air(18, 4, 0xD2, 0xD4) });
        BinaryPrimitives.WriteInt32LittleEndian(table.AsSpan(FieldLook.ZonesAt + 2 * 8), 1);
        Assert.Equal((0, 1), (FieldLook.Sky(table, 1), FieldLook.Sky(table, 2)));

        // The lights of the figures: the first comes from where the angle says, turned the other way; the shadows from the same side, at 50 degrees.
        (row[0x14], row[0x17], row[0x20], row[0x23], row[0x24], row[0x26]) = (255, 51, 102, 204, 51, 153);
        Short(row, 0x1A, 90);
        BinaryPrimitives.WriteSingleLittleEndian(row[0x1C..], -1);
        look = FieldLook.Of(table, 2);
        Assert.Equal((1f, 0.2f, 0.4f), (look.Key.Diffuse.X, look.Key.Gloss.X, look.Rim.Diffuse.X));
        Assert.Equal(new Vector3(0.8f, 0.2f, 0.6f), look.Rim.Gloss);
        Assert.True((look.ToKey - Vector3.Normalize(new Vector3(-1, 1, 0))).Length() < 1e-5f);
        Assert.True((look.ToShade - new Vector3(-0.6427876f, 0.7660444f, 0)).Length() < 1e-5f);

        BinaryPrimitives.WriteInt32LittleEndian(table.AsSpan(FieldLook.ZonesAt + 4), 40);
        Assert.Throws<ArgumentOutOfRangeException>(() => FieldLook.Of(table, 0));
    }

    [Fact]
    public void Lamps_follow_the_camera()
    {
        // Real numbers: Naraku area 2, camera and lights read in the same frame.
        Vector3 eye = new(487.68f, 170.35f, 2345.31f), look = new(655.49f, 150.35f, 1960.29f);
        var (rim, fill) = FieldLook.Lamps(eye, look, 0.35f);
        Assert.Equal(120.48f, (rim - eye).Length(), 1);
        Assert.True((fill - new Vector3(607.60f, 130.35f, 2070.17f)).Length() < 0.05f);
        Assert.Equal(new Vector3(0, 0, 50), FieldLook.Lamps(new Vector3(0, 0, 50), default, 0).Rim); // up close it does not go behind the eye
    }

    [Fact]
    public void Clothes_that_would_clash_have_a_second_version()
    {
        const int size = 0x34D800;
        var code = new byte[size];
        void Row(int at, int look, int list, params short[] with)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(code.AsSpan(at), (ushort)look);
            BinaryPrimitives.WriteInt32LittleEndian(code.AsSpan(at + 4), 0x100000 + list);
            BinaryPrimitives.WriteInt32LittleEndian(code.AsSpan(at + 8), with.Length);
            for (int i = 0; i < with.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(code.AsSpan(list + i * 2), with[i]);
        }
        Row(0x34D35C, 1000, 0x100, 8000, 2010);
        Row(0x34D410, 8000, 0x200, 1000);
        static Gear Wear(GearKind kind, int look) => new(1, "", kind, new int[5], 0, 0, 0, Strike.Plain, Array.Empty<Resistance>(), 0, look);
        var outfit = Outfit.Read(code)!;
        var saved = new StringWriter();
        outfit.Save(saved);
        foreach (var o in new[] { outfit, Outfit.Load(new StringReader(saved.ToString())) })
        {
            Assert.Equal(new[] { "pl01_000hd1", "pl08_000bd0", "pl08_000lg0" }, o.Pieces(Wear(GearKind.Head, 1000), Wear(GearKind.Body, 8000), Wear(GearKind.Legs, 8000)));
            Assert.Equal(new[] { "pl08_000hd0", "pl01_000bd0", "pl08_000lg1" }, o.Pieces(Wear(GearKind.Head, 8000), Wear(GearKind.Body, 1000), Wear(GearKind.Legs, 8000)));
        }
        Assert.Null(Outfit.Read(code.AsSpan(0, 0x34D400)));
        BinaryPrimitives.WriteInt32LittleEndian(code.AsSpan(0x34D35C + 8), 5000);
        Assert.Null(Outfit.Read(code));
    }

    [Fact]
    public void Lz11_copies_short_medium_and_long()
    {
        // Three bytes as they are, then copies of 3 from behind 6, 0x20 and 0x120 long.
        byte[] packed =
        {
            0x11, 0x49, 0x01, 0, 0b00011100, 1, 2, 3, 5 << 4, 2, 0x20 - 0x11 >> 4, (0x20 - 0x11 & 15) << 4, 2,
            1 << 4 | 0, 0x120 - 0x111 >> 4, (0x120 - 0x111 & 15) << 4, 2,
        };
        var data = Lz11.Unpack(packed);
        Assert.Equal(3 + 6 + 0x20 + 0x120, data.Length);
        Assert.All(Enumerable.Range(0, data.Length), i => Assert.Equal(i % 3 + 1, data[i]));
        for (int n = 0; n < packed.Length; n++) Assert.Throws<InvalidDataException>(() => Lz11.Unpack(packed.AsSpan(0, n)));
    }
}
