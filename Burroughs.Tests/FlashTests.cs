using System;
using System.Buffers.Binary;
using System.Linq;
using System.Numerics;
using Burroughs.Events;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class FlashTests
{
    private static FlashNode Node(FlashKind kind, int size, params (int At, object Value)[] fields)
    {
        var data = new byte[size];
        foreach (var (at, value) in fields)
            if (value is int i) BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(at), i);
            else if (value is float f) BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), f);
            else data[at] = (byte)value;
        return new(kind, "", 0, Vector3.Zero, Quaternion.Identity, 1, data, 3, Array.Empty<FlashFrame>());
    }

    [Fact]
    public void A_file_says_when_and_where_each_part_begins()
    {
        var file = new byte[0x90 + 2 * 192 + 2 * 0x60];
        void I(int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(at), v);
        void F(int at, float v) => BinaryPrimitives.WriteSingleLittleEndian(file.AsSpan(at), v);
        I(0x80, 2); I(0x88, 0x90);
        F(0, 5); F(8, -15); // the offset of the whole flash
        for (int n = 0; n < 2; n++)
        {
            int o = 0x90 + 192 * n, p = 0x90 + 2 * 192 + 0x60 * n;
            F(o + 0x44, 20); F(o + 0x5C, 1); F(o + 0x60, 2); I(o + 0x80, 7 + n); I(o + 0x90, p); "T-BOARD"u8.CopyTo(file.AsSpan(o + 0x9C));
            I(p + 4, 7); I(p + 0xC, 1); I(p + 0x10, 0x2C); I(p + 0x14, 0x20);
        }
        int first = 0x90 + 2 * 192;
        I(first + 0x20, 0x50); I(first + 0x24, 4); I(first + 0x50, 3);
        I(0x90 + 192 + 0x98, 2); // the second uses the image of the first
        var all = FlashFile.Read(file);
        Assert.Equal(new[] { (FlashKind.Board, "T-BOARD", 7, 3), (FlashKind.Board, "T-BOARD", 8, 3) }, all.Select(n => (n.Kind, n.Name, n.Start, n.Picture)));
        Assert.Equal(new Vector3(7, 20, -15), all[0].Place(Vector3.UnitX));
    }

    /// <summary>0x00269768: up to the stage it goes toward that, then toward the end.</summary>
    [Fact]
    public void Values_walk_through_their_stops()
    {
        var span = new FlashSpan(1, 5, new[] { (3f, 0.5f) });
        Assert.Equal(new[] { 1f, 2f, 3f, 4f, 5f }, new[] { 0, 5, 10, 15, 20 }.Select(t => span.Now(t, 20)));
        Assert.Equal(3f, new FlashSpan(1, 5, Array.Empty<(float, float)>()).Now(10, 20));
    }

    /// <summary>0x00303AC8: it widens while slowing down, still once the push is over; the other way round with type 1.</summary>
    [Theory]
    [InlineData(0, 0, 10f)]
    [InlineData(1, 90, 10f)]
    public void Rings_open_or_close(int type, int step, float inner)
    {
        var ring = Node(FlashKind.Ring, 0x6C, (0x24, 255), (0x28, 2), (0x30, 1f), (0x34, 90), (0x38, 8), (0x40, 10f), (0x50, 30f), (0x54, 1f), (0x58, 55f), (0x60, 3f), (0x64, -0.1f), (0x68, (byte)type));
        var flash = new Flash(new[] { ring }, Vector3.Zero, () => 0);
        for (int i = 0; i <= step; i++) flash.Step();
        var far = flash.Patches[0].Points.Select(p => p.At.Length()).ToArray();
        Assert.Equal((inner, inner + 86), (MathF.Round(far.Min(), 2), MathF.Round(far.Max(), 2)));
        Assert.Equal(8 * 3 * 6, far.Length);
        // Halfway the push is over: 3 * 30 - 0.1 * 30² / 2.
        flash = new Flash(new[] { ring }, Vector3.Zero, () => 0);
        for (int i = 0; i <= 45; i++) flash.Step();
        Assert.Equal(55, flash.Patches[0].Points.Min(p => p.At.Length()), 2);
    }

    [Fact]
    public void The_screen_is_tinted_and_the_flash_ends()
    {
        var screen = Node(FlashKind.Screen, 0xE4, (4, -1), (8, -1), (0x24, 255), (0x28, 2), (0x2C, 0.5f), (0x30, 0.5f), (0x90, 200f), (0x94, 400f), (0xB8, 10));
        var flash = new Flash(new[] { screen }, Vector3.Zero, () => 0);
        var seen = Enumerable.Range(0, 11).Select(_ => { flash.Step(); return flash.Discs[0]; }).ToArray();
        Assert.Equal(new[] { 0, 0.2f, 0.4f, 0.6f, 0.8f, 1, 0.8f, 0.6f, 0.4f, 0.2f, 0 }, seen.Select(d => MathF.Round(d.Colour.W, 1)));
        // A disc that widens, not a veil (0x001F6704).
        Assert.Equal((200f, 300f, 400f), (seen[0].Radius, seen[5].Radius, seen[10].Radius));
        Assert.False(flash.Over);
        flash.Step();
        Assert.True(flash.Over);
    }

    /// <summary>0x0025CB28: whoever turns shows its face, whatever direction it has in the file; its right stays level.</summary>
    [Theory]
    [InlineData(0, 0, 100)]
    [InlineData(60, 80, -30)]
    public void Some_shapes_face_the_viewer(float x, float y, float z)
    {
        var board = Node(FlashKind.Board, 0x98, (0x24, 255), (0x2C, 0f), (0x30, 1f), (0x38, 1f), (0x3C, 1f), (0x8C, 10), (0x90, 50f)) with { Faces = true };
        var flash = new Flash(new[] { board }, Vector3.Zero, () => 0);
        flash.Step(new(x, y, z));
        var points = flash.Patches[0].Points;
        Assert.All(points, p => Assert.Equal(0, Vector3.Dot(p.At, Vector3.Normalize(new(x, y, z))), 3));
        Assert.Equal(points[0].At.Y, points[1].At.Y, 3);
    }

    [Fact]
    public void Bands_vanish_at_the_edges_and_at_both_ends()
    {
        var bands = Node(FlashKind.Bands, 0xD8, (4, -1), (8, -1), (0x24, 255), (0x30, 1f), (0x34, 30), (0x38, 1), (0x40, -1), (0x44, -1), (0x60, 255), (0x6C, 1f), (0x78, 0.25f), (0x7C, 0.75f), (0x80, 30),
            (0x84, 1), (0x8C, 8), (0x90, 1f), (0x98, 2f), (0xA8, 3f), (0xB0, 40f), (0xBC, 100f), (0xC4, 100f));
        var flash = new Flash(new[] { bands }, Vector3.Zero, () => 0);
        flash.Step(); flash.Step();
        var points = flash.Patches[0].Points;
        Assert.Equal(8 * 3 * 6, points.Count);
        Assert.All(points.Where(p => p.Uv.X is 0 or 1), p => Assert.Equal(0, p.Colour.W));
        float Seen(float v) => points.Where(p => MathF.Abs(p.Uv.Y - points.Min(q => q.Uv.Y) - v) < 0.01f).Max(p => p.Colour.W);
        Assert.Equal(new[] { 0, 0.5f, 1, 1, 0.5f, 0 }, new[] { 0, 0.25f, 0.5f, 1.5f, 1.75f, 2 }.Select(Seen));
        // 40 wide in all, a hundred from the center.
        Assert.Equal(MathF.Sqrt(100 * 100 + 20 * 20), points.Max(p => p.At.Length()), 1);
    }

    [Fact]
    public void Sparks_fly_away_only_while_they_are_fed()
    {
        var sheet = new PlumeSheet(PlumeKind.Spark, 5, 1, 0, 0) { Lasts = 3, Alpha = 255, Fades = 1, Radius = new(10, 0, 0), Speed = new(4, 0, 0) };
        var plume = new Plume(sheet, Vector3.Zero, new Random(2).NextSingle);
        plume.Step();
        Assert.Equal(10, plume.Seen[0].At.Length(), 2);
        plume.Step();
        Assert.Equal(14, plume.Seen[0].At.Length(), 2);
        for (int i = 0; i < 10; i++) plume.Step();
        Assert.True(plume.Over);
    }

    private static FlashNode Wake(byte deep = 0) => Node(FlashKind.Swirl, 0x1C + 0xF0, (0, 7), (4, 3), (8, -1), (0xC, 0x000F1EFF), (0x10, 0x000A0A82), (0x14, 0x00820A0A), (0x18, 0.6f),
        (0x1C + 0x20, 1), (0x1C + 0x24, 1), (0x1C + 0x30, 0xFFFFFF), (0x1C + 0x34, 0xFFFFFF), (0x1C + 0x50, 255), (0x1C + 0x54, 1), (0x1C + 0x5C, 1f), (0x1C + 0x64, 2f), (0x1C + 0x68, 2f),
        (0x1C + 0xB8, 20), (0x1C + 0xC0, deep), (0x1C + 0xC8, 10f), (0x1C + 0xD0, 50f));

    /// <summary>Measured in the original: the head is as wide as size times seats divided by 7, up to eight seats, and the tip reaches 1.7 widths.</summary>
    [Fact]
    public void A_wake_grows_to_eight_steps_and_ends_in_a_drop()
    {
        var wake = new Wake(Wake(), new Random(3).NextSingle);
        FlashPoint[] Now() { var all = new System.Collections.Generic.List<FlashPoint>(); wake.Step(all); return all.ToArray(); }
        Assert.Empty(Now()); // just born, it does not count
        Assert.Empty(Now());
        Assert.Equal((2 - 1) * 12 + 18, Now().Length);
        FlashPoint[] last = Array.Empty<FlashPoint>();
        for (int i = 0; i < 9; i++) last = Now();
        Assert.Equal(7 * 12 + 18, last.Length);
        var head = last[0].At;
        Assert.Equal(2 * 8 / 7f, last[1].At.Y - head.Y, 3);
        Assert.Equal(1.7f * 2 * 8 / 7f, last.Skip(7 * 12).Max(p => (p.At - head).Length()), 3);
        Assert.Equal(Vector4.One, last[0].Colour);
        Assert.Equal(0, last[1].Colour.W);
    }

    /// <summary>P-SPHRE (0x002E5C18): the radius grows for the whole life, on a circle of a sphere.</summary>
    [Fact]
    public void Orbiting_grains_stay_on_a_growing_sphere()
    {
        var sheet = new PlumeSheet(PlumeKind.Orbit, 20, 1, 0, 0) { Lasts = 1, Alpha = 255, Fades = 1, Radius = new(10, 50, 0), Speed = new(0.1f, 0, 0) };
        var plume = new Plume(sheet, new(1, 2, 3), new Random(5).NextSingle);
        for (int i = 0; i <= 10; i++) { plume.Step(); Assert.Equal(10 + 2 * i, (plume.Seen[0].At - new Vector3(1, 2, 3)).Length(), 2); }
    }

    /// <summary>The parts cover each other in the order of the file, and look at depth only if their Z TEST says so.</summary>
    [Fact]
    public void Parts_keep_their_place_and_their_depth()
    {
        FlashNode Board(byte deep) => Node(FlashKind.Board, 0x98, (0x24, 255), (0x28, 2), (0x30, 1f), (0x8C, 20), (0x90, 1f), (0x94, deep), (0x38, 5f), (0x3C, 5f));
        var flash = new Flash(new[] { Board(1), Board(0) }, default, new Random(1).NextSingle);
        flash.Step();
        Assert.Equal(new[] { (0, true), (1, false) }, flash.Patches.Select(p => (p.Turn, p.Deep)));
        Assert.Equal(2, flash.Parts);
    }

    /// <summary>0x002F9914: one tip per wedge, from the edge of the first band toward the center, long in proportion to how much has passed.</summary>
    [Fact]
    public void A_crown_points_inwards_and_grows()
    {
        var crown = Node(FlashKind.Crown, 0xD0, (0x34, 10), (0x38, 6), (0x5C + 0x24, 255), (0x5C + 0x28, 2), (0x5C + 0x30, 1f), (0x5C + 0x34, 10), (0x5C + 0x38, 6), (0x5C + 0x40, 10f), (0x5C + 0x50, 2f),
            (0x5C + 0x54, 1f), (0x5C + 0x58, 1f), (0xC8, 4f));
        var flash = new Flash(new[] { crown }, default, new Random(1).NextSingle);
        flash.Step();
        Assert.Equal(6 * (18 + 6), flash.Patches[0].Points.Count);
        for (int i = 0; i < 5; i++) flash.Step();
        Assert.Equal(12 - 4 * 0.5f, flash.Patches[0].Points[6 * 18].At.Length(), 3);
        Assert.Equal(12, flash.Patches[0].Points[6 * 18 + 1].At.Length(), 3);
    }

    /// <summary>0x001F7768: a board is as large as the file says times the side of the image divided by 32.</summary>
    [Fact]
    public void Boards_grow_with_their_picture()
    {
        var board = Node(FlashKind.Board, 0x98, (0x24, 255), (0x28, 2), (0x30, 1f), (0x8C, 20), (0x90, 10f), (0x38, 1f), (0x3C, 1f));
        float Reach(Func<int, Vector2>? size, Func<Vector3, float> along)
        {
            var flash = new Flash(new[] { board }, default, () => 0, size);
            flash.Step();
            return flash.Patches[0].Points.Max(p => MathF.Abs(along(p.At)));
        }
        Assert.Equal(10, Reach(null, p => p.X), 3);
        Assert.Equal(new[] { 10f, 20f }, new[] { Reach(_ => new(64, 32), p => p.X), Reach(_ => new(64, 32), p => p.Z) }.Order());
    }
}
