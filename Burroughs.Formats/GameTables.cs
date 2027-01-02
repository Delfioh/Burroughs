using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>A subtable whose row size is known, read in the game's code.</summary>
public readonly record struct KnownTable(string File, int Table, int RowSize, string What);

/// <summary>
/// Known tables and fields of SMT IV (USA 1.0.0). The positions come from the disassembled code, not from the dump: until <see cref="Check"/> confirms them on the
/// real files they are hypotheses.
/// </summary>
public static class GameTables
{
    public static readonly IReadOnlyList<KnownTable> Known = new KnownTable[]
    {
        new("battle/NKMBaseTable.tbb", 0, 148, "demons"),
        new("battle/NKMBaseTable.tbb", 1, 168, "demons, group 1"),
        new("battle/SkillData.tbb", 0, 104, "active skills"),
        new("battle/SkillData.tbb", 1, 60, "passive skills"),
        new("unite/UniteTable.tbb", 1, 4, "fusions, group 1"),
        new("unite/UniteTable.tbb", 2, 4, "fusions by race"),
        new("unite/UniteTable.tbb", 4, 28, "special fusions"),
        new("unite/InheritTable.tbb", 1, 4, "inheritance"),
        new("item/ItemTable.tbb", 0, 88, "items"),
        new("item/ItemTable.tbb", 1, 128, "consumables"),
        new("item/ItemTable.tbb", 2, 168, "equipment"),
        new("item/ItemTable.tbb", 3, 60, "items, group 3"),
        new("item/ItemTable.tbb", 4, 48, "items, group 4"),
        new("item/ItemTable.tbb", 5, 44, "items, group 5"),
        new("item/GauntletAppTable.tbb", 0, 64, "Gauntlet apps"),
        new("battle/DevilDNA.tbb", 0, 116, "DNA, group 0"),
        new("battle/DevilDNA.tbb", 1, 96, "DNA, group 1"),
    };

    /// <summary>
    /// How many rows have possible values in the known fields. A table read in the right place is close to 100%; a misread one drops at once, because a level taken
    /// at random is above 99 more than half of the time.
    /// </summary>
    public static (int Good, int Used) Check(TblTable table, Func<Demon, bool> test)
    {
        int good = 0, used = 0;
        for (int i = 0; i < table.RowCount; i++)
        {
            var row = table.Row(i);
            if (row.IndexOfAnyExcept((byte)0) < 0) continue; // riga vuota
            used++;
            if (test(Demon.Read(i, row))) good++;
        }
        return (good, used);
    }

    public static (int Good, int Used) Check(TblTable table, Func<Skill, bool> test)
    {
        int good = 0, used = 0;
        for (int i = 0; i < table.RowCount; i++)
        {
            var row = table.Row(i);
            if (row.IndexOfAnyExcept((byte)0) < 0) continue;
            used++;
            if (test(Skill.Read(i + 1, row))) good++;
        }
        return (good, used);
    }

    /// <summary>Names (battle/NKMSortIndex.tbb, table 1) and drawings (table 3: number of the en* file) of all the demons.</summary>
    public static DemonName[] Names(TbcrFile index)
    {
        TblTable names = index.Tables[1], art = index.Tables[3];
        var to = new DemonName[names.RowCount];
        for (int i = 0; i < to.Length; i++)
            to[i] = new DemonName(Text(names.Row(i)), i < art.RowCount && art.RowSize >= 2 ? U16(art.Row(i), 0) : 0);
        return to;
    }

    /// <summary>
    /// Which drawing each demon has in battle (NKMBaseTable 1, +0x88): battle/devil/en{number}.bin. The same number is also in NKMSortIndex, but not for bosses.
    /// The one at +0xA6 is a smaller figure, used on another screen (0x0018F56C).
    /// </summary>
    public static int[] Pictures(TbcrFile baseTable) =>
        Enumerable.Range(0, baseTable.Tables[1].RowCount).Select(i => (int)U16(baseTable.Tables[1].Row(i), 0x88)).ToArray();

    /// <summary>How a demon's large drawing moves when it talks from up close (0x002957BC).</summary>
    public static int[] Poses(TbcrFile baseTable) => Enumerable.Range(0, baseTable.Tables[1].RowCount).Select(i => (int)baseTable.Tables[1].Row(i)[0xA2]).ToArray();

    /// <summary>
    /// The small figure that Start puts in the sheet instead of the portrait: the one at +0xA6 if there is one, otherwise the battle one (0x0018FABC).
    /// </summary>
    public static Figurine[] Figurines(TbcrFile baseTable) => Enumerable.Range(0, baseTable.Tables[1].RowCount).Select(i =>
    {
        var row = baseTable.Tables[1].Row(i);
        int small = (short)U16(row, 0xA6);
        return new Figurine(small > 0 ? small : U16(row, 0x88), (row[0xA5] & 1) != 0, (row[3] & 1) != 0);
    }).ToArray();

    /// <summary>The name of the script that moves each demon (NKMBaseTable 1, +0x8A): battle/AI/{name}.bf. If it is missing, the game uses tmp.bf.</summary>
    public static string[] Scripts(TbcrFile baseTable) =>
        Enumerable.Range(0, baseTable.Tables[1].RowCount).Select(i => Text(baseTable.Tables[1].Row(i)[0x8A..])).ToArray();

    /// <summary>All of a demon's skills (NKMBaseTable 0): the eight starting ones and those learned by leveling up.</summary>
    public static int[] EverySkill(ReadOnlySpan<byte> r)
    {
        var all = new List<int>();
        for (int i = 0; i < 8; i++) all.Add(U16(r, 0x3C + i * 2));
        for (int i = 0; i < 8; i++) all.Add(U16(r, 0x4E + i * 4));
        return all.Where(s => s != 0).Distinct().ToArray();
    }

