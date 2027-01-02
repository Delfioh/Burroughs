using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Formats;
using Burroughs.Models;

namespace Burroughs.Probe;

/// <summary>The interface's cutouts: checks all the families and prepares those of the menus for the viewer.</summary>
internal static class InterfaceProbe
{
    /// <summary>The English names of the skills are only in the game's program, which smt4-extract writes next to the files.</summary>
    private static void FindNames(Report report, string root, string folder)
    {
        if (TableProbe.Executable(root) is not { } code) { report.Line("Skill names: exefs/code.bin is missing. Write it with smt4-extract <rom> <folder> --only code"); return; }
        var names = SkillNames.Find(File.ReadAllBytes(code), 500, out string how);
        report.Line($"Nomi delle abilità: {how}{(names.Length > 0 ? $". Per controllo: 10 {names.ElementAtOrDefault(9)}, 19 {names.ElementAtOrDefault(18)}, 28 {names.ElementAtOrDefault(27)}, 81 {names.ElementAtOrDefault(80)}" : "")}");
        if (names.Length > 0) File.WriteAllLines(Path.Combine(folder, "nomi_abilita.txt"), names);
        if (Phrase(File.ReadAllBytes(code), Unfused) is { } unfused) File.WriteAllText(Path.Combine(folder, "mai_fuso.txt"), unfused);
        else report.Line("Fusion history: the sentence for those not born from a fusion is not where USA 1.0 has it");
        string? touch = Phrase(File.ReadAllBytes(code), TouchMe);
        if (touch != null) File.WriteAllText(Path.Combine(folder, "guanto.txt"), touch);
        else report.Line("Gauntlet to touch: the text is not where USA 1.0 has it");
        if (Plain(File.ReadAllBytes(code), Beaten) is { } beaten) File.WriteAllText(Path.Combine(folder, "comincia_nemico.txt"), beaten);
        else report.Line("Enemy goes first: the text is not where USA 1.0 has it");
        var said = Murmurs(File.ReadAllBytes(code));
        if (said.Length > 0) File.WriteAllLines(Path.Combine(folder, "burroughs.txt"), said);
        else report.Line("What Burroughs says in the field: the sentences are not where USA 1.0 has them");
        var counts = Counted.Select(at => Phrase(File.ReadAllBytes(code), at)).ToArray();
        if (counts.All(c => c != null)) File.WriteAllLines(Path.Combine(folder, "contati.txt"), counts!);
        else report.Line("How many are left for a quest: the sentences are not where USA 1.0 has them");
    }

    /// <summary>How many a quest still needs, in the order of TallyKind (next to 0x002E8558 and 0x002E876C).</summary>
    private static readonly int[] Counted = { 0x2E86E4, 0x2E8724, 0x2E8980, 0x2E89C0, 0x2E89E0, 0x2E8944 };
    /// <summary>What the History page says of those not born from a fusion: in the middle of the page's drawing code, in wide letters.</summary>
    private const int Loaded = 0x100000, Unfused = 0x1CD714;
    /// <summary>The text that says to touch the Gauntlet, next to what opens it (0x002D7B58).</summary>
    private const int TouchMe = 0x2D7CC4;

    /// <summary>The one for a battle where the enemies go first: in the middle of the function that shows it (0x003AE354), in normal letters.</summary>
    private const int Beaten = 0x3AE4B4;

    /// <summary>
    /// What Burroughs says to those who stand still: nine rows with voice and text (0x001E2AF0). And when there is a new App (0x002DFE88), which has voice 400004.
    /// </summary>
    private const int Idle = 0x447AB0, IdleRow = 0x60, IdleRows = 9, FreshApp = 0x40450C, FreshVoice = 400004;

