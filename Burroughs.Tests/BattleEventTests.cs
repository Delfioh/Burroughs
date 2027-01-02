using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>The scripts that step into battle, with made-up programs, lines and enemies.</summary>
public class BattleEventTests
{
    private static readonly Dictionary<int, int> Takes = new()
    {
        [0x00C] = 1, [0x0C4] = 1, [0x030] = 0, [0x275] = 0, [0x0D6] = 1, [0x045] = 3, [0x078] = 4, [0x079] = 0, [0x254] = 0, [0x001] = 1, [0x038] = 2, [0x051] = 1, [0x146] = 1, [0x147] = 0, [0x195] = 1, [0x1A5] = 2, [0x1FE] = 0, [0x21A] = 1, [0x21B] = 1, [0x21C] = 1, [0x236] = 1, [0x238] = 1, [0x260] = 1,
        [0x07A] = 2, [0x0CF] = 3, [0x0D0] = 1, [0x102] = 0, [0x103] = 1, [0x104] = 0, [0x106] = 1, [0x139] = 1, [0x21D] = 0, [0x21E] = 0, [0x21F] = 1, [0x220] = 3, [0x221] = 3, [0x223] = 2, [0x224] = 2, [0x225] = 3, [0x227] = 2, [0x228] = 2, [0x229] = 3,
        [0x25D] = 0, [0x241] = 0, [0x242] = 0, [0x245] = 1, [0x01B] = 0, [0x0A7] = 1, [0x0BD] = 1, [0x0BE] = 1, [0x0BC] = 0, [0x22C] = 1, [0x22E] = 1, [0x231] = 1, [0x239] = 1, [0x23C] = 1, [0x243] = 0, [0x246] = 1, [0x247] = 3, [0x24F] = 0,
    };

    private static (Op, ushort, uint) I(Op op, int operand = 0) => (op, (ushort)operand, 0);

    private static IEnumerable<(Op, ushort, uint)> Call(int command, params int[] with) => with.Reverse().SelectMany(v => v < 0 ? new[] { I(Op.PushIS, -v), I(Op.Minus) } : new[] { I(Op.PushIS, v) }).Append(I(Op.Comm, command));

    /// <summary>Raises the flag only if the command answered yes.</summary>
    private static IEnumerable<(Op, ushort, uint)> Flag(int flag, int command, params int[] with) =>
        Call(command, with).Concat(new[] { I(Op.PushReg), I(Op.PopLIX, 1), I(Op.PushLIX, 1), I(Op.If, 0) }).Concat(Call(0x001, flag));

    private static int Run(EventStage stage, IEnumerable<(Op, ushort, uint)> program, Action<int>? each = null)
    {
        var script = new Script(Flw0File.Parse(Fake.Flw0("prova", new[] { program.Count() }, program.Append(I(Op.End)).ToArray())), "prova", stage, new Shared(), Takes);
        for (int i = 1; i < 500; i++)
        {
            bool more = script.Step();
            stage.Tick();
            if (!more) return i;
            each?.Invoke(i);
        }
        throw new InvalidOperationException("It does not end.");
    }

    [Fact]
    public void An_encounter_can_have_another_behind_it()
    {
        var row = new byte[96];
        row[20] = 5;
        Assert.Equal(0, Formation.ReadEvent(2, row).Next);
        row[0x40] = 3;
        Assert.Equal(3, Formation.ReadEvent(2, row).Next);
    }

    [Fact]
    public void A_battle_requested_with_its_sequel_says_so_and_one_without_clears_it()
    {
        int now = 0;
        NextEvent? then = null;
        var stage = new EventStage { Duel = n => now = n, Sequel = n => then = n };
        Run(stage, Call(0x045, 2, 27, 1));
        Assert.Equal((2, 27, 1), (now, then!.Event, then.Procedure));
        Assert.Equal(EventStage.Footing.Here, stage.After);
        Run(stage, Call(0x0D6, 311));
        Assert.Equal((311, (NextEvent?)null), (now, then));
        Assert.Equal(EventStage.Footing.OutsideUnlessWon, stage.After); // 0x002EB634
        Run(stage, Call(0x0CF, 13, 77, 1)); // the same ones, going through the map
        Assert.Equal((13, 77, 1), (now, then!.Event, then.Procedure));
        Run(stage, Call(0x0D0, 1));
        Assert.Equal((1, (NextEvent?)null), (now, then));
        Assert.Equal(EventStage.Footing.Outside, stage.After); // 0x002EB59C
    }

