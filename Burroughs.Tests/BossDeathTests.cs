using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using Burroughs.Events;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class BossDeathTests
{
    private static byte[] Shorts(int size, params (int At, short Value)[] values)
    {
        var row = new byte[size];
        foreach (var (at, value) in values) BitConverter.GetBytes(value).CopyTo(row, at);
        return row;
    }

    private static byte[] File(params byte[][] rows)
    {
        var times = Shorts(28, (0, 3), (2, 4), (4, 6), (6, 2), (0xA, 0), (0xC, 2), (0xE, 5), (0x12, 1), (0x14, 3), (0x16, 4), (0x18, 7));
        var names = new byte[40];
        names[0] = 1; names[20] = 2;
        Encoding.ASCII.GetBytes("lampo").CopyTo(names, 4);
        Encoding.ASCII.GetBytes("botto").CopyTo(names, 24);
        var tables = new[] { (28, times.Concat(times).ToArray()), (124, rows.SelectMany(r => r).ToArray()), (20, names) };
        var head = new byte[0x20];
        Encoding.ASCII.GetBytes("TBCR").CopyTo(head, 0);
        BitConverter.GetBytes(0x20).CopyTo(head, 4);
        BitConverter.GetBytes(3).CopyTo(head, 8);
        var body = new List<byte>();
        for (int i = 0; i < 3; i++)
        {
            BitConverter.GetBytes(body.Count).CopyTo(head, 12 + i * 4);
            body.AddRange(Encoding.ASCII.GetBytes("TBL1"));
            foreach (int n in new[] { tables[i].Item2.Length, tables[i].Item1, 16 }) body.AddRange(BitConverter.GetBytes(n));
            body.AddRange(tables[i].Item2);
        }
        return head.Concat(body).ToArray();
    }

    private static byte[] Boss(short number, short demon, short model, byte options, params (int At, short Value)[] more)
    {
        var row = Shorts(156, new (int, short)[] { (0, number), (2, demon), (4, model), (0x7C, 1), (0x84, 2), (0x8C, 1), (0x8A, -5) }.Concat(more).ToArray());
        new byte[] { options, 60, 20, 30 }.CopyTo(row, 8);
        return row;
    }

    [Fact]
    public void A_wide_demon_falls_around_its_own_point()
    {
        Assert.Equal((10, 20, 100), BossDeath.Around(0, 0, 10, 20, 100, 100)); // senza riga, a metà
        Assert.Equal((100, -30, 200), BossDeath.Around(200, 0, 100, 20, 150, 100)); // 25 punti più in là: il quadrato si allarga di 50 per tenerla intera
        Assert.Equal((-10, -10, 120), BossDeath.Around(0, 50, 0, 10, 100, 100));
    }

    [Fact]
    public void Una_riga_e_lunga_156_byte_anche_se_il_file_ne_dichiara_124()
    {
        var all = BossDeath.ReadAll(File(Boss(8, 808, 15, 7), Boss(4, 805, 15, 6, (0x1C, 3), (0x1E, -1), (0x20, 5), (0x22, 100), (0x44, 9), (0x46, 2))));
        Assert.Equal(new[] { (8, 808), (4, 805) }, all.Select(b => (b.Boss, b.Demon)));
        Assert.Equal((true, false), (all[0].Holds, all[1].Holds));
        Assert.True(Vector3.Distance(new Vector3(0.6f, 0.2f, 0.3f), all[0].Tint) < 1e-5f);
        Assert.Equal(new[] { new DeathFlash("lampo", 0, 0, 0), new DeathFlash("botto", 0, -5, 2), new DeathFlash("lampo", 0, 0, 5) }, all[0].Flashes);
        Assert.Equal(new[] { 1, 3, 4 }, all[1].Flashes.Select(f => f.Step)); // chi non aspetta ha gli altri tempi
        Assert.Equal(new Tremble(3, -1, 5 * 0.01f, 1), Assert.Single(all[1].Figure[0]));
        Assert.Equal(9, Assert.Single(all[1].View[1]).Step);
        Assert.Empty(all[1].View[0]);
    }

    [Fact]
    public void I_grandi_stanno_in_512_punti_gli_altri_in_quanto_basta()
    {
        var all = BossDeath.ReadAll(File(Boss(8, 808, 15, 7, (0x96, -120)), Boss(6, 807, 16, 7, (0x96, 66)), Boss(1, 1, 16, 7)));
        Assert.Equal((190 - 256f, -118.5f - 120 - 256, 512f), all[0].Square(39, -396, 302, 555));
        Assert.Equal((199.5f - 77, 66f - 77, 154f), all[1].Square(178, 40, 43, 103)); // il centro è scritto: il quadrato cresce da una parte sola
        Assert.Equal((10f, 0f, 100f), all[2].Square(20, 0, 80, 100));
    }

    private static List<(BossDying.Phase, int)> Until(BossDying dying, Func<BossDying, bool> enough, List<int>? sounds = null, List<string>? flashes = null)
    {
        var seen = new List<(BossDying.Phase, int)>();
        for (int i = 0; i < 1000 && !enough(dying); i++)
        {
            var (sound, flash) = dying.Step();
            if (sound != 0) sounds?.Add(sound);
            if (flash is { } f) flashes?.Add($"{f.File} {dying.Now} {dying.At}");
            seen.Add((dying.Now, dying.At));
        }
        return seen;
    }

    [Fact]
    public void Aspetta_lo_script_e_si_spezza_quando_lui_vuole()
    {
        var how = BossDeath.ReadAll(File(Boss(8, 808, 15, 7)))[0];
        var (dying, sounds, flashes) = (new BossDying(how, new[] { 10, 5, 12 }, new Random(1)), new List<int>(), new List<string>());
        var seen = Until(dying, d => d.Heeded, sounds, flashes);
        Assert.Equal(10 + 8, seen.Count); // l'entrata, e i passi da 0 a 7 dell'attesa, contati di giro in giro
        Assert.Equal((BossDying.Phase.Waits, 2), seen[^1]);
        Until(dying, d => d.At == 4 && d.Now == BossDying.Phase.Waits);
        dying.Step();
        Assert.Equal((BossDying.Phase.Waits, 0), (dying.Now, dying.At)); // nessuno l'ha lasciato andare
        dying.Let();
        seen = Until(dying, d => d.Over, sounds, flashes);
        Assert.Equal((BossDying.Phase.Leaves, 0), seen[0]);
        Assert.Equal(12 + 1, seen.Count);
        Assert.Equal(new[] { 0x106, 0x107 }, sounds);
        Assert.Equal(new[] { "lampo Waits 0", "botto Leaves 2", "lampo Leaves 5" }, flashes);
        Assert.Equal((Vector2.Zero, Vector2.Zero), (dying.Figure, dying.View));
    }

    [Fact]
    public void Chi_non_aspetta_fa_un_giro_e_se_ne_va()
    {
        var how = BossDeath.ReadAll(File(Boss(4, 805, 15, 6)))[0];
        var dying = new BossDying(how, new[] { 10, 5, 12 }, new Random(1));
        Assert.True(dying.Heeded);
        Assert.Equal(10 + 5 + 12 + 1, Until(dying, d => d.Over).Count);
    }

    [Fact]
    public void La_tinta_arriva_di_colpo_e_se_ne_va_piano()
    {
        var how = BossDeath.ReadAll(File(Boss(4, 805, 15, 6)))[0];
        var dying = new BossDying(how, new[] { 10, 5, 12 }, new Random(1));
        Until(dying, d => d.At == 2);
        Assert.Equal(0.5f, dying.Light.Y);
        var greens = Enumerable.Range(0, 5).Select(_ => { dying.Step(); return MathF.Round(dying.Light.Y, 4); }).ToArray();
        Assert.Equal(new[] { 0.425f, 0.4f, 0.35f, 0.2f, 0.2f }, greens); // 0,3 diviso 4, 3, 2, 1
        Until(dying, d => d.Now == BossDying.Phase.Leaves && d.At == 5);
        Assert.Equal(0.2f, dying.Light.Y, 4);
        dying.Step();
        Assert.Equal(0.35f, dying.Light.Y, 4);
        dying.Step();
        Assert.Equal(0.5f, dying.Light.Y, 4);
    }

    [Fact]
    public void La_telecamera_arretra_e_poi_torna()
    {
        var how = BossDeath.ReadAll(File(Boss(4, 805, 15, 6, (0xC, 6), (0xE, 1), (0x10, 2), (0x12, -4), (0x14, 3), (0x16, 2), (0x18, 8), (0x1A, 2))))[0];
        var dying = new BossDying(how, new[] { 1, 1, 12 }, new Random(1));
        Until(dying, d => d.Now == BossDying.Phase.Leaves);
        Assert.Equal(0, dying.Back);
        var far = Enumerable.Range(0, 10).Select(_ => { dying.Step(); return dying.Back; }).ToArray();
        Assert.Equal(new float[] { 0, 3, 6, 8, 10, 10, 10, 10, 5, 0 }, far);
    }

    [Fact]
    public void Un_tremolio_sta_fra_meta_e_tutto_e_poi_si_spegne()
    {
        var one = new Trembler(new Random(3));
        one.Start(new Tremble(0, 8, 0.2f, 1));
        var seen = Enumerable.Range(0, 9).Select(_ => { one.Step(); return one.At; }).ToArray();
        Assert.All(seen[..5], p => Assert.True(Math.Abs(p.X) is >= 0.0999f and <= 0.2001f && Math.Abs(p.Y) is >= 0.4999f and <= 1.0001f));
        for (int i = 1; i < 5; i++) Assert.True(seen[i].X * seen[i - 1].X > 0 || seen[i].Y * seen[i - 1].Y > 0); // uno dei due non cambia lato
        Assert.True(Math.Abs(seen[7].Y) <= 0.2501f);
        Assert.Equal(Vector2.Zero, seen[8]);
        one.Start(new Tremble(0, -1, 0.1f, 0.1f));
        for (int i = 0; i < 500; i++) one.Step();
        Assert.NotEqual(Vector2.Zero, one.At);
    }

    private sealed class Bed : IDeathbed
    {
        public List<string> Said { get; } = new();
        public int Waits { get; set; } = 2;
        public bool Dies(int demon, int boss) { Said.Add($"muore {demon} {boss}"); return Waits-- <= 0; }
        public void Lets() { Said.Add("via"); Over = true; }
        public bool Over { get; private set; }
    }

    private static (Op, ushort, uint) I(Op op, int operand = 0) => (op, (ushort)operand, 0);

    [Fact]
    public void Lo_script_chiede_la_morte_aspetta_e_la_lascia_finire()
    {
        var bed = new Bed();
        IEnumerable<(Op, ushort, uint)> Call(int command, params int[] with) => with.Reverse().Select(v => I(Op.PushIS, v)).Append(I(Op.Comm, command));
        var program = Call(0x249, 8, 808).Concat(Call(0x24A)).Concat(Call(0x24B)).Append(I(Op.End)).ToArray();
        var stage = new EventStage { Battle = new BattleCues { Deathbed = bed } };
        var script = new Script(Flw0File.Parse(Fake.Flw0("prova", new[] { program.Length }, program)), "prova", stage, new Shared(), new Dictionary<int, int> { [0x249] = 2, [0x24A] = 0, [0x24B] = 0 });
        for (int i = 0; i < 20 && script.Step(); i++) stage.Tick();
        Assert.Equal(new[] { "muore 808 8", "muore 808 8", "muore 808 8", "via" }, bed.Said);
    }

    [Fact]
    public void Il_velo_del_colpo_sale_e_se_ne_va()
    {
        var cues = new BattleCues();
        var stage = new EventStage { Battle = cues };
        cues.Blink(2, 0.75f);
        var seen = Enumerable.Range(0, 5).Select(_ => { stage.Tick(); return MathF.Round(cues.Veil, 3); }).ToArray();
        Assert.Equal(new[] { 0.375f, 0.75f, 0.375f, 0, 0 }, seen);
    }
}
