using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Burroughs.Formats;

/// <summary>The file is not a save that can be read here. The message is for whoever chose it.</summary>
public sealed class SaveRefusedException : Exception
{
    public SaveRefusedException(string why) : base(why) { }
}

/// <summary>Flynn in the save (+0x90, 0x002B66EC). The totals with equipment and passives are made again from these by 0x0029960C.</summary>
/// <param name="Gear">Seven item numbers, 0 for an empty slot (+0x00).</param>
/// <param name="Bare">HP, MP and the five stats with nothing on (+0x0E). HP and MP are those of level 1: 0x0029960C counts them again from the level.</param>
/// <param name="Totals">The same with everything on (+0x1C): not needed to play, only to check.</param>
/// <param name="Skills">Eight places, 0 where there is nothing (+0x34); <paramref name="Ranks"/> goes alongside (+0x44).</param>
/// <param name="Ailments">One bit each (+0x72).</param>
/// <param name="Leaning">Below zero Chaos, above Law (+0x74).</param>
public sealed record SavedHero(string Name, int[] Gear, int[] Bare, int[] Totals, int Hp, int Mp, long Experience, int[] Skills, int[] Ranks, int Ailments, int Leaning, int Level);

/// <summary>A demon of the party (0x604 bytes, 0x002A89E4; created by 0x001A7CAC, made again by 0x0029C950).</summary>
/// <param name="Slot">Its place among the twenty-four: <see cref="OriginalSave.Active"/> counts with these.</param>
/// <param name="Bare">The five stats (+0x04), which incenses and levels raise. The HP and MP before them (+0x00) are those of its creation and are not used again.</param>
/// <param name="Totals">HP, MP and stats with passives (+0x0E), to check.</param>
/// <param name="Bonus">HP, MP and the five stats on top (+0x58C, written by 0x001DBE2C).</param>
/// <param name="Blessed">1, 2 and 3 are 5, 8 and 10% more HP and MP (+0x601).</param>
/// <param name="Whispered">It has already taught Flynn its skills (+0x4B).</param>
/// <param name="Missed">Battles spent without experience (+0x600).</param>
/// <param name="Lineage">Who went into its fusions, and how many times (+0x8C, one byte per demon, 0x0029C7C8).</param>
public sealed record SavedDemon(int Slot, int Demon, int Level, int[] Bare, int[] Totals, int[] Bonus, int Blessed, int Hp, int Mp, long Experience, int[] Skills, int Ailments, bool Whispered, int Missed,
    (int Demon, int Many)[] Lineage);

/// <summary>A page of the compendium (0x34 bytes per demon, 0x0029C178).</summary>
/// <param name="Written">It has been registered (+0x16 bit 0, 0x001AD328): otherwise level, stats and skills are empty.</param>
/// <param name="Joined">It has been in the party (+0x2E bit 1, 0x0029ED08).</param>
/// <param name="Beaten">How many were beaten, up to 63 (+0x2E from bit 2, 0x002227FC).</param>
/// <param name="Studied">+0x16 bit 1 (0x001DD9F4).</param>
/// <param name="Blessed">As in <see cref="SavedDemon"/> (+0x16 from bit 2).</param>
public sealed record SavedPage(int Demon, bool Written, bool Joined, bool Studied, int Beaten, int Fondness, int Level, int[] Stats, int Blessed, int Hp, int Mp, int[] Skills, long Experience);

/// <summary>A quest (four bytes, +0xBBA4): the marks (+0, 0x00240E04), the step (+1, 0x00241D70), and two more bits (+2).</summary>
public readonly record struct SavedQuest(int Number, int Marks, int Step, int More);

/// <summary>The prey of a hunt (14 bytes, 0x00348DD4): the quest and, condition by condition, how many.</summary>
public readonly record struct SavedHunt(int Quest, int[] Counts);

/// <summary>An offer of a shop (four bytes, 0x002C0C04).</summary>
public readonly record struct SavedOffer(int Shop, bool Goods, int Shelf, int Percent, int Done, int Left);

/// <summary>A guard on its rounds (20 bytes, 0x00273FA4): at which stop it is and for how many more steps, of thirty a second.</summary>
public readonly record struct SavedRound(int Slot, int Stop, int Steps);