    /// <summary>0x001ED32C: the white flash lasts twenty-one steps, at most at eight tenths, and then nothing is left.</summary>
    [Fact]
    public void The_white_flash_passes_and_goes_away()
    {
        var stage = new EventStage();
        var seen = new List<float>();
        int steps = Run(stage, Call(0x01B), _ => { if (stage.Veil == true) seen.Add(stage.VeilAlpha); });
        Assert.InRange(steps, 21, 23);
        Assert.Equal(0.8f, seen.Max(), 0.001f);
        Assert.Null(stage.Veil);
        Run(stage, Call(0x0A7, 5));
        Assert.NotNull(stage.Streaks);
        for (int i = 0; i < 5; i++) stage.Tick();
        Assert.Null(stage.Streaks);
    }

    /// <summary>0x003CD430: behind the barrier every hit takes one off an enemy, and off ours the usual; once it falls, everything comes back.</summary>
    [Fact]
    public void Behind_the_barrier_every_hit_is_worth_one()
    {
        static Fighter One(bool enemy) => new() { Enemy = enemy, Hp = 500, MaxHp = 500, Stats = new[] { 50, 50, 50, 50, 50 }, Strike = new Strike(0, 1, 1, 100, 60, 50) };
        static int Lost(bool enemy, bool warded)
        {
            var (who, on) = (One(!enemy), One(enemy));
            new BattleRules(new GameRandom(3), BattleNumbers.Guess) { Steady = true, Warded = warded }.Perform(who, null, new[] { on });
            return 500 - on.Hp;
        }
        Assert.Equal(1, Lost(enemy: true, warded: true));
        Assert.True(Lost(enemy: true, warded: false) > 1);
        Assert.Equal(Lost(enemy: false, warded: false), Lost(enemy: false, warded: true));
        bool up = false;
        Run(new EventStage { Battle = new BattleCues { Wards = b => up = b } }, Call(0x245, 1));
        Assert.True(up);
    }

    /// <summary>0x00327D24: once Xi Wangmu's barrier has fallen, the turn starts again whole.</summary>
    [Fact]
    public void When_the_scene_opens_the_camera_returns_to_the_front()
    {
        int times = 0;
        Run(new EventStage { Battle = new BattleCues { Fronts = () => times++ } }, Call(0x23C, 0));
        Assert.Equal(0, times);
        Run(new EventStage { Battle = new BattleCues { Fronts = () => times++ } }, Call(0x24F));
        Assert.Equal(1, times);
    }

    [Fact]
    public void A_script_can_restart_the_turn()
    {
        int times = 0;
        Run(new EventStage { Battle = new BattleCues { Renews = () => times++ } }, Call(0x25D));
        Assert.Equal(1, times);
    }

    /// <summary>A command counts for the procedure that asks for it, not for the whole script: encounter 24 has an entrance that nobody calls, and its enemy must not wait for it.</summary>
    [Fact]
    public void An_entrance_counts_only_in_the_procedure_that_asks_for_it()
    {
        var script = Flw0File.Parse(Fake.Flw0("enters", Call(0x241).Append(I(Op.End)).ToArray()));
        Assert.True(script.Calls("enters", 0x241));
        Assert.False(script.Calls("enters", 0x242));
        Assert.False(script.Calls("ends", 0x241));
    }

    /// <summary>0x0030B828: the story Hordes speak in chorus, and the script waits until it has been read.</summary>
    [Fact]
    public void A_horde_speaks_in_chorus_in_the_story_too()
    {
        var stage = new EventStage { Lines = new Dictionary<int, DialoguePage[]> { [1] = new[] { new DialoguePage("", "a\nb\nc\nd\ne", 0) } }, Battle = new BattleCues { Standing = () => 50 } };
        var script = new Script(Flw0File.Parse(Fake.Flw0("prova", new[] { 3 }, Call(0x235, 1).Append(I(Op.End)).ToArray())), "prova", stage, new Shared(), new Dictionary<int, int> { [0x235] = 1 });
        Assert.True(script.Step());
        Assert.NotNull(stage.Message);
        Assert.False(stage.Message!.Narrates);
        // Halfway four of them speak, each a line of its own in a place of its own; the first and the last are never missing.
        var voices = stage.Message.Choir!;
        Assert.Equal(4, voices.Select(v => v.Line).Distinct().Count());
        Assert.Equal(4, voices.Select(v => v.Place).Distinct().Count());
        Assert.Contains(0, voices.Select(v => v.Line));
        Assert.Contains(4, voices.Select(v => v.Line));
        // The first never waits (0x0028E93C). The speech bubble is big after four steps, is fully visible after eight, and at the ninth there is the text.
        Assert.Equal(0, voices[0].Late);
        for (int i = 0; i < 4; i++) { stage.Tick(); script.Step(); }
        Assert.Equal((1, 0.5f), (stage.Message.Grown(voices[0]), stage.Message.Heard(voices[0])));
        for (int i = 4; i < Choir.Latest + Choir.Comes; i++) { stage.Tick(); script.Step(); }
        Assert.True(stage.Message.Waits);
        Assert.All(voices, v => Assert.Equal(1, stage.Message.Heard(v)));
        stage.Press();
        for (int i = 0; i < 20 && script.Step(); i++) stage.Tick();
        Assert.Null(stage.Message);
    }

