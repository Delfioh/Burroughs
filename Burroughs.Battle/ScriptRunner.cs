using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>Un comando nativo: quanti argomenti prende dalla pila e che cosa risponde (0 se non risponde).</summary>
public readonly record struct NativeCommand(int Arguments, Func<int[], int> Run);

/// <summary>
/// Esegue una procedura FlowScript dall'inizio alla fine. Basta per l'IA dei nemici, che decide in un colpo solo; gli
/// script degli eventi hanno comandi che aspettano, e chiederanno di fermarsi e riprendere.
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

    /// <summary>I comandi che lo script usa e che non sappiamo eseguire.</summary>
    public IEnumerable<int> Missing => _script.Code.Where(c => c.Op == Op.Comm && !_commands.ContainsKey(c.Operand)).Select(c => (int)c.Operand).Distinct();

    public void Run(int procedure = 0)
    {
        var stack = new Stack<int>();
        var back = new Stack<(int At, int[] Locals)>();
        var locals = new int[256];
        int answer = 0, now = Position(_script.Procedures, procedure);
        int Pop() => stack.Count > 0 ? stack.Pop() : throw new InvalidDataException("Lo script legge da una pila vuota.");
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
                // qui | e & e non || e &&: i due valori vanno tolti entrambi dalla pila
                case Op.Or: Push((Pop() != 0) | (Pop() != 0)); break;
                case Op.And: Push((Pop() != 0) & (Pop() != 0)); break;
                case Op.Eq: Push(Pop() == Pop()); break;
                case Op.Neq: Push(Pop() != Pop()); break;
                // il primo valore è quello in cima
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
                        throw new NotSupportedException($"Comando nativo {c.Operand:X3} sconosciuto.");
                    var arguments = new int[command.Arguments];
                    for (int i = 0; i < arguments.Length; i++) arguments[i] = Pop(); // il primo è in cima
                    answer = command.Run(arguments);
                    break;
                default: throw new NotSupportedException($"Istruzione {c.Op} non ancora eseguibile.");
            }
        }
        throw new InvalidDataException("Lo script non finisce.");
    }

    private int Position(IReadOnlyList<Label> labels, int index) =>
        index < labels.Count && _at.TryGetValue(labels[index].Index, out int at) ? at
            : throw new InvalidDataException($"Etichetta {index} fuori dallo script.");
}
