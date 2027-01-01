using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>La macchina degli script, con programmi inventati.</summary>
public class EventTests
{
    /// <summary>1 segna l'argomento, 2 aspetta tanti passi, 3 risponde con il doppio, 4 segna due argomenti.</summary>
    private sealed class Notes : ICommands
    {
        public List<string> Said { get; } = new();
        public bool Run(int command, Script s)
        {
            switch (command)
            {
                case 1: Said.Add(s.Int(0).ToString()); return true;
                case 2: return s.Elapsed >= s.Int(0);
                case 3: s.Answer(s.Int(0) * 2); return true;
                case 4: Said.Add($"{s.Int(0)},{s.Int(1)}"); return true;
                default: Said.Add(s.Float(0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)); return true;
            }
        }
    }

    private static readonly Dictionary<int, int> Takes = new() { [1] = 1, [2] = 1, [3] = 1, [4] = 2, [5] = 1 };

    private static (Script Script, Notes Notes) Start(int[] jumps, params (Op, ushort, uint)[] code)
    {
        var notes = new Notes();
        return (new Script(Flw0File.Parse(Fake.Flw0("prova", jumps, code)), "prova", notes, new Shared(), Takes), notes);
    }

    private static (Op, ushort, uint) I(Op op, int operand = 0, uint wide = 0) => (op, (ushort)operand, wide);

    private static List<string> Play(int[] jumps, params (Op, ushort, uint)[] code)
    {
        var (script, notes) = Start(jumps, code);
        while (script.Step()) { }
        return notes.Said;
    }

    [Fact]
    public void Waiting_takes_exactly_that_many_steps()
    {
        var (script, notes) = Start(Array.Empty<int>(), I(Op.Proc), I(Op.PushIS, 3), I(Op.Comm, 2), I(Op.PushIS, 7), I(Op.Comm, 1), I(Op.End));
        for (int i = 0; i < 3; i++) { Assert.True(script.Step()); Assert.Empty(notes.Said); }
        Assert.False(script.Step());
        Assert.Equal(new[] { "7" }, notes.Said);
    }

    [Fact]
    public void The_first_argument_is_the_last_one_pushed() =>
        Assert.Equal(new[] { "8,5" }, Play(Array.Empty<int>(), I(Op.PushIS, 5), I(Op.PushIS, 8), I(Op.Comm, 4), I(Op.End)));

    [Theory]
    [InlineData(Op.Add, 13)] [InlineData(Op.Sub, 3)] [InlineData(Op.Mul, 40)] [InlineData(Op.Div, 1)]
    [InlineData(Op.Less, 0)] [InlineData(Op.Greater, 1)] [InlineData(Op.LessEq, 0)] [InlineData(Op.GreaterEq, 1)]
    [InlineData(Op.Eq, 0)] [InlineData(Op.Neq, 1)] [InlineData(Op.And, 1)] [InlineData(Op.Or, 1)]
    public void Sums_have_the_last_one_pushed_on_the_left(Op op, int expected) =>
        Assert.Equal(new[] { expected.ToString() }, Play(Array.Empty<int>(), I(Op.PushIS, 5), I(Op.PushIS, 8), I(op), I(Op.Comm, 1), I(Op.End)));

    [Fact]
    public void One_real_number_makes_the_sum_real() =>
        Assert.Equal(new[] { "2.5" }, Play(Array.Empty<int>(), I(Op.PushIS, 1), I(Op.PushF, 0, BitConverter.SingleToUInt32Bits(1.5f)), I(Op.Add), I(Op.Comm, 5), I(Op.End)));

    [Fact]
    public void An_answer_can_be_kept_in_a_variable() =>
        Assert.Equal(new[] { "-42" }, Play(Array.Empty<int>(), I(Op.PushIS, 21), I(Op.Comm, 3), I(Op.PushReg), I(Op.PopLIX, 2), I(Op.PushLIX, 2), I(Op.Minus), I(Op.Comm, 1), I(Op.End)));

    [Theory]
    [InlineData(0, "2")] [InlineData(1, "1")]
    public void If_jumps_when_the_answer_is_no(int value, string expected) =>
        // 0 valore, 1 se, 2-3 segna 1, 4 fine, 5-6 segna 2, 7 fine
        Assert.Equal(new[] { expected }, Play(new[] { 5 }, I(Op.PushIS, value), I(Op.If), I(Op.PushIS, 1), I(Op.Comm, 1), I(Op.End), I(Op.PushIS, 2), I(Op.Comm, 1), I(Op.End)));

    [Fact]
    public void Wide_numbers_take_two_places_when_counting_jumps() =>
        // 0-1 numero largo, 2 segna, 3 salta a 6, 4-5 mai, 6 fine
        Assert.Equal(new[] { "70000" }, Play(new[] { 6 }, I(Op.PushI, 0, 70000), I(Op.Comm, 1), I(Op.Goto), I(Op.PushIS, 9), I(Op.Comm, 1), I(Op.End)));

    [Fact]
    public void A_forgotten_argument_counts_as_zero() =>
        Assert.Equal(new[] { "8,0" }, Play(Array.Empty<int>(), I(Op.PushIS, 8), I(Op.Comm, 4), I(Op.End)));

    [Fact]
    public void The_command_table_skips_empty_places_and_survives_a_file()
    {
        var program = new byte[0x306038 + 642 * 8];
        void Put(int i, uint function, int takes)
        {
            BitConverter.TryWriteBytes(program.AsSpan(0x306038 + i * 8), function);
            BitConverter.TryWriteBytes(program.AsSpan(0x306038 + i * 8 + 4), takes);
        }
        Put(0, 0x00100000, 1); Put(641, 0x00100010, 5);
        var table = CommandTable.Read(program);
        Assert.Equal(new Dictionary<int, int> { [0] = 1, [641] = 5 }, table);
        var text = new StringWriter();
        CommandTable.Save(table, text);
        Assert.Equal(table, CommandTable.Load(new StringReader(text.ToString())));
        Put(3, 0x00100001, 1); // non può essere una funzione
        Assert.Empty(CommandTable.Read(program));
        Assert.Empty(CommandTable.Read(new byte[16]));
    }

    [Fact]
    public void A_program_that_never_waits_is_stopped()
    {
        var (script, _) = Start(new[] { 0 }, I(Op.Goto));
        Assert.Throws<InvalidOperationException>(() => script.Step());
    }

    [Fact]
    public void Unknown_commands_and_procedures_are_refused()
    {
        var (script, _) = Start(Array.Empty<int>(), I(Op.Comm, 99), I(Op.End));
        Assert.Throws<InvalidDataException>(() => script.Step());
        Assert.Throws<InvalidDataException>(() => new Script(Flw0File.Parse(Fake.Flw0("prova", I(Op.End))), "altra", new Notes(), new Shared(), Takes));
    }
}