    /// <summary>The demons as enemies, one per row.</summary>
    public static EnemySheet[] Enemies(TbcrFile baseTable) =>
        Enumerable.Range(0, baseTable.Tables[1].RowCount).Select(i => Dressed(EnemySheet.Read(i, baseTable.Tables[1].Row(i)), i < baseTable.Tables[0].RowCount ? baseTable.Tables[0].Row(i) : default)).ToArray();

    /// <summary>Race and way of hitting are only in the first table, and apply to the same demon on both sides.</summary>
    private static EnemySheet Dressed(EnemySheet sheet, ReadOnlySpan<byte> demon) =>
        demon.Length < 0x10 ? sheet : sheet with { Race = demon[2], Strike = sheet.Strike with { Style = demon[0x0F] } };

    /// <summary>Active skills. Position 0 is empty: they are counted from 1.</summary>
    public static Skill?[] Skills(TbcrFile skillData)
    {
        var t = skillData.Tables[0];
        var to = new Skill?[t.RowCount + 1];
        for (int i = 0; i < t.RowCount; i++) if (t.Row(i).IndexOfAnyExcept((byte)0) >= 0) to[i + 1] = Skill.Read(i + 1, t.Row(i));
        return to;
    }

    public static string[] Races(TbcrFile index) =>
        Enumerable.Range(0, index.Tables[0].RowCount).Select(i => Text(index.Tables[0].Row(i))).ToArray();

    /// <summary>An ASCII text that ends with a zero.</summary>
    public static string TextOf(ReadOnlySpan<byte> row) => Text(row);

    /// <summary>The tables are in Shift-JIS in the USA version too: the % sign of the escape chance is the wide one.</summary>
    private static readonly System.Text.Encoding ShiftJis = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(932)!;

    internal static string Text(ReadOnlySpan<byte> row)
    {
        int end = row.IndexOf((byte)0);
        return ShiftJis.GetString(end < 0 ? row : row[..end]);
    }

    internal static ushort U16(ReadOnlySpan<byte> row, int at) => BinaryPrimitives.ReadUInt16LittleEndian(row[at..]);
}

/// <param name="Art">The drawing: battle/devil/en{Art:000}.bin.</param> <param name="Always">It has no portrait: the figure is there even without Start (+0xA5, bit
/// 0; 0x0018F7C8).</param> <param name="Never">The portrait is always there (+0x03, bit 0; 0x0018FA84).</param>
public readonly record struct Figurine(int Art, bool Always, bool Never)
{
    public bool Shows(bool asked) => Art > 0 && (Always || asked && !Never);
}

/// <param name="Art">Its drawing in battle: battle/devil/en{Art:000}.bin. 0 if it has none.</param>
public readonly record struct DemonName(string Name, int Art);

/// <summary>
/// Who goes first: usually it is drawn, but a story encounter can have decided it, and on the map it depends on how the two touched: caught from behind, the
/// enemies go first; hit with the sword, the party goes first and the enemies start wounded.
/// </summary>
public enum Opening { Drawn, Party, Enemies, Ambush }

/// <summary>
/// How a won battle closes (0x001FD804, 0x001B6504): with black in ten steps, with its own script (battle/Common/btlfade.bf: a sound and white smoke; the Domain
/// masters, Omoikane and Michizane), with white, with nothing, or with black only when losing. Nobody asks for white.
/// </summary>
public enum Parting { Dark, Smoke, White, Cut, DarkIfLost }

/// <summary>
/// A group of enemies (battle/EncountData.tbb, table 2, 28 bytes): up to six demons. Its number is also that of the positions in battle/pos_arrange/00_NNNN.earg.
/// </summary>
public sealed record Formation(int Id, int[] Demons)
{
    public static Formation Read(int id, ReadOnlySpan<byte> r)
    {
        if (r.Length < 24) throw new ArgumentException($"Row of {r.Length} bytes: too short for a group.");
        var demons = new List<int>();
        for (int i = 0; i < 6; i++) if (GameTables.U16(r, 12 + i * 2) is var d and not 0) demons.Add(d);
        return new Formation(id, demons.ToArray()) { Relief = r.Length >= 0x1C ? GameTables.U16(r, 0x18) : 0, Next = r.Length >= 0x1C ? GameTables.U16(r, 0x1A) : 0 };
    }

    /// <summary>After beating this group, the chance out of 100 that another from the same zone arrives (+0x18, 0x003BC8B0). See <c>Reinforcements</c>.</summary>
    public int Relief { get; init; }

