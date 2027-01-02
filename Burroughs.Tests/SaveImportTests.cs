using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using Burroughs.Events;
using Burroughs.Field;
using Burroughs.Formats;
using Burroughs.Play;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Saves of the original, written here byte by byte: none comes from the game.</summary>
public class SaveImportTests
{
    private const int Place = 0xA8C0, Demons = 0x11C, DemonSize = 0x604, Bag = 0x9874, Pages = 0xC1F8, Navi = 0x1C62C;

    /// <summary>A file with the header, a Flynn at level 3 with one demon, standing in a dungeon; the offsets are those of the block, without the header.</summary>
    private sealed class Draft
    {
        public readonly byte[] File = new byte[OriginalSave.Size];

        public Draft()
        {
            "DDS4GAME"u8.CopyTo(File);
            BinaryPrimitives.WriteInt32LittleEndian(File.AsSpan(12), OriginalSave.Block);
            Word(0x88, 3).Byte(0x8A, 1).Long(0x8C, 1234).Long(0x1F4E0, 7325);
            foreach (int at in new[] { 0, 0xDC }) Name(at, "Zed");
            Byte(0x4C, 3).Long(0x50, 7325).Byte(0x106, 3);
            Words(0x9E, 44, 40, 5, 6, 7, 8, 9).Words(0xBA, 30, 20).Long(0xC0, 250);
            Companion(0, 1, 4);
            for (int i = 0; i < 24; i++) Byte(0x917C + i, i == 0 ? 0 : 0xFF);
            Byte(0x9194, 0).Byte(0x9195, 0xFF).Byte(0x9196, 0xFF);
            Byte(Place, 1).Byte(Place + 1, 10).Byte(Place + 2, 2).Real(Place + 4, 100).Real(Place + 8, -50).Real(Place + 12, 25).Real(Place + 16, 90).Real(Place + 20, 45).Long(Place + 0xDD8, -1).Long(Place + 0xE54, -1).Long(Place + 0x18, -1);
        }

        public Draft Byte(int at, int value) { File[OriginalSave.Header + at] = (byte)value; return this; }
        public Draft Word(int at, int value) { BinaryPrimitives.WriteUInt16LittleEndian(File.AsSpan(OriginalSave.Header + at), (ushort)value); return this; }
        public Draft Words(int at, params int[] values) { for (int i = 0; i < values.Length; i++) Word(at + i * 2, values[i]); return this; }
        public Draft Long(int at, int value) { BinaryPrimitives.WriteInt32LittleEndian(File.AsSpan(OriginalSave.Header + at), value); return this; }
        public Draft Real(int at, float value) { BinaryPrimitives.WriteSingleLittleEndian(File.AsSpan(OriginalSave.Header + at), value); return this; }
        public Draft Bits(int at, params int[] which) { foreach (int b in which) File[OriginalSave.Header + at + b / 8] |= (byte)(1 << b % 8); return this; }

        /// <summary>In wide letters, as the game writes them.</summary>
        public Draft Name(int at, string name)
        {
            for (int i = 0; i < name.Length; i++)
            {
                int wide = char.IsUpper(name[i]) ? 0x8260 + name[i] - 'A' : 0x8281 + name[i] - 'a';
                Byte(at + i * 2, wide >> 8).Byte(at + i * 2 + 1, wide);
            }
            return this;
        }

        public Draft Companion(int slot, int demon, int level)
        {
            int at = Demons + slot * DemonSize;
            return Words(at + 4, 11, 12, 13, 14, 15).Words(at + 0x2A, 9, 8).Long(at + 0x30, 77).Words(at + 0x34, 1, 0, 2).Word(at + 0x46, demon).Byte(at + 0x48, level);
        }
    }

    private static ImportTables Tables() => new(PlaythroughTests.Tables());
    private static (SavedGame Game, ImportReport Report) Import(Draft from, ImportTables? tables = null) => SaveImport.Convert(OriginalSave.Read(from.File), tables ?? Tables());
    private static string Refused(byte[] file) => Assert.Throws<SaveRefusedException>(() => OriginalSave.Read(file)).Message;