    [Theory]
    [InlineData(100, 5)]
    [InlineData(70, 5)]
    [InlineData(69, 4)]
    [InlineData(40, 4)]
    [InlineData(39, 3)]
    public void The_fewer_remain_the_fewer_voices_the_choir_has(int standing, int voices) => Assert.Equal(voices, Choir.Of(Choir.Voices(standing), new Random(1)).Length);

    /// <summary>0x001F3658: between half and full strength, only one axis changes direction at a time, and in the last ten steps it dies out.</summary>
    [Fact]
    public void A_scene_shakes_and_then_stands_still()
    {
        var tremor = new SceneTremor(new Random(3));
        tremor.Start(4, 40);
        var last = System.Numerics.Vector2.Zero;
        for (int i = 0; i < 39; i++)
        {
            tremor.Tick();
            var now = tremor.Offset;
            if (i < 30) Assert.True(Math.Abs(now.X) is >= 2 and <= 4 && Math.Abs(now.Y) is >= 2 and <= 4);
            if (i > 0) Assert.True(Math.Sign(now.X) == Math.Sign(last.X) || Math.Sign(now.Y) == Math.Sign(last.Y));
            last = now;
        }
        Assert.True(last.Length() < 1);
        tremor.Tick();
        Assert.Equal(System.Numerics.Vector2.Zero, tremor.Offset);
    }

    /// <summary>0x0031C00C and 0x00324010: the script waits for the effect to end; if the file is missing, it does not wait.</summary>
    [Fact]
    public void A_battle_effect_on_stage_is_waited_for()
    {
        var shown = new List<int>();
        var stage = new EventStage { Flare = n => { shown.Add(n); return n == 4 ? 30 : 0; } };
        Run(stage, Call(0x0BD, 4));
        Assert.InRange(Run(stage, Call(0x0BE, 1)), 30, 32);
        Run(stage, Call(0x0BC));
        Assert.Equal(new[] { 4, 0 }, shown);
    }

    [Fact]
    public void Companions_are_added_once_and_one_comes_in_when_the_script_calls()
    {
        int joined = 0;
        var stage = new EventStage { Battle = new BattleCues { Joins = () => joined++ } };
        Run(stage, Call(0x078, 1, 0, 1, 0).Concat(Call(0x078, 1, 1, 0, 0)));
        Assert.Equal(new[] { 3, 5, 4 }, stage.Beside);
        Run(stage, Call(0x254));
        Assert.Equal(1, joined);
        Run(stage, Call(0x079));
        Assert.Empty(stage.Beside);
        Run(stage, Call(0x07A, 93, 0).Concat(Call(0x07A, 93, 0))); // Lucifer, by himself (0x00245414)
        Assert.Equal(new[] { 93 }, stage.Beside);
    }

    [Theory]
    [InlineData(0x195, new[] { 3 }, true)]        // the third turn
    [InlineData(0x195, new[] { 4 }, false)]
    [InlineData(0x1A5, new[] { 70, 50 }, true)]   // 70 is at half
    [InlineData(0x1A5, new[] { 70, 49 }, false)]
    [InlineData(0x1A5, new[] { 71, 100 }, false)] // 71 has fallen
    [InlineData(0x1FE, new int[0], true)]
    [InlineData(0x21A, new[] { 5 }, false)]
    public void A_script_asks_how_the_battle_is_going(int command, int[] with, bool yes)
    {
        var stage = new EventStage { Battle = new BattleCues { Turn = () => 3, Icons = () => 2, Health = d => d == 70 ? (20, 40) : null } };
        Run(stage, Flag(9, command, with));
        Assert.Equal(yes, stage.Flags.Contains(9));
        Assert.Empty(stage.Unknown);
    }