    /// <summary>
    /// A story encounter (battle/EventEncountData.tbb, 96 bytes), such as the Minotaur. Its positions are in 01_NNNN.earg, which often moves the camera too.
    /// </summary>
    public bool Event { get; init; }
    /// <summary>The background of a story encounter. The others take it from the zone.</summary>
    public string? Backdrop { get; init; }
    /// <summary>The flags at the head of a story encounter: 1 the enemies go first, 2 the party does, 8 escape is possible. Measured.</summary>
    public Opening First { get; init; }
    public bool CanFlee { get; init; } = true;
    /// <summary>No randomness: every hit lands, no criticals, damage always the same. Among story encounters only the guided battle has it.</summary>
    public bool Steady { get; init; }
    /// <summary>Nobody can be recruited by talking (bit 4, 0x0030B534, command 263).</summary>
    public bool Spurns { get; init; }
    /// <summary>Those who die fade to black, whatever hit them (bit 7, 0x003CF6A8 and 0x003D3C0C).</summary>
    public bool Fades { get; init; }
    /// <summary>If the enemies go first, the first one to act makes no sound (bit 27, 0x0023F864).</summary>
    public bool Mute { get; init; }
    /// <summary>
    /// The order is by Agility alone, without the random number (bit 24, 0x002552A0); wind takes nobody away (0x003BD88C) and skill 137 does not escape
    /// (0x0023D99C).
    /// </summary>
    public bool Ranked { get; init; }
    /// <summary>When it comes after another one, its arrival is not announced (bit 25, 0x003BC728 and 0x001B6378).</summary>
    public bool Hushed { get; init; }
    /// <summary>The music of the battle. Only story encounters choose one; the others have number 7, measured.</summary>
    public int Music { get; init; } = 7;
    /// <summary>The encounter that comes as soon as this one is won, in the same battle; 0 if it is over (0x003BF2CC).</summary>
    public int Next { get; init; }
    /// <summary>
    /// The demon that makes its sound when the script asks for it (command 252). Deduced: 79 of the 81 encounters with that command have it written at byte 6.
    /// </summary>
    public int Herald { get; init; }
    /// <summary>The script that steps in during a story encounter (battle/event/BtlEventNNN), if any.</summary>
    public string? Script { get; init; }

    /// <summary>
    /// Those who fall stay standing until the end of the battle (flag 6: they die in mode 22, which does nothing; 0x003CF6B0, 0x003D3C14, 0x00240820).
    /// </summary>
    public bool Lingers { get; init; }
    /// <summary>
    /// When won it gives nothing and shows no results: no experience, macca, items or music (flag 8; 0x001FD7E0 skips 0x001F81EC). There are 6 such encounters, all
    /// followed by a scene.
    /// </summary>
    public bool Unpaid { get; init; }
    /// <summary>
    /// The camera does not move to the side of whoever is choosing (flag 26; 0x00256B80, 0x003D687C): 73 encounters, almost all with large bosses.
    /// </summary>
    public bool Centred { get; init; }
    /// <summary>With flag 24, the row of Systematic.tbb that says who fights (+4); 0 if none.</summary>
    public int Drill { get; init; }
    /// <summary>
    /// An ailment that lands here more or less often than it should: which one, and by how many points out of a hundred. The manager keeps them at +0xF4 and +0xF6
    /// (0x003BDB00); that they come from +8 and +0xA of the row is deduced, like <see cref="Herald"/> from +0xF2: the distance is the same. Only training 2 uses
    /// it, where number 5 never lands.
    /// </summary>
    public (int Ailment, int By) Tilt { get; init; }
    /// <summary>How the field is left after winning (+0x0B, 0x001FD804): see <see cref="Parting"/>.</summary>
    public Parting Parts { get; init; }
    /// <summary>
    /// The enemies are already there when it opens, instead of arriving one after the other (flag 5; manager +0xE0, 0x02000000: 0x0023F78C, 0x0023FD6C).
    /// </summary>
    public bool Posed { get; init; }

    public static Formation ReadEvent(int id, ReadOnlySpan<byte> r)
    {
        if (r.Length < 32) throw new ArgumentException($"Row of {r.Length} bytes: too short for an encounter.");
        var demons = new List<int>();
        for (int i = 0; i < 6; i++) if (GameTables.U16(r, 20 + i * 2) is var d and not 0) demons.Add(d);
        return new Formation(id, demons.ToArray()) 
        {
            Event = true, Parts = (Parting)r[0x0B], Drill = (r[3] & 1) != 0 ? GameTables.U16(r, 4) : 0, Herald = GameTables.U16(r, 6), Tilt = (r[8], (sbyte)r[0x0A]), Music = (int)BinaryPrimitives.ReadUInt32LittleEndian(r[16..]) & 0xFFFFFF, Next = r.Length >= 0x42 ? GameTables.U16(r, 0x40) : 0, Backdrop = $"b{r[13]:000}_{r[14]:00}", CanFlee = (r[0] & 8) != 0, Steady = (r[1] & 4) != 0, Hushed = (r[3] & 2) != 0, Spurns = (r[0] & 0x10) != 0, Posed = (r[0] & 0x20) != 0, Lingers = (r[0] & 0x40) != 0, Centred = (r[3] & 4) != 0, Unpaid = (r[1] & 1) != 0, Fades = (r[0] & 0x80) != 0, Mute = (r[3] & 8) != 0, Ranked = (r[3] & 1) != 0,
            Script = r.Length >= 0x48 && System.Text.Encoding.ASCII.GetString(r.Slice(0x28, 32)).Split('\0')[0] is { Length: > 1 } script ? script : null,
            First = (r[0] & 1) != 0 ? Opening.Enemies : (r[0] & 2) != 0 ? Opening.Party : Opening.Drawn,
        };
    }

    public string PlacesFile => $"{(Event ? 1 : 0):00}_{Id:0000}.earg";
}

/// <summary>
/// Where the battle takes place (battle/EncountData.tbb, table 0, 160 bytes): a zone of a map, its background and the groups found there, each with its weight
/// (table 1). Several rows can be about the same zone, depending on the story: the first one with flag <paramref name="After"/> raised and <paramref name="Until"/>
/// not yet holds (0x002BA9D8; 0 asks for nothing).
/// </summary>
/// <param name="Map">The number in map/mNNN. Naraku is 10; 11 is a leftover whose map does not exist.</param>
/// <param name="Backdrop">battle/battle_map/bAAA_BB.bam.</param>
public sealed record EncounterArea(int Map, int Part, (int A, int B) Backdrop, (int Group, int Weight)[] Groups, int After = 0, int Until = 0)
{
    public string BackdropName => $"b{Backdrop.A:000}_{Backdrop.B:00}";

