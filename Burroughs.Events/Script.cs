using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>Chi esegue i comandi nativi. Risponde falso per farsi richiamare al passo dopo, come nel gioco.</summary>
public interface ICommands
{
    bool Run(int command, Script script);
}

/// <summary>Le variabili che tutti gli script vedono (0x004C4744 interi, 0x004C4D44 con la virgola).</summary>
public sealed class Shared
{
    public const int Count = 384;
    public int[] Whole { get; } = new int[Count];
    public float[] Real { get; } = new float[Count];
}

/// <summary>
/// Una procedura di uno script .bf in esecuzione (ciclo a 0x0019DFBC, istruzioni a 0x0044DED0). A ogni passo va avanti finché un comando
/// chiede di aspettare. <see cref="Elapsed"/> conta quante volte l'ha già chiesto: i comandi che durano lo usano come orologio.
/// </summary>
public sealed class Script
{
    private enum Kind : byte { Whole, Real, Return, Text }
    private readonly record struct Value(Kind Kind, int Whole, float Real = 0);

    /// <summary>Quante istruzioni senza mai aspettare: oltre è un giro a vuoto, e il gioco vero si bloccherebbe.</summary>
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
    /// <summary>A quale istruzione è, contando come il file: PushI e PushF ne occupano due.</summary>
    public int Index => _next < _file.Code.Count ? _file.Code[_next].Index : -1;
    public int Elapsed { get; private set; }
    public bool Done { get; private set; }

    /// <param name="takes">Quanti argomenti toglie ogni comando (la tabella a 0x00406038).</param>
    public Script(Flw0File file, string procedure, ICommands commands, Shared shared, IReadOnlyDictionary<int, int> takes)
    {
        (_file, _commands, _shared, _takes, Name) = (file, commands, shared, takes, procedure);
        for (int i = 0; i < file.Code.Count; i++) _at[file.Code[i].Index] = i;
        var start = file.Procedures.Where(p => p.Name == procedure).ToArray();
        if (start.Length == 0) throw new InvalidDataException($"La procedura {procedure} non c'è.");
        Go(start[0].Index);
    }

    /// <summary>L'argomento numero i, contando dall'ultimo messo.</summary>
    public int Int(int i) => ToInt(_stack[^(i + 1)]);
    public float Float(int i) => ToFloat(_stack[^(i + 1)]);
    /// <summary>Null se non è un testo.</summary>
    public string? Text(int i) => _stack[^(i + 1)] is { Kind: Kind.Text } v ? _file.TextAt(v.Whole) : null;
    /// <summary>L'ultima risposta: per chi ha chiamato la procedura è il suo risultato.</summary>
    public int Answered => ToInt(_answer);
    public void Answer(int value) => _answer = new(Kind.Whole, value);
    public void Answer(float value) => _answer = new(Kind.Real, 0, value);

    /// <summary>Un passo. Falso quando è finita.</summary>
    public bool Step()
    {
        for (int i = 0; !Done; i++)
        {
            if (i == Limit) throw new InvalidOperationException($"{Name} gira senza mai aspettare, istruzione {Index}.");
            if (!One()) { Elapsed++; return true; }
            Elapsed = 0;
        }
        return false;
    }

    private void Go(int index)
    {
        if (!_at.TryGetValue(index, out _next)) throw new InvalidDataException($"{Name} salta a {index}, che non è un'istruzione.");
    }

    /// <summary>Un'istruzione; falso se bisogna rifarla al passo dopo.</summary>
    private bool One()
    {
        if (_next >= _file.Code.Count) throw new InvalidDataException($"{Name} esce dal codice.");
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
            case Op.PushIS: Push(n); break; // senza segno: chi vuole un numero negativo aggiunge Minus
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
            default: throw new InvalidDataException($"{Name}: istruzione {one.Op} che il gioco non ha.");
        }
        _next++;
        return true;
    }

    private bool Command(int number)
    {
        if (!_takes.TryGetValue(number, out int takes)) throw new InvalidDataException($"{Name} chiama il comando {number:X3}, che non esiste.");
        // Quattro script del gioco (e172_01, e173, e175, e176) dimenticano un argomento: là la pila resta sfasata e da lì in poi tutto vale zero (visto in Pocky). Tre non li apre nessuno.
        while (_stack.Count < takes) _stack.Insert(0, default);
        if (!_commands.Run(number, this)) return false;
        _stack.RemoveRange(_stack.Count - takes, takes);
        _next++;
        return true;
    }

    /// <summary>Il primo a uscire dalla pila sta a sinistra: PushIS 5, PushIS 8, Sub fa 3 (0x002A0FEC). Basta un numero con la virgola e lo sono tutti.</summary>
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
            Op.Div => j == 0 ? throw new DivideByZeroException($"{Name} divide per zero, istruzione {Index}.") : i / j,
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
        if (_stack.Count == 0) throw new InvalidDataException($"{Name}: la pila è vuota all'istruzione {Index}.");
        var last = _stack[^1];
        _stack.RemoveAt(_stack.Count - 1);
        return last;
    }

    private static bool IsReal(Value v) => v.Kind == Kind.Real;
    private static bool Truth(Value v) => IsReal(v) ? v.Real != 0 : v.Whole != 0;
    private static int ToInt(Value v) => v.Kind == Kind.Real ? (int)v.Real : v.Kind == Kind.Text ? 0 : v.Whole;
    private static float ToFloat(Value v) => v.Kind == Kind.Real ? v.Real : v.Kind == Kind.Text ? 0 : v.Whole;
}
