using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>What one is going to ask for: the number the script expects (command 128).</summary>
public enum ParleyKind { Scout = 0, Truce = 1, Chat = 2, Plea = 3, Money = 4, Gift = 5, Stray = 7, Begging = 8, Quest = 9 }

/// <summary>How much having talked costs (0x003CFB78).</summary>
public enum ParleyCost { Icon = 1, TwoIcons = 2, HalfIcon = 3, All = 4, Nothing = 7 }

/// <summary>How it ended (command 126): whether the demon is one of ours, how much it costs, and whether the others leave or the truce holds.</summary>
public readonly record struct ParleyEnd(bool Joined, ParleyCost Cost, int Mood)
{
    /// <summary>They all leave, and the battle ends (measured in the original with its test variables).</summary>
    public const int AllLeave = 2;
    /// <summary>The truce: we are the ones to leave, without paying icons (0x003CFC28).</summary>
    public const int Truce = 3;
}

/// <summary>Who Flynn was and what state Flynn is in while talking.</summary>
public readonly record struct ParleyHero(int Level, int Hp, int MostHp, int Mp, int MostMp);

/// <summary>
/// What the negotiation asks of the battle. Enemies are referred to by seat, companions too; a seat that does not exist is -1.
/// </summary>
public interface IParley
{
    int Target { get; }
    ParleyHero Hero { get; }
    int Macca { get; }
    /// <summary>0..last inclusive (0x002C0BCC).</summary>
    int UpTo(int last);
    /// <summary>Between two numbers, inclusive (0x00297004).</summary>
    int Between(int a, int b);
    int DemonOf(int foe);
    /// <summary>What horde it is: 0 a single demon, otherwise a group speaking in chorus.</summary>
    int Crowd(int foe);
    bool Ails(int foe, int ailment);
    void Ail(int foe, int ailment, bool on);
    /// <summary>Distracted by the chatter: will lose that many turns (0x003001E8).</summary>
    void Distract(int foe, int turns);
    /// <summary>Leaves the battle, as a friend or not.</summary>
    void Leaves(int foe);
    /// <summary>All the enemies run away.</summary>
    void AllLeave();
    /// <summary>A new enemy shows up.</summary>
    int Summon(int demon);
    /// <summary>Another enemy that would join too: alive, not stronger, not already ours, of another species (0x0031F57C).</summary>
    int Companion(int foe);
    /// <summary>The seat of one of ours who had got lost and has come back, or -1.</summary>
    int Stray() => -1;
    /// <summary>Whether from here someone can come with us.</summary>
    bool Joins => true;
    /// <summary>An ailment given to or removed from one of ours (0x002F7DD4).</summary>
    void Mark(int member, int ailment, bool on) { }
    void Pay(int macca);
    void Tally(int what, int by, bool most) { }
    int Count(int item);
    void Give(int item, int many);
    void Lose(int hp, int mp);
    /// <summary>Percentages of the maximum: to Flynn only or to all those on the field.</summary>
    /// <param name="cures">Ailments are cured too (0x002F7F60).</param>
    void Heal(int hpPercent, int mpPercent, bool all, bool cures = false);
    void Cure();
    bool Room(int many);
    int Member(int demon);
    int DemonAt(int member);
    int Recruit(int demon);
    /// <summary>If there is room, it enters the field at once.</summary>
    void Enter(int member);
    /// <summary>The companion whose life the speaker can ask for; -1 if none. And the one who loses it.</summary>
    int Tribute(int but) => -1;
    void Slay(int member);
    /// <summary>The skill a demon just taken learns; 0 if none.</summary>
    int Teach(int member) => 0;
    /// <summary>How many times we have hit it: the more they are, the more easily it gets angry.</summary>
    int Struck(int foe) => 0;
    /// <summary>The action label says which App is helping, for that many steps.</summary>
    void Credit(int app, int steps) { }
    /// <summary>Keeps in mind what it got: if it falls later, it gives it back.</summary>
    void Owe(int foe, int item, int macca) { }
    /// <summary>One, two or three more points in all stats.</summary>
    void Grow(int member, int points);
    void Earn(int experience);
}