    /// <returns>First the new App, then the lines in a row: voice, space, text.</returns>
    private static string[] Murmurs(byte[] code)
    {
        if (code.Length < Idle - Loaded + IdleRow * IdleRows) return Array.Empty<string>();
        var all = Enumerable.Range(0, IdleRows).Select(i => (Voice: BitConverter.ToInt32(code, Idle - Loaded + i * IdleRow), Text: Phrase(code, Idle + i * IdleRow + 4)))
            .Prepend((Voice: FreshVoice, Text: Phrase(code, FreshApp))).ToArray();
        return all.All(m => m.Text != null && m.Voice is > 0 and < 1_000_000) ? all.Select(m => $"{m.Voice} {m.Text}").ToArray() : Array.Empty<string>();
    }

    private static string? Plain(ReadOnlySpan<byte> code, int address)
    {
        var from = code[Math.Min(address - Loaded, code.Length)..];
        int ends = from[..Math.Min(from.Length, 0x31)].IndexOf((byte)0); // the copy stops at 0x31 letters (0x0026CA40)
        return ends > 4 && from[..ends].IndexOfAnyExceptInRange((byte)' ', (byte)'~') < 0 ? System.Text.Encoding.ASCII.GetString(from[..ends]) : null;
    }

    private static string? Phrase(ReadOnlySpan<byte> code, int address)
    {
        var from = code[Math.Min(address - Loaded, code.Length)..];
        if (from.Length < 4 || from[0] is not (0x81 or 0x82 or (byte)'%')) return null;
        // Wide letters go back to normal: the game's font draws them narrow.
        return string.Concat(GameTables.TextOf(from[..Math.Min(from.Length, 256)]).Select(c => c == '\u3000' ? ' ' : c == '\u2019' ? '\'' : c is >= '\uFF01' and <= '\uFF5E' ? (char)(c - 0xFEE0) : c));
    }

    /// <summary>The other families are backgrounds, maps and other portraits: many, and these menus do not use them.</summary>
    private static readonly string[] Wanted =
    {
        "battle", "battlelow", "commandmenu", "event", "NUMBERFONT", "number_font", "partypanel", "messagewindow", "common", "commonbg", "icon",
        "buttonhelp", "status", "camp", "item", "title", "config", "BtlFilter", "buttleup", "result", "levelup", "levelupresult", "call", "stbustup", "mikadomenu", "quest", "faceiconall", "shop", "saveload", "fusion", "blackboard", "automap", "mapnavi", "sortmenu", "credit", "entry", "playlog", "wisp",
    };

