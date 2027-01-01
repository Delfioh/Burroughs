using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Burroughs.Events;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>What the scripts command on the screen, with made-up programs and lines.</summary>
public class EventStageTests
{
    /// <summary>A command the game does not have: to see what is done with an unknown one.</summary>
    private const int Nobody = 0xFFF;
    private static readonly Dictionary<int, int> Takes = new()
    {
        [0x003] = 1, [0x007] = 2, [0x008] = 2, [0x00C] = 1, [0x044] = 1, [0x04A] = 2, [0x050] = 1, [0x082] = 1, [0x095] = 1, [0x096] = 1, [0x0A1] = 2,
        [0x0A3] = 1, [0x0B6] = 0, [0x0C1] = 3, [0x0F0] = 0,
        [0x024] = 2, [0x03B] = 3, [0x03C] = 2, [0x0DD] = 0, [0x082] = 1, [0x083] = 0, [0x0DE] = 0, [0x03E] = 1, [0x04C] = 1, [0x04D] = 1, [0x0A9] = 2, [0x0AA] = 1, [0x0B3] = 2, [0x0B5] = 1, [0x0CA] = 3, [0x0D1] = 4,
        [0x006] = 1, [0x025] = 0, [0x048] = 1, [0x056] = 0, [0x086] = 0, [0x087] = 3, [0x089] = 1, [0x08B] = 1, [0x08C] = 1, [0x08D] = 2, [0x08E] = 2, [0x097] = 2, [0x098] = 1, [0x099] = 2,
        [0x0A2] = 2, [0x0A4] = 2, [0x0A5] = 2, [0x0A6] = 1, [0x0AE] = 1, [0x0AF] = 1, [0x0B0] = 0,
        [0x03A] = 0, [0x043] = 1, [0x09A] = 0, [0x09B] = 1, [0x000] = 1, [0x001] = 1, [0x002] = 1, [0x004] = 1, [0x005] = 1, [0x0AC] = 2, [0x020] = 1, [0x021] = 1, [0x026] = 1, [0x051] = 1, [0x017] = 1, [0x046] = 1, [0x047] = 1, [0x05E] = 0, [0x07D] = 1, [0x0F7] = 2, [0x0F8] = 0, [0x0F9] = 2, [0x0FA] = 1, [0x207] = 1, [0x209] = 0, [0x01C] = 1, [0x208] = 0, [0x20B] = 0, [0x20F] = 0,
        [0x0C9] = 0, [0x0CC] = 3, [0x0E1] = 1, [0x0E6] = 2, [0x0E9] = 4, [0x0EA] = 0, [0x0EB] = 2, [0x0EC] = 1,
        [0x016] = 2, [0x08F] = 2, [0x201] = 1, [0x0A0] = 2, [0x146] = 1, [0x0A8] = 2, [0x09F] = 2,
        [0x279] = 0, [0x27A] = 1, [0x27B] = 1, [Nobody] = 0, [0x20C] = 1, [0x200] = 1, [0x1FF] = 1, [0x05B] = 1, [0x0EF] = 2, [0x04B] = 1, [0x055] = 1, [0x0AB] = 2,
        [0x0D9] = 0, [0x0DA] = 2, [0x0E2] = 3, [0x0E3] = 2, [0x0E4] = 0, [0x0E5] = 0,
    };

    private static (Op, ushort, uint) I(Op op, int operand = 0) => (op, (ushort)operand, 0);

    /// <summary>A command with its arguments in the order in which it reads them.</summary>
    private static IEnumerable<(Op, ushort, uint)> Call(int command, params int[] with) => with.Reverse().Select(v => v > ushort.MaxValue ? (Op.PushI, (ushort)0, (uint)v) : I(Op.PushIS, v)).Append(I(Op.Comm, command));

    private static Script Begin(EventStage stage, params IEnumerable<(Op, ushort, uint)>[] calls) =>
        new(Flw0File.Parse(Fake.Flw0("prova", Array.Empty<int>(), calls.SelectMany(c => c).Append(I(Op.End)).ToArray())), "prova", stage, new Shared(), Takes);

    /// <summary>How many steps it takes for the script to end.</summary>
    private static int Steps(EventStage stage, Script script, Action<int>? each = null)
    {
        for (int i = 1; i < 1000; i++)
        {
            bool more = script.Step();
            stage.Tick();
            if (!more) return i;
            each?.Invoke(i);
        }
        throw new InvalidOperationException("It does not end.");
    }

    private static Dictionary<int, DialoguePage[]> Said(params DialoguePage[] pages) => new() { [4] = pages };

    [Fact]
    public void Opening_the_curtain_takes_one_step_less_than_closing_it()
    {
        var stage = new EventStage(white: true);
        Assert.Equal((1f, true), (stage.Curtain, stage.White));
        int opens = Steps(stage, Begin(stage, Call(0x008, 0, 10)));
        Assert.Equal((0f, false), (stage.Curtain, stage.White));
        Assert.Equal(opens + 1, Steps(stage, Begin(stage, Call(0x007, 1, 10))));
        Assert.Equal((1f, true), (stage.Curtain, stage.White));
    }

    [Fact]
    public void A_picture_fades_in_by_itself_while_the_script_goes_on()
    {
        var stage = new EventStage();
        var script = new Script(Flw0File.Parse(Fake.Flw0("prova", Array.Empty<int>(), Call(0x095, 12).Concat(new[]
        {
            I(Op.PushReg), I(Op.PopLIX, 1), I(Op.PushLIX, 1), I(Op.Comm, 0x0A3), I(Op.PushIS, 4), I(Op.PushLIX, 1), I(Op.Comm, 0x0A1),
        }).Concat(Call(0x00C, 9)).Append(I(Op.End)).ToArray())), "prova", stage, new Shared(), Takes);
        var seen = new List<float>();
        Steps(stage, script, _ => seen.Add(stage.Pictures.Single().Alpha));
        Assert.Equal(12, stage.Pictures.Single().Number);
        Assert.Equal(new[] { 0.25f, 0.5f, 0.75f, 1, 1 }, seen.Take(5));
    }

    /// <summary>In e508 the money pouch arrives while the question has just been written; the answers instead wait for A (0x00286928, 0x001150D4).</summary>
    [Fact]
    public void AQuestionLetsTheScriptGoOnAsSoonAsItIsWrittenButItsAnswersWaitForTheKey()
    {
        var stage = new EventStage();
        stage.Lines = new Dictionary<int, DialoguePage[]> { [4] = new DialoguePage[] { new("", "Paghi?", 0) }, [5] = new DialoguePage[] { new("", "Sì\nNo", 0) } };
        var script = Begin(stage, Call(0x020, 4), Call(0x001, 77), Call(0x005, 5));
        for (int i = 0; i < 60; i++) { script.Step(); stage.Tick(); }
        Assert.Contains(77, stage.Flags);
        Assert.Null(stage.Choice);
        stage.Press();
        script.Step();
        Assert.NotNull(stage.Choice);
    }