    [Fact]
    public void Marks_last_until_the_next_battle()
    {
        var stage = new EventStage { Battle = new BattleCues() };
        Run(stage, Call(0x21B, 5).Concat(Call(0x21B, 40)).Concat(Call(0x21C, 5)));
        Run(stage, Flag(1, 0x21A, 40));
        Run(stage, Flag(2, 0x21A, 5));
        Assert.Equal(new[] { 1 }, stage.Flags);
        stage.Battle!.Forget();
        Run(stage, Flag(3, 0x21A, 40));
        Assert.DoesNotContain(3, stage.Flags);
    }

    [Fact]
    public void The_demon_steps_forward_and_then_returns_to_its_place()
    {
        var cues = new BattleCues();
        var stage = new EventStage { Battle = cues };
        var seen = new List<(float Dim, float Face)>();
        Run(stage, Call(0x238, 0).Concat(Call(0x146, 70)).Concat(Call(0x236, 1)).Concat(Call(0x00C, 20)), _ => seen.Add((cues.Dim, cues.SpeakerAlpha)));
        Assert.Equal((70, 1f, 1f, 0f), (cues.Speaker, cues.Dim, cues.SpeakerAlpha, cues.Enemies));
        Assert.Equal(BattleCues.Waits, seen.TakeWhile(s => s.Face == 0).Count()); // the scene starts darkening first
        Assert.True(seen[0].Dim > 0);
        int leaves = Run(stage, Call(0x238, 1).Concat(Call(0x147)).Concat(Call(0x236, 0)));
        Assert.InRange(leaves, BattleCues.Dims, BattleCues.Dims + 2); // 236 waits until the scene is light again
        Assert.Equal((null, 0f), ((int?)cues.Speaker, cues.Dim));
        Assert.InRange(cues.Enemies, 0.1f, 0.9f); // the enemies take longer
    }

    [Fact]
    public void Instructions_in_battle_do_not_darken_the_icons()
    {
        var stage = new EventStage { Battle = new BattleCues(), Lines = new Dictionary<int, DialoguePage[]> { [4] = new[] { new DialoguePage("", "ecco", 0) } } };
        bool seen = false;
        Run(stage, Call(0x260, 4), _ =>
        {
            if (stage.Message is not { } m) return;
            seen = true;
            Assert.Equal((true, 0f), (m.Explains, m.Shade));
            if (m.Written) stage.Press();
        });
        Assert.True(seen);
    }

    [Fact]
    public void When_to_call_the_script()
    {
        byte[] Row(int when, string name) { var r = new byte[36]; BitConverter.GetBytes(when).CopyTo(r, 0); Encoding.ASCII.GetBytes(name).CopyTo(r, 4); return r; }
        // 812 is in the two high bytes, and the second byte says that it counts.
        var all = BattleHook.ReadAll(TbcrFile.Parse(Fake.Tbcr((36, Row(0, "apre").Concat(Row(4, "dopo")).Concat(Row(1, "")).Concat(Row(812 << 16 | 0x105, "cade")).ToArray())))).ToArray();
        Assert.Equal(new[] { new BattleHook(BattleMoment.Start, "apre"), new BattleHook(BattleMoment.AfterAction, "dopo"), new BattleHook(BattleMoment.Fallen, "cade", 812) }, all);
    }

    /// <summary>The flags of the row of a story encounter (0x003BC470).</summary>
    [Fact]
    public void The_flags_of_an_encounter()
    {
        Formation Read(int bit) { var row = new byte[96]; row[bit >> 3] = (byte)(1 << (bit & 7)); return Formation.ReadEvent(1, row); }
        (bool, bool, bool, bool, bool) Of(int bit) => Read(bit) is var f ? (f.Spurns, f.Fades, f.Ranked, f.Hushed, f.Mute) : default;
        Assert.Equal((true, false, false, false, false), Of(4));
        Assert.Equal((false, true, false, false, false), Of(7));
        Assert.Equal((false, false, true, false, false), Of(24));
        Assert.Equal((false, false, false, true, false), Of(25));
        Assert.Equal((false, false, false, false, true), Of(27));
        Assert.Equal((true, false, false, true), (Read(5).Posed, Read(6).Posed, Read(5).Lingers, Read(6).Lingers));
        Assert.Equal((true, false, true, false), (Read(26).Centred, Read(25).Centred, Read(8).Unpaid, Read(26).Unpaid));
    }