    public static void Run(Report report, (string Full, string Name)[] files, string root, string to)
    {
        string folder = Path.Combine(to, "interfaccia");
        Directory.CreateDirectory(folder);
        FindNames(report, root, folder);
        int read = 0, all = 0, parts = 0, textures = 0, converted = 0, groups = 0, outside = 0;
        foreach (var f in files.Where(f => f.Name.StartsWith("tex/", StringComparison.OrdinalIgnoreCase) && f.Name.Count(c => c == '/') == 1))
        {
            try
            {
                if (f.Name.EndsWith("GroupTable.tgd", StringComparison.OrdinalIgnoreCase)) { groups += SpriteGroup.ReadAll(File.ReadAllBytes(f.Full)).Length; continue; }
                if (!f.Name.EndsWith(".ttd", StringComparison.OrdinalIgnoreCase)) continue;
                all++;
                var table = SpriteTable.Parse(File.ReadAllBytes(f.Full));
                read++;
                parts += table.Parts.Count;
                string name = Path.GetFileNameWithoutExtension(f.Name);
                if (!Wanted.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                string own = Path.Combine(folder, name);
                Directory.CreateDirectory(own);
                File.Copy(f.Full, Path.Combine(own, "ritagli.ttd"), true);
                var group = files.FirstOrDefault(g => g.Name.Equals($"tex/{name}GroupTable.tgd", StringComparison.OrdinalIgnoreCase)).Full;
                if (group != null) File.Copy(group, Path.Combine(own, "gruppi.tgd"), true);
                foreach (string texture in table.Textures.Distinct())
                {
                    textures++;
                    var image = files.FirstOrDefault(g => g.Name.Equals($"tex/stex/{table.Name}/{texture}.stex", StringComparison.OrdinalIgnoreCase)).Full;
                    image ??= files.FirstOrDefault(g => g.Name.Equals($"tex/stex/{table.Name}/{texture}.cmp", StringComparison.OrdinalIgnoreCase)).Full; // minimaps are compressed
                    if (image == null) continue;
                    var data = File.ReadAllBytes(image);
                    var stex = StexImage.Parse(Lz11.Is(data) ? Lz11.Unpack(data) : data);
                    File.WriteAllBytes(Path.Combine(own, texture + ".png"), stex.ToPng());
                    converted++;
                    outside += table.Parts.Count(p => table.Textures[p.Texture] == texture && !p.Plain && (p.X < 0 || p.Y < 0 || p.X + p.Width > stex.Width || p.Y + p.Height > stex.Height));
                }
            }
            catch (InvalidDataException e) { report.Line($"  {f.Name}: {e.Message}"); }
        }
        int fonts = 0;
        Directory.CreateDirectory(Path.Combine(folder, "caratteri"));
        foreach (var f in files.Where(f => f.Name.StartsWith("font/rodin", StringComparison.OrdinalIgnoreCase)))
        {
            try { CtrFont.Parse(File.ReadAllBytes(f.Full)); }
            catch (InvalidDataException e) { report.Line($"  {f.Name}: {e.Message}"); continue; }
            File.Copy(f.Full, Path.Combine(folder, "caratteri", Path.GetFileName(f.Name)), true);
            fonts++;
        }
        if (files.FirstOrDefault(f => f.Name == "battle/UI/BattleComTable.tbb").Full is { } commands) File.Copy(commands, Path.Combine(folder, "BattleComTable.tbb"), true);
        foreach (string text in new[] { "camp/CampComTable.tbb", "camp/SortMenuTable.tbb", "camp/PartyPanelHelp.tbb", "camp/partypanel.mbm", "camp/camp.bf", "camp/camp.mbm", "camp/PlayLogTable.tbb", "camp/config.mbm", "camp/ConfigTable.tbb", "name/name.mbm", "event/quest/QuestUITable.tbb", "item/ItemHelpMess.mbm", "saveLoadUI/SaveLoadUITable.tbb", "saveLoadUI/saveloadUI.mbm", "status/profile.mbm", "clear_save/clearSave.bf", "clear_save/clearSave.mbm", "clear_save/clearSave.tbb", "unite/unite.mbm", "bible/bible.mbm", "unite/unite.bf", "unite/SearchTable.tbb", "item/GauntletAppTable.tbb", "item/GauntletAppHelpMessage.tbb", "camp/gauntletApp.mbm" })
            if (files.FirstOrDefault(f => f.Name == text).Full is { } said) File.Copy(said, Path.Combine(folder, Path.GetFileName(text)), true);
        if (files.FirstOrDefault(f => f.Name == "battle/SkillHelpMess.mbm").Full is { } help) File.Copy(help, Path.Combine(folder, "SkillHelpMess.mbm"), true);
        foreach (string text in new[] { "Common/common.mbm", "SkillInfoMess.mbm", "SkillHelpMess.tbb", "BattleUI.mbm" }) // the notices of the battle
            if (files.FirstOrDefault(f => f.Name == "battle/" + text).Full is { } told) File.Copy(told, Path.Combine(folder, Path.GetFileName(text)), true);
        // Flynn's lights when standing, at the blacksmith's and in Equip.
        if (files.FirstOrDefault(f => f.Name == "status/status.bcenv").Full is { } lamps && CgfxFile.Open(File.ReadAllBytes(lamps)) is { } air && StageLight.Read(air, figures: true) is { } light)
            File.WriteAllText(Path.Combine(folder, "status", "luci.json"), light.ToJson().ToJsonString());
        else report.Line("Status lights: not read");
        report.Line($"Fonts read: {fonts}");
        report.Line($"Clip families: {read} of {all}, clips {parts}, groups {groups}");
        report.Line($"For the menus: {converted} textures of {textures}; clips reaching outside their texture: {outside}");
    }
}
