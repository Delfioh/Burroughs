using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Burroughs.Events;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Negotiations: commands, tallies and windows, with made-up tables, lines and demons.</summary>
public class ParleyTests
{
    private static readonly Dictionary<int, int> Takes = new()
    {
        [0x001] = 1, [0x003] = 1, [0x005] = 1, [0x040] = 1, [0x041] = 0, [0x042] = 2, [0x103] = 1, [0x106] = 1, [0x111] = 1, [0x112] = 2, [0x11C] = 2, [0x11D] = 1, [0x11F] = 1, [0x127] = 1, [0x213] = 1, [0x10A] = 1, [0x10C] = 1, [0x217] = 2, [0x218] = 2, [0x23C] = 1, [0x13A] = 2, [0x126] = 3, [0x12E] = 2,
        [0x12F] = 1, [0x131] = 1, [0x132] = 1, [0x133] = 2, [0x134] = 0, [0x135] = 3, [0x13F] = 2, [0x140] = 3, [0x141] = 3, [0x144] = 1, [0x149] = 1, [0x203] = 3, [0x11A] = 2, [0x207] = 1, [0x251] = 1, [0x26A] = 1, [0x26B] = 1,
    };

    private static (Op, ushort, uint) I(Op op, int operand = 0) => (op, (ushort)operand, 0);
    private static IEnumerable<(Op, ushort, uint)> Call(int command, params int[] with) => with.Reverse().Select(v => I(Op.PushIS, v)).Append(I(Op.Comm, command));
    /// <summary>Calls and puts the answer in the common variable number <paramref name="to"/>.</summary>
    private static IEnumerable<(Op, ushort, uint)> Ask(int to, int command, params int[] with) => Call(command, with).Append(I(Op.PushReg)).Append(I(Op.PopIX, to));

    private static byte[] Words(params int[] all) => all.SelectMany(n => BitConverter.GetBytes((ushort)n)).ToArray();

    private static byte[] Text(params byte[][] rows)
    {
        var body = rows.Select(r => r.Concat(new byte[] { 0xFF, 0xFF }).ToArray()).ToArray();
        var d = new List<byte>(new byte[0x20]);
        int at = 0x20 + rows.Length * 16;
        for (int i = 0; i < rows.Length; i++) { foreach (int n in new[] { i, body[i].Length, at, 0 }) d.AddRange(BitConverter.GetBytes(n)); at += body[i].Length; }
        foreach (var b in body) d.AddRange(b);
        var all = d.ToArray();
        "MSG2"u8.CopyTo(all.AsSpan(4));
        BitConverter.GetBytes(rows.Length).CopyTo(all, 0x10);
        BitConverter.GetBytes(0x20).CopyTo(all, 0x14);
        return all;
    }

    private static byte[] Say(string s) => Encoding.ASCII.GetBytes(s);
    private static byte[] Code(int code, params int[] with) => new byte[] { 0xF8, (byte)code }.Concat(Words(with)).ToArray();

    /// <summary>Four demons: 1 can be recruited, 2 cannot, 3 is asked in exchange for 1, 4 does not show itself up close.</summary>
    private static ParleySheet[] Sheets() => ParleySheet.ReadAll(TbcrFile.Parse(Fake.Tbcr(
        (148, Enumerable.Range(0, 5).SelectMany(i => { var r = new byte[148]; (r[2], r[0x30], r[0x31]) = ((byte)(10 + i), 1, 2); return r; }).ToArray()),
        (168, Enumerable.Range(0, 5).SelectMany(i =>
        {
            var r = new byte[168];
            r[2] = (byte)(i * 3);
            BitConverter.GetBytes((ushort)(i switch { 1 => 1 << 5, 3 => 1 << 10, _ => 0 })).CopyTo(r, 0x16);
            if (i == 1) (r[0x58], r[0x64], r[0x82]) = (7, 9, 3);
            if (i == 4) r[0xA5] = 2;
            return r;
        }).ToArray()))));

    private static ParleyTables Tables()
    {
        var all = Enumerable.Range(0, 18).Select(_ => (2, Words(0))).ToArray();
        all[6] = (2, Words(1, 0, 1, 0, 0, 0, 0, 0));
        all[7] = (2, Words(30, 1000, 10, 1000, 5, 5, 5, 5));
        all[8] = (2, Words(50, 1, 51, 2, 52, 2));
        all[10] = (2, Words(0, 40, 60));
        all[13] = (2, Words(16, 33, 51));
        all[14] = (2, Words(0, 1, 2, 3, 4, 5, 10, 11, 12, 13, 14, 15));
        return ParleyTables.Read(TbcrFile.Parse(Fake.Tbcr(all)));
    }