    /// <summary>With flag 24 a weak point does not give Smirk, and whoever has it does not lose it (0x0022AA5C).</summary>
    [Fact]
    public void With_flag_24_Smirk_does_not_move()
    {
        Fighter F(bool enemy) => new() { Enemy = enemy, Hp = 999, MaxHp = 999, Mp = 99, MaxMp = 99, Stats = new[] { 5, 5, 5, 5, 5 }, Resistances = Enumerable.Repeat(new Resistance(2, 125), Resistance.Count).ToArray() };
        int Grins(bool rooted, bool had) => Enumerable.Range(1, 200).Count(s =>
        {
            var who = F(true);
            who.Smirking = had;
            new BattleRules(new GameRandom((uint)s), BattleNumbers.Guess) { Rooted = rooted }.Perform(who, new Skill(1, "", 1, 1, Reach.OneFoe, 5, 1, 100, 0, 0), new[] { F(false) });
            return who.Smirking;
        });
        Assert.InRange(Grins(false, false), 1, 199);
        Assert.Equal(0, Grins(true, false));
        Assert.Equal(200, Grins(true, true));
    }

    /// <summary>With flag 24 the same hit always does the same damage, at every difficulty, never misses and a multi-hit is always the longest one (0x00228834, 0x003BDF18, 0x003CF830).</summary>
    [Fact]
    public void With_flag_24_nothing_is_random()
    {
        Fighter F(bool enemy) => new() { Enemy = enemy, Hp = 9999, MaxHp = 9999, Mp = 99, MaxMp = 99, Stats = new[] { 20, 20, 20, enemy ? 90 : 5, 20 } };
        var many = new Skill(1, "", 1, 0, Reach.OneFoe, 0, 40, 100, 0, 0) { MinHits = 2, MaxHits = 5 };
        string Blow(uint seed, int difficulty, bool rooted) => string.Join(',', new BattleRules(new GameRandom(seed), BattleNumbers.Guess, difficulty) { Rooted = rooted }
            .Perform(F(false), many, new[] { F(true) }).Hits.Select(h => $"{h.Outcome}{h.Hp}"));
        var all = from seed in Enumerable.Range(1, 60) from level in new[] { 0, 1, 2 } select (Seed: (uint)seed, Level: level);
        string only = Assert.Single(all.Select(a => Blow(a.Seed, a.Level, true)).Distinct());
        Assert.Equal(5, only.Split(',').Length);
        Assert.True(all.Select(a => Blow(a.Seed, a.Level, false)).Distinct().Count() > 20);
    }

    /// <summary>With flag 24 the queue makes no random rolls and nobody goes missing (0x002552A0, 0x003BD88C).</summary>
    [Fact]
    public void The_queue_rolls_nothing_and_nobody_goes_missing()
    {
        Fighter F(int speed) => new() { Hp = 999, MaxHp = 999, Stats = new[] { 5, 5, 5, speed, 5 } };
        Fighter slow = F(10), fast = F(11);
        Assert.All(Enumerable.Range(1, 50), s => Assert.Same(fast, new Rounds(new GameRandom((uint)s)) { Ranked = true }.Order(new[] { slow, fast })[0]));
        foreach (bool rooted in new[] { false, true })
        {
            var on = F(5);
            var wind = new Skill(1, "", 0, 1, Reach.OneFoe, 5, 1, 100, (int)Ailment.Lost, 100) { SureAilment = true };
            new BattleRules(new GameRandom(3), BattleNumbers.Guess) { Rooted = rooted, Steady = true }.Perform(new Fighter { Enemy = true, Hp = 9, MaxHp = 9, Stats = new[] { 5, 5, 5, 5, 5 } }, wind, new[] { on });
            Assert.Equal(!rooted, on.Astray);
        }
    }