/// <summary>
/// Talking with demons. The whole negotiation is run by a script of the game (battle/talk/talk.bf, procedure "talk"): here are its
/// commands, from 0x100 up. The lines depend on the demon's personality.
/// </summary>
public sealed class Negotiation
{
    public const string Procedure = "talk", StrayProcedure = "stray_Main";
    private const int Remembered = 32;
    /// <summary>No demon is fonder of anyone than this (0x00245888).</summary>
    public const int MostFond = 9999;
    /// <summary>In number order, as in the executable: TalkTone + name + .mbm.</summary>
    public static readonly string[] Tones = { "Boy", "Young", "Gentle", "Ijin", "Oldman", "Girl", "Gal", "Lady", "Oldwoman", "Beast", "Heehaw", "Info", "Nakigoe", "Unarigoe", "Unknown",
        "HumanMale", "HumanFemale", "Human03", "Human04", "Human05", "Shiki01", "Shiki02", "Shiki03", "Shiki04", "Shiki05", "Shiki06", "Shiki07", "Shiki08", "Shiki09", "Shiki10",
        "MajinTrum", "MajinPale", "MajinBlack", "MajinRed", "MajinWhite", "MajinMat", "MajinDavid", "MajinMother", "MajinShadow" };

    private readonly ParleyTables _tables;
    private readonly ParleySheet[] _sheets;
    private readonly byte[] _system;
    private readonly Func<string, byte[]?> _file;
    private readonly HashSet<int> _used = new(), _asked = new();
    private readonly Dictionary<(int Foe, int Kind), int> _tired = new();
    private readonly Dictionary<int, int> _slots = new();
    private Dictionary<int, DialoguePage[]>? _said, _told;
    private byte[]? _tone;
    private ParleyTopics? _topics;

    /// <param name="file">A file of battle/talk by name, nothing if there is none.</param>
    public Negotiation(ParleyTables tables, ParleySheet[] sheets, Func<string, byte[]?> file)
    {
        (_tables, _sheets, _file) = (tables, sheets, file);
        _system = file("TalkSystem.mbm") ?? throw new InvalidDataException("The system sentences for negotiations are missing.");
    }

    public IParley World { get; set; } = null!;
    public ParleyKind Kind { get; private set; }
    public ParleyEnd End { get; private set; }
    /// <summary>How fond each demon is of us, and which ones are in the compendium: they last longer than one battle.</summary>
    public Dictionary<int, int> Fondness { get; init; } = new();
    public HashSet<int> Registered { get; init; } = new();
    /// <summary>The test variables of the game's developers (at +0x22A8 of the battle, command 259): 13 = 5 makes one ask for a companion, 12 = 1 makes every answer go well. In play they are all zero.</summary>
    public IReadOnlyDictionary<int, int>? Trials { get; init; }
    /// <summary>The active gauntlet Apps.</summary>
    public HashSet<int> Apps { get; init; } = new();
    public Func<int, string> DemonName { get; set; } = d => $"{d}";
    public Func<int, string> RaceName { get; set; } = r => $"{r}";
    public Func<int, string> ItemName { get; set; } = i => $"{i}";
    public Func<int, string> SkillName { get; set; } = s => $"{s}";
    public Func<string> HeroName { get; set; } = () => "Flynn";
    /// <summary>A demon makes a cry: 0 happy, 1 indifferent, 2 joins, 3 gets angry.</summary>
    public Action<int, int>? Cry { get; set; }

    /// <summary>The window stays open between one line and the next (command 040).</summary>
    public bool Keeps { get; private set; }

    /// <summary>Another battle begins: nobody is tired of hearing us any more.</summary>
    public void Forget() { _tired.Clear(); _asked.Clear(); }

    /// <summary>Starts a negotiation.</summary>
    public void Begin(ParleyKind kind, IParley world)
    {
        (World, Kind, End, Keeps) = (world, kind, new(false, ParleyCost.Icon, 1), false);
        _used.Clear();
        _slots.Clear();
        Load(Sheet(world.DemonOf(world.Target)).Tone);
        (_said, _told) = (null, null);
    }

    private ParleySheet Sheet(int demon) => demon >= 0 && demon < _sheets.Length ? _sheets[demon] : new(0, 0, 0, 1, 0, Array.Empty<int>(), 0, 0, 0, 0, 0, false);

    /// <summary>What a way of speaking is called in the game's files.</summary>
    public static string ToneName(int tone) => tone >= 0 && tone < Tones.Length ? Tones[tone] : tone >= Tones.Length && tone < Tones.Length + 20 ? $"Boss{tone - Tones.Length + 1:00}" : "Unknown";

    private void Load(int tone)
    {
        string name = ToneName(tone);
        _tone = _file($"TalkTone{name}.mbm");
        _topics = _file($"Tone{name}.tbb") is { } t ? ParleyTopics.Read(TbcrFile.Parse(t)) : null;
        _said = null;
    }