    [Fact]
    public void A_question_stays_open_until_one_of_its_answers_is_taken()
    {
        var stage = new EventStage { Lines = new Dictionary<int, DialoguePage[]> { [4] = new DialoguePage[] { new("Uno", "Vieni?", 0) }, [5] = new DialoguePage[] { new("", "Sì\nNo\nForse", 0) } } };
        var script = Begin(stage, Call(0x004, 4), Call(0x005, 5));
        for (int i = 0; i < 60; i++) { script.Step(); stage.Tick(); if (i == 20) stage.Press(); }
        Assert.Equal(new[] { "Sì", "No", "Forse" }, stage.Choice!.Options);
        Assert.True(stage.Message!.Asked);
        stage.Move(-1);
        stage.Move(-1);
        Assert.Equal(1, stage.Choice.Chosen);
        stage.Press();
        Assert.InRange(Steps(stage, script), StageMessage.Closes, StageMessage.Closes + 2);
        Assert.Null(stage.Message);
        Assert.Null(stage.Choice);
        Assert.False(stage.Move(1));
    }

    [Theory]
    [InlineData(0x004, false)]
    [InlineData(0x020, true)]
    [InlineData(0x021, true)]
    public void A_question_opens_waits_and_lets_B_answer_only_when_asked_so(int asks, bool backs)
    {
        EventStage Open(int steps)
        {
            var stage = new EventStage { Lines = new Dictionary<int, DialoguePage[]> { [4] = new DialoguePage[] { new("Uno", "Vieni?", 0) }, [5] = new DialoguePage[] { new("", "Sì\nNo\nForse", 0) } } };
            var script = Begin(stage, Call(asks, 4), Call(0x005, 5));
            for (int i = 0; stage.Choice == null && i < 200; i++) { script.Step(); if (stage.Choice == null) { stage.Tick(); stage.Press(); } }
            Assert.NotNull(stage.Choice);
            Wait(stage, steps);
            return stage;
        }
        void Wait(EventStage stage, int steps) { for (int i = 0; i < steps; i++) stage.Tick(); }

        var stage = Open(StageChoice.Opens - 1);
        stage.Move(1);
        stage.Press();
        stage.Back();
        Assert.Equal((0, false), (stage.Choice!.Chosen, stage.Choice.Taken));
        Wait(stage, StageChoice.Pauses);
        stage.Press();
        Assert.False(stage.Choice.Taken);
        Wait(stage, 1);
        stage.Press();
        Assert.True(stage.Choice.Taken);

        stage = Open(StageChoice.Opens);
        stage.Move(1); // moving takes the wait away
        stage.Press();
        Assert.Equal((1, true), (stage.Choice!.Chosen, stage.Choice.Taken));

        stage = Open(StageChoice.Opens);
        stage.Back();
        Assert.Equal((backs ? 2 : 0, backs), (stage.Choice!.Chosen, stage.Choice.Taken));
    }

    /// <summary>It comes in empty from the right, and once answered goes out to the left: measured in the original, the same for scripts, tavern and shops.</summary>
    [Fact]
    public void The_list_slides_in_empty_and_out_again()
    {
        var stage = new EventStage { Lines = new Dictionary<int, DialoguePage[]> { [5] = new DialoguePage[] { new("", "Sì\nNo", 0) } } };
        new Script(Flw0File.Parse(Fake.Flw0("prova", Array.Empty<int>(), Call(0x02C, 5, 0).Append(I(Op.End)).ToArray())), "prova", stage, new Shared(), new Dictionary<int, int> { [0x02C] = 2 }).Step();
        var list = stage.Choice!;
        var way = new List<int>();
        for (int i = 0; i <= StageChoice.Opens; i++) { way.Add(list.Slide); Assert.Equal(Math.Min(1, i / 8f), list.Alpha); Assert.Equal(i == StageChoice.Opens, list.Ready); stage.Tick(); }
        Assert.Equal(new[] { 320, 265, 215, 170, 130, 95, 65, 40, 20, 5, 0 }, way);
        Assert.True(stage.Move(1));
        stage.Press();
        Assert.True(list.Taken);
        Assert.False(list.Lettered || stage.Move(1));
        way.Clear();
        for (int i = 0; i < StageChoice.Shuts; i++) { Assert.False(list.Shut); Assert.Equal(1, list.Alpha); way.Add(list.Slide); stage.Tick(); }
        Assert.Equal(new[] { 0, -80, -160, -240, -320 }, way);
        Assert.True(list.Shut);
        Assert.Equal(1, list.Chosen);
    }

    [Fact]
    public void The_answer_and_the_flags_reach_the_script()
    {
        var stage = new EventStage { Lines = new Dictionary<int, DialoguePage[]> { [5] = new DialoguePage[] { new("", "Sì\nNo", 0) } } };
        stage.Flags.Add(7);
        // The answer becomes the flag to raise; then 7 is read, which is there, and it is removed.
        var script = new Script(Flw0File.Parse(Fake.Flw0("prova", Array.Empty<int>(), Call(0x005, 5).Append(I(Op.PushReg)).Append(I(Op.Comm, 0x001))
            .Concat(Call(0x000, 7)).Append(I(Op.PushReg)).Append(I(Op.Comm, 0x0FA)).Concat(Call(0x002, 7)).Append(I(Op.End)).ToArray())), "prova", stage, new Shared(), Answers);
        for (int i = 0; i < StageChoice.Opens; i++) { script.Step(); stage.Tick(); }
        stage.Move(1);
        stage.Press();
        Steps(stage, script);
        Assert.Contains(1, stage.Flags);
        Assert.Equal(1, stage.Reply);
        Assert.DoesNotContain(7, stage.Flags);
    }

    private static readonly Dictionary<int, int> Answers = new(Takes) { [0x001] = 1 };

    [Fact]
    public void The_veil_is_drawn_and_lifted_in_ten_steps()
    {
        var stage = new EventStage();
        Assert.Equal(11, Steps(stage, Begin(stage, Call(0x047, 0)), i => Assert.Equal((i - 1) / 10f, stage.VeilAlpha, 3)));
        Assert.Equal((false, 1f), (stage.Veil, stage.VeilAlpha));
        Steps(stage, Begin(stage, Call(0x046, 0)), i => Assert.Equal(1 - (i - 1) / 10f, stage.VeilAlpha, 3));
        Assert.Null(stage.Veil);
    }

    [Fact]
    public void The_gauntlet_waits_to_be_touched_and_the_money_arrives()
    {
        int purse = 0, mood = 0;
        var stage = new EventStage { Earn = n => purse += n, Lean = n => mood += n };
        var script = Begin(stage, Call(0x05E), Call(0x017, 300), Call(0x207, 300), Call(0x07D, 0xFFFF), Call(0x00C, 3), Call(0x209), Call(0x0F9, 4, 1));
        for (int i = 0; i < 50; i++) { script.Step(); stage.Tick(); }
        Assert.False(stage.Engage!.Touched);
        stage.Press();
        for (int i = 0; i < StageEngage.Whitens; i++) { script.Step(); stage.Tick(); }
        Assert.Equal((true, 0f), (stage.Engage!.Finished, stage.Engage.White));
        for (int i = 0; i < StageEngage.Whites; i++) { script.Step(); stage.Tick(); }
        Assert.Equal(1, stage.Engage!.White, 3);
        for (int i = 0; i < 13; i++) { script.Step(); stage.Tick(); }
        Assert.Equal((true, 1f), (stage.White, stage.Curtain));
        Assert.Equal((300, 60, 240, -1), (purse, stage.Tag!.Amount, stage.Tag.Total, mood)); // the money starts running after the touch
        Steps(stage, script);
        for (int i = 0; i < 6; i++) stage.Tick();
        Assert.Null(stage.Tag);
        Assert.Equal((4, 1), stage.TakeTown());
        Assert.Null(stage.TakeTown());
    }