    [Fact]
    public void Flynn_his_demon_and_the_place_come_over()
    {
        var (game, report) = Import(new Draft().Words(0xC4, 1, 0, 2).Byte(0xD4, 4).Byte(0xD6, 1).Word(0x104, -7));
        var hero = game.Squad[0];
        Assert.Equal(("Zed", 1234, 7325, 0, -7), (game.Hero, game.Macca, game.Seconds, game.Difficulty, game.Leaning));
        Assert.Equal((3, 250L, 30, 20), (hero.Level, (long)hero.Experience, hero.Hp, hero.Mp));
        Assert.Equal(new[] { 5, 6, 7, 8, 9 }, hero.BareStats);
        Assert.Equal(new[] { 1, 2 }, hero.Skills);
        Assert.Equal(new[] { 1, 4 }, Assert.Single(hero.Ranks!)); // only those above the first are written
        var demon = game.Squad[1];
        Assert.Equal((1, 4, 9, 8, 77L), (demon.Demon, demon.Level, demon.Hp, demon.Mp, (long)demon.Experience));
        Assert.Equal(new[] { 11, 12, 13, 14, 15 }, demon.BareStats);
        Assert.Equal(new[] { 1, 2 }, demon.Skills);
        Assert.Equal(new[] { 1, -1, -1 }, game.Posts);
        Assert.Equal((null, 10, 2, 90f, 45f, null), (game.Place!.Town, game.Place.Map, game.Place.Part, game.Place.Facing, game.Place.Eye, game.Place.Floor));
        Assert.Equal(new[] { 100f, -50, 25 }, game.Place.At);
        Assert.Contains(report.Lines, l => l.StartsWith("not imported: StreetPass"));
    }

    [Fact]
    public void HP_and_MP_are_counted_again_from_the_level_and_a_total_that_does_not_match_is_said()
    {
        var tables = Tables();
        var (hp, mp) = tables.Roster.Growth.Hero(3);
        var (game, report) = Import(new Draft(), tables);
        Assert.Equal((hp, mp), (game.Squad[0].BareHp, game.Squad[0].BareMp));
        Assert.Contains(report.Doubts, d => d.StartsWith("Zed: HP 0 in the file")); // the draft leaves the totals at zero
        var whole = tables.Roster.Again(game.Squad[0]);
        var right = new Draft().Words(0xAC, new[] { whole.MaxHp, whole.MaxMp }.Concat(whole.Stats).ToArray());
        Assert.DoesNotContain(Import(right, tables).Report.Doubts, d => d.StartsWith("Zed"));
    }

    [Fact]
    public void The_order_of_the_party_is_that_of_the_list_and_who_fights_follows()
    {
        var draft = new Draft().Companion(3, 1, 9).Byte(0x917C, 3).Byte(0x917D, 0).Byte(0x9194, 0).Byte(0x9195, 3);
        var (game, _) = Import(draft);
        Assert.Equal(new[] { 9, 4 }, game.Squad.Skip(1).Select(f => f.Level));
        Assert.Equal(new[] { 2, 1, -1 }, game.Posts);
    }

    [Fact]
    public void Each_group_of_items_has_its_counters_and_what_is_finished_stays_with_zero()
    {
        // one from each group, first and last: 0x00404378
        var draft = new Draft().Word(Bag, 1).Word(Bag + 0xF0, 2).Word(Bag + 0x166, 3).Word(Bag + 0x168, 4).Word(Bag + 0x76C, 5).Word(Bag + 0x8FC + 799 * 2, 6).Bits(Bag + 0xF3C, 0, 99).Bits(Bag + 0xF49, 4);
        var bag = Import(draft).Game.Bag.Select(b => (b[0], b[1])).Order();
        Assert.Equal(new[] { (1, 2), (5, 0), (60, 3), (61, 4), (831, 1), (951, 5), (1950, 6), (1951, 1), (2050, 1) }, bag);
    }

    [Fact]
    public void What_is_not_something_to_wear_is_left_out_and_said()
    {
        var (game, report) = Import(new Draft().Word(0x90, 900));
        Assert.Empty(game.Squad[0].Gear);
        Assert.Contains(report.Doubts, d => d.Contains("item 900"));
    }