    /// <summary>
    /// The game multiplies by one third and by hundredths, it does not divide: a calculation that would give an exact integer comes out a hair below, and truncating loses a point
    /// (0x003BEB40, 0x003BEDD0). Seen in 179 hits out of 11,000 replayed from the original.
    /// </summary>
    [Fact]
    public void Damage_is_rounded_as_in_the_game()
    {
        var bolt = new Skill(1, "", 1, 1, Reach.OneFoe, 3, 0, 100, 0, 0) { MinHits = 1, MaxHits = 1 };
        int Blow(int magic, int power) => -new BattleRules(new GameRandom(1), BattleNumbers.Guess) { Steady = true }.Perform(new Fighter { Enemy = true, Hp = 99, MaxHp = 99, Mp = 99, MaxMp = 99, Stats = new[] { 5, 5, magic, 5, 5 }, Strike = new Strike(0, 1, 1, 100, 80, 0) },
            bolt with { Power = power }, new[] { new Fighter { Hp = 999, MaxHp = 999, Stats = new[] { 5, 5, 5, 5, 5 } } }).Hits[0].Hp;
        float Game(int magic, int power) { float r = power + magic * 4.5f; r *= 1 / 3f; r *= 0.8f; r *= 80 * 0.01f; return r; }
        var all = (from magic in Enumerable.Range(10, 60) from power in Enumerable.Range(1, 60) select (magic, power)).ToArray();
        Assert.All(all, x => Assert.Equal((int)Game(x.magic, x.power), Blow(x.magic, x.power)));
        Assert.Contains(all, x => (int)Game(x.magic, x.power) == (int)((x.power + x.magic * 4.5m) * 0.64m / 3) - 1); // the exact calculation would sometimes say one point more
    }

    /// <summary>With flag 24 an ailment always takes hold, and of its roll only the variation remains, which does not count (0x003BD9F0, 0x003BDB80).</summary>
    [Fact]
    public void With_flag_24_ailments_always_land()
    {
        (int, uint) Taken(uint seed, bool rooted, Ailment kind)
        {
            var on = new Fighter { Hp = 999, MaxHp = 999, Stats = new[] { 5, 5, 5, 5, 5 } };
            var random = new GameRandom(seed);
            new BattleRules(random, BattleNumbers.Guess) { Rooted = rooted }.Perform(new Fighter { Enemy = true, Hp = 9, MaxHp = 9, Mp = 9, MaxMp = 9, Stats = new[] { 5, 5, 5, 5, 5 } },
                new Skill(1, "", 1, 2, Reach.OneFoe, 5, 0, 100, (int)kind, 20), new[] { on });
            return (on.Ailments, random.State);
        }
        Assert.All(Enumerable.Range(1, 80), s => Assert.NotEqual(0, Taken((uint)s, true, Ailment.Poison).Item1));
        Assert.Contains(Enumerable.Range(1, 80), s => Taken((uint)s, false, Ailment.Poison).Item1 == 0);
        // the wind carries nobody away, but its roll is made like the others
        Assert.All(Enumerable.Range(1, 80), s => Assert.Equal((0, Taken((uint)s, true, Ailment.Poison).Item2), Taken((uint)s, true, Ailment.Lost)));
    }

    /// <summary>Whoever is protected from ailments does not go below half of the skill's probability: the limit comes afterwards (0x003BDABC).</summary>
    [Fact]
    public void Repairing_does_not_go_below_half()
    {
        float Odds(int shelter) => new BattleRules(new GameRandom(1), BattleNumbers.Guess).Afflicts(new Fighter { Stats = new[] { 5, 5, 5, 5, 5 } }, new Skill(1, "", 1, 2, Reach.OneFoe, 5, 0, 100, (int)Ailment.Poison, 40),
            new Fighter { Hp = 9, MaxHp = 9, Stats = new[] { 5, 5, 5, 5, 5 }, Passives = new[] { new Passive(1, 0, 0, 0, 0, 0, 0, shelter, 0) } }, (int)Ailment.Poison);
        Assert.Equal((0.4f, 0.28f, 0.2f), (Odds(0), MathF.Round(Odds(30), 4), Odds(80)));
    }

    [Fact]
    public void An_encounter_says_its_script_and_whether_randomness_counts()
    {
        var row = new byte[96];
        Assert.Equal((null, false), (Formation.ReadEvent(1, row).Script, Formation.ReadEvent(1, row).Steady));
        Encoding.ASCII.GetBytes("prova").CopyTo(row, 0x28);
        row[1] = 4;
        Assert.Equal(("prova", true), (Formation.ReadEvent(1, row).Script, Formation.ReadEvent(1, row).Steady));
    }

