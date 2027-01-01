using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>Whoever executes the native commands. Returns false to be called again at the next step, as in the game.</summary>
public interface ICommands
{
    bool Run(int command, Script script);
}

/// <summary>The variables that all scripts see (0x004C4744 integers, 0x004C4D44 floating point).</summary>
public sealed class Shared
{
    public const int Count = 384;
    public int[] Whole { get; } = new int[Count];
    public float[] Real { get; } = new float[Count];
}

/// <summary>
/// A procedure of a .bf script being executed (loop at 0x0019DFBC, instructions at 0x0044DED0). At every step it goes on until a command
/// asks to wait. <see cref="Elapsed"/> counts how many times it has already asked: the commands that take time use it as a clock.
/// </summary>
public sealed class Script
{
    private enum Kind : byte { Whole, Real, Return, Text }
    private readonly record struct Value(Kind Kind, int Whole, float Real = 0);

    /// <summary>How many instructions without ever waiting: beyond that it is an endless loop, and the real game would hang.</summary>
    private const int Limit = 1_000_000;

    private readonly Flw0File _file;
    private readonly Shared _shared;
    private readonly ICommands _commands;
    private readonly IReadOnlyDictionary<int, int> _takes;
    private readonly Dictionary<int, int> _at = new();
    private readonly List<Value> _stack = new();
    private readonly Dictionary<int, int> _whole = new();
    private readonly Dictionary<int, float> _real = new();
    private Value _answer;
    private int _next;

    public string Name { get; }
    /// <summary>Which instruction it is at, counting like the file: PushI and PushF take two.</summary>
    public int Index => _next < _file.Code.Count ? _file.Code[_next].Index : -1;
    public int Elapsed { get; private set; }
    public bool Done { get; private set; }

    /// <param name="takes">How many arguments each command takes (the table at 0x00406038).</param>
    public Script(Flw0File file, string procedure, ICommands commands, Shared shared, IReadOnlyDictionary<int, int> takes)
    {
        (_file, _commands, _shared, _takes, Name) = (file, commands, shared, takes, procedure);
        for (int i = 0; i < file.Code.Count; i++) _at[file.Code[i].Index] = i;
        var start = file.Procedures.Where(p => p.Name == procedure).ToArray();
        if (start.Length == 0) throw new InvalidDataException($"There is no procedure {procedure}.");
        Go(start[0].Index);
    }

    /// <summary>Argument number i, counting from the last one pushed.</summary>
    public int Int(int i) => ToInt(_stack[^(i + 1)]);
    public float Float(int i) => ToFloat(_stack[^(i + 1)]);
    /// <summary>Null if it is not a text.</summary>
    public string? Text(int i) => _stack[^(i + 1)] is { Kind: Kind.Text } v ? _file.TextAt(v.Whole) : null;
    /// <summary>The last answer: for whoever called the procedure it is its result.</summary>
    public int Answered => ToInt(_answer);
    public void Answer(int value) => _answer = new(Kind.Whole, value);
    public void Answer(float value) => _answer = new(Kind.Real, 0, value);

    /// <summary>One step. False when it is over.</summary>
    public bool Step()
    {
        for (int i = 0; !Done; i++)
        {
            if (i == Limit) throw new InvalidOperationException($"{Name} loops without ever waiting, instruction {Index}.");
            if (!One()) { Elapsed++; return true; }
            Elapsed = 0;
        }
        return false;
    }

    private void Go(int index)
    {
        if (!_at.TryGetValue(index, out _next)) throw new InvalidDataException($"{Name} jumps to {index}, which is not an instruction.");
    }