    [Fact]
    public void Flags_quests_and_prey()
    {
        var hunt = new Quest(7, "Hunt", "", "", 2, false, default) { Kind = QuestKind.Hunt, Needs = new[] { (QuestNeed.Foe, 20, 5), (QuestNeed.Foe, 21, 5) } };
        var draft = new Draft().Bits(0xB9A4, 1, 1028, 4095).Byte(0xBBA4 + 7 * 4, 5).Byte(0xBBA4 + 7 * 4 + 1, 3).Byte(0xBBA4 + 8 * 4, 0x20).Word(0xC1E4, 7).Words(0xC21E + 2, 0, 4);
        var (game, _) = Import(draft, Tables() with { Quests = new[] { hunt } });
        Assert.Equal(new[] { 1, 1028, 4095 }, game.Flags);
        Assert.Equal(7, game.Quests!.Active);
        Assert.Equal(new[] { 7, 21, 4 }, Assert.Single(game.Quests.Beaten));
        Assert.Equal(new[] { 7, 3 }, Assert.Single(game.Quests.Steps!));
        Assert.Equal(new[] { 7, QuestLog.Translated(5, 0) }, game.Quests.Marks[0]);
        Assert.Contains(Import(draft).Report.Doubts, d => d.Contains("quest 7")); // without the tables it cannot be known which prey
    }

    [Fact]
    public void Apps_compendium_and_terminals()
    {
        int page = Pages + 0x34;
        var draft = new Draft().Bits(0x981E, 0, 3, 140, 143).Long(0x9870, 55).Byte(page, 6).Words(page + 2, 1, 2, 3, 4, 5).Byte(page + 0x16, 1).Words(page + 0x1C, 1).Word(page + 0x2C, 30).Word(page + 0x2E, 2 | 3 << 2).Bits(0x1E9B4, 2, 19);
        var (game, _) = Import(draft);
        Assert.Equal(new[] { 3, 140 }, game.Apps); // 0 and those past the last are not Apps
        Assert.Equal((55, 6), (game.AppPoints, Assert.Single(game.Ledger!).Level));
        Assert.Equal(new[] { 1, 30 }, Assert.Single(game.Fondness));
        Assert.Equal((1, 1), (Assert.Single(game.Registered), Assert.Single(game.Beaten!)));
        Assert.Equal(new[] { 2, 19 }, game.Terminals);
    }

    [Fact]
    public void Minimap_chests_and_the_time_before_the_crystals()
    {
        var tables = Tables() with { Clocks = new[] { (10, 8, 20), (5, 4, 120) }, Yields = 4 };
        var draft = new Draft().Bits(Navi + 0x12F0, 9).Bits(Navi + 0xCF0, 64 + 5).Bits(Place + 0xD7C + 8, 7).Bits(Place + 0x750, 12).Bits(Place + 0x794, 30).Bits(Place + 0xC98, 0, 2).Long(Place + 0xE60 + 8 * 4, 900).Long(Place + 0xE60 + 4 * 4, 110 * 1800);
        var (game, _) = Import(draft, tables);
        Assert.Equal(new[] { 9, Mapper.MarkOf(1, 5), Mapper.TileOf(102, 7) }, game.Charted);
        var memory = new HoardMemory();
        memory.Restore(game.Hoarded);
        Assert.Equal((900, 110 * 1800), (memory.Clocks[10], memory.Clocks[5])); // some maps take longer than an hour
        Assert.Equal((12, 30), (Assert.Single(memory.Opened), Assert.Single(memory.Lit)));
        Assert.Equal(new[] { 1, 3 }, game.Combed); // the file says which are full
    }

    [Fact]
    public void In_a_town_on_the_overworld_and_in_a_Domain()
    {
        var (town, report) = Import(new Draft().Byte(Place, 3).Byte(Place + 1, 203));
        Assert.Equal(3, town.Place!.Town);
        Assert.Contains(report.Doubts, d => d.Contains("room of a town"));
        Assert.Throws<SaveRefusedException>(() => Import(new Draft().Byte(Place, 3).Byte(Place + 1, 12)));
        var world = Import(new Draft().Byte(Place, 2).Byte(Place + 1, 101)).Game.Place!;
        Assert.Equal((101, 90f, 0f), (world.Map, world.Facing, world.Eye));
        var domain = Import(new Draft().Byte(Place + 1, ZoneName.Domains).Byte(Place + 2, 0).Byte(Place + 3, 4)).Game.Place!;
        Assert.Equal((ZoneName.Domains, 4), (domain.Map, domain.Part));
    }

