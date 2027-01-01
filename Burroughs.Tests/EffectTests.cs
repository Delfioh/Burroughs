using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class EffectTests
{
    /// <summary>An effect with a single layer, to be filled in: the start of key k is 0x30 + 0x44 k, the particle emitter is at 0x154.</summary>
    private static byte[] One(string version, int lasts, Action<byte[]> layer, Vector3 where = default, short at = 0)
    {
        bool old = string.CompareOrdinal(version, "14") < 0;
        var data = new byte[0x1E4 + (old ? 0x228 : 0x348)];
        Encoding.ASCII.GetBytes($"VER.{version}C").CopyTo(data, 0);
        Put(data, 0x0C, 1); Put(data, 0x10, 1);
        BitConverter.GetBytes(at).CopyTo(data, 0xA8);
        data[0xAA] = 1;
        for (int i = 0; i < 3; i++)
            if (old) Put(data, 0xAC + i * 4, (int)(where[i] * 4096)); else Real(data, 0xAC + i * 4, where[i]);
        var one = new byte[data.Length - 0x1E4];
        Put(one, 0x20, lasts);
        Encoding.ASCII.GetBytes("luce").CopyTo(one, 0x204);
        for (int k = 0; k < 4; k++) { Real(one, 0x30 + k * 0x44 + 0x30, 1); Real(one, 0x30 + k * 0x44 + 0x34, 1); }
        layer(one);
        one.CopyTo(data, 0x1E4);
        return data;
    }

    private static void Put(byte[] to, int at, int value) => BitConverter.GetBytes(value).CopyTo(to, at);
    private static void Real(byte[] to, int at, float value) => BitConverter.GetBytes(value).CopyTo(to, at);

    /// <summary>All the timings of a key, its opacity and its size.</summary>
    private static void Key(byte[] layer, int number, int time, byte alpha, float size)
    {
        int at = 0x30 + number * 0x44;
        for (int t = 0; t < 9; t++) Put(layer, at + t * 4, time);
        layer[at + 0x27] = alpha;
        Real(layer, at + 0x28, size);
    }

    private static EffectQuad[] After(byte[] data, int steps, Matrix4x4? camera = null, float scale = 1, Vector3 origin = default)
    {
        var play = new EffectPlay(EffectFile.Parse(data), origin, scale, new Random(1));
        for (int i = 0; i < steps; i++) play.Step();
        return play.Quads(camera).ToArray();
    }

    private static float Width(EffectQuad q) => Vector3.Distance(q.TopLeft, q.TopRight);

    [Fact]
    public void A_board_grows_from_key_to_key_and_ends()
    {
        var data = One("17", 10, l => { Key(l, 0, 0, 100, 1); Key(l, 1, 10, 200, 11); }, new Vector3(1, 2, 0));
        Assert.Equal(new[] { 2f, 3, 4 }, Enumerable.Range(1, 3).Select(n => MathF.Round(Width(After(data, n).Single()), 3)));
        Assert.Equal(110, After(data, 1).Single().A);
        Assert.Equal(new Vector3(6, 12, 3), (After(data, 1, null, 5, new Vector3(1, 2, 3)).Single() is var q ? (q.TopLeft + q.BottomRight) / 2 : default));
        Assert.Empty(After(data, 11));
        var play = new EffectPlay(EffectFile.Parse(data), default, 1);
        Assert.False(play.Over);
        for (int i = 0; i < 12; i++) play.Step();
        Assert.True(play.Over);
    }

    [Fact]
    public void Changing_key_costs_a_step()
    {
        var data = One("17", 20, l => { Key(l, 0, 0, 255, 1); Key(l, 1, 2, 255, 3); Key(l, 2, 4, 255, 5); });
        Assert.Equal(new[] { 2f, 3, 3, 4, 5 }, Enumerable.Range(1, 5).Select(n => MathF.Round(Width(After(data, n).Single()), 3)));
    }

    [Fact]
    public void Old_files_count_in_4096ths_and_up_to_thirty()
    {
        var data = One("12", 10, l => { Key(l, 0, 0, 30, 1); Key(l, 1, 10, 30, 1); }, new Vector3(0.5f, 0, 0));
        var quad = After(data, 1).Single();
        Assert.Equal(246, quad.A);
        Assert.Equal(0.5f, (quad.TopLeft.X + quad.TopRight.X) / 2, 3);
    }

    [Fact]
    public void Some_stay_nine_units_ahead_of_the_camera()
    {
        var data = One("17", 10, l => { Key(l, 0, 0, 255, 2); Key(l, 1, 10, 255, 2); l[0x150] = 0x22; });
        var quad = After(data, 1, Matrix4x4.CreateTranslation(3, 4, 50)).Single();
        Assert.Equal((new Vector3(2, 5, 41), EffectBlend.Add), (quad.TopLeft, quad.Blend));
    }

    [Fact]
    public void A_spiral_throws_as_many_as_its_curve_says_around_a_circle()
    {
        var data = One("17", 30, l =>
        {
            Key(l, 0, 0, 255, 1); Key(l, 1, 30, 255, 1);
            l[0x344] = 1; l[0x150] = 1;
            Real(l, 0x154 + 0x10, 1);
            Put(l, 0x154 + 0x14, 200); Put(l, 0x154 + 0x18, 30);
            BitConverter.GetBytes((short)200).CopyTo(l, 0x154 + 0x38);
            Put(l, 0x154 + 0x44, 4); Put(l, 0x154 + 0x4C, 77);
            Put(l, 0x154 + 0x44 + 24 + 4, 4);
        });
        var quads = After(data, 12);
        Assert.Equal(4, quads.Length);
        Assert.All(quads, q => Assert.Equal(77, q.A));
        Assert.All(quads, q => Assert.Equal(2, ((q.TopLeft + q.BottomRight) / 2).Length(), 2));
        Assert.Equal(4, quads.Select(q => MathF.Round(((q.TopLeft + q.BottomRight) / 2).X, 1) + 100 * MathF.Round(((q.TopLeft + q.BottomRight) / 2).Z, 1)).Distinct().Count());
    }

    /// <summary>A layer that emits: it lasts as <paramref name="lasts"/> says, and immediately emits four.</summary>
    private static byte[] Thrower(byte kind, int lasts, Action<byte[]> more) => One("17", 30, l =>
    {
        Key(l, 0, 0, 255, 1); Key(l, 1, 30, 255, 1);
        l[0x344] = kind; l[0x150] = 1;
        Real(l, 0x154 + 0x10, 1);
        Put(l, 0x154 + 0x14, 200); Put(l, 0x154 + 0x18, lasts);
        BitConverter.GetBytes((short)200).CopyTo(l, 0x154 + 0x38);
        Put(l, 0x154 + 0x44, 4); Put(l, 0x154 + 0x4C, 77);
        Put(l, 0x154 + 0x44 + 24 + 4, 4);
        more(l);
    });

    private static Vector3 Middle(EffectQuad q) => (q.TopLeft + q.BottomRight) / 2;

    /// <summary>The circles are tilted around z, then y, then x (0x0032AF68): with x and z at 90 degrees the circle, which is born flat, ends up in the plane x = 0. The other way round it would end up in z = 0.</summary>
    [Fact]
    public void Circles_tilt_around_z_first()
    {
        var quads = After(Thrower(1, 30, l => { Put(l, 0x154 + 0x2C, 90); Put(l, 0x154 + 0x34, 90); }), 12);
        Assert.Equal(4, quads.Length);
        Assert.All(quads, q => Assert.Equal((0f, 2f), (MathF.Round(MathF.Abs(Middle(q).X), 2), MathF.Round(Middle(q).Length(), 2))));
    }

    /// <summary>When the emitter has finished, its particles disappear too, however much they still had to live (0x00193080).</summary>
    [Fact]
    public void What_was_thrown_ends_with_who_threw_it()
    {
        var data = Thrower(1, 10, _ => { });
        Assert.NotEmpty(After(data, 10));
        Assert.Empty(After(data, 11));
    }

    /// <summary>The randomly rolled angle stays written in the layer, and a repeating one skews it further (0x00203240, 0x00192A50).</summary>
    [Fact]
    public void A_repeat_bends_what_the_first_time_had_bent()
    {
        var data = One("17", 3, l => { Key(l, 0, 0, 255, 1); BitConverter.GetBytes((short)90).CopyTo(l, 0x30 + 0x2C); Put(l, 0x30 + 0x40, 10); });
        data[0xAA] = 2;
        int At(int steps)
        {
            var play = new EffectPlay(EffectFile.Parse(data), default, 1, new Always());
            for (int i = 0; i < steps; i++) play.Step();
            var q = play.Quads().Single();
            var side = q.TopRight - q.TopLeft;
            return (int)MathF.Round(MathF.Abs(MathF.Atan2(side.Y, side.X)) * 180 / MathF.PI);
        }
        Assert.Equal(new[] { 80, 80, 80, 70, 70 }, Enumerable.Range(1, 5).Select(At));
    }

    /// <summary>Repeating costs one step each time, but the effect still closes at the duration written in the file (0x00200B38).</summary>
    [Fact]
    public void An_effect_ends_when_the_file_says()
    {
        var data = One("17", 10, l => { Key(l, 0, 0, 255, 1); Key(l, 1, 10, 255, 1); });
        data[0xAA] = 8;
        Assert.Single(After(data, 81));
        Assert.Empty(After(data, 82));
    }

    /// <summary>A die that always rolls the maximum.</summary>
    private sealed class Always : Random
    {
        public override int Next(int max) => max - 1;
        public override int Next(int min, int max) => max - 1;
    }

    /// <summary>Whatever faces the camera is turned with the view and not with its inverse (0x001AB084): with a tilted camera the sides come out as in the game, not straight toward the viewer.</summary>
    [Fact]
    public void Facing_the_camera_uses_the_view_itself()
    {
        var camera = Matrix4x4.CreateRotationY(0.4f);
        var data = Thrower(2, 30, l => l[0x150] = 0);
        var side = Vector3.Normalize(After(data, 12, camera).First() is var q ? q.TopRight - q.TopLeft : default);
        Matrix4x4.Invert(camera, out var view);
        Assert.Equal(0, Vector3.Distance(Vector3.Transform(Vector3.UnitX, view), side), 3);
    }

    /// <summary>Drawings in a row: by default they take turns, when loose they hand the light over to each other. The additive ones keep the total the same, the covering ones stay whole until the next is there.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public void Pictures_in_a_row_can_melt_into_each_other(int blend)
    {
        var data = One("17", 40, l =>
        {
            (l[0x150], l[0x151]) = ((byte)(blend << 1), 2);
            foreach (var (at, name) in new[] { (0x204, "primo"), (0x22C, "dopo") }) { Array.Clear(l, at, 0x20); Encoding.ASCII.GetBytes(name).CopyTo(l, at); Put(l, at + 0x20, 8); }
            for (int k = 0; k < 4; k++) l[0x30 + k * 0x44 + 0x27] = 200;
        });
        EffectQuad[] At(int step, bool melts)
        {
            var play = new EffectPlay(EffectFile.Parse(data), default, 1, new Random(1)) { Dissolves = melts };
            for (int i = 0; i < step; i++) play.Step();
            return play.Quads().ToArray();
        }
        for (int step = 1; step < 8; step++) Assert.Equal(("primo", 200), (At(step, false).Single().Picture, At(step, false).Single().A));
        Assert.Equal("primo", At(1, true).Single().Picture);
        for (int step = 2; step < 8; step++)
        {
            var both = At(step, true);
            Assert.Equal(new[] { "primo", "dopo" }, both.Select(q => q.Picture));
            if (blend == 1) Assert.InRange(both.Sum(q => q.A), 199, 201); else Assert.Equal(200, both.Max(q => q.A));
        }
        Assert.True(At(7, true)[1].A > At(3, true)[1].A);
    }

    [Theory]
    [InlineData("star03_02_53", "star03_02")]
    [InlineData("star03_02_35", "star03_02")]
    [InlineData("star03_53_1", "star03_53_1")]
    public void A_mark_at_the_end_of_a_picture_is_not_its_name(string written, string opened)
    {
        var data = One("17", 10, l => Encoding.ASCII.GetBytes(written).CopyTo(l, 0x204));
        Assert.Equal(opened, EffectFile.Parse(data).Layers[0].Pictures[0].Name);
    }

    [Fact]
    public void Broken_files_are_refused()
    {
        Assert.Throws<InvalidDataException>(() => EffectFile.Parse(new byte[0x400]));
        var data = One("17", 10, _ => { });
        Assert.Throws<InvalidDataException>(() => EffectFile.Parse(data.AsSpan(0, data.Length - 1)));
        Put(data, 0xA4, 7); // a layer that does not exist
        Assert.Throws<InvalidDataException>(() => EffectFile.Parse(data));
    }

    /// <summary>An effect whose tail colors the scene.</summary>
    private static EffectFile Tinted(params (int Color, int At)[] keys)
    {
        var tail = new byte[128];
        for (int i = 0; i < keys.Length; i++) { tail[i * 8] = (byte)keys[i].Color; Put(tail, i * 8 + 4, keys[i].At); }
        return EffectFile.Parse(One("17", 5, l => Key(l, 0, 0, 255, 1)).Concat(tail).ToArray());
    }

    private static float[] Reds(SceneTint tint, int steps) => Enumerable.Range(0, steps).Select(_ => { tint.Step(); return MathF.Round(tint.Color.X, 3); }).ToArray();

    [Fact]
    public void An_effect_tints_the_scene_and_lets_it_go()
    {
        var file = Tinted((0, 0), (3, 3), (3, 8), (0, 9));
        Assert.Equal(new[] { new TintKey(0, 0), new TintKey(3, 3), new TintKey(3, 8), new TintKey(0, 9) }, file.Tint);
        var tint = new SceneTint();
        tint.Begin(file);
        // three steps to get there, then one lost at each key: at the end of the curve it is still blue, and stays so
        Assert.Equal(new[] { 0.37f, 0.24f, 0.11f, 0.11f, 0.11f }, Reds(tint, 5));
        Assert.Equal(0.11f, Reds(tint, 5)[^1]);
        tint.Leave();
        var going = Reds(tint, 9);
        Assert.Equal(new[] { 0.149f, 0.188f, 0.227f }, going[..3]);
        Assert.Equal(0.461f, going[8]);
        Assert.Equal(SceneTint.Still.X, Reds(tint, 1)[0]);
    }

    [Fact]
    public void Only_the_first_curve_of_an_action_counts()
    {
        var tint = new SceneTint();
        tint.Begin(Tinted((0, 0), (0, 0), (0, 0), (0, 0))); // without timings it is not a curve
        tint.Begin(Tinted((0, 0), (1, 4), (1, 6), (1, 9)));
        tint.Begin(Tinted((0, 0), (2, 4), (2, 6), (2, 9)));
        Reds(tint, 30);
        Assert.Equal(SceneTint.Colors[1], tint.Color, new Close());
        tint.Leave(); // still for more than ten steps: it goes back at once
        tint.Step();
        Assert.Equal(SceneTint.Still, tint.Color);
        Assert.Empty(EffectFile.Parse(One("17", 5, l => Key(l, 0, 0, 255, 1))).Tint);
    }

    /// <summary>At a quarter turn the game has zero, not almost zero: otherwise a spark starts from the wrong side (0x00407FC0, seen in G_zan04).</summary>
    [Theory]
    [InlineData(90, 1, 0)]
    [InlineData(-90, -1, 0)]
    [InlineData(180, 0, -1)]
    [InlineData(-180, 0, -1)]
    [InlineData(0, 0, 1)]
    public void A_quarter_turn_is_exact(float degrees, float sin, float cos) => Assert.Equal((sin, cos), EffectPlay.Circle(degrees));

    private sealed class Close : System.Collections.Generic.IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 1e-4f;
        public int GetHashCode(Vector3 v) => 0;
    }
}