    /// <summary>The row that holds now, according to the story flags (0x002BA9D8).</summary>
    public static EncounterArea? Choose(IEnumerable<EncounterArea> all, int map, int part, Func<int, bool> raised) =>
        all.FirstOrDefault(a => a.Map == map && a.Part == part && (a.After == 0 || raised(a.After)) && (a.Until == 0 || !raised(a.Until)));

    public static EncounterArea[] ReadAll(TbcrFile encounters)
    {
        TblTable areas = encounters.Tables[0], lists = encounters.Tables[1];
        var all = new List<EncounterArea>();
        for (int i = 0; i < areas.RowCount; i++)
        {
            var r = areas.Row(i);
            int list = GameTables.U16(r, 14);
            if (r[0] == 0 || list >= lists.RowCount) continue;
            var groups = new List<(int, int)>();
            for (int at = 0; at + 4 <= lists.RowSize; at += 4)
                if (GameTables.U16(lists.Row(list), at + 2) is var weight and not 0) groups.Add((GameTables.U16(lists.Row(list), at), weight));
            all.Add(new EncounterArea(r[0], r[1], (r[2], r[3]), groups.ToArray(), GameTables.U16(r, 10), GameTables.U16(r, 12)));
        }
        return all.ToArray();
    }
}

/// <summary>How a demon takes an element: the high 6 bits say what happens, the low 10 the percentage.</summary>
public readonly record struct Resistance(int Kind, int Percent)
{
    /// <summary>
    /// The slots: the eight elements, then the ailments (11 poison, 12 panic, 13 sleep, 14 bind, 15 sickness, 16 state 10) and 17 for hits without an element.
    /// Measured with a different percentage in every slot.
    /// </summary>
    public const int Count = 18;
    public static readonly string[] Names = { "normale", "annulla", "debole", "riflette", "assorbe", "resiste" };
    public static Resistance Decode(ushort raw) => new(raw >> 10, raw & 0x3FF);
    public bool Plausible => Kind < Names.Length;
    public override string ToString() => $"{(Plausible ? Names[Kind] : $"?{Kind}")} {Percent}";
}

/// <summary>A row of NKMBaseTable 0 (148 bytes).</summary>
public sealed record Demon(int Id, int Race, int Level, int Hp, int Mp, int HpPerLevel, int MpPerLevel,
    int[] Stats, int[] Skills, Resistance[] Resistances)
{
    public const int MinRow = 0x90;
    /// <summary>How many times out of 100 Death's Door leaves it with one HP, if it is sick (+0x33, 0x00228F44).</summary>
    public int Doomed { get; init; }

    public static Demon Read(int id, ReadOnlySpan<byte> r)
    {
        if (r.Length < MinRow) throw new ArgumentException($"Row of {r.Length} bytes: too short for a demon.");
        var stats = new int[5];
        for (int i = 0; i < 5; i++) stats[i] = GameTables.U16(r, 0x1A + i * 2);
        var skills = new int[8];
        for (int i = 0; i < 8; i++) skills[i] = GameTables.U16(r, 0x3C + i * 2);
        var resist = new Resistance[Resistance.Count];
        for (int i = 0; i < resist.Length; i++) resist[i] = Resistance.Decode(GameTables.U16(r, 0x6C + i * 2));
        int bits = GameTables.U16(r, 0x08);
        byte[] row = r[..MinRow].ToArray();
        return new Demon(id, r[0x02], r[0x03], GameTables.U16(r, 0x14), GameTables.U16(r, 0x16), r[0x18], r[0x19], stats, skills, resist)
        {
            Lessons = Enumerable.Range(0, 8).Select(i => (Level: (int)BinaryPrimitives.ReadUInt16LittleEndian(row[(0x4C + i * 4)..]), Skill: (int)BinaryPrimitives.ReadUInt16LittleEndian(row[(0x4E + i * 4)..]))).ToArray(),
            Creed = r[0x05], Evolves = GameTables.U16(r, 0x2A), EvolvesAt = r[0x29], Mutates = r[0x2C] & 127, Build = GameTables.U16(r, 0x2E) >> 9 & 15, Gives = GameTables.U16(r, 0x2C) >> 7 & 127, Gift = (GameTables.U16(r, 0x2C) | GameTables.U16(r, 0x2E) << 16) >> 14 & 127,
            Leanings = r.Slice(0x24, 5).ToArray().Select(b => (int)b).ToArray(),
            Doomed = r[0x33], Voice = r[0x32], Strike = new Strike(r[0x0A], bits >> 5 & 7, bits >> 8 & 7, r[0x0B], GameTables.U16(r, 0x10), GameTables.U16(r, 0x12)) { Ailment = r[0x0C], AilmentChance = r[0x0D], Reach = Skill.ReachOf(bits >> 1 & 15), Style = r[0x0F] },
        };
    }

    /// <summary>What kind of voice it has when it teaches Flynn, 0, 1 or 2 (+0x32, 0x002F68E0).</summary>
    public int Voice { get; init; }

    /// <summary>On leveling up, how likely a point is to go to each stat (0x003C2538).</summary>
    public int[] Leanings { get; init; } = { 1, 1, 1, 1, 1 };

    /// <summary>Its alignment (+5, 0x001CD644): 1 neutral, 4 Law, 5 Chaos.</summary>
    public int Creed { get; init; }

    /// <summary>What it evolves into (+0x2A) and from which level (+0x29); 0 if it does not.</summary>
    public int Evolves { get; init; }
    public int EvolvesAt { get; init; }
    /// <summary>The chances, at each level, that a skill mutates and that it brings a gift, and which row of gifts (+0x2C).</summary>
    public int Mutates { get; init; }
    public int Gives { get; init; }
    public int Gift { get; init; }
    /// <summary>The size: 0 like a person, 1 small, 2 large (+0x2C, bits 25-28). It sets the height that the camera looks from on its turn (0x003D6870).</summary>
    public int Build { get; init; }

    /// <summary>The skills that it learns and at which level, eight slots (+0x4C). Empty ones have skill 0.</summary>
    public (int Level, int Skill)[] Lessons { get; init; } = Array.Empty<(int, int)>();

    /// <summary>
    /// What it learns going from one level to another (0x003C2254). A future skill that it already knows leaves its level to the next one, which therefore comes
    /// earlier. Measured in the original.
    /// </summary>
    public IEnumerable<int> Learned(int from, int to, IReadOnlyCollection<int> known)
    {
        int slot = 0;
        foreach (var (level, skill) in Lessons)
        {
            if (skill != 0 && level > from && known.Contains(skill)) continue;
            int at = Lessons[slot++].Level;
            if (skill != 0 && level > from && at > from && at <= to) yield return skill;
        }
    }

    /// <summary>
    /// Whether at that level it has nothing left to learn (0x003C2254): that is when it teaches Flynn.
    /// </summary>
    /// <param name="known">What it knew before leveling up.</param>
    public bool Finished(int from, int to, IReadOnlyCollection<int> known)
    {
        int slot = 0;
        foreach (var (level, skill) in Lessons)
        {
            if (skill != 0 && level > from && known.Contains(skill)) continue;
            int at = Lessons[slot++].Level;
            if (skill != 0 && level > from && at > to) return false;
        }
        return true;
    }

    /// <summary>The normal attack when the demon is on the player's side (0x002475E4).</summary>
    public Strike Strike { get; init; } = Strike.Plain;

    public bool Plausible => Level is >= 1 and <= 99 && Stats.All(s => s <= 999) && Resistances.All(x => x.Plausible);
}