    /// <summary>In the original: after 01C or 017 command 209 waits five steps, after 208 none, and none if the money has already changed hands.</summary>
    [Theory]
    [InlineData(0x01C, false, 5)]
    [InlineData(0x017, true, 0)]
    [InlineData(0x208, false, 0)]
    public void Only_a_price_still_to_pay_keeps_the_script_until_the_tag_is_out(int opens, bool pays, int waits)
    {
        int Lasts(int closes)
        {
            var stage = new EventStage();
            var calls = new List<IEnumerable<(Op, ushort, uint)>> { opens == 0x208 ? Call(opens) : Call(opens, 300) };
            if (pays) calls.AddRange(new[] { Call(0x207, 300), Call(0x20B) });
            calls.Add(Call(closes));
            return Steps(stage, Begin(stage, calls.ToArray()));
        }
        Assert.Equal(waits, Lasts(0x209) - Lasts(0x20F));
    }

    [Theory]
    [InlineData(0x0AC, -1.5f, 18, 15)]
    [InlineData(0x0AC, 0f, 5, 15)]
    [InlineData(0x0A9, 1.5f, 4, 0)]
    public void A_figure_stands_where_the_script_says(ushort command, float aside, int tail, int nearer)
    {
        var stage = new EventStage();
        var script = Begin(stage, new[] { (Op.PushF, (ushort)0, BitConverter.SingleToUInt32Bits(aside)), I(Op.PushIS, 31), I(Op.Comm, command) }, Call(0x00C, 9));
        for (int i = 0; i < 5; i++) { script.Step(); stage.Tick(); }
        var one = stage.Figures.Single();
        Assert.Equal((31, FigureKind.InWorld, aside, tail, 1f, nearer), (one.Number, one.Kind, one.Aside, one.Tail, one.Alpha, one.Nearer));
    }

    /// <summary>The barrier of a Domain asks, then the script looks at a flag: the map must remember the answer, not the flag.</summary>
    [Fact]
    public void The_map_remembers_the_answer_whatever_the_script_reads_next()
    {
        var stage = new EventStage { Lines = new Dictionary<int, DialoguePage[]> { [5] = new DialoguePage[] { new("", "Yes\nNo", 0) } } };
        stage.Flags.Add(49);
        var script = Begin(stage, Call(0x005, 5).Concat(Call(0x000, 49)).ToArray());
        for (int i = 0; i < StageChoice.Opens + 20; i++) { script.Step(); stage.Tick(); }
        stage.Press();
        Steps(stage, script);
        Assert.Equal((1, 0), (script.Answered, stage.Picked));
    }

    [Fact]
    public void A_script_can_stop_the_sound_it_started()
    {
        var stopped = new List<int>();
        var stage = new EventStage { Ring = n => n + 1, Silence = stopped.Add };
        var script = new Script(Flw0File.Parse(Fake.Flw0("prova", Array.Empty<int>(), Call(0x03E, 30).Append(I(Op.PushReg)).Append(I(Op.Comm, 0x03F)).Append(I(Op.End)).ToArray())), "prova", stage, new Shared(), new Dictionary<int, int>(Takes) { [0x03F] = 1 });
        Steps(stage, script);
        Assert.Equal(new[] { 31 }, stopped);
    }

    [Fact]
    public void The_gauntlet_cannot_be_touched_while_it_opens()
    {
        var stage = new EventStage();
        var script = Begin(stage, Call(0x05E));
        var heard = new List<int>();
        stage.Sound = heard.Add;
        for (int i = 0; i < StageEngage.Opens - 1; i++) { script.Step(); stage.Tick(); }
        stage.Press();
        Assert.False(stage.Engage!.Touched);
        stage.Tick();
        stage.Press();
        stage.Press();
        Assert.True(stage.Engage.Touched);
        Assert.Single(heard);
        Assert.Equal(207, Steps(stage, script) - 1);
    }

    [Fact]
    public void A_call_on_the_gauntlet_grows_open_and_the_script_waits_for_it_to_vanish()
    {
        var stage = new EventStage();
        var script = Begin(stage, Call(0x03A), Call(0x09B, 8), Call(0x00C, 12), Call(0x09A), Call(0x00C, 1));
        var seen = new List<(float Alpha, float Scale)>();
        StageFigure? call = null;
        for (bool more = true; more && seen.Count < 100;)
        {
            more = script.Step();
            stage.Tick();
            if ((call = stage.Figures.SingleOrDefault() ?? call) != null) seen.Add((stage.Figures.Any() ? call!.Alpha : 0, call!.Scale));
        }
        Assert.Equal(new[] { 0.265f, 0.469f, 0.626f }, seen.Take(3).Select(s => MathF.Round(s.Alpha, 3)));
        Assert.Equal(seen[1].Alpha, seen[1].Scale); // it grows while it brightens
        Assert.Equal((1f, 1f), seen[10]);
        var leaving = seen.Where((s, i) => i > 11 && s.Alpha is > 0 and < 1).ToArray();
        Assert.InRange(leaving.Length, 9, 10);
        Assert.All(leaving, s => Assert.Equal(1, s.Scale)); // and it goes away without shrinking
        Assert.Empty(stage.Figures);
        Assert.Equal((8, 5), (call!.Number, call.Tail));
    }

    [Fact]
    public void Colored_words_keep_their_place_in_the_text()
    {
        var pages = Dialogue.Parse(Lines((4, Text("Il ", 0xF8, 0x04, 5, 0, "Menu", 0xF8, 0x04, 0, 0, " c'e.", 0xF8, 0x02, "Poi.", 0xFF, 0xFF))))[4];
        Assert.Equal(("Il Menu c'e.", "Poi."), (pages[0].Text, pages[1].Text));
        Assert.Equal(new[] { (3, 5), (7, 0) }, pages[0].Tints);
        Assert.Null(pages[1].Tints);
    }

    [Theory]
    [InlineData("7", 7)]
    [InlineData("12345678901", 17)]
    public void Colors_move_when_a_number_is_put_in(string many, int back)
    {
        var page = new DialoguePage("", "Il {n} Me c'e' {n}.", 0, Tints: new[] { (3, 1), (9, 0) }).Put("{n}", many);
        Assert.Equal($"Il {many} Me c'e' {many}.", page.Text);
        Assert.Equal(new[] { (3, 1), (back, 0) }, page.Tints);
    }

    [Fact]
    public void Only_the_navigator_is_not_live()
    {
        var stage = new EventStage();
        Steps(stage, Begin(stage, Call(0x09B, 2), Call(0x09B, 8)));
        Assert.Equal(new[] { true, false }, stage.Figures.Select(f => f.Live == 0));
        var live = new List<float>();
        for (int i = 0; i < 30; i++) { stage.Tick(); live.Add(stage.Figures.Last().Live); }
        Assert.Equal((0.5f, 1f), (live.Min(), live.Max()));
    }

    [Fact]
    public void The_instructions_are_a_message_of_their_own_kind()
    {
        var stage = new EventStage { Lines = Said(new DialoguePage("", "Premi.", 0)) };
        var script = Begin(stage, Call(0x043, 4));
        for (int i = 0; i < 30; i++) { script.Step(); stage.Tick(); }
        Assert.Equal((true, false, true), (stage.Message!.Explains, stage.Message.Narrates, stage.Message.Written));
        stage.Press();
        Steps(stage, script);
        Assert.Null(stage.Message);
    }

    [Fact]
    public void Busts_enter_from_the_right_with_the_face_they_were_given()
    {
        var stage = new EventStage();
        Steps(stage, Begin(stage, Call(0x099, 7, 12)));
        var bust = stage.Figures.Single();
        Assert.Equal((1, 12, 4), (bust.Side, bust.Pose, bust.Tail));
    }