    private static byte[] Topics()
    {
        byte[] Row(int question, bool valid, int needs)
        {
            var r = new byte[ParleyTopics.RowSize];
            for (int i = 0; i < 58; i++) BitConverter.GetBytes((ushort)(question + i)).CopyTo(r, i * 2);
            BitConverter.GetBytes(valid ? 1 : 0).CopyTo(r, 0x74);
            BitConverter.GetBytes(needs).CopyTo(r, 0x78);
            return r;
        }
        return Fake.Tbcr((120, Row(100, true, 0).Concat(Row(200, false, 0)).Concat(Row(300, true, 77)).ToArray())); // the file declares 120, the rows are 124 long
    }

    private sealed class World : IParley
    {
        public Queue<int> Rolls = new();
        public int Purse = 100;
        public ParleyHero Flynn = new(9, 40, 50, 8, 20);
        public int Target => 0;
        public ParleyHero Hero => Flynn;
        public int Macca => Purse;
        public int UpTo(int last) => Rolls.Count > 0 ? Math.Min(last, Rolls.Dequeue()) : 0;
        public int Between(int a, int b) => a;
        public int DemonOf(int foe) => 1;
        public int Crowd(int foe) => 0;
        public bool Ails(int foe, int ailment) => false;
        public void Ail(int foe, int ailment, bool on) { }
        public void Leaves(int foe) { }
        public void AllLeave() { }
        public readonly List<(int Foe, int Turns)> Idle = new();
        public void Distract(int foe, int turns) => Idle.Add((foe, turns));
        public int Summoned;
        public int Summon(int demon) { Summoned++; return -1; }
        public int Companion(int foe) => -1;
        public void Pay(int macca) => Purse += macca;
        public int Count(int item) => 0;
        public void Give(int item, int many) { }
        public void Lose(int hp, int mp) => Flynn = Flynn with { Hp = Flynn.Hp - hp, Mp = Flynn.Mp - mp };
        public void Heal(int hpPercent, int mpPercent, bool all, bool cures) => Healed.Add((hpPercent, mpPercent, all, cures));
        public readonly List<(int Hp, int Mp, bool All, bool Cures)> Healed = new();
        public void Cure() { }
        public bool Room(int many) => true;
        public int Member(int demon) => -1;
        public int DemonAt(int member) => -1;
        public int Recruit(int demon) => 0;
        public void Enter(int member) { }
        public int Tribute(int but) => but + 100;
        public int Teach(int member) => member + 40;
        public int Struck(int foe) => foe + 3;
        public readonly List<(int Foe, int Item, int Macca)> Owed = new();
        public void Owe(int foe, int item, int macca) => Owed.Add((foe, item, macca));
        public readonly List<int> Slain = new();
        public void Slay(int member) => Slain.Add(member);
        public void Grow(int member, int points) { }
        public void Earn(int experience) { }
    }

    private static (EventStage Stage, World World) Meet(params byte[][] lines)
    {
        var files = new Dictionary<string, byte[]> { ["TalkSystem.mbm"] = Text(Say("il gioco"), Say("si").Concat(Code(1)).Concat(Say("no")).ToArray()), ["TalkToneYoung.mbm"] = Text(lines.Length > 0 ? lines : new[] { Say("ciao") }), ["ToneYoung.tbb"] = Topics() };
        var world = new World();
        var parley = new Negotiation(Tables(), Sheets(), files.GetValueOrDefault) { DemonName = d => $"demone {d}", RaceName = r => $"razza {r}", ItemName = i => $"oggetto {i}", SkillName = s => $"abilità {s}" };
        parley.Begin(ParleyKind.Scout, world);
        return (new EventStage { Parley = parley }, world);
    }

    private static int[] Run(EventStage stage, IEnumerable<(Op, ushort, uint)> program, Action? each = null)
    {
        var shared = new Shared();
        var script = new Script(Flw0File.Parse(Fake.Flw0("talk", program.Append(I(Op.End)).ToArray())), "talk", stage, shared, Takes);
        for (int i = 0; i < 500; i++)
        {
            bool more = script.Step();
            stage.Tick();
            if (!more) { Assert.Empty(stage.Unknown); return shared.Whole; }
            each?.Invoke();
        }
        throw new InvalidOperationException("It does not end.");
    }