    [Fact]
    public void Without_randomness_every_hit_is_the_same()
    {
        Fighter One(bool enemy) => new() { Name = "x", Enemy = enemy, Hp = 9999, MaxHp = 9999, Stats = new[] { 20, 20, 20, 20, 20 }, Strike = new Strike(0, 1, 1, 100, 60, 50) };
        HashSet<(Outcome, int)> Blows(bool steady)
        {
            var random = new GameRandom(5);
            return Enumerable.Range(0, 60).Select(_ => new BattleRules(random, BattleNumbers.Guess) { Steady = steady }.Perform(One(false), null, new[] { One(true) }).Hits[0]).Select(h => (h.Outcome, h.Hp)).ToHashSet();
        }
        Assert.Single(Blows(true));
        Assert.True(Blows(false).Count > 5);
    }

    [Fact]
    public void An_event_books_the_next_encounter()
    {
        int booked = 0;
        Run(new EventStage { Battle = new BattleCues(), Ambush = n => booked = n }, Call(0x0C4, 11));
        Assert.Equal(11, booked);
    }

    [Fact]
    public void An_event_wants_a_battle_at_once()
    {
        int now = 0;
        Run(new EventStage { Battle = new BattleCues(), Duel = n => now = n }, Call(0x030).Concat(Call(0x0D6, 311)));
        Assert.Equal(311, now);
    }

    /// <summary>030 and 275 (0x002FB4C0, 0x00316FFC): after one step the sound 0x184 and the still picture; the script resumes at the third. 030 stops only the map.</summary>
    [Theory]
    [InlineData(0x030)]
    [InlineData(0x275)]
    public void The_picture_freezes_before_a_battle(int command)
    {
        var heard = new List<int>();
        var woven = new List<bool>();
        int now = 0;
        Run(new EventStage { Battle = new BattleCues(), Weaves = woven.Add, Sound = heard.Add, Duel = n => now = n }, Call(command).Concat(Call(0x0D6, 311)));
        Assert.Equal(new[] { command == 0x275 }, woven);
        Assert.Equal(311, now);
        Assert.Equal(new[] { 0x1000184 }, heard);
    }

    /// <summary>A test field: Flynn (100 HP, 40 MP) and an ally with half; an enemy in seat 5.</summary>
    private sealed class Ring : IArena
    {
        public readonly List<string> Said = new();
        public ParleyHero Hero { get; set; } = new(10, 100, 200, 40, 50);
        public int Hp(int seat) => seat == 5 ? 7 : 0;
        public int Struck(int seat) => seat == 5 ? 3 : 0;
        public void Lose(int hp, int mp) => Said.Add($"perde {hp} {mp}");
        public void Drain(Func<ParleyHero, (int Hp, int Mp)> much) => Said.Add($"tutti {much(Hero)} {much(new(5, 50, 100, 20, 30))}");
        public void Heal(int hp, int mp, bool cures) => Said.Add($"cura {hp} {mp} {cures}");
        public void Glows(int seat, bool up) => Said.Add($"{seat}: {(up ? "su" : "giù")}");
        public void Boost(int seat, int which, int by) => Said.Add($"{seat}: {which} {by}");
        public void Ail(int seat, int ailment, bool on, bool fair) => Said.Add($"{seat}: stato {ailment} {on} {fair}");
        public void Spare(int demon) => Said.Add($"salvo {demon}");
        public void Leaves(int seat) => Said.Add($"via dal posto {seat}");
    }

    [Theory]
    [InlineData(0x103, new[] { 30 }, "perde 30 0")]
    [InlineData(0x103, new[] { 500 }, "perde 99 0")] // words do not kill
    [InlineData(0x106, new[] { 9 }, "perde 0 9")]
    [InlineData(0x223, new[] { 0, -1 }, "-1: 0 -1|-1: giù")]
    [InlineData(0x224, new[] { 3, 1 }, "-2: 0 1|-2: 1 1|-2: 2 1|-2: su")] // 3 means all of them
    [InlineData(0x225, new[] { 5, 2, -1 }, "5: 2 -1|5: giù")]
    [InlineData(0x223, new[] { 1, 0 }, "-1: 1 0")] // zero takes away what there was, and nothing is visible
    [InlineData(0x220, new[] { 8, 1, 1 }, "-1: stato 8 True True")]
    [InlineData(0x221, new[] { 9, 0, 0 }, "-2: stato 9 False False")]
    [InlineData(0x227, new[] { 50, 0 }, "tutti (100, 0) (50, 0)")] // half of the maximum
    [InlineData(0x228, new[] { 25, 1 }, "tutti (0, 10) (0, 5)")] // a quarter of what one has
    [InlineData(0x228, new[] { 12, 2 }, "tutti (0, 12) (0, 12)")]
    [InlineData(0x229, new[] { 100, 50, 0 }, "cura 100 50 False")]
    [InlineData(0x229, new[] { 100, 100, 1 }, "cura 100 100 True")] // and it heals
    [InlineData(0x239, new[] { 855 }, "salvo 855")]
    [InlineData(0x139, new[] { 12 }, "via dal posto 12")]
    public void The_words_of_a_boss_leave_a_mark(int command, int[] with, string said)
    {
        var ring = new Ring();
        var stage = new EventStage { Battle = new BattleCues { Arena = ring } };
        Run(stage, Call(command, with));
        Assert.Equal(said, string.Join("|", ring.Said));
        Assert.Empty(stage.Unknown);
    }