/// <summary>
/// A normal attack: what it hits with, how many times, how hard.
/// </summary>
/// <param name="Percent">A percentage on everything that it does, skills included: 130 means a third more.</param>
public sealed record Strike(int Element, int MinHits, int MaxHits, int Accuracy, int Percent, int Power)
{
    /// <summary>No extra weight on anyone. Placed before <see cref="Plain"/>, which uses it when created.</summary>
    public static readonly int[] Even = new int[3];
    public static readonly Strike Plain = new(0, 1, 1, 100, 100, 0);
    /// <summary>The ailment that it gives, with its chance; 0 none.</summary>
    public int Ailment { get; init; }
    /// <summary>Who it reaches: almost always one target, but some weapons and enemies sweep everyone or shoot at random.</summary>
    public Reach Reach { get; init; } = Reach.OneFoe;
    public int AilmentChance { get; init; }
    /// <summary>Chance of a critical, before Luck.</summary>
    public int Critical { get; init; }
    /// <summary>
    /// Dexterity counts instead of Strength. For demons the element decides; for the protagonist the weapon in hand, so a gun with fire bullets is still a gun
    /// (0x003BDCD8).
    /// </summary>
    public bool Gun { get; init; } = Element == 1;
    /// <summary>How it moves: 0-3 blades, 4-6 demons, 7-10 guns, 11 and 12 the others. It selects the staging, see <see cref="StagingBook"/>.</summary>
    public int Style { get; init; }
    /// <summary>Its weight on those of Law, neutral and Chaos, out of 100; 0 changes nothing. Two swords have it: Sophia's Sword and Longinus.</summary>
    public int[] Tilts { get; init; } = Even;
    public bool Plausible => Element < 8 && MinHits >= 1 && MinHits <= MaxHits && Accuracy is > 0 and <= 200 && Percent is > 0 and <= 1000 && Power < 2000;
}

