using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Burroughs.Formats;

/// <summary>FlowScript instructions, the same in all the Atlus games that use it.</summary>
public enum Op : ushort
{
    PushI, PushF, PushIX, PushIF, PushReg, PopIX, PopFX, Proc, Comm, End, Jump, Call, Run, Goto,
    Add, Sub, Mul, Div, Minus, Not, Or, And, Eq, Neq, Less, Greater, LessEq, GreaterEq, If,
    PushIS, PushLIX, PushLFX, PopLIX, PopLFX, PushStr, PopReg,
}

/// <param name="Index">Position in the code section, which is what labels point to.</param> <param name="Operand">The 16 bits next to the instruction.</param>
/// <param name="Wide">The 32 bits that follow PushI and PushF; 0 for the others.</param>
public readonly record struct Instruction(int Index, Op Op, ushort Operand, uint Wide);

public readonly record struct Label(string Name, int Index);

/// <summary>A .bf script (FLW0): procedures, jumps, instructions.</summary>
public sealed class Flw0File
{
    public const int OpCount = (int)Op.PopReg + 1;
    private const int HeaderSize = 32, SectionSize = 16;

    public IReadOnlyList<Label> Procedures { get; private init; } = Array.Empty<Label>();
    public IReadOnlyList<Label> Jumps { get; private init; } = Array.Empty<Label>();
    public IReadOnlyList<Instruction> Code { get; private init; } = Array.Empty<Instruction>();
    private byte[] Texts { get; init; } = Array.Empty<byte>();

    /// <summary>Whether that procedure asks for a command; false also if the script does not have it.</summary>
    public bool Calls(string procedure, int command) => Body(procedure).Any(c => c.Op == Op.Comm && c.Operand == command);

    /// <summary>
    /// The numbers that a procedure passes to a command, once per call: the first is the one that the command reads first, that is, the last one pushed.
    /// </summary>
    public IEnumerable<int[]> Sent(string procedure, int command, int count)
    {
        var code = Body(procedure);
        for (int i = count; i < code.Length; i++)
            if (code[i].Op == Op.Comm && code[i].Operand == command && Enumerable.Range(1, count).All(n => code[i - n].Op is Op.PushIS or Op.PushI))
                yield return Enumerable.Range(1, count).Select(n => code[i - n].Op == Op.PushI ? (int)code[i - n].Wide : code[i - n].Operand).ToArray();
    }

    /// <summary>The procedure names that a procedure passes to a command, under a number: the events that follow it.</summary>
    public IEnumerable<string> Named(string procedure, int command)
    {
        var code = Body(procedure);
        for (int i = 2; i < code.Length; i++)
            if (code[i].Op == Op.Comm && code[i].Operand == command && code[i - 1].Op is Op.PushIS or Op.PushI && code[i - 2].Op == Op.PushStr) yield return TextAt(code[i - 2].Operand);
    }

    private Instruction[] Body(string procedure)
    {
        var order = Procedures.OrderBy(p => p.Index).ToArray();
        int which = Array.FindIndex(order, p => p.Name == procedure);
        if (which < 0) return Array.Empty<Instruction>();
        int end = which + 1 < order.Length ? order[which + 1].Index : int.MaxValue;
        return Code.Where(c => c.Index >= order[which].Index && c.Index < end).ToArray();
    }

    /// <summary>The text that the script passes to that command the first time it calls it.</summary>
    public string? Awaited(int command) => Enumerable.Range(1, Math.Max(0, Code.Count - 1)).Where(i => Code[i].Op == Op.Comm && Code[i].Operand == command && Code[i - 1].Op == Op.PushStr)
        .Select(i => TextAt(Code[i - 1].Operand)).FirstOrDefault();

    /// <summary>The text that starts at that byte of the text section: names of files and procedures.</summary>
    public string TextAt(int at)
    {
        var rest = Texts.AsSpan(Math.Min(at, Texts.Length));
        int end = rest.IndexOf((byte)0);
        return Plain(end < 0 ? rest : rest[..end]);
    }

    /// <summary>Passwords are written in wide characters (Shift-JIS, `82 60` is A): they are brought back to those typed on a keyboard.</summary>
    private static string Plain(ReadOnlySpan<byte> bytes)
    {
        var text = new StringBuilder();
        for (int i = 0; i < bytes.Length; i++)
            if (bytes[i] is 0x81 or 0x82 && i + 1 < bytes.Length)
                text.Append((bytes[i], bytes[++i]) switch
                {
                    (0x81, 0x40) => ' ',
                    (0x82, >= 0x4F and <= 0x58 and var digit) => (char)('0' + digit - 0x4F),
                    (0x82, >= 0x60 and <= 0x79 and var high) => (char)('A' + high - 0x60),
                    (0x82, >= 0x81 and <= 0x9A and var low) => (char)('a' + low - 0x81),
                    _ => '?',
                });
            else text.Append(bytes[i] < 0x80 ? (char)bytes[i] : '?');
        return text.ToString();
    }