    [Fact]
    public void The_script_sees_places_hit_points_and_actions()
    {
        var stage = new EventStage { Battle = new BattleCues { Arena = new Ring(), SeatOf = d => d == 880 ? 5 : -1 } };
        int Answer(int command, params int[] with)
        {
            var script = new Script(Flw0File.Parse(Fake.Flw0("prova", new[] { with.Length + 2 }, Call(command, with).Append(I(Op.End)).ToArray())), "prova", stage, new Shared(), Takes);
            while (script.Step()) { }
            return script.Answered;
        }
        Assert.Equal(new[] { 100, 40, 5, 7, 3 }, new[] { Answer(0x102), Answer(0x104), Answer(0x22E, 880), Answer(0x22C, 5), Answer(0x23C, 5) });
    }

    [Fact]
    public void The_veil_covers_little_by_little_and_goes_away()
    {
        var cues = new BattleCues();
        var stage = new EventStage { Battle = cues };
        var seen = new List<float>();
        Run(stage, Call(0x247, 10, 1, 255), _ => seen.Add(cues.Veil));
        Assert.Equal((1f, ((byte)255, (byte)255, (byte)255)), (cues.Veil, cues.VeilTint));
        Assert.InRange(seen.Count, 9, 11);
        Assert.InRange(seen[4], 0.4f, 0.6f);
        Run(stage, Call(0x246, 5));
        Assert.Equal(0, cues.Veil);
    }

    [Fact]
    public void A_script_can_end_the_battle_remove_icons_and_hide_the_panels()
    {
        var cues = new BattleCues();
        var given = new List<int>();
        cues.Grants = given.Add;
        var stage = new EventStage { Battle = cues };
        Run(stage, Call(0x21D).Concat(Call(0x21F, -2)).Concat(Call(0x243)).Concat(Call(0x231, 0)));
        Assert.Equal((false, true, -2), (cues.Panels, cues.Closed, Assert.Single(given)));
        Assert.Equal((true, false), (cues.TakeRefusal(), cues.TakeRefusal()));
        cues.Forget();
        Assert.Equal((true, false, 1f), (cues.Panels, cues.Closed, cues.Enemies));
        cues.Forget(absent: true);
        Assert.Equal(0, cues.Enemies);
    }

    [Theory]
    [InlineData(1, 23)]
    [InlineData(4, 35)]
    public void Those_summoned_by_command_leave_the_vortex_one_every_four_steps_and_the_script_waits_for_the_last(int foes, int waits)
    {
        var cues = new BattleCues();
        int came = 0;
        cues.Enters = () => { came++; return (foes - 1) * 4; };
        cues.Forget(absent: true);
        int steps = Run(new EventStage { Battle = cues }, Call(0x241).Concat(Call(0x242))) - 1;
        Assert.Equal((1, waits, 1f), (came, steps, cues.Enemies));
    }

    [Fact]
    public void A_spared_enemy_keeps_one_hit_point()
    {
        var foe = new Fighter { Hp = 3, MaxHp = 30, Enemy = true, Spared = true };
        var who = new Fighter { Hp = 50, MaxHp = 50, Stats = new[] { 99, 99, 99, 99, 99 } };
        var rules = new BattleRules(new GameRandom(1), BattleNumbers.Guess) { Steady = true };
        for (int i = 0; i < 5; i++) rules.Perform(who, null, new[] { foe });
        Assert.Equal((0, 5), (who.Struck, foe.Struck));
        Assert.Equal(1, foe.Hp);
    }
}