    /// <summary>One instruction; false if it has to be redone at the next step.</summary>
    private bool One()
    {
        if (_next >= _file.Code.Count) throw new InvalidDataException($"{Name} runs past the end of the code.");
        var one = _file.Code[_next];
        int n = one.Operand;
        switch (one.Op)
        {
            case Op.PushI: Push(unchecked((int)one.Wide)); break;
            case Op.PushF: Push(BitConverter.UInt32BitsToSingle(one.Wide)); break;
            case Op.PushIX: Push(_shared.Whole[n]); break;
            case Op.PushIF: Push(_shared.Real[n]); break;
            case Op.PushReg: _stack.Add(_answer); break;
            case Op.PopIX: _shared.Whole[n] = ToInt(Pop()); break;
            case Op.PopFX: _shared.Real[n] = ToFloat(Pop()); break;
            case Op.PushIS: Push(n); break; // unsigned: whoever wants a negative number adds Minus
            case Op.PushLIX: Push(_whole.GetValueOrDefault(n)); break;
            case Op.PushLFX: Push(_real.GetValueOrDefault(n)); break;
            case Op.PopLIX: _whole[n] = ToInt(Pop()); break;
            case Op.PopLFX: _real[n] = ToFloat(Pop()); break;
            case Op.PushStr: _stack.Add(new(Kind.Text, n)); break;
            case Op.Proc or Op.Run: break;
            case Op.Comm: return Command(n);
            case Op.End:
                if (_stack.Count == 0) { Done = true; return true; }
                Go(ToInt(Pop()) + 1);
                return true;
            case Op.Jump: Go(_file.Procedures[n].Index); return true;
            case Op.Call:
                _stack.Add(new(Kind.Return, one.Index));
                Go(_file.Procedures[n].Index);
                return true;
            case Op.Goto: Go(_file.Jumps[n].Index); return true;
            case Op.If:
                if (Truth(Pop())) break;
                Go(_file.Jumps[n].Index);
                return true;
            case Op.Minus: Push(Pop() is var m && IsReal(m) ? new Value(Kind.Real, 0, -ToFloat(m)) : new Value(Kind.Whole, -ToInt(m))); break;
            case Op.Not: Push(Truth(Pop()) ? 0 : 1); break;
            case >= Op.Add and <= Op.GreaterEq: Two(one.Op); break;
            default: throw new InvalidDataException($"{Name}: instruction {one.Op}, which the game does not have.");
        }
        _next++;
        return true;
    }

    private bool Command(int number)
    {
        if (!_takes.TryGetValue(number, out int takes)) throw new InvalidDataException($"{Name} calls command {number:X3}, which does not exist.");
        // Four scripts of the game (e172_01, e173, e175, e176) forget an argument: there the stack stays out of line and from then on everything is zero (seen in the original). Three are never opened by anyone.
        while (_stack.Count < takes) _stack.Insert(0, default);
        if (!_commands.Run(number, this)) return false;
        _stack.RemoveRange(_stack.Count - takes, takes);
        _next++;
        return true;
    }

    /// <summary>The first one off the stack goes on the left: PushIS 5, PushIS 8, Sub gives 3 (0x002A0FEC). One floating point number is enough to make all of them so.</summary>
    private void Two(Op op)
    {
        Value a = Pop(), b = Pop();
        if (IsReal(a) || IsReal(b))
        {
            float x = ToFloat(a), y = ToFloat(b);
            switch (op)
            {
                case Op.Add: Push(x + y); return;
                case Op.Sub: Push(x - y); return;
                case Op.Mul: Push(x * y); return;
                case Op.Div: Push(x / y); return;
            }
            Push(Holds(op, x.CompareTo(y), x != 0, y != 0));
            return;
        }
        int i = ToInt(a), j = ToInt(b);
        Push(op switch
        {
            Op.Add => i + j, Op.Sub => i - j, Op.Mul => i * j,
            Op.Div => j == 0 ? throw new DivideByZeroException($"{Name} divides by zero, instruction {Index}.") : i / j,
            _ => Holds(op, i.CompareTo(j), i != 0, j != 0),
        });
    }

    private static int Holds(Op op, int order, bool a, bool b) => (op switch
    {
        Op.Or => a || b, Op.And => a && b, Op.Eq => order == 0, Op.Neq => order != 0,
        Op.Less => order < 0, Op.Greater => order > 0, Op.LessEq => order <= 0, _ => order >= 0,
    }) ? 1 : 0;

    private void Push(int v) => _stack.Add(new(Kind.Whole, v));
    private void Push(float v) => _stack.Add(new(Kind.Real, 0, v));
    private void Push(Value v) => _stack.Add(v);

    private Value Pop()
    {
        if (_stack.Count == 0) throw new InvalidDataException($"{Name}: the stack is empty at instruction {Index}.");
        var last = _stack[^1];
        _stack.RemoveAt(_stack.Count - 1);
        return last;
    }

    private static bool IsReal(Value v) => v.Kind == Kind.Real;
    private static bool Truth(Value v) => IsReal(v) ? v.Real != 0 : v.Whole != 0;
    private static int ToInt(Value v) => v.Kind == Kind.Real ? (int)v.Real : v.Kind == Kind.Text ? 0 : v.Whole;
    private static float ToFloat(Value v) => v.Kind == Kind.Real ? v.Real : v.Kind == Kind.Text ? 0 : v.Whole;
}