    [Fact]
    public void Where_sound_comes_late_the_voice_is_sent_before_the_letters()
    {
        var stage = new EventStage { Leads = 3, Lines = Said(new("Voce", "Ciao!", 21), new("Voce", "Eh?", 22), new("Voce", "Mah", 0)) };
        List<int> voices = new(), ready = new();
        (stage.Voice, stage.Foresees) = ((n, _) => voices.Add(n), ready.AddRange);
        var script = Begin(stage, Call(0x003, 4));
        void Go(int steps) { for (int i = 0; i < steps; i++) { Assert.True(script.Step()); stage.Tick(); } }

        Go(StageMessage.Opens + StageMessage.Pauses - 3);
        Assert.Equal(new[] { 21, 22 }, ready); // ready as soon as it opens
        Assert.Empty(voices);
        Go(1);
        Assert.Equal((1, 0), (voices.Count, stage.Message!.Shown));
        Go(2);
        Assert.Equal(0, stage.Message.Shown);
        Go(1);
        Assert.Equal(2, stage.Message.Shown); // the letters at their usual time
        Go(5);
        stage.Press();
        Assert.Equal(new[] { 21, 22 }, voices);
        Go(3);
        Assert.Equal(0, stage.Message.Shown); // on turning the page it is the letters that wait
        Go(1);
        Assert.Equal(2, stage.Message.Shown);
        Go(5);
        stage.Press();
        Go(1);
        Assert.Equal((2, 2), (voices.Count, stage.Message.Shown)); // without voice nothing is waited for
    }

    [Fact]
    public void A_message_opens_writes_waits_for_the_button_and_closes()
    {
        var stage = new EventStage { Lines = Said(new("Voce", "Ciao!", 21), new("Voce", "Eh?", 0)) };
        var voices = new List<int>();
        stage.Voice = (n, _) => voices.Add(n);
        var script = Begin(stage, Call(0x003, 4));
        void Go(int steps) { for (int i = 0; i < steps; i++) { Assert.True(script.Step()); stage.Tick(); } }

        int cut = 0;
        stage.Hush = () => cut++;
        Go(1);
        stage.Press(); // too early: it does not count
        Go(StageMessage.Opens + StageMessage.Pauses - 1);
        Assert.Equal((1f, 0), (stage.Message!.Alpha, stage.Message.Shown));
        Assert.Empty(voices); // while the window is opening nobody talks
        Go(1);
        Assert.Equal(new[] { 21 }, voices);
        Go(1);
        Assert.Equal((4, false), (stage.Message.Shown, stage.Message.Written));
        stage.Press(); // it finishes writing
        Assert.True(stage.Message.Written);
        Assert.Equal(0, cut); // and the voice goes on
        Go(50); // without a button it waits
        stage.Press();
        Assert.Equal(1, cut); // going on cuts it off
        Assert.Equal(("Eh?", 0), (stage.Message.Page.Text, stage.Message.Shown));
        Assert.Single(voices); // the second page has no voice
        Go(2);
        stage.Press();
        Go(StageMessage.Closes);
        Assert.False(script.Step());
        Assert.Null(stage.Message);
    }

    [Fact]
    public void A_missing_line_does_not_stop_the_scene()
    {
        var stage = new EventStage();
        Assert.Equal(1, Steps(stage, Begin(stage, Call(0x003, 4))));
    }

    [Fact]
    public void Films_and_names_hold_the_script_until_someone_answers()
    {
        var stage = new EventStage();
        var script = Begin(stage, Call(0x044, 1), Call(0x050, 0), Call(0x04A, 2, 7));
        for (int i = 0; i < 20; i++) Assert.True(script.Step());
        Assert.Equal(1, stage.Movie);
        Assert.Contains(0x801, stage.Flags);
        Assert.Null(stage.Naming);
        stage.MovieEnded();
        for (int i = 0; i < 20; i++) Assert.True(script.Step());
        Assert.Equal(0, stage.Naming);
        stage.Named();
        Assert.False(script.Step());
        Assert.Equal(new NextEvent(2, 7), stage.TakeNext());
        Assert.Null(stage.TakeNext());
    }

    [Fact]
    public void The_fall_waits_for_its_scene_and_lifts_the_curtain_alone()
    {
        bool ready = false;
        var stage = new EventStage(white: true) { SceneReady = () => ready };
        var script = Begin(stage, Call(0x0B6), Call(0x00C, 30));
        for (int i = 0; i < 5; i++) { Assert.True(script.Step()); stage.Tick(); }
        Assert.Equal((false, 1f), (stage.Scene, stage.Curtain));
        ready = true;
        for (int i = 0; i < 5; i++) { script.Step(); stage.Tick(); }
        Assert.True(stage.Scene);
        Assert.Equal(0.5f, stage.Curtain, 3);
        for (int i = 0; i < 6; i++) { script.Step(); stage.Tick(); }
        Assert.Equal(0, stage.Curtain);
    }

    [Fact]
    public void Travelling_is_only_noted_and_unknown_commands_do_not_stop_anything()
    {
        var met = new List<(int, string, bool)>();
        var stage = new EventStage { Puzzled = (command, procedure, index) => met.Add((command, procedure, index >= 0)) };
        Assert.Equal(1, Steps(stage, Begin(stage, Call(Nobody), Call(0x0C1, 36, 1, 0))));
        Assert.Equal(Nobody, Assert.Single(met).Item1); // and it says so, with the script and the point
        Assert.True(met[0].Item2 != "" && met[0].Item3);
        Assert.Equal((36, 1, 0), stage.TakeTravel());
        Assert.Null(stage.TakeTravel());
        Assert.Equal(new[] { Nobody }, stage.Unknown);
    }

    /// <summary>What one has, who is there, whether there is room; and the things a script makes happen.</summary>
    [Fact]
    public void Tokyo_asks_what_one_has_and_changes_things()
    {
        var told = new List<string>();
        var stage = new EventStage
        {
            Count = item => item * 2, Follows = demon => demon == 360, Room = many => many < 3,
            Dress = item => told.Add($"indossa {item}"), Quake = (steps, by) => told.Add($"trema {steps} {by}"), Duel = n => told.Add($"incontro {n}"),
        };
        int Asked(int command, int what) { var script = Begin(stage, Call(command, what)); Steps(stage, script); return script.Answered; }
        void Do(IEnumerable<(Op, ushort, uint)> what) => Steps(stage, Begin(stage, what));
        Assert.Equal(new[] { 10, 0 }, new[] { Asked(0x20C, 5), Asked(0x20C, 0) });
        Assert.Equal(new[] { 1, 0 }, new[] { Asked(0x200, 360), Asked(0x200, 361) });
        Assert.Equal(new[] { 1, 0 }, new[] { Asked(0x1FF, 2), Asked(0x1FF, 3) });
        Do(Call(0x05B, 186).Concat(Call(0x0EF, 10, 50)).Concat(Call(0x04B, 61)));
        Assert.Equal(new[] { "indossa 186", "trema 10 50", "incontro 61" }, told);
        Do(Call(0x055, 2));
        Assert.Equal((2, (int?)null), (stage.TakeTerminal(), stage.TakeTerminal()));
        Do(Call(0x0AB, 811, 0));
        Assert.True(Assert.Single(stage.Figures) is { Demon: true, Number: 811, Kind: FigureKind.InWorld });
        Assert.Empty(stage.Unknown);
    }