    /// <summary>The placeholders of the texts: F872 an item, F873 a demon, F875 a race, F877 a skill, F878 money, each with its number (command 042).</summary>
    private string Fill(int code, int n)
    {
        int Slot(int first) => _slots.GetValueOrDefault(first + n - 1, -1);
        return code switch
        {
            0x43 => HeroName(),
            0x72 => Slot(0) is >= 0 and var item ? ItemName(item) : "",
            0x73 => Slot(8) is >= 0 and var demon ? DemonName(demon) : "",
            0x75 => Slot(16) is >= 0 and var race ? RaceName(race) : "",
            0x77 => Slot(20) is >= 0 and var skill ? SkillName(skill) : "",
            0x79 => Slot(32) is >= 0 and var legion ? SkillName(legion) : "",
            0x78 => $"{Math.Max(0, Slot(24))}",
            _ => "",
        };
    }

    internal DialoguePage[]? Line(int number, bool system)
    {
        var all = system ? _told ??= Dialogue.Parse(_system, Fill) : _said ??= _tone == null ? new() : Dialogue.Parse(_tone, Fill);
        if (!all.TryGetValue(number, out var pages)) return null;
        string speaker = system ? "" : Fill(0x73, 1);
        return pages.Select(p => p with { Speaker = speaker }).ToArray();
    }

    /// <summary>One of the weights, in percent: which one won, from 1 (0x00312CD0).</summary>
    private int Weighted(IReadOnlyList<int> weights)
    {
        int roll = World.UpTo(99), sum = 0;
        for (int i = 0; i < weights.Count; i++)
        {
            if (weights[i] == 0) continue;
            sum += weights[i];
            if (sum > roll) return i + 1;
        }
        return 0;
    }

    /// <summary>What whoever talks like this asks for: the weights count only where table 6 says yes, and are rescaled to a hundred (0x00312F78).</summary>
    private int Wants(int row)
    {
        var weights = Enumerable.Range(0, 4).Select(i => _tables[6, row * 4 + i] != 0 ? _tables[7, row * 4 + i] : 0).ToArray();
        int all = weights.Sum(), sum = 0;
        if (all == 0) return -1;
        for (int i = 0; i < 4; i++) weights[i] = weights[i] * 100 / all;
        int roll = World.UpTo(weights.Sum() - 1);
        for (int i = 0; i < 4; i++) if (weights[i] > 0 && (sum += weights[i]) > roll) return i + 1;
        return -1;
    }

    private int Any(IReadOnlyList<int> all) => all.Count == 0 ? -1 : all[World.UpTo(all.Count - 1)];

    /// <summary>A topic not yet touched, among the first thirty-two (0x00318C88).</summary>
    private int Topic(ICollection<int> flags)
    {
        if (_topics is not { } topics) return -1;
        var free = Enumerable.Range(0, topics.Count).Where(i => topics.Valid(i) && (topics.Needs(i) == 0 || flags.Contains(topics.Needs(i)))).Take(Remembered).Where(i => !_used.Contains(i)).ToArray();
        int one = Any(free);
        if (one >= 0) _used.Add(one);
        return one;
    }

    private int Swapped(int demon)
    {
        int other = Sheet(demon).Swap;
        return other != 0 && Sheet(other).Bit(10) && Sheet(other).Level <= World.Hero.Level && World.Member(other) < 0 ? other : -1;
    }