    [Theory]
    [InlineData(0x11D, new[] { 1 }, 0, 1)]        // it lets itself be recruited
    [InlineData(0x10C, new[] { 2 }, 0, 42)]
    [InlineData(0x23C, new[] { 0 }, 0, 3)]
    [InlineData(0x213, new[] { 5 }, 0, 105)]      // the battle knows who can be asked for
    [InlineData(0x11D, new[] { 2 }, 0, 0)]
    [InlineData(0x251, new[] { 1 }, 0, 0)]        // zero: it steps forward
    [InlineData(0x251, new[] { 4 }, 0, 1)]
    [InlineData(0x11F, new[] { 1 }, 0, 3)]        // 3 is level 9, like Flynn
    [InlineData(0x11F, new[] { 2 }, 0, -1)]
    [InlineData(0x12E, new[] { 0, 0 }, 74, 1)]    // 30 and 10: three times out of four the first
    [InlineData(0x12E, new[] { 0, 0 }, 75, 3)]
    [InlineData(0x12E, new[] { 1, 0 }, 0, -1)]
    [InlineData(0x12F, new[] { 2 }, 1, 52)]
    [InlineData(0x131, new[] { 1 }, 39, 2)]       // a zero weight is skipped
    [InlineData(0x131, new[] { 1 }, 40, 3)]
    [InlineData(0x132, new[] { 0 }, 0, 16)]
    [InlineData(0x132, new[] { 2 }, 0, 33)]
    [InlineData(0x132, new[] { 99 }, 0, 51)]
    [InlineData(0x133, new[] { 1, 4 }, 0, 14)]
    [InlineData(0x135, new[] { 0, 0, 3 }, 0, 103)]
    [InlineData(0x135, new[] { 0, 1, 1 }, 0, 105)] // the first answer begins after the four fields of the question
    [InlineData(0x135, new[] { 2, 3, 0 }, 0, 340)]
    [InlineData(0x13F, new[] { 20, 100 }, 19, 1)]
    [InlineData(0x13F, new[] { 20, 100 }, 20, 0)]
    [InlineData(0x13F, new[] { 100, 100 }, 100, 1)]
    [InlineData(0x140, new[] { 200, 80, 120 }, 0, 159)] // 0.8 in thousandths of 1024 loses something
    [InlineData(0x141, new[] { 5, 5, 9 }, 0, 1)]
    [InlineData(0x141, new[] { 10, 5, 9 }, 0, 0)]
    public void Every_command_answers_as_the_game_does(int command, int[] with, int roll, int answer)
    {
        var (stage, world) = Meet();
        world.Rolls.Enqueue(roll);
        Assert.Equal(answer, Run(stage, Ask(0, command, with))[0]);
    }

    [Fact]
    public void A_topic_does_not_come_back_and_some_wait_for_the_story()
    {
        var (stage, world) = Meet();
        world.Rolls = new(new[] { 9, 9 });
        var seen = Run(stage, Ask(0, 0x134).Concat(Ask(1, 0x134)));
        Assert.Equal((0, -1), (seen[0], seen[1])); // the second does not count, the third wants flag 77
        stage.Flags.Add(77);
        Assert.Equal(2, Run(stage, Ask(0, 0x134))[0]);
    }

    [Fact]
    public void Lines_contain_names_and_figures_of_the_moment()
    {
        var (stage, _) = Meet(Code(0x73, 1).Concat(Say(" ")).Concat(Code(0x75, 1)).Concat(Say(" ")).Concat(Code(0x78, 1)).Concat(Say(" ")).Concat(Code(0x72, 1)).ToArray());
        string text = "", who = "";
        Run(stage, Call(0x042, 8, 1).Concat(Call(0x042, 16, 5)).Concat(Call(0x042, 24, 95)).Concat(Call(0x042, 0, 7)).Concat(Call(0x003, 0)), () =>
        {
            if (stage.Message is { Written: true } m) { (text, who) = (m.Page.Text, m.Page.Speaker); stage.Press(); }
        });
        Assert.Equal(("demone 1 razza 5 95 oggetto 7", "demone 1"), (text, who));
    }