    [Fact]
    public void From_a_random_Domain_one_starts_in_front_of_its_entrance()
    {
        var draft = new Draft().Byte(Place + 1, ZoneName.Domains).Byte(Place + 2, 0).Byte(Place + 0x2E, 12).Byte(Place + 0x30, 3).Words(Place + 0x32, 10, 20, 30, 90);
        var (game, report) = Import(draft);
        Assert.Equal((12, 3, 270f), (game.Place!.Map, game.Place.Part, game.Place.Facing));
        Assert.Equal(new[] { 10f, 20, 30 }, game.Place.At);
        Assert.Contains(report.Doubts, d => d.Contains("random Domain"));
    }

    [Fact]
    public void A_finished_game_starts_over()
    {
        var (game, _) = Import(new Draft().Byte(0x8A, 2).Word(0x66, 1));
        Assert.Equal((null, true, 1), (game.Place, game.Cleared, game.Cycle));
    }

    [Fact]
    public void Other_files_are_refused()
    {
        Assert.Contains("not a decrypted", Refused(Array.Empty<byte>()));
        Assert.Contains("not a decrypted", Refused(Encoding.ASCII.GetBytes("{ \"Version\": 1 }")));
        Assert.Contains("cut short", Refused(new Draft().File[..^1]));
        Assert.Contains("cut short", Refused(new Draft().File[..8]));
        Assert.Contains("another region", Refused(new Draft().File.Append((byte)0).ToArray()));
        var other = new Draft().File;
        other[12]++;
        Assert.Contains("another region", Refused(other));
        Assert.Contains("version 2", Refused(new Draft().Word(0x88, 2).File));
        Assert.Contains("Japanese", Refused(new Draft().Byte(0xDC, 0x83).Byte(0xDD, 0x41).File)); // a katakana
    }

    [Theory]
    [InlineData(0x106, 0), InlineData(0x106, 4), InlineData(0x50, 1), InlineData(0x8A, 9), InlineData(0xDC, 0), InlineData(0x91, 0xFF), InlineData(0xC5, 0xFF), InlineData(0x8F, 0xFF), InlineData(0x24BB0, 1)]
    [InlineData(Demons + 0x47, 0xFF), InlineData(Demons + 0x48, 0), InlineData(Demons + 0x35, 0xFF), InlineData(0x9194, 7), InlineData(0x9195, 0), InlineData(Place, 0), InlineData(Place, 8), InlineData(Place + 7, 0x7F)]
    public void A_damaged_one_is_refused(int at, int value) => Assert.Contains("damaged", Refused(new Draft().Byte(at, value).File));

    [Fact]
    public void Whatever_is_in_it_either_it_comes_over_and_can_be_resumed_or_it_is_refused()
    {
        var chance = new Random(4);
        var tables = Tables() with { Clocks = new[] { (10, 8, 20) }, Yields = 400, Awaited = new[] { 1 } };
        int refused = 0, came = 0;
        for (int i = 0; i < 300; i++)
        {
            var draft = new Draft();
            for (int k = 0; k < 1 << i % 12; k++) draft.Byte(chance.Next(OriginalSave.Block), chance.Next(256));
            try
            {
                var (game, _) = Import(draft, tables);
                new Playthrough { Roster = tables.Roster }.Resume(game);
                came++;
            }
            catch (SaveRefusedException) { refused++; }
        }
        Assert.True(came > 20 && refused > 20, $"{came} came, {refused} refused");
    }

    [Fact]
    public void The_file_is_only_read_and_what_comes_out_can_be_written_and_read_again()
    {
        string folder = Directory.CreateTempSubdirectory().FullName, file = Path.Combine(folder, "sdds4game1.sav"), ours = Path.Combine(folder, "ours.json");
        try
        {
            File.WriteAllBytes(file, new Draft().File);
            File.SetAttributes(file, FileAttributes.ReadOnly);
            var (game, _) = SaveImport.Read(file, Tables());
            Assert.Equal(new Draft().File, File.ReadAllBytes(file));
            game.Write(ours);
            Assert.Equal((game.Hero, game.Macca, game.Squad.Length), (SavedGame.Read(ours).Hero, SavedGame.Read(ours).Macca, SavedGame.Read(ours).Squad.Length));
            Assert.Throws<SaveRefusedException>(() => SaveImport.Read(Path.Combine(folder, "none.sav"), Tables()));
        }
        finally
        {
            File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(folder, true);
        }
    }
}