    public int LabelSize { get; private init; }
    public bool BigEndian { get; private init; }
    /// <summary>Bytes of the embedded message (0 if the texts are in a separate .mbm).</summary>
    public int EmbeddedMessageBytes { get; private init; }

    public static bool IsFlw0(ReadOnlySpan<byte> data) =>
        data.Length >= HeaderSize && (data[8..].StartsWith("FLW0"u8) || data[8..].StartsWith("0WLF"u8));

    public static Flw0File Parse(ReadOnlySpan<byte> data)
    {
        if (!IsFlw0(data)) throw new InvalidDataException("Not a FLW0 script.");
        bool big = !LooksLittle(data);
        int count = I32(data, 16, big);
        if (count is < 0 or > 64) throw new InvalidDataException($"FLW0 with {count} sections.");

        Label[] procedures = Array.Empty<Label>(), jumps = Array.Empty<Label>();
        Instruction[] code = Array.Empty<Instruction>();
        byte[] texts = Array.Empty<byte>();
        int labelSize = 0, message = 0;
        for (int i = 0; i < count; i++)
        {
            int h = HeaderSize + i * SectionSize;
            int type = I32(data, h, big), size = I32(data, h + 4, big), n = I32(data, h + 8, big), at = I32(data, h + 12, big);
            if (size < 0 || n < 0 || at < 0 || (long)at + (long)size * n > data.Length)
            {
                // Missing strings do not prevent reading the code.
                if (type == 4) continue;
                throw new InvalidDataException($"Section {type} outside the file.");
            }
            var body = data.Slice(at, size * n);
            switch (type)
            {
                case 0: procedures = ReadLabels(body, size, n, big); labelSize = size; break;
                case 1: jumps = ReadLabels(body, size, n, big); if (n > 0) labelSize = size; break;
                case 2: code = ReadCode(body, size, big); break;
                case 3: message = body.Length; break;
                case 4: texts = data[at..].ToArray(); break; // the written length can be shorter: e531 says 48 and uses 120
                default: throw new InvalidDataException($"Section of unknown type {type}.");
            }
        }
        return new Flw0File
        {
            Procedures = procedures, Jumps = jumps, Code = code, Texts = texts,
            LabelSize = labelSize, BigEndian = big, EmbeddedMessageBytes = message,
        };
    }

    /// <summary>There are few sections: the right byte order is the one in which their number is small.</summary>
    private static bool LooksLittle(ReadOnlySpan<byte> data) =>
        BinaryPrimitives.ReadUInt32LittleEndian(data[16..]) <= BinaryPrimitives.ReadUInt32BigEndian(data[16..]);

    private static Label[] ReadLabels(ReadOnlySpan<byte> body, int size, int count, bool big)
    {
        if (count > 0 && size < 9) throw new InvalidDataException($"Labels of {size} bytes.");
        var labels = new Label[count];
        for (int i = 0; i < count; i++)
        {
            var one = body.Slice(i * size, size);
            var name = one[..(size - 8)];
            int end = name.IndexOf((byte)0);
            labels[i] = new Label(Encoding.ASCII.GetString(end < 0 ? name : name[..end]), I32(one, size - 8, big));
        }
        return labels;
    }

    private static Instruction[] ReadCode(ReadOnlySpan<byte> body, int size, bool big)
    {
        if (size != 4) throw new InvalidDataException($"Instructions of {size} bytes instead of 4.");
        var code = new List<Instruction>(body.Length / 4);
        for (int at = 0; at < body.Length; at += 4)
        {
            ushort op = U16(body, at, big), operand = U16(body, at + 2, big);
            if (op >= OpCount) throw new InvalidDataException($"Unknown instruction {op} at position {at / 4}.");
            uint wide = 0;
            int index = at / 4;
            if ((Op)op is Op.PushI or Op.PushF)
            {
                at += 4;
                if (at >= body.Length) throw new InvalidDataException("Code truncated after a PUSH.");
                wide = unchecked((uint)I32(body, at, big));
            }
            code.Add(new Instruction(index, (Op)op, operand, wide));
        }
        return code.ToArray();
    }

    private static ushort U16(ReadOnlySpan<byte> s, int at, bool big) =>
        big ? BinaryPrimitives.ReadUInt16BigEndian(s[at..]) : BinaryPrimitives.ReadUInt16LittleEndian(s[at..]);

    private static int I32(ReadOnlySpan<byte> s, int at, bool big)
    {
        if (at < 0 || at + 4 > s.Length) throw new InvalidDataException("Truncated file.");
        return big ? BinaryPrimitives.ReadInt32BigEndian(s[at..]) : BinaryPrimitives.ReadInt32LittleEndian(s[at..]);
    }
}
