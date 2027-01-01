using System;
using System.Buffers.Binary;
using System.Linq;
using System.Numerics;
using Burroughs.Field;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Made-up numbers: the real ones are in the player's own dump.</summary>
public class PlumeTests
{
    private static Func<float> Dice(int seed = 1) { var r = new Random(seed); return r.NextSingle; }

    [Fact]
    public void A_sheet_is_read_where_the_editor_says()
    {
        var file = new byte[PlumeSheet.Size];
        void F(int at, float v) => BinaryPrimitives.WriteSingleLittleEndian(file.AsSpan(at), v);
        void I(int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(at), v);
        Assert.Null(PlumeSheet.Read(file)); // a kind that is not on the maps
        I(0x80, 1); I(0x88, 0x90); I(0x120, 0x150); I(0x154, 1); I(0x160, 0x2C); I(0x164, 0xF0); I(0x170, 0x120); I(0x174, 4);
        I(0x15C, 9); F(0xEC, 1); F(0xF0, 2); I(0x270, 8);
        I(0x1A0, 3); F(0x1A4, 0.5f); I(0x234, 16); file[0x239] = 1;
        file[0x1AC] = 10; file[0x1AD] = 20; file[0x1AE] = 30; I(0x1CC, 200); I(0x1D0, 2);
        F(0x1E0, 7); F(0x244, 60); F(0x24C, 80); I(0x254, 120); F(0x258, 25);
        var s = PlumeSheet.Read(file)!;
        Assert.Equal((PlumeKind.Atom, 16, 3, 0.5f, 8), (s.Kind, s.Life, s.Count, s.CountSpread, s.Picture));
        Assert.Equal(((byte)10, (byte)20, (byte)30), s.Young);
        Assert.Equal((true, true, 200, 14f, 120f, 160f, 120, 50f), (s.Running, s.Glows, s.Alpha, s.Scale.From, s.Radius.From, s.Radius.To, s.Settles, s.Speed.From)); // the node doubles the sizes
    }

    [Fact]
    public void Smoke_rises_grows_and_fades()
    {
        var sheet = new PlumeSheet(PlumeKind.Smoke, 10, 1, 0, 7) { Alpha = 100, Appears = 0.2f, Fades = 0.5f, Scale = new(10, 20, 0), Speed = new(5, 0, 0), Pull = 1, SwaySpeed = new(0, 0, 0) };
        var plume = new Plume(sheet, new(100, 50, 0), Dice());
        plume.Step();
        Assert.Equal((new Vector3(100, 50, 0), 10f, (byte)0), (plume.Seen[0].At, plume.Seen[0].Size, plume.Seen[0].A));
        plume.Step(); // the first step of the one that was already there: 5 - 1
        Assert.Equal((2, 54f, 11f, (byte)50), (plume.Seen.Count, plume.Seen[0].At.Y, plume.Seen[0].Size, plume.Seen[0].A));
        for (int i = 0; i < 30; i++) plume.Step();
        Assert.Equal(10, plume.Seen.Count);
        Assert.Contains(plume.Seen, m => m.A == 100);
    }

    /// <summary>0x002D065C: whoever reaches the edge of the sphere bounces, and never goes outside.</summary>
    [Fact]
    public void Flies_never_leave_their_sphere()
    {
        var sheet = new PlumeSheet(PlumeKind.Atom, 40, 1, 0.3f, 8) { Running = true, Alpha = 255, Appears = 0, Fades = 1, Scale = new(5, 5, 0), Radius = new(60, 80, 0), Settles = 20, Speed = new(25, 0, 0.3f) };
        var plume = new Plume(sheet, new(0, 100, 0), Dice(4));
        plume.Step();
        Assert.NotEmpty(plume.Seen); // the first time there are already a few
        float most = 0;
        for (int i = 0; i < 500; i++) { plume.Step(); most = Math.Max(most, plume.Seen.Max(m => (m.At - new Vector3(0, 100, 0)).Length())); }
        Assert.InRange(most, 60, 95);
    }
}