public enum SavedGround { None = 0, Dungeon = 1, World = 2, Town = 3 }

/// <summary>Where the game was saved (+0xA8C0, 0x002C2B1C; written by 0x00275B48, read back by 0x0027007C).</summary>
/// <param name="Map">In town it is two hundred plus the number of the screen.</param>
/// <param name="Domain">Which Domain it is when the map is that of the Domains (+3); 0 is one dug at random.</param>
/// <param name="Floor">Which of the floors of the area (+0xDD8), -1 if there is none.</param>
public sealed record SavedSpot(SavedGround Ground, int Map, int Part, int Domain, float X, float Y, float Z, float Facing, float Eye, int Floor);

/// <summary>
/// A save of the original game, as it comes out of the console or of an emulator already decrypted (sdds4game1.sav and sdds4game2.sav): a header of 0x80 bytes and, after it, the block
/// that the game keeps in memory at *(0x0043E2A8 + 4), copied as it is (0x001DB804 writes, 0x0021041C reads). Every offset below is from the start of that block.
/// Nothing in it is a checksum, and the game checks none: here the file is believed only if its parts agree with each other.
/// The file is never written.
/// </summary>
public sealed class OriginalSave
{
    /// <summary>The header (0x002D8ED4), the block, and the two together.</summary>
    public const int Header = 0x80, Block = 0x24DB0, Size = Header + Block;
    /// <summary>"DDS4GAME", as two words the way 0x002D8ED4 writes them.</summary>
    public const uint Magic = 0x34534444, MagicToo = 0x454D4147;
    /// <summary>The only version that this program writes (+0x88).</summary>
    public const int Version = 3;
    public const int StockSlots = 24, HighestDemon = 0x500, HighestItem = 2050;
    private const int Stock = 0x11C, DemonSize = 0x604, Pages = 0xC1F8, PageSize = 0x34, Spot = 0xA8C0, Quests = 0xBBA4, QuestCount = 0x190, Navi = 0x1C62C, Shops = 0x1E9AC, HighestSkill = 1000, Top = 9999;

    private readonly byte[] _all;
    private OriginalSave(byte[] all) => _all = all;

    private int U8(int at) => _all[Header + at];
    private int S8(int at) => (sbyte)_all[Header + at];
    private int U16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(_all.AsSpan(Header + at));
    private int S16(int at) => BinaryPrimitives.ReadInt16LittleEndian(_all.AsSpan(Header + at));
    private int S32(int at) => BinaryPrimitives.ReadInt32LittleEndian(_all.AsSpan(Header + at));
    private uint U32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(_all.AsSpan(Header + at));
    private float F32(int at) => BinaryPrimitives.ReadSingleLittleEndian(_all.AsSpan(Header + at));
    private int[] Shorts(int at, int many) => Enumerable.Range(0, many).Select(i => U16(at + i * 2)).ToArray();
    private int[] Signed(int at, int many) => Enumerable.Range(0, many).Select(i => S16(at + i * 2)).ToArray();
    private int[] Bits(int at, int bytes) => Enumerable.Range(0, bytes * 8).Where(i => (U8(at + i / 8) >> i % 8 & 1) != 0).ToArray();