/// <summary>
/// A row of NKMBaseTable 1 (168 bytes): the demon as an enemy (0x0023ED24, 0x002475E4). It has HP, stats and resistances of its own, different from those that it
/// would have in the party.
/// </summary>
/// <param name="Stats">Strength, Dexterity, Magic, Agility, Luck.</param>
/// <param name="Icons">How many Press Turn icons it brings to its side: almost always one, more for some bosses.</param>
public sealed record EnemySheet(int Id, int Level, int Hp, int Mp, int[] Stats, Strike Strike, int Icons, Resistance[] Resistances)
{
    /// <summary>La razza, dalla prima tabella: vedi <see cref="Demon"/>.</summary>
    public int Race { get; init; }
    /// <summary>How many times out of 100 Death's Door leaves it with one HP, if it is sick (+0x6B, 0x00228F44).</summary>
    public int Doomed { get; init; }
    public static EnemySheet Read(int id, ReadOnlySpan<byte> r)
    {
        if (r.Length < 0x48) throw new ArgumentException($"Row of {r.Length} bytes: too short for an enemy.");
        var stats = new int[5];
        for (int i = 0; i < 5; i++) stats[i] = GameTables.U16(r, 0x0C + i * 2);
        var resist = new Resistance[Resistance.Count];
        for (int i = 0; i < resist.Length; i++) resist[i] = Resistance.Decode(GameTables.U16(r, 0x24 + i * 2));
        var strike = new Strike(r[0x19], r[0x18] & 7, r[0x18] >> 3 & 7, r[0x1A], GameTables.U16(r, 0x1E), GameTables.U16(r, 0x20)) { Ailment = r[0x1B], AilmentChance = r[0x1C], Reach = Skill.ReachOf(r[0x17] >> 4) };
        var skills = new List<int>();
        for (int at = 0x48; at < 0x58 && at + 2 <= r.Length; at += 2) if (GameTables.U16(r, at) is var one and not 0) skills.Add(one);
        return new EnemySheet(id, r[0x02], GameTables.U16(r, 0x04), GameTables.U16(r, 0x08), stats, strike, GameTables.U16(r, 0x22), resist) { Skills = skills.ToArray(), Experience = r.Length < 0x70 ? 0 : BinaryPrimitives.ReadInt32LittleEndian(r[0x6C..]),
            Macca = r.Length < 0x7C ? 0 : BinaryPrimitives.ReadInt32LittleEndian(r[0x78..]), Drops = Dropped(r), Chief = (r[0x03] & 1) != 0,
            Doomed = r.Length > 0x6B ? r[0x6B] : 0, Listed = (r[0x16] & 1) != 0, Kin = r.Length < 0x82 ? Array.Empty<int>() : new int[] { GameTables.U16(r, 0x7C), GameTables.U16(r, 0x7E), GameTables.U16(r, 0x80) }.TakeWhile(k => k != 0).ToArray() };
    }

    private static (int Item, int Percent)[] Dropped(ReadOnlySpan<byte> r)
    {
        var all = new List<(int, int)>();
        for (int at = 0x58; at < 0x6A && at + 4 <= r.Length; at += 6) if (GameTables.U16(r, at) is var item and not 0) all.Add((item, GameTables.U16(r, at + 2)));
        return all.ToArray();
    }

    /// <summary>The experience for beating it: each party member gets about a quarter.</summary>
    public int Experience { get; init; }
    /// <summary>The money that it leaves. In the real tables no enemy has any: items are sold instead.</summary>
    public int Macca { get; init; }
    /// <summary>It always gives its group its silhouette, whatever the level of the others.</summary>
    public bool Chief { get; init; }
    /// <summary>Whether its affinities can be learned (+0x16, bit 0). Bosses stay a question mark.</summary>
    public bool Listed { get; init; }
    /// <summary>Other forms of the same demon: knowing one is enough (+0x7C, 0x0029EC6C).</summary>
    public int[] Kin { get; init; } = Array.Empty<int>();
    /// <summary>Up to three items, each with its chance.</summary>
    public (int Item, int Percent)[] Drops { get; init; } = Array.Empty<(int, int)>();

    /// <summary>Its skills as an enemy, passives included (0x002E1EA8): not always those that it would have in the party.</summary>
    public int[] Skills { get; init; } = Array.Empty<int>();

    public bool Plausible => Level is >= 1 and <= 99 && Hp > 0 && Stats.All(s => s <= 999) && Icons is >= 1 and <= 8 && Strike.Plausible && Resistances.All(x => x.Plausible);
}

/// <summary>What stays on until it is used: shields, and the charges that multiply the next hit.</summary>
[Flags]
public enum Ward { None = 0, Tetrakarn = 1, Makarakarn = 2, Tetraja = 4, Charge = 8, Concentrate = 16 }

/// <summary>Who a skill can hit, seen from its user.</summary> <remarks>RandomFoes: every hit picks an opponent at random (0x003CF914, 0x003D47A0).</remarks>
public enum Reach { OneFoe, AllFoes, OneAlly, AllAllies, Everyone, RandomFoes }

/// <summary>What improves in one of Flynn's skills as it levels up: power, healing, ailment chance, lower MP.</summary>
public enum Upgrade { None, Power, Heal, Ailment, Mp }