    /// <returns>Like <see cref="ICommands.Run"/>, or nothing if the command is not one of those.</returns>
    internal bool? Run(int command, Script s, ICollection<int> flags)
    {
        var w = World;
        switch (command)
        {
            case 0x010 or 0x011: return true; // test printouts
            case 0x06E or 0x06F: w.Tally(s.Int(0), s.Int(1), most: command == 0x06F); return true; // the Play Log counts (0x00202050, 0x002CDDD8)
            case 0x00B: s.Answer(w.Between(0, s.Int(0))); return true; // 0x001B4B98
            case 0x00F: s.Answer(MathF.Sqrt(s.Float(0))); return true; // 0x001D3A9C
            case 0x040: Keeps = s.Int(0) != 0; return true; // 0x003108E8
            case 0x042: _slots[s.Int(0)] = s.Int(1); (_said, _told) = (null, null); return true; // 0x00211934
            case 0x100: s.Answer(w.Hero.Level); return true;
            case 0x101: s.Answer(w.Hero.MostHp); return true;
            case 0x102: s.Answer(w.Hero.Hp); return true;
            case 0x103: w.Lose(Math.Min(s.Int(0), w.Hero.Hp - 1), 0); return true; // never kills
            case 0x104: s.Answer(w.Hero.Mp); return true;
            case 0x105: s.Answer(w.Hero.MostMp); return true;
            case 0x106: w.Lose(0, Math.Min(s.Int(0), w.Hero.Mp)); return true;
            case 0x107: w.Heal(s.Int(0), s.Int(1), all: true, s.Int(2) > 0); return true; // 0x002F7F18
            case 0x108: s.Answer(w.Member(s.Int(0))); return true;
            case 0x109: s.Answer(w.DemonAt(s.Int(0))); return true;
            case 0x10A: w.Slay(s.Int(0)); return true; // 0x002176EC
            case 0x10B: w.Grow(s.Int(0), s.Int(1)); return true;
            case 0x10C: s.Answer(w.Teach(s.Int(0))); return true; // 0x003004BC
            case 0x124: s.Answer(0); return true; // legion skills: only Hordes give them, and they cannot be talked to
            case 0x125 or 0x24C or 0x24D or 0x24E: return true;
            case 0x10D: s.Answer(w.Target); return true;
            case 0x10E: s.Answer(w.DemonOf(s.Int(0))); return true;
            case 0x10F: s.Answer(Sheet(s.Int(0)).Level); return true;
            case 0x110: s.Answer(Sheet(s.Int(0)).Race); return true;
            case 0x111: s.Answer(Fondness.GetValueOrDefault(s.Int(0))); return true;
            case 0x112: Fondness[s.Int(0)] = Math.Clamp(Fondness.GetValueOrDefault(s.Int(0)) + s.Int(1), 0, MostFond); return true;
            case 0x113: s.Answer(_asked.Contains(s.Int(0)) ? 1 : 0); return true;
            case 0x114: if (s.Int(1) != 0) _asked.Add(s.Int(0)); else _asked.Remove(s.Int(0)); return true;
            case 0x115: s.Answer(Sheet(s.Int(0)).Tone); return true;
            case 0x20A: s.Answer(Sheet(s.Int(0)).OtherTone); return true;
            case 0x118: s.Answer(Any(Sheet(s.Int(0)).Gifts)); return true; // 0x002F7694
            case 0x11A: s.Answer(_tired.GetValueOrDefault((s.Int(0), s.Int(1)))); return true; // 0x00300190
            case 0x203: _tired[(s.Int(0), s.Int(1))] = _tired.GetValueOrDefault((s.Int(0), s.Int(1))) + s.Int(2); return true; // 0x00300278
            case 0x11B: s.Answer(w.Ails(s.Int(0), s.Int(1)) ? 1 : 0); return true;
            case 0x222: w.Ail(s.Int(0), s.Int(1), s.Int(2) != 0); return true;
            case 0x11C: w.Distract(s.Int(0), s.Int(1)); return true; // Chitchat: one, or two with Chitchat+
            case 0x212: w.Mark(s.Int(0), s.Int(1), s.Int(2) != 0); return true;
            case 0x11D: s.Answer(Sheet(s.Int(0)).Bit(5) ? 1 : 0); return true;
            case 0x11E: s.Answer(Sheet(s.Int(0)).Bit(6) ? 1 : 0); return true;
            case 0x122: s.Answer(Sheet(s.Int(0)).Bit(7) ? 1 : 0); return true;
            case 0x219: s.Answer(Sheet(s.Int(0)).Bit(8) ? 1 : 0); return true;
            case 0x251: s.Answer(Sheet(s.Int(0)).Near ? 0 : 1); return true;
            case 0x11F: s.Answer(Swapped(s.Int(0))); return true; // 0x00318770
            case 0x120: s.Answer(Sheet(s.Int(0)).BegMacca); return true;
            case 0x121: s.Answer(Sheet(s.Int(0)).BegItem); return true;
            case 0x204: s.Answer(Sheet(s.Int(0)).Special); return true;
            case 0x214: s.Answer(Sheet(s.Int(0)).Experience); return true;
            case 0x126: End = new(s.Int(0) == 2, (ParleyCost)s.Int(1), s.Int(2)); return true;
            case 0x127: s.Answer(Apps.Contains(s.Int(0)) ? 1 : 0); return true;
            case 0x128: s.Answer((int)Kind); return true;
            case 0x129: s.Answer(w.Companion(w.Target)); return true;
            case 0x12B: s.Answer(_tables[4, s.Int(0) * 2]); return true;
            case 0x12C: s.Answer(_tables[4, s.Int(0) * 2 + 1]); return true;
            case 0x12D: s.Answer(s.Int(1) is >= 1 and <= 3 and var third ? _tables[5, s.Int(0) * 3 + third - 1] : 0); return true;
            case 0x12E: s.Answer(Wants(s.Int(0))); return true;
            case 0x12F: // pairs: the item and its class
                int kind = s.Int(0);
                var pairs = _tables.Table(8);
                s.Answer(Any(Enumerable.Range(0, pairs.Count / 2).Where(i => pairs[i * 2 + 1] == kind).Select(i => pairs[i * 2]).ToArray()));
                return true;
            case 0x130: s.Answer(_tables[9, s.Int(0) * 6 + s.Int(1)]); return true;
            case 0x131: s.Answer(s.Int(0) is >= 1 and <= 3 and var which ? Weighted(_tables.Table(9 + which)) : 0); return true;
            case 0x132: s.Answer(_tables[13, Math.Clamp(s.Int(0), 1, Math.Max(1, _tables.Table(13).Count)) - 1]); return true; // 0x00312C74
            case 0x133: s.Answer(s.Int(1) is >= 0 and < 6 ? _tables[14, s.Int(0) * 6 + s.Int(1)] : -1); return true;
            case 0x134: s.Answer(Topic(flags)); return true;
            case 0x135: s.Answer(_topics?[s.Int(0), s.Int(1), s.Int(2)] ?? 0); return true;
            case 0x136: s.Answer(_tables[15, s.Int(0)]); return true;
            case 0x137: s.Answer(Any(Sheet(s.Int(0)).Gifts.Concat(_tables.Table(16).Where(i => i != 0)).ToArray())); return true; // 0x0031CEAC
            case 0x138: s.Answer(Any(_tables.Table(17))); return true;
            case 0x139: w.Leaves(s.Int(0)); return true;
            case 0x13A: w.Credit(s.Int(0), s.Int(1)); return true; // 0x003002DC
            case 0x13B: return true; // an animation
            case 0x13D: s.Answer(w.Summon(s.Int(0))); return true;
            case 0x13F: s.Answer(s.Int(0) >= s.Int(1) || w.UpTo(s.Int(1)) < s.Int(0) ? 1 : 0); return true; // 0x00205B14
            case 0x140: s.Answer((int)((long)s.Int(0) * (w.Between(s.Int(1) << 10, s.Int(2) << 10) / 100) >> 10)); return true; // 0x00205A98
            case 0x141: s.Answer(s.Int(1) <= s.Int(0) && s.Int(0) <= s.Int(2) ? 1 : 0); return true;
            case 0x145: s.Answer(w.Crowd(s.Int(0))); return true;
            case 0x1FF: s.Answer(w.Room(s.Int(0)) ? 1 : 0); return true;
            case 0x200: s.Answer(w.Member(s.Int(0)) >= 0 ? 1 : 0); return true;
            case 0x201: s.Answer(w.Recruit(s.Int(0))); return true;
            case 0x205: Load(s.Int(0)); return true;
            case 0x206: s.Answer(w.Macca); return true;
            case 0x207: w.Pay(s.Int(0)); return true;
            case 0x20C: s.Answer(w.Count(s.Int(0))); return true;
            case 0x20D: w.Give(s.Int(0), s.Int(1)); return true;
            case 0x211: s.Answer(w.Stray()); return true;
            case 0x213: s.Answer(w.Tribute(s.Int(0))); return true; // 0x00318A34
            case 0x215: w.Earn(s.Int(0)); return true;
            case 0x217: w.Owe(s.Int(0), s.Int(1), 0); return true;
            case 0x218: w.Owe(s.Int(0), 0, s.Int(1)); return true;
            case 0x223 or 0x246 or 0x247 or 0x268: return true;
            case 0x229: w.Heal(s.Int(0), s.Int(1), all: false, s.Int(2) > 0); return true; // 0x002F12EC
            case 0x22B: w.Cure(); return true;
            case 0x237: w.Enter(s.Int(0)); return true;
            case 0x23C: s.Answer(w.Struck(s.Int(0))); return true; // begin_ChkAngry
            case 0x253: s.Answer(1); return true; // here one can talk
            case 0x263: s.Answer(w.Joins ? 1 : 0); return true; // and recruit (0x0030B534)
            case 0x255: Cry?.Invoke(s.Int(0), s.Int(1)); return true;
            case 0x259: s.Answer(Trials?.GetValueOrDefault(s.Int(0)) ?? 0); return true; // 0x002F127C
            case 0x25E: w.Heal(s.Int(0), 0, all: true); return true;
            case 0x261: w.AllLeave(); return true;
            case 0x26A: s.Answer(Registered.Contains(s.Int(0)) ? 1 : 0); return true;
            case 0x26B: Registered.Add(s.Int(0)); return true;
            default: return null;
        }
    }
}