    /// <exception cref="SaveRefusedException">It is not a save, or not one of this version of the game, or it is damaged.</exception>
    public static OriginalSave Read(byte[] file)
    {
        if (file.Length < 8 || BinaryPrimitives.ReadUInt32LittleEndian(file) != Magic || BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(4)) != MagicToo)
            throw new SaveRefusedException("This is not a decrypted Shin Megami Tensei IV save. Choose sdds4game1.sav or sdds4game2.sav.");
        if (file.Length < Size) throw new SaveRefusedException($"The save is cut short: {file.Length} bytes instead of {Size}.");
        if (file.Length > Size || BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(12)) != Block) throw new SaveRefusedException("The save has a different size from those of the English version: it may come from another region.");
        var save = new OriginalSave((byte[])file.Clone());
        save.Check();
        return save;
    }

    private void Check()
    {
        static SaveRefusedException Damaged(string what) => new($"The save is damaged: {what}.");
        if (U16(0x88) != Version) throw new SaveRefusedException($"The save is of version {U16(0x88)}, version {Version} is needed: it may come from another region, or be damaged.");
        if (Foreign(0x90 + 0x4C, 0x12)) throw new SaveRefusedException("The name is not written in Latin letters: the save may come from the Japanese version, which cannot be imported.");
        if (Kind is not (1 or 2)) throw Damaged("it does not say whether the game was finished");
        var hero = Hero;
        if (hero.Level is < 1 or > 99) throw Damaged($"Flynn is at level {hero.Level}");
        if (hero.Name == "") throw Damaged("Flynn has no name");
        // The first 0x80 bytes are what the load screen shows, written from the rest in the same moment (0x001A1954).
        if (!_all.AsSpan(Header, 0x12).SequenceEqual(_all.AsSpan(Header + 0x90 + 0x4C, 0x12)) || U8(0x4C) != hero.Level || S32(0x50) != Seconds || U8(0x63) != Difficulty) throw Damaged("its summary does not match the rest");
        if (hero.Gear.Any(g => g > HighestItem) || hero.Skills.Any(s => s > HighestSkill) || hero.Bare.Any(b => b is < 0 or > Top)) throw Damaged("Flynn's equipment, skills or stats do not exist");
        if (Seconds < 0 || Difficulty is > 2 || Macca < 0 || AppPoints < 0) throw Damaged("time, difficulty or money are out of range");
        for (int i = 0; i < StockSlots; i++)
            if (U16(Stock + i * DemonSize + 0x46) > HighestDemon) throw Damaged($"demon {i + 1} of the party does not exist");
        foreach (var d in Party)
            if (d.Level is < 1 or > 99 || d.Skills.Any(s => s > HighestSkill) || d.Hp > Top || d.Mp > Top || d.Bare.Any(b => b is < 0 or > Top)) throw Damaged($"demon {d.Slot + 1} of the party makes no sense");
        var seats = Active.Where(a => a >= 0).ToArray();
        if (seats.Distinct().Count() != seats.Length || seats.Any(s => Party.All(d => d.Slot != s))) throw Damaged("who is fighting is not in the party");
        if (Kind == 1 && Place is var spot && (!Enum.IsDefined(spot.Ground) || spot.Ground == SavedGround.None || new[] { spot.X, spot.Y, spot.Z, spot.Facing, spot.Eye }.Any(v => !float.IsFinite(v) || Math.Abs(v) > 1e6f)))
            throw Damaged("the place makes no sense");
    }

    // ---- the game

    /// <summary>1 a game under way, 2 one finished and ready to start over (+0x8A, 0x001A1954).</summary>
    public int Kind => U8(0x8A);
    /// <summary>+0x8C (0x002A8A08).</summary>
    public int Macca => S32(0x8C);
    /// <summary>Play time (+0x1F4E0, 0x002544E4 is right after it).</summary>
    public int Seconds => S32(0x1F4E0);
    /// <summary>0 Prentice, 1 Fellow, 2 Master (+0x24BB0, 0x00297688).</summary>
    public int Difficulty => U8(0x24BB0);
    /// <summary>How many times the game was started over (+0x66, 0x002CECD8).</summary>
    public int Cycle => U16(0x66);
    /// <summary>What Charon is owed (+0x1F4DC, 0x00223A18).</summary>
    public int Debt => S32(0x1F4DC);
    /// <summary>+0x1F8E8 (0x002891C8).</summary>
    public string TerminalName => NameAt(0x1F8E8, 0x28);

    // ---- who

    public SavedHero Hero => new(NameAt(0x90 + 0x4C, 0x12), Shorts(0x90, 7), Signed(0x9E, 7), Signed(0xAC, 7), U16(0xBA), U16(0xBC), U32(0xC0), Shorts(0xC4, 8), Enumerable.Range(0, 8).Select(i => U8(0xD4 + i)).ToArray(),
        U16(0x102), S16(0x104), U8(0x106));

    private SavedDemon[]? _party;
    public IReadOnlyList<SavedDemon> Party => _party ??= Enumerable.Range(0, StockSlots).Select(i => (i, At: Stock + i * DemonSize)).Where(s => U16(s.At + 0x46) != 0).Select(s => new SavedDemon(s.i, U16(s.At + 0x46), U8(s.At + 0x48),
        Signed(s.At + 4, 5), Signed(s.At + 0xE, 7), Signed(s.At + 0x58C, 7), U8(s.At + 0x601), U16(s.At + 0x2A), U16(s.At + 0x2C), U32(s.At + 0x30), Shorts(s.At + 0x34, 8), U16(s.At + 0x44), U8(s.At + 0x4B) != 0, U8(s.At + 0x600),
        Enumerable.Range(1, HighestDemon - 1).Where(d => U8(s.At + 0x8C + d) != 0).Select(d => (d, U8(s.At + 0x8C + d))).ToArray())).ToArray();

    /// <summary>The order of the party list, by slot (+0x917C); 0xFF is nobody.</summary>
    public int[] Order => Enumerable.Range(0, StockSlots).Select(i => U8(0x917C + i)).Where(s => s < StockSlots).ToArray();
    /// <summary>The three who fight, by slot; -1 is nobody (+0x9194, 0x0025452C).</summary>
    public int[] Active => Enumerable.Range(0, 3).Select(i => S8(0x9194 + i)).Select(s => s < 0 ? -1 : s).ToArray();
    /// <summary>Who is escorted in a quest, and their HP; nothing if the bit at +0x97A0 is off (0x002B6E60, 0x002562E4).</summary>
    public (int Demon, int Hp)? Escorted => (U8(0x97A0) & 1) != 0 && U16(0x91DE) is > 0 and var who ? (who, U16(0x91C2)) : null;
    /// <summary>The partners of the story who walk along (+0x97A2, 0x00245414).</summary>
    public int[] Beside => Shorts(0x97A2, 3).Where(g => g != 0).ToArray();

    // ---- what

    /// <summary>The Apps owned (+0x981E, 0x0023F554).</summary>
    public int[] Apps => Bits(0x981E, 0x12).Where(a => a is > 0 and <= 0x8C).ToArray();
    /// <summary>+0x9870 (0x0026E690 spends them).</summary>
    public int AppPoints => S32(0x9870);

    /// <summary>Where each group of items starts in the program (0x00404378), and its counters in the bag (0x00282E54, 0x002B492C).</summary>
    private static readonly (int First, int Last, int At)[] Pockets =
    {
        (831, 950, 0), (1, 60, 0xF0), (61, 180, 0x168), (181, 300, 0x258), (301, 420, 0x348), (421, 540, 0x438), (541, 660, 0x528), (661, 780, 0x618), (781, 830, 0x708), (951, 1150, 0x76C), (1151, 1950, 0x8FC),
    };
    /// <summary>Of these there is one or none: a bit each, after the counters.</summary>
    private const int FirstRelic = 1951, LastRelic = 2050, Bag = 0x9874, RelicBits = 0xF3C, HadBits = 0xF49;

    /// <summary>The bag (+0x9874): what is worn is counted in it. With zero is what has been had and is no longer there (0x0025B920).</summary>
    public IReadOnlyDictionary<int, int> Things
    {
        get
        {
            var bag = new Dictionary<int, int>();
            foreach (int had in Bits(Bag + HadBits, 0x100)) if (had + 1 <= HighestItem) bag[had + 1] = 0;
            foreach (var (first, last, at) in Pockets) for (int i = first; i <= last; i++) if (U16(Bag + at + (i - first) * 2) is > 0 and var many) bag[i] = many;
            foreach (int key in Bits(Bag + RelicBits, 0xD)) if (FirstRelic + key <= LastRelic) bag[FirstRelic + key] = 1;
            return bag;
        }
    }

    // ---- the story

    /// <summary>+0xB9A4 (0x002ADF14).</summary>
    public int[] Flags => Bits(0xB9A4, 0x200);
    public SavedQuest[] QuestMarks => Enumerable.Range(0, QuestCount).Select(q => new SavedQuest(q, U8(Quests + q * 4), U8(Quests + q * 4 + 1), U8(Quests + q * 4 + 2))).Where(q => q.Number > 0 && (q.Marks | q.Step | q.More) != 0).ToArray();
    /// <summary>The side quest taken (+0xC1E4, 0x00290694).</summary>
    public int ActiveQuest => U16(0xC1E4);
    /// <summary>Four for the main hunts (+0xC1E6) and one for the side quest (+0xC21E, which has no number of its own).</summary>
    public SavedHunt[] Hunts => Enumerable.Range(0, 5).Select(i => 0xC1E6 + i * 14).Select((at, i) => new SavedHunt(i == 4 ? ActiveQuest : U16(at), Shorts(at + 2, 6))).Where(h => h.Quest != 0).ToArray();
    /// <summary>The side quest whose battle was won (+0x1F8E4, 0x003491C8).</summary>
    public int Tested => S32(0x1F8E4);
    /// <summary>The story encounter that the next enemy touched will be (+0x18 of the place, 0x0026FCA0).</summary>
    public int Ambush => S32(Spot + 0x18);

    private SavedPage[]? _pages;
    public IReadOnlyList<SavedPage> Compendium => _pages ??= Enumerable.Range(1, HighestDemon - 1).Select(d => (d, At: Pages + d * PageSize)).Select(p => new SavedPage(p.d, (U8(p.At + 0x16) & 1) != 0, (U16(p.At + 0x2E) & 2) != 0, (U8(p.At + 0x16) & 2) != 0,
        (U16(p.At + 0x2E) & 0xFF) >> 2, U16(p.At + 0x2C), U8(p.At), Signed(p.At + 2, 5), U8(p.At + 0x16) >> 2 & 15, U16(p.At + 0x18), U16(p.At + 0x1A), Shorts(p.At + 0x1C, 8), U32(p.At + 0x30)))
        .Where(p => p.Written || p.Joined || p.Studied || p.Beaten > 0 || p.Fondness > 0).ToArray();
    /// <summary>The skills that some demon has had (+0x24BC4, 0x001A14E4).</summary>
    public int[] Skilled => Bits(0x24BC4, 0x40).Where(s => s is > 0 and <= 500).ToArray();

    // ---- where

    public SavedSpot Place => new((SavedGround)U8(Spot), U8(Spot + 1), U8(Spot + 2), U8(Spot + 3), F32(Spot + 4), F32(Spot + 8), F32(Spot + 0xC), F32(Spot + 0x10), F32(Spot + 0x14), S32(Spot + 0xDD8));
    /// <summary>Where the entrance of the random Domain is (+0x2E of the place, 0x0025C374): map, area, point and facing; the floor is apart (+0xDDC).</summary>
    public SavedSpot Mouth => new(U8(Spot + 0x2E) >= 101 ? SavedGround.World : SavedGround.Dungeon, U8(Spot + 0x2E), U8(Spot + 0x30), 0, S16(Spot + 0x32), S16(Spot + 0x34), S16(Spot + 0x36), S16(Spot + 0x38), S16(Spot + 0x38), S32(Spot + 0xDDC));
    /// <summary>+0x1D of the place (0x002D1DA0).</summary>
    public int Zoom => U8(Spot + 0x1D);
    /// <summary>The piles of junk knocked down (+0x744 of the place, 0x002DF7B0).</summary>
    public int[] Broken => Bits(Spot + 0x744, 0xC);
    /// <summary>The chests opened (+0x750 of the place, 0x002E8510), by row of ms_takara_Table.</summary>
    public int[] Opened => Bits(Spot + 0x750, 0x40);
    /// <summary>The crystals that shine (+0x794 of the place, 0x002F364C), by row.</summary>
    public int[] Lit => Bits(Spot + 0x794, 0x40);
    /// <summary>The marks examined (+0x7D4 of the place, 0x00208B00), by row of the door table.</summary>
    public int[] Spotted => Bits(Spot + 0x7D4, 0x400);
    /// <summary>The random Domains undone: the minutes before they come back, 255 never (+0xBD8 of the place, 0x002762D0), by row.</summary>
    public (int Row, int Minutes)[] Dens => Enumerable.Range(0, 0x40).Select(i => (i, U8(Spot + 0xBD8 + i))).Where(d => d.Item2 != 0).ToArray();
    /// <summary>The relic spots where there is still something (+0xC98 of the place, 0x002F364C), by row of SearchPointTable.</summary>
    public int[] Laden => Bits(Spot + 0xC98, 0x40);
    /// <summary>The relic spots whose name is known (+0xCD8 of the place, 0x00316F2C).</summary>
    public int[] Named => Bits(Spot + 0xCD8, 0x40);
    /// <summary>The snares sprung (+0xD18 of the place, 0x002D29AC).</summary>
    public int[] Sprung => Bits(Spot + 0xD18, 0x40);
    /// <summary>Which idle line comes next (+0xD5B of the place, 0x001E2AF0).</summary>
    public int Chat => U8(Spot + 0xD5B);
    /// <summary>Sixteen buyers and for how many minutes they want nothing more (+0xD5C of the place, 0x0031C34C).</summary>
    public (int Who, int Minutes)[] Resting => Enumerable.Range(0, 16).Select(i => (i, S16(Spot + 0xD5C + i * 2))).Where(r => r.Item2 > 0).ToArray();
    /// <summary>The Apps that Burroughs has already talked about (+0xD9C of the place, 0x002DFE88).</summary>
    public int[] Noticed => Bits(Spot + 0xD9C, 0x12).Where(a => a is > 0 and <= 0x8C).ToArray();
    /// <summary>The maps scanned: a byte each, 3 when done (+0xE14 of the place, 0x001E266C).</summary>
    public int[] Surveyed => Enumerable.Range(0, 0x40).Where(m => U8(Spot + 0xE14 + m) == 3).ToArray();
    /// <summary>The last warning about who waits in a place (+0xE54 of the place, 0x00276840), -1 none.</summary>
    public int Warned => S32(Spot + 0xE54);
    /// <summary>The entrances of random Domains knocked on (+0xE58 of the place, 0x002FB090), by row.</summary>
    public int[] Knocked => Bits(Spot + 0xE58, 8);
    /// <summary>In how many steps the crystals come back (+0xE60 of the place, 0x002F364C): which map each is for is in MapSystemTable.</summary>
    public int[] Clocks => Enumerable.Range(0, 0x30).Select(i => S32(Spot + 0xE60 + i * 4)).ToArray();
    /// <summary>The guards of the active quest that move (bit 2 of the first byte; +0xF20 of the place, 0x00273FA4).</summary>
    public SavedRound[] Rounds => Enumerable.Range(0, 16).Select(i => (i, At: Spot + 0xF20 + i * 0x14)).Where(r => (U8(r.At) & 5) == 5).Select(r => new SavedRound(r.i, U8(r.At + 3), U16(r.At + 8))).ToArray();

    /// <summary>The squares of the minimap uncovered, all the areas in a row (+0x12F0 of the minimap, 0x003423B8).</summary>
    public int[] Squares => Bits(Navi + 0x12F0, 0x1000);
    /// <summary>The marks of the minimap uncovered: floor and number (+0xCF0 of the minimap, eight bytes per floor, 0x0024C500).</summary>
    public (int Floor, int Number)[] Marks => Bits(Navi + 0xCF0, 0x600).Select(b => (b / 64, b % 64)).ToArray();
    /// <summary>The tiles of the overworld uncovered: map 101, 102 or 103 and number, five per row (+0xD7C of the place, 0x00231C68).</summary>
    public (int Map, int Tile)[] WorldTiles => Enumerable.Range(0, 3).SelectMany(w => Bits(Spot + 0xD7C + w * 8, 5).Where(t => t < 35).Select(t => (101 + w, t))).ToArray();

    // ---- around

    /// <summary>The terminals reached (+8 of the shops' block, 0x0026373C).</summary>
    public int[] Terminals => Bits(Shops + 8, 4).Where(t => t < 20).ToArray();
    /// <summary>The goods already seen in the shops, by item (+0x1EB80, 0x00343E44 takes one away).</summary>
    public int[] Seen => Bits(0x1EB80, 0x88).Select(b => b + 1).ToArray();
    /// <summary>How the lists were sorted (+0x1EC18, 0x002A0FAC): one byte per list, bit 7 is from the last.</summary>
    public int[] Sorts => Enumerable.Range(0, 27).Select(i => U8(0x1EC18 + i)).ToArray();
    /// <summary>The demons that Mido has announced (+0x1EC4D, 0x0031172C), by row of their table.</summary>
    public int[] Announced => Bits(0x1EC4D, 15);
    /// <summary>The special fusions that Mido has announced: bit 2 of their byte, by number; from 64 on they are elsewhere (+0x1EC98 and +0x24BE4, 0x002CD9F4).</summary>
    public int[] AnnouncedRecipes => Enumerable.Range(0, 0x48).Where(n => (U8((n < 0x40 ? 0x1EC98 : 0x24BE4) + n) & 4) != 0).ToArray();
    /// <summary>What Mido has already explained (+0x1EC69, 0x002D7804).</summary>
    public int[] Heard => Bits(0x1EC69, 0x10);
    /// <summary>The offers of the shops (0x002C0C04): seven per weapon shop, two per shop of goods.</summary>
    public SavedOffer[] Offers => Enumerable.Range(0, 84).Select(i => (i / 7 + 1, false, i % 7, At: Shops + 0x1C + i * 4)).Concat(Enumerable.Range(0, 26).Select(i => (i / 2 + 1, true, i % 2, At: Shops + 0x16C + i * 4)))
        .Select(o => new SavedOffer(o.Item1, o.Item2, o.Item3, U16(o.At), U8(o.At + 2), U8(o.At + 3) & 31)).Where(o => (o.Percent | o.Done | o.Left) != 0).ToArray();
    /// <summary>The forty-two counts of the Play Log (+0x1F4E4, 0x002544E4).</summary>
    public int[] Deeds => Enumerable.Range(0, 42).Select(i => S32(0x1F4E4 + i * 4)).ToArray();
    /// <summary>Music, effects, voices and area noises (+0x24C04, 0x002E0C54); nothing if they were never written (+0x24C08).</summary>
    public int[]? Volumes => U8(0x24C08) == 0 ? null : Enumerable.Range(0, 4).Select(i => U8(0x24C04 + i)).ToArray();

    // ---- names

    /// <summary>A name is in Shift-JIS, in wide letters, closed by a zero.</summary>
    private string NameAt(int at, int bytes)
    {
        var name = new StringBuilder();
        for (int i = 0; i < bytes && U8(at + i) is > 0 and var c; i++)
        {
            if (c < 0x80) { name.Append((char)c); continue; }
            if (i + 1 < bytes) name.Append(Narrow(c << 8 | U8(at + ++i)) ?? '?');
        }
        return name.ToString().TrimEnd();
    }

    private static char? Narrow(int wide) => wide switch
    {
        0x8140 => ' ', 0x8143 => ',', 0x8144 => '.', 0x8146 => ':', 0x8147 => ';', 0x8148 => '?', 0x8149 => '!', 0x8151 => '_', 0x815E => '/', 0x8166 => '\'', 0x8169 => '(', 0x816A => ')', 0x817B => '+', 0x817C => '-', 0x8181 => '=',
        0x8193 => '%', 0x8194 => '#', 0x8195 => '&', 0x8196 => '*', 0x8197 => '@',
        >= 0x824F and <= 0x8258 => (char)('0' + wide - 0x824F), >= 0x8260 and <= 0x8279 => (char)('A' + wide - 0x8260), >= 0x8281 and <= 0x829A => (char)('a' + wide - 0x8281),
        _ => null,
    };

    /// <summary>Kana or kanji: only the Japanese version lets one write them.</summary>
    private bool Foreign(int at, int bytes)
    {
        for (int i = 0; i < bytes && U8(at + i) is > 0 and var c; i++)
        {
            if (c < 0x80) continue;
            if (c is >= 0xA1 and <= 0xDF || i + 1 >= bytes) return c is >= 0xA1 and <= 0xDF;
            if ((c << 8 | U8(at + ++i)) is >= 0x829F and <= 0x8396 or >= 0x889F) return true;
        }
        return false;
    }
}