/// <summary>
/// A row of SkillData 0 (104 bytes).
/// </summary>
/// <param name="Id">From 1: the first row is skill 1. Demons and scripts use this number.</param>
/// <param name="Name">The internal name, the programmers' one: agi, bufu, dia…</param>
/// <param name="Element">0 physical, 1 gun, 2 fire, 3 ice, 4 electricity, 5 force, 6 light, 7 dark; beyond, ailments and the like.</param>
public sealed record Skill(int Id, string Name, int MpCost, int Kind, Reach Reach, int Element, int Power, int Accuracy, int Ailment, int AilmentChance)
{
    public static Skill Read(int id, ReadOnlySpan<byte> r)
    {
        if (r.Length < 0x31) throw new ArgumentException($"Row of {r.Length} bytes: too short for a skill.");
        int bits = GameTables.U16(r, 0x28) | GameTables.U16(r, 0x2A) << 16;
        var reach = ReachOf(bits >> 5 & 15);
        var skill = new Skill(id, GameTables.Text(r[..32]), r[0x22], r[0x23], reach, bits >> 12 & 31, GameTables.U16(r, 0x2C), r[0x2E], r[0x2F], r[0x30])
        {
            Letter = GameTables.U16(r, 0x24), MinHits = Math.Max(1, bits >> 17 & 15), MaxHits = Math.Max(1, bits >> 21 & 15), Critical = (int)((uint)bits >> 25), Sign = bits & 31, Aim = bits >> 5 & 15,
        };
        if (r.Length < 0x50) return skill;
        return skill with
        {
            Boosts = new int[] { (sbyte)r[0x32], (sbyte)r[0x33], (sbyte)r[0x34] },
            Whispers = (r[0x3B] & 0x80) == 0, Steps = r.Length < 0x68 ? Array.Empty<(Upgrade, int)>() : r.Slice(0x58, 16).ToArray().Chunk(2).TakeWhile(p => p[0] != 0).Select(p => ((Upgrade)p[0], (int)p[1])).ToArray(),
            Heal = GameTables.U16(r, 0x36) & 0xFFF, HealPercent = r[0x43], FixedDamage = GameTables.U16(r, 0x4C), HpPercent = r[0x49] != 0 ? 50 : r[0x47],
            Grants = r[0x23] >= 4 ? (Ward)(r[0x3B] & 31) : 0, Cures = r[0x23] == 3 ? Cure.Mask(r[0x38] & 0x7F) : 0, Whim = (bits >> 9 & 3) >= 2, Afield = r[0x23] == 3 && (bits >> 9 & 1) != 0, LeavesOne = (r[0x3A] & 0x80) != 0, SureAilment = r[0x48] != 0, Banishes = r[0x4A] != 0, Dooms = r[0x44],
            CountsGuards = r[0x4E] != 0, DrainHp = r[0x3E], DrainMp = r[0x3F], HalvesMp = (r[0x39] & 0x80) != 0, Robs = r[0x3A] & 0x7F, Tilts = new int[] { r[0x40], r[0x41], r[0x42] },
            Death = r.Length > 0x57 && r[0x57] is > 1 and < 0x16 ? r[0x57] : 0, Inverts = (r[0x35] & 1) != 0, Usable = (bits >> 9 & 3) >= 2,
            Swells = (r[0x35] & 2) != 0, Stretches = r[0x4F], Walls = r[0x46], Chatter = r[0x45], Opaque = (r[0x35] & 0xF4) != 0 || (GameTables.U16(r, 0x38) & 0x0180) != 0,
            Peaks = (r[0x39] & 0x40) != 0, Escapes = (r[0x37] & 0x10) != 0, Recalls = (r[0x35] & 8) != 0, Gambles = (r[0x35] & 0x10) != 0, Exhausts = (r[0x39] & 4) != 0, Dies = (r[0x39] & 2) != 0, Icons = r.Length > 0x56 ? r[0x56] : 0, Beams = r[0x2F] == 4,
        };
    }

    /// <summary>Like 0x003D0E18: 4 and 7 go with "one ally", 6 hits random opponents, 8 goes with "all allies".</summary>
    internal static Reach ReachOf(int code) =>
        code switch { 0 => Reach.OneFoe, 1 => Reach.AllFoes, 6 => Reach.RandomFoes, 3 or 8 => Reach.AllAllies, 5 => Reach.Everyone, _ => Reach.OneAlly };

    /// <summary>Its place in alphabetical order, passives included (+0x24).</summary>
    public int Letter { get; init; }

    /// <summary>Cast in panic it does nothing (0x00228448): kinds 7, 9 and 11, aims 7 and 8, and what gives Smirk.</summary>
    public bool Vain => Kind is 7 or 9 or 11 || Aim is 7 or 8 || Ailment == 4;
    /// <summary>Anyone in the party can be chosen, Stock included: Recarm, Samarecarm, Sabbatma and Invitation (0x0028D5C4, 0x003D0E18).</summary>
    public bool Beyond => Aim == 7;
    /// <summary>Brings in a demon from Stock: Sabbatma (124), and Invitation (125), which revives it if it has fallen.</summary>
    public bool Summons => Kind == 7 && Beyond;
    /// <summary>Whether a demon can teach it to Flynn (+0x38, bit 31 off).</summary>
    public bool Whispers { get; init; }
    /// <summary>What Flynn gains at each level of the skill beyond the first (+0x58).</summary>
    public (Upgrade Kind, int By)[] Steps { get; init; } = Array.Empty<(Upgrade, int)>();
    /// <summary>The highest level that Flynn can take it to (0x0013861C).</summary>
    public int Highest => Whispers ? Steps.Length + 1 : 0;
    /// <summary>Quanto aggiunge in tutto a quel livello (0x0028412C).</summary>
    public int Bonus(int rank, Upgrade kind) => Whispers ? Steps.Take(Math.Max(0, rank - 1)).Where(s => s.Kind == kind).Sum(s => s.By) : 0;