    [Fact]
    public void A_story_moves_on_step_by_step_and_is_remembered()
    {
        var log = new QuestLog();
        Assert.Equal(1, log.StepOf(11));
        log.Advance(11);
        Assert.Equal((2, true), (log.StepOf(11), log.Fresh(11)));
        log.Look(11);
        log.Advance(11, 2);
        Assert.False(log.Fresh(11)); // it is already there
        log.Advance(11, 10);
        var again = new QuestLog();
        again.Restore(log.Record());
        Assert.Equal((10, true), (again.StepOf(11), again.Fresh(11)));
        log.Advance(11, 1);
        Assert.Equal((1, false), (log.StepOf(11), log.Fresh(11)));
    }

    [Fact]
    public void Smoke_opens_in_the_first_time_and_closes_thirty_steps_late()
    {
        int[] times = { 180, 20, 180, 20 };
        Assert.Equal(new SmokeFade(1, 1), SmokeFade.At(times, closes: false, 0));
        Assert.Equal(0.5f, SmokeFade.At(times, false, 90).White, 3);
        Assert.Equal(new SmokeFade(0, 0), SmokeFade.At(times, false, 180));
        Assert.Equal(0, SmokeFade.At(times, true, 50).Smoke);
        Assert.Equal(1, SmokeFade.At(times, true, 210).Smoke);

        var stage = new EventStage { SmokeTimes = new[] { times } };
        Assert.Equal(182, Steps(stage, Begin(stage, Call(0x024, 0, 0)))); // 181 waits, counted in the game
        Assert.Equal((0f, default(SmokeFade)), (stage.Curtain, stage.Smoke));
        Assert.Equal(212, Steps(stage, Begin(stage, Call(0x024, 0, 1)))); // 211
        Assert.Equal((1f, true), (stage.Curtain, stage.White));
        Assert.Equal(1, Steps(stage, Begin(stage, Call(0x024, 9, 0)))); // a row that does not exist does not stop anything
    }

    [Fact]
    public void The_times_of_the_smoke_are_four_whole_numbers_a_row()
    {
        var table = new byte[32];
        for (int i = 0; i < 8; i++) table[i * 4] = (byte)(i + 1);
        Assert.Equal(new[] { 5, 6, 7, 8 }, SmokeFade.Read(table)[1]);
    }

    [Fact]
    public void Whitening_takes_one_step_more_than_coming_back()
    {
        var stage = new EventStage();
        Assert.Equal(27, Steps(stage, Begin(stage, Call(0x04C, 25))));
        Assert.Equal((1f, true), (stage.Curtain, stage.White));
        Assert.Equal(91, Steps(stage, Begin(stage, Call(0x04D, 90))));
        Assert.Equal(0, stage.Curtain);
    }

    [Fact]
    public void A_figure_is_hidden_shown_at_once_and_leaves_in_four_steps()
    {
        const int first = 0x300000;
        var stage = new EventStage();
        Steps(stage, Begin(stage, Call(0x0A9, 27, 0), Call(0x0B5, first)));
        Assert.Equal((27, 0f), (stage.Figures.Single().Number, stage.Figures.Single().Alpha));
        Steps(stage, Begin(stage, Call(0x0B3, first, 0)));
        Assert.Equal(1, stage.Figures.Single().Alpha);
        Steps(stage, Begin(stage, Call(0x0AA, first), Call(0x00C, 2)));
        Assert.Equal(0.25f, stage.Figures.Single().Alpha, 3);
        stage.Tick();
        Assert.Empty(stage.Figures);
        Steps(stage, Begin(stage, Call(0x0B3, first, 0))); // an old handle does no harm
        Assert.Empty(stage.Figures);
    }

    [Fact]
    public void On_the_map_a_script_places_films_poses_and_then_lets_go()
    {
        bool filming = true;
        (int, int, int)? placed = null;
        var stage = new EventStage { Place = (a, b, c) => placed = (a, b, c), Filming = () => filming };
        var script = Begin(stage, Call(0x0E2, 36, 1, 0), Call(0x0DA, 30, 0), Call(0x0E3, 36, 1), Call(0x0E4), Call(0x0E5), Call(0x0D1, 920, 110, 5, 90), Call(0x00C, 3));
        for (int i = 0; i < 9; i++) Assert.True(script.Step());
        Assert.Equal((36, 1, 0), placed);
        Assert.Equal((30, 0f), stage.Pose);
        Assert.Equal((36, 1), stage.Filmed);
        Assert.Null(stage.View);
        filming = false;
        script.Step();
        Assert.Null(stage.Filmed);
        Assert.Equal((new System.Numerics.Vector3(920, 110, 5), 90f), stage.View);
        stage.Leave();
        Assert.Null(stage.View);
        Assert.Null(stage.Pose);
    }

    /// <summary>0x0019F608: e259_02 leaves the screen red and moves on to e260_01, which does not remove it.</summary>
    [Fact]
    public void Nothing_but_the_curtain_outlives_its_script()
    {
        var stage = new EventStage();
        Steps(stage, Begin(stage, Call(0x0A0, 872, 128), Call(0x016, 0x7F0000FF, 20), Call(0x007, 1, 24)));
        Assert.True(stage.Veil);
        Assert.NotEmpty(stage.Figures);
        stage.Sweep();
        Assert.Null(stage.Veil);
        Assert.Empty(stage.Figures);
        Assert.Equal(1, stage.Curtain);
    }

    [Fact]
    public void Leaving_an_event_lifts_the_black_in_ten_steps()
    {
        var stage = new EventStage();
        Steps(stage, Begin(stage, Call(0x007, 0, 10)));
        Assert.Equal(1, stage.Curtain);
        stage.Leave();
        for (int i = 0; i < 5; i++) stage.Tick();
        Assert.Equal(0.5f, stage.Curtain, 3);
        for (int i = 0; i < 5; i++) stage.Tick();
        Assert.Equal(0, stage.Curtain, 3);
    }

    [Fact]
    public void The_signs_of_the_map_take_longer_to_go_the_first_time()
    {
        var stage = new EventStage();
        Assert.Equal(13, Steps(stage, Begin(stage, Call(0x0D9))));
        Assert.Equal(10, Steps(stage, Begin(stage, Call(0x0D9))));
        stage.Leave();
        Assert.Equal(13, Steps(stage, Begin(stage, Call(0x0D9))));
    }

    [Fact]
    public void Music_stops_only_if_it_is_the_one_named()
    {
        var stage = new EventStage();
        Steps(stage, Begin(stage, Call(0x03B, 5, 120, 0), Call(0x03C, 6, 30)));
        Assert.Equal(5, stage.Music);
        Steps(stage, Begin(stage, Call(0x03C, 5, 30)));
        Assert.Equal(0, stage.Music);
    }