    [Fact]
    public void The_window_may_stay_open_between_two_lines()
    {
        (float Least, int Steps) Two(int keeps)
        {
            var (stage, _) = Meet(Say("uno"), Say("due"));
            float least = 1;
            int steps = 0;
            bool open = false;
            Run(stage, Call(0x040, keeps).Concat(Call(0x003, 0)).Concat(Call(0x003, 1)).Concat(Call(0x041)), () =>
            {
                steps++;
                if (stage.Message is { Written: true } m) { open |= m.Page.Text == "uno"; if (m.Page.Text == "due") open = false; stage.Press(); }
                if (open) least = Math.Min(least, stage.Message?.Alpha ?? 0);
            });
            Assert.Null(stage.Message);
            return (least, steps);
        }
        Assert.Equal(1, Two(1).Least);
        Assert.True(Two(0).Least < 1);
        Assert.True(Two(1).Steps < Two(0).Steps);
    }

    [Fact]
    public void The_game_narrates_and_offers_choices_with_its_own_sentences()
    {
        var (stage, _) = Meet();
        bool told = false;
        string[] options = Array.Empty<string>();
        var seen = Run(stage, Call(0x144, 0).Concat(Ask(0, 0x149, 1)), () =>
        {
            if (stage.Message is { Written: true } m) { told = m.Narrates && m.Page.Text == "il gioco"; stage.Press(); }
            if (stage.Choice is { } c) { options = c.Options.ToArray(); if (c.Chosen == 0) stage.Move(1); stage.Press(); }
        });
        Assert.True(told);
        Assert.Equal(new[] { "si", "no" }, options);
        Assert.Equal(1, seen[0]);
    }

    [Fact]
    public void Whoever_negotiates_does_not_die_and_trust_has_a_limit()
    {
        var (stage, world) = Meet();
        var seen = Run(stage, Call(0x103, 500).Concat(Call(0x106, 500)).Concat(Call(0x112, 1, 9000)).Concat(Call(0x112, 1, 9000)).Concat(Ask(0, 0x111, 1)).Concat(Call(0x207, 30))
            .Concat(Call(0x203, 0, 2, 3)).Concat(Call(0x203, 0, 2, 1)).Concat(Ask(1, 0x11A, 0, 2)).Concat(Call(0x26B, 1)).Concat(Ask(2, 0x26A, 1)).Concat(Call(0x126, 2, 3, 1)));
        Assert.Equal((1, 0, 130), (world.Flynn.Hp, world.Flynn.Mp, world.Purse));
        Assert.Equal(new[] { 9999, 4, 1 }, seen.Take(3));
        Assert.Equal(new ParleyEnd(true, ParleyCost.HalfIcon, 1), stage.Parley!.End);
        stage.Parley.Forget();
        Assert.Equal((9999, 0), (Run(stage, Ask(0, 0x111, 1))[0], Run(stage, Ask(0, 0x11A, 0, 2))[0])); // tiredness passes, trust does not
    }

    /// <summary>0x003001E8 and 0x003002DC: Chitchat takes turns away; the card of an App does not make anyone arrive.</summary>
    [Fact]
    public void Small_talk_wastes_the_foes_turns()
    {
        var (stage, world) = Meet();
        var seen = Run(stage, Call(0x11C, 0, 2).Concat(Call(0x13A, 58, 20)).Concat(Ask(0, 0x127, 58)));
        Assert.Equal(new[] { (0, 2) }, world.Idle);
        Assert.Equal((0, 0), (world.Summoned, seen[0]));
    }

    /// <summary>0x002176EC, 0x0031F4E8, 0x003235B4: the life of an ally, and the gifts the enemy keeps in mind.</summary>
    [Fact]
    public void The_foe_takes_a_life_and_remembers_the_gifts()
    {
        var (stage, world) = Meet(Code(0x77, 1).Concat(Say("!")).ToArray());
        string text = "";
        Run(stage, Call(0x10A, 4).Concat(Call(0x217, 0, 7)).Concat(Call(0x218, 0, 90)).Concat(Call(0x042, 20, 3)).Concat(Call(0x003, 0)), () =>
        {
            if (stage.Message is { Written: true } m) { text = m.Page.Text; stage.Press(); }
        });
        Assert.Equal(4, Assert.Single(world.Slain));
        Assert.Equal(new[] { (0, 7, 0), (0, 0, 90) }, world.Owed);
        Assert.Equal("abilità 3!", text);
    }
}