    /// <summary>
    /// How those killed by it fall (+0x57, 0x003D3B70), which is also the number of its model in battle/dead_effect: 2 fire, 3 ice, 4 electricity, 5 wind, 6
    /// almighty, 7 light, 8 dark, 9 blow, 10 and 11 slashes, 12 shots, 13 and 14 others. Zero: fades to black.
    /// </summary>
    public int Death { get; init; }
    /// <summary>The sign in front of it in the menus (0x002AE54C).</summary>
    public int Sign { get; init; }
    /// <summary>Who it goes to, with the game's number: 4 is "self", which <see cref="Reach"/> does not tell apart.</summary>
    public int Aim { get; init; } = 2;
    public int MinHits { get; init; } = 1;
    public int MaxHits { get; init; } = 1;
    /// <summary>Chance of a critical, before Luck.</summary>
    public int Critical { get; init; }
    /// <summary>How far it moves attack, defense and agility.</summary> <summary>Steps up or down, or a code: see <see cref="Shifted"/>.</summary>
    public int[] Boosts { get; init; } = { 0, 0, 0 };
    public bool Shifts => Boosts.Any(b => b != 0);
    /// <summary>Scambia vantaggi e svantaggi (+0x35, bit 0).</summary>
    public bool Inverts { get; init; }
    /// <summary>The receiver's magic grows for three turns (+0x35, bit 1, 0x003BFF78). Only 117.</summary>
    public bool Swells { get; init; }
    /// <summary>Maximum HP for this battle, as a percentage (+0x4F, 0x003C0154); 0 if it does not touch them.</summary>
    public int Stretches { get; init; }
    /// <summary>Raises a wall that repels everything except one element: that one, plus one (+0x46, 0x003C0118). Only bosses do it, 272-275.</summary>
    public int Walls { get; init; }
    /// <summary>
    /// Takes the user's attack, defense and agility to the maximum, besides what it does to the target (+0x38, bit 0x4000, 0x003D5350). Only 318.
    /// </summary>
    public bool Peaks { get; init; }
    /// <summary>Escapes, with no roll and no icons spent (+0x36, bit 0x1000, 0x003D42D8). It is 137.</summary>
    public bool Escapes { get; init; }
    /// <summary>The three demons of highest level replace those in battle (+0x35, bit 3, 0x003D0F48). It is 127.</summary>
    public bool Recalls { get; init; }
    /// <summary>From here on, a missed or nullified hit costs one more icon, to anyone (+0x35, bit 4, 0x003C013C). It is 126.</summary>
    public bool Gambles { get; init; }
    /// <summary>The user is left with one HP (+0x38, bit 0x400, 0x003D5410). It is 123, Blood Ritual.</summary>
    public bool Exhausts { get; init; }
    /// <summary>The user dies (+0x38, bit 0x200, 0x003D54AC). It is 95, Recarmdra.</summary>
    public bool Dies { get; init; }
    /// <summary>How many extra, flashing icons (+0x56, 0x003D4374 and 0x0026C2F4). 321 gives three.</summary>
    public int Icons { get; init; }
    /// <summary>Gives Smirk (+0x2F at 4). Useless to those with an ailment (0x0023D9F4): it is 139.</summary>
    public bool Beams { get; init; }
    /// <summary>The Horde discusses (1) or quarrels (2) instead of acting (+0x45, 0x003D454C). Only 144 and 145.</summary>
    public int Chatter { get; init; }
    /// <summary>Can be chosen in battle (+0x28, 0x0028D5C4).</summary>
    public bool Usable { get; init; }
    /// <summary>It has an effect that is not done here (0x0023D5E4): whether it is of use or not cannot be told.</summary>
    public bool Opaque { get; init; }

    /// <summary>Where a buff ends up, from -3 to 3 (0x003BF7D0): -5 removes the buffs, -6 the debuffs, -7 both, -9 takes to the minimum.</summary>
    public static int Shifted(int now, int by) => by switch { -5 => Math.Min(now, 0), -6 => Math.Max(now, 0), -7 => 0, -9 => -3, _ => Math.Clamp(now + by, -3, 3) };
    /// <summary>PV curati; 4000 vuol dire tutti.</summary>
    public int Heal { get; init; }
    public int HealPercent { get; init; }
    /// <summary>The protections and charges that it gives the receiver (+0x38, bits 24 to 28).</summary>
    public Ward Grants { get; init; }
    /// <summary>The ailments that it removes, one bit each (+0x38). Only cures.</summary>
    public int Cures { get; init; }
    /// <summary>Fixed damage, whatever the stats.</summary>
    public int FixedDamage { get; init; }
    /// <summary>The fixed damage counts once for every element that the target nullifies, repels or drains (+0x4E). A single skill, 317.</summary>
    public bool CountsGuards { get; init; }
    /// <summary>Damage as a percentage of the target's remaining HP.</summary>
    public int HpPercent { get; init; }
    /// <summary>How much of the HP and MP taken goes back to the attacker, out of 100 (+0x3E, +0x3F). If it drains only MP it takes no HP.</summary>
    public int DrainHp { get; init; }
    public int DrainMp { get; init; }
    public bool Drains => DrainHp != 0 || DrainMp != 0;
    /// <summary>Takes half of the remaining MP, and no HP (+0x38, bit 0x8000).</summary>
    public bool HalvesMp { get; init; }
    /// <summary>Takes macca instead of dealing damage: how much it leaves, out of 100 (+0x38, 0x7F0000). 0 if it does not steal.</summary>
    public int Robs { get; init; }
    /// <summary>Its weight on those of Law, neutral and Chaos, out of 100 (+0x40); 0 changes nothing.</summary>
    public int[] Tilts { get; init; } = { 0, 0, 0 };
    /// <summary>Leaves the target with 1 HP.</summary>
    public bool LeavesOne { get; init; }
    /// <summary>The ailment needed to leave the target with one HP; without it, it takes only one (+0x44, 0x003BE40C). It is 77, Death's Door: sickness.</summary>
    public int Dooms { get; init; }
    /// <summary>Sends the demon hit back to Stock, without doing anything to it (+0x4A, 0x003D4214). It is 266, Lucifer's.</summary>
    public bool Banishes { get; init; }
    /// <summary>Can also be used from the menu, outside battle (0x00298AE4: a cure, with 1 or 3 in bits 9 and 10).</summary>
    public bool Afield { get; init; }
    /// <summary>Those in panic can cast it at random (0x003CF4E4).</summary>
    public bool Whim { get; init; }
    /// <summary>The ailment always lands, with no roll (+0x48).</summary>
    public bool SureAilment { get; init; }

    /// <summary>Accuracy goes above 100 (spells have 120 and 200); 254 and 255 are special chances.</summary>
    public bool Plausible => Kind <= 15 && Accuracy <= 200 && AilmentChance is <= 100 or >= 254;
}