    [Fact]
    public void Each_command_says_how_the_music_comes_and_goes()
    {
        var stage = new EventStage();
        var heard = new List<string>();
        stage.Tuned = (music, rises, falls) => heard.Add($"{music} {rises} {falls}");
        stage.Paused = () => heard.Add("pausa");
        stage.Resumed = () => heard.Add("ripresa");
        Steps(stage, Begin(stage, Call(0x03B, 5, 120, 0), Call(0x03C, 5, 30), Call(0x0DD), Call(0x082, 7), Call(0x083), Call(0x0DE), Call(0x0F0)));
        Assert.Equal(new[] { "5 120 45", "0 0 30", "pausa", "7 0 45", "0 0 15", "ripresa", "ripresa" }, heard);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void A_script_can_bring_reinforcements_in_silently(int sings, bool quiet)
    {
        var stage = new EventStage();
        Steps(stage, Begin(stage, Call(0x0E6, 0, sings)));
        Assert.Equal(quiet, stage.Unsung);
    }

    [Fact]
    public void Every_film_has_a_name()
    {
        Assert.Equal(26, Enumerable.Range(0, Movies.Count).Select(Movies.Name).Distinct().Count());
        Assert.Throws<ArgumentOutOfRangeException>(() => Movies.Name(26));
        Assert.Throws<ArgumentOutOfRangeException>(() => Movies.Name(-1));
    }

    // ----- Lines -----

    private static byte[] Lines(params (int Id, byte[] Text)[] all)
    {
        var o = new MemoryStream();
        var w = new BinaryWriter(o);
        w.Write(0); w.Write("MSG2"u8); w.Write(0L); w.Write(all.Length); w.Write(0x20); w.Write(0L);
        int at = 0x20 + all.Length * 16;
        foreach (var (id, text) in all) { w.Write(id); w.Write(text.Length); w.Write(at); w.Write(0); at += text.Length; }
        foreach (var (_, text) in all) w.Write(text);
        return o.ToArray();
    }

    private static byte[] Text(params object[] pieces) => pieces.SelectMany(p => p is string s ? Encoding.ASCII.GetBytes(s) : new[] { (byte)(int)p }).ToArray();

    [Fact]
    public void A_line_knows_who_speaks_and_splits_where_the_button_is_awaited()
    {
        var said = Dialogue.Parse(Lines((4, Text(0xF8, 0x13, 3, 0, 0, 0, 0xD7, 0xD2, 2, 0, "Uno.", 0xF8, 0x02, "Due.", 0xFF, 0xFF))))[4];
        Assert.Equal(new[] { (185047, VoiceManner.Soft), (0, 1) }, said.Select(p => (p.Voice, p.Manner)));
        var pages = Dialogue.Parse(Lines((4, Text(0xF8, 0x12, "Voce", 0, 0, "Chi", 0xF8, 0x01, "sei?", 0xF8, 0x02, "Parla.", 0xFF, 0xFF, "resto"))))[4];
        Assert.Equal(new[] { new DialoguePage("Voce", "Chi\nsei?", 0), new DialoguePage("Voce", "Parla.", 0) }, pages);
    }

    /// <summary>F871: who is speaking the game knows, and it goes on the name plate; if nobody says so it stays as it was.</summary>
    [Fact]
    public void A_speaker_the_game_fills_in_goes_on_the_plate()
    {
        var lines = Lines((4, Text(0xF8, 0x71, 1, 0, "Ciao.", 0xF8, 0x02, "Ancora.", 0xFF, 0xFF)));
        Assert.Equal(new[] { new DialoguePage("Angel", "Ciao.", 0), new DialoguePage("Angel", "Ancora.", 0) }, Dialogue.Parse(lines, (code, _) => code == 0x71 ? "Angel" : "?")[4]);
        Assert.Equal(new DialoguePage("", "Ciao.", 0), Dialogue.Parse(lines)[4][0]);
    }

    [Fact]
    public void Broken_lines_are_refused()
    {
        var good = Lines((4, Text("Ciao", 0xFF, 0xFF)));
        Assert.Throws<InvalidDataException>(() => Dialogue.Parse(new byte[8]));
        Assert.Throws<InvalidDataException>(() => Dialogue.Parse(good.AsSpan(0, good.Length - 3)));
        Assert.Throws<InvalidDataException>(() => Dialogue.Parse(Lines((4, Text("Ciao", 0xF8, 0x13)))));
    }

    [Fact]
    public void Eyes_open_twice_under_a_fading_white()
    {
        Assert.Equal(new Waking(Waking.Shut, 1), Waking.At(0));
        Assert.Equal(Waking.Wide, Waking.At(135).Lid);
        Assert.Equal(Waking.Shut, Waking.At(142).Lid);
        Assert.Equal(Waking.Wide, Waking.At(150).Lid);
        Assert.Equal(Waking.Shut, Waking.At(199).Lid);
        Assert.Equal(Waking.Wide, Waking.At(Waking.Lasts).Lid);
        Assert.Equal(0.7f, Waking.At(230).White, 3);
        Assert.Equal(0, Waking.At(Waking.Lasts).White, 3);

        var stage = new EventStage();
        Assert.Equal(Waking.Lasts + 2, Steps(stage, Begin(stage, Call(0x025))));
        Assert.Null(stage.Eyes);
    }

    [Fact]
    public void A_veil_is_not_the_curtain()
    {
        var stage = new EventStage();
        Steps(stage, Begin(stage, Call(0x048, 1), Call(0x008, 0, 0)));
        Assert.True(stage.Veil);
        Steps(stage, Begin(stage, Call(0x056)));
        Assert.Null(stage.Veil);
    }

    [Fact]
    public void A_coloured_veil_takes_its_steps_and_stays()
    {
        var stage = new EventStage();
        Assert.Equal(21, Steps(stage, Begin(stage, Call(0x016, 0x7F0000FF, 20)), i => Assert.Equal((i - 1) / 20f, stage.VeilAlpha, 3)));
        Assert.Equal(((byte)255, (byte)0, (byte)0), stage.VeilTint);
        Steps(stage, Begin(stage, Call(0x048, 0)));
        Assert.Equal((false, null), (stage.Veil, stage.VeilTint));
    }

    [Fact]
    public void A_figure_glides_back_to_its_place_and_stops_there()
    {
        var stage = new EventStage();
        Steps(stage, Begin(stage, Call(0x0A0, 872, 128)));
        Steps(stage, Begin(stage, Call(0x08F, 0x300000, 30)));
        Assert.InRange(stage.Figures.Single().Side, 100, 127);
        for (int i = 0; i < 40; i++) stage.Tick();
        Assert.Equal(0, stage.Figures.Single().Side);
    }

    [Fact]
    public void A_demon_joins_when_the_script_says_so()
    {
        int who = 0;
        var stage = new EventStage { Joins = n => who = n };
        Steps(stage, Begin(stage, Call(0x201, 176)));
        Assert.Equal(176, who);
    }

    /// <summary>0x00118E3C: if a bust portrait speaks, whoever stands behind is dimmed all the same, and stays dimmed when the bust leaves (e695_03).</summary>
    [Fact]
    public void Those_behind_a_talking_bust_go_dim_and_stay_dim()
    {
        var stage = new EventStage { Battle = new BattleCues(), Lines = Said(new DialoguePage("Uno", "Ciao", 0, 65536 - 395)) };
        var script = Begin(stage, Call(0x0A0, 8, -110), Call(0x146, 395), Call(0x003, 4));
        script.Step();
        stage.Tick();
        Assert.False(stage.Figures.Single().Speaks);
    }

    /// <summary>0x002523D0: 0A0 stands up a demon, and in the texts demon 8 is -8; character 8 is another one.</summary>
    [Fact]
    public void A_demon_on_stage_answers_to_its_number_below_zero()
    {
        var stage = new EventStage { Lines = Said(new DialoguePage("Uno", "Ciao", 0, 65536 - 8)) };
        var script = Begin(stage, Call(0x0A0, 8, -110), Call(0x097, 8, 110), Call(0x003, 4));
        script.Step();
        stage.Tick();
        Assert.Equal(new[] { (true, true), (false, false) }, stage.Figures.Select(f => (f.Demon, f.Speaks)));
        Assert.NotNull(stage.Message!.Tail);
    }

    /// <summary>0x001AA144, 0x00108018: whoever does not say who speaks leaves the tail as it was, in the middle if nobody has moved it; whoever names one that is not visible removes it, zero puts it back in the middle.</summary>
    [Theory]
    [InlineData(null, null, 0, 5)]
    [InlineData(9, null, 0, null)]
    [InlineData(7, null, 0, 4)]
    [InlineData(7, 0, 0, 5)]
    [InlineData(9, 7, 0, 4)]
    [InlineData(null, null, 6, 5)]
    public void The_window_points_where_the_last_name_said(int? first, int? then, int seat, int? tail)
    {
        var stage = new EventStage { Seat = seat, Lines = Said(new DialoguePage("Uno", "A", 0, first), new DialoguePage("Uno", "B", 0, then)) };
        var script = Begin(stage, Call(0x099, 7, 1), Call(0x003, 4));
        script.Step();
        for (int i = 0; i < 60; i++) { stage.Tick(); script.Step(); }
        stage.Press();
        for (int i = 0; i < 3; i++) { stage.Tick(); script.Step(); }
        Assert.Equal("B", stage.Message!.Page.Text);
        Assert.Equal(tail, stage.Message.Tail);
    }

    [Theory]
    [InlineData(0x27A, 6, 4)]
    [InlineData(0x27A, 5, 5)]
    [InlineData(0x27B, 6, 4)]
    public void In_the_bars_of_Tokyo_the_last_seat_is_on_the_right(int command, int seat, int tail)
    {
        var stage = new EventStage { Seat = seat, Lines = Said(new DialoguePage("Uno", "A", 0)) };
        Begin(stage, Call(command, 4)).Step();
        Assert.Equal(tail, stage.Message!.Tail);
    }

    [Fact]
    public void Who_is_silent_stays_in_the_dark_until_the_narrator_speaks()
    {
        var stage = new EventStage { Lines = Said(new DialoguePage("Uno", "Ciao", 0, 7, new[] { new DialogueFace(7, 3) })) };
        var script = Begin(stage, Call(0x099, 7, 1), Call(0x097, 8, 110), Call(0x003, 4));
        script.Step();
        stage.Tick();
        var (near, far) = (stage.Figures.First(), stage.Figures.Last());
        Assert.Equal((true, false), (near.Speaks, far.Speaks));
        Assert.Equal((4, 17), (stage.Message!.Tail, far.Tail));
        Assert.Equal(3, near.Pose);
        Assert.Equal(1, near.Before.Pose);
        for (int i = 0; i < 8; i++) stage.Tick();
        Assert.Equal(0, near.Before.Share);
        Assert.Equal(48 * MathF.Pow(0.7f, 9), near.Slide, 2);

        var tale = new EventStage { Lines = Said(new DialoguePage("", "Intanto", 0)) };
        var told = Begin(tale, Call(0x099, 7, 1), Call(0x006, 4));
        told.Step();
        Assert.True(tale.Message!.Narrates);
        Assert.True(tale.Figures.Single().Speaks);
    }

    [Theory]
    [InlineData(0x006, true)]
    [InlineData(0x021, false)] // e185_02 in the original
    [InlineData(0x026, false)]
    [InlineData(0x051, false)]
    public void Only_one_way_of_telling_lights_everybody(int command, bool lit)
    {
        var stage = new EventStage { Lines = Said(new DialoguePage("Uno", "Ciao", 0, 7, new[] { new DialogueFace(7, 3) })) };
        Begin(stage, Call(0x099, 7, 1), Call(0x097, 8, 110), Call(0x003, 4)).Step();
        stage.Lines = Said(new DialoguePage("", "Intanto", 0));
        Begin(stage, Call(command, 4)).Step();
        Assert.Equal((true, lit), (stage.Figures.First().Speaks, stage.Figures.Last().Speaks));
    }

    [Fact]
    public void Figures_come_and_go_in_the_steps_asked()
    {
        var stage = new EventStage();
        Steps(stage, Begin(stage, Call(0x097, 153, 0)));
        var one = stage.Figures.Single();
        int handle = 0x300000;
        Steps(stage, Begin(stage, Call(0x0A6, handle)));
        Assert.Equal(0, one.Alpha);
        Steps(stage, Begin(stage, Call(0x0A4, handle, 10)));
        for (int i = 0; i < 4; i++) stage.Tick();
        Assert.Equal(0.5f, one.Alpha, 3);
        for (int i = 0; i < 5; i++) stage.Tick();
        Assert.Equal(1, one.Alpha, 3);
        Steps(stage, Begin(stage, Call(0x098, handle)));
        for (int i = 0; i < 3; i++) stage.Tick();
        Assert.Empty(stage.Figures);
    }

    /// <summary>Two shots: in the first figure A is on the left, in the second on the right. The backdrop is behind.</summary>
    private static CloseCut[] Cuts()
    {
        CloseCut One(float x) => new("prova", new[] { new CloseEye(new(x, 0, 200), new(x, 0, 0), 0, 0.4f), new CloseEye(new(x + 1, 0, 200), new(x, 0, 0), 0, 0.4f) },
            new[] { new[] { new System.Numerics.Vector3(0, 0, -100) }, new[] { new System.Numerics.Vector3(x, 0, 0) }, null, null });
        return Enumerable.Range(0, 12).Select(i => One(i == 1 ? 30 : -30)).ToArray();
    }

    /// <summary>0x001CE8A4, 0x001CE900: this is how the bigger demons come in.</summary>
    [Fact]
    public void A_close_up_looms_black_and_then_takes_the_light()
    {
        const int demon = 0x400000;
        var stage = new EventStage { Cuts = Cuts() };
        Steps(stage, Begin(stage, Call(0x08B, 7), Call(0x087, 0, 0, 0), Call(0x08D, demon, 1), Call(0x0A8, demon, 30)));
        for (int i = 0; i < 40; i++) stage.Tick();
        var card = stage.Close!.Cards.Single(c => c.Person == 7);
        Assert.Equal((1f, 0f), (card.Alpha, card.Light)); // a silhouette remains
        Steps(stage, Begin(stage, Call(0x09F, demon, 30)));
        stage.Tick();
        Assert.Equal((1f, 1f), (card.Alpha, card.Light));
    }

    [Fact]
    public void The_camera_flies_from_one_cut_to_the_next_and_the_words_wait()
    {
        const int back = 0x400000, person = 0x400001;
        var stage = new EventStage { Cuts = Cuts(), Lines = Said(new DialoguePage("Chi", "Ciao", 0, 7)) };
        Steps(stage, Begin(stage, Call(0x089, 1), Call(0x08B, 7), Call(0x087, 0, 0, 0), Call(0x08D, person, 1)));
        for (int i = 0; i < 6; i++) stage.Tick();
        Assert.Equal(new[] { 0, 7 }, stage.Close!.Cards.Select(c => c.Person));
        Assert.All(stage.Close.Cards, c => Assert.Equal(1, c.Alpha));
        Assert.Equal(-29, stage.Close.Eye.From.X); // the finished shot stays on the last frame

        var script = Begin(stage, Call(0x087, 1, 0, 10), Call(0x003, 4));
        script.Step();
        for (int i = 0; i < 5; i++) stage.Tick();
        Assert.True(stage.Close.Flying);
        Assert.Equal(0.5f, stage.Close.Eye.From.X, 2);
        Assert.Equal(0, stage.Message!.Growth);
        Assert.Equal(4, stage.Message.Tail);
        for (int i = 0; i < 6; i++) stage.Tick();
        Assert.False(stage.Close.Flying);
        Assert.Equal(30, stage.Close.Cards.Last().Place.X);
        Assert.True(stage.Message.Growth > 0);

        Steps(stage, Begin(stage, Call(0x08C, person), Call(0x08C, back), Call(0x086)));
        Assert.Null(stage.Close);
    }

    [Fact]
    public void The_empty_cut_sends_everybody_away_and_the_backdrop_comes_back_with_the_next_one()
    {
        const int person = 0x400001;
        var stage = new EventStage { Cuts = Cuts() };
        Steps(stage, Begin(stage, Call(0x089, 1), Call(0x08B, 7), Call(0x087, 0, 0, 0), Call(0x08D, person, 1)));
        for (int i = 0; i < 6; i++) stage.Tick();
        Steps(stage, Begin(stage, Call(0x087, CloseStage.Clear, 0, 20)));
        for (int i = 0; i < 22; i++) stage.Tick();
        Assert.Empty(stage.Close!.Cards);
        Steps(stage, Begin(stage, Call(0x087, 1, 0, 30), Call(0x08D, person, 1)));
        for (int i = 0; i < 32; i++) stage.Tick();
        Assert.Equal(new[] { 0, 7 }, stage.Close.Cards.Select(c => c.Person));
        Assert.All(stage.Close.Cards, c => Assert.Equal(1, c.Alpha));
    }

    [Fact]
    public void A_face_asked_of_somebody_never_seen_is_lost_and_later_it_blends()
    {
        const int person = 0x400000;
        var stage = new EventStage { Cuts = Cuts() };
        Steps(stage, Begin(stage, Call(0x08B, 7), Call(0x087, 0, 0, 0), Call(0x08D, person, 1), Call(0x08E, person, 2)));
        for (int i = 0; i < 6; i++) stage.Tick();
        var card = stage.Close!.Cards.Single();
        Assert.Equal(1, card.Pose);
        Steps(stage, Begin(stage, Call(0x08E, person, 2)));
        Assert.Equal((2, 1), (card.Pose, card.Before!.Value.Pose));
        for (int i = 0; i < 6; i++) stage.Tick();
        Assert.Null(card.Before);
    }

    [Fact]
    public void The_cuts_survive_being_written()
    {
        using var file = new MemoryStream();
        using (var writer = new BinaryWriter(file, System.Text.Encoding.UTF8, leaveOpen: true)) CloseCut.Write(writer, Cuts());
        file.Position = 0;
        var again = CloseCut.Read(new BinaryReader(file));
        Assert.Equal(12, again.Length);
        Assert.Equal(Cuts()[1].Eyes, again[1].Eyes);
        Assert.Equal(30, again[1].Spot(1, 99)!.Value.X);
        Assert.Null(again[1].Spot(2, 0));
    }

    [Fact]
    public void A_text_says_who_speaks_and_which_face_they_make()
    {
        var pages = Dialogue.Parse(Lines((4, Text(0xF8, 0x7A, 7, 0, 0xF8, 0x7B, 7, 0, 2, 0, 1, 0, 3, 0, "Uno.", 0xF8, 0x02, "Due.", 0xFF, 0xFF))))[4];
        Assert.Equal(new int?[] { 7, 7 }, pages.Select(p => p.Person));
        Assert.Equal(new[] { new DialogueFace(7, 2, 1, 3) }, pages[0].Faces);
        Assert.Null(pages[1].Faces);
    }

    [Fact]
    public void The_cast_table_finds_a_face_by_person_pose_and_dress()
    {
        var own = new byte[4 + 12 * 20];
        own[0] = 7;
        for (int i = 4; i < own.Length; i += 2) own[i] = (byte)(i / 2);
        var cast = new CastTable(Fake.Tbcr((44, new byte[44]), (4, own)), Fake.Tbcr((2, new byte[] { 9, 0 }), (2, new byte[] { 5, 0, 6, 0 })));
        Assert.Equal((2, 3, 4), (cast.Bust(7, 1), cast.Close(7, 1), cast.Close(7, 1, 1, 2)));
        Assert.Equal((12, 16), (cast.Bust(7, 2), cast.Close(7, 2, 2, 1)));
        Assert.Null(cast.Bust(8, 1));
        Assert.Equal((9, 6), (cast.Picture(1), cast.Backdrop(2)));
        Assert.Null(cast.Backdrop(3));
    }

    /// <summary>The first visit from B ends with 9, 1, 0F7: the number, then the type.</summary>
    [Fact]
    public void AScriptOpensAShopByNumberAndKind()
    {
        var stage = new EventStage();
        var script = Begin(stage, Call(0x0F7, 1, 9));
        for (int i = 0; i < 3; i++) script.Step();
        Assert.Equal((9, true), stage.Market);
    }

    /// <summary>The passage between two areas of the world map, as written in l001: it shrinks, flies, lands on the other side, grows back.</summary>
    [Fact]
    public void A_script_carries_the_token_to_another_region()
    {
        var seen = new List<string>();
        int flying = 0;
        var stage = new EventStage
        {
            Token = mood => seen.Add($"pedina {mood}"),
            Fly = (from, to) => { seen.Add($"vola {from.Part}.{from.Place} {to.Part}.{to.Place}"); flying = 3; },
            Flying = () => flying-- > 0,
            Land = (part, place) => seen.Add($"posa {part}.{place}"),
        };
        var script = Begin(stage, Call(0xEC, 1), Call(0xE9, 0, 0, 6, 17), Call(0xEA), Call(0xEB, 6, 17), Call(0xEC, 2), Call(0xCC, 101, 8, 13), Call(0xC9), Call(0xE1, 0), Call(0xE6, 0, 1));
        Assert.True(Steps(stage, script) >= 3);
        Assert.Equal(new[] { "pedina 2", "vola 0.0 6.17", "posa 6.17", "pedina 3" }, seen);
        Assert.Equal((101, 8, 13), stage.TakeTravel());
        Assert.Empty(stage.Unknown);
    }

    [Fact]
    public void QuelCheUnaProceduraManda()
    {
        var file = Flw0File.Parse(Fake.Flw0("ascensore", Array.Empty<int>(), Call(0x0CA, 18, 2, 0).Concat(Call(0x021, 100)).Concat(Call(0x0CA, 18, 3, 1)).Append(I(Op.End)).ToArray()));
        Assert.Equal(new[] { new[] { 18, 2, 0 }, new[] { 18, 3, 1 } }, file.Sent("ascensore", 0x0CA, 3));
        Assert.Empty(file.Sent("un'altra", 0x0CA, 3));
    }

    /// <summary>e531 writes a length shorter than its texts, and e504 the passwords in wide characters: "Erawan" at the black market.</summary>
    [Fact]
    public void Texts_run_to_the_end_and_command_words_are_read()
    {
        var bytes = Fake.Flw0("prova", Array.Empty<int>(), I(Op.PushStr, 0), I(Op.PushStr, 12), I(Op.End))
            .Concat("l001_04to05\0"u8.ToArray()).Concat(new byte[] { 0x82, 0x64, 0x82, 0x92, 0x82, 0x81, 0x81, 0x40, 0x82, 0x51, 0 }).ToArray();
        var file = Flw0File.Parse(bytes);
        Assert.Equal("l001_04to05", file.TextAt(0));
        Assert.Equal("Era 2", file.TextAt(12));
    }
}
