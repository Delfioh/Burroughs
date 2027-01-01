using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>A native command: how many arguments it takes from the stack and what it answers (0 if it does not answer).</summary>
public readonly record struct NativeCommand(int Arguments, Func<int[], int> Run);

/// <summary>
/// Runs a FlowScript procedure from start to end. Enough for the enemy AI, which decides in one go; event
/// scripts have commands that wait, and will need to stop and resume.
/// </summary>
public sealed class ScriptRunner
{
    private const int StepLimit = 100_000;
    private readonly Flw0File _script;
    private readonly IReadOnlyDictionary<int, NativeCommand> _commands;
    private readonly Dictionary<int, int> _at = new();

    public ScriptRunner(Flw0File script, IReadOnlyDictionary<int, NativeCommand> commands)
    {
        _script = script;
        _commands = commands;
        for (int i = 0; i < script.Code.Count; i++) _at[script.Code[i].Index] = i;
    }

    /// <summary>The commands that the script uses and that we do not know how to run.</summary>
    public IEnumerable<int> Missing => _script.Code.Where(c => c.Op == Op.Comm && !_commands.ContainsKey(c.Operand)).Select(c => (int)c.Operand).Distinct();

    public void Run(int procedure = 0)
    {
        var stack = new Stack<int>();
        var back = new Stack<(int At, int[] Locals)>();
        var locals = new int[256];
        int answer = 0, now = Position(_script.Procedures, procedure);
        int Pop() => stack.Count > 0 ? stack.Pop() : throw new InvalidDataException("The script reads from an empty stack.");
        void Push(bool b) => stack.Push(b ? 1 : 0);

        for (int steps = 0; steps < StepLimit; steps++)
        {
            if (now >= _script.Code.Count) return;
            var c = _script.Code[now++];
            switch (c.Op)
            {
                case Op.Proc: break;
                case Op.PushI: stack.Push((int)c.Wide); break;
                case Op.PushIS: stack.Push((short)c.Operand); break;
                case Op.PushReg: stack.Push(answer); break;
                case Op.PopReg: answer = Pop(); break;
                case Op.PushLIX: stack.Push(locals[c.Operand]); break;
                case Op.PopLIX: locals[c.Operand] = Pop(); break;
                case Op.Add: stack.Push(Pop() + Pop()); break;
                case Op.Sub: { int a = Pop(), b = Pop(); stack.Push(a - b); break; }
                case Op.Mul: stack.Push(Pop() * Pop()); break;
                case Op.Div: { int a = Pop(), b = Pop(); stack.Push(b == 0 ? 0 : a / b); break; }
                case Op.Minus: stack.Push(-Pop()); break;
                case Op.Not: Push(Pop() == 0); break;
                // here | and & are not || and &&: both values must be popped from the stack
                case Op.Or: Push((Pop() != 0) | (Pop() != 0)); break;
                case Op.And: Push((Pop() != 0) & (Pop() != 0)); break;
                case Op.Eq: Push(Pop() == Pop()); break;
                case Op.Neq: Push(Pop() != Pop()); break;
                // the first value is the one on top
                case Op.Less: Push(Pop() < Pop()); break;
                case Op.Greater: Push(Pop() > Pop()); break;
                case Op.LessEq: Push(Pop() <= Pop()); break;
                case Op.GreaterEq: Push(Pop() >= Pop()); break;
                case Op.If: if (Pop() == 0) now = Position(_script.Jumps, c.Operand); break;
                case Op.Goto: now = Position(_script.Jumps, c.Operand); break;
                case Op.Jump: now = Position(_script.Procedures, c.Operand); break;
                case Op.Call: back.Push((now, locals)); locals = new int[256]; now = Position(_script.Procedures, c.Operand); break;
                case Op.End:
                    if (back.Count == 0) return;
                    (now, locals) = back.Pop();
                    break;
                case Op.Comm:
                    if (!_commands.TryGetValue(c.Operand, out var command))
                        throw new NotSupportedException($"Unknown native command {c.Operand:X3}.");
                    var arguments = new int[command.Arguments];
                    for (int i = 0; i < arguments.Length; i++) arguments[i] = Pop(); // the first is on top
                    answer = command.Run(arguments);
                    break;
                default: throw new NotSupportedException($"Instruction {c.Op} cannot be run yet.");
            }
        }
        throw new InvalidDataException("The script does not end.");
    }

    private int Position(IReadOnlyList<Label> labels, int index) =>
        index < labels.Count && _at.TryGetValue(labels[index].Index, out int at) ? at
            : throw new InvalidDataException($"Label {index} outside the script.");
}
