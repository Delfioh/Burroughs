using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Formats;
using Burroughs.Models;

namespace Burroughs.Probe;

/// <summary>I ritagli dell'interfaccia: controlla tutte le famiglie e prepara per il visore quelle dei menu.</summary>
internal static class InterfaceProbe
{
    /// <summary>I nomi inglesi delle abilità stanno solo nel programma del gioco, che smt4-extract scrive accanto ai file.</summary>
    private static void FindNames(Report report, string root, string folder)
    {
        if (TableProbe.Executable(root) is not { } code) { report.Line("Nomi delle abilità: manca exefs/code.bin. Lo scrive smt4-extract <rom> <cartella> --only code"); return; }
        var names = SkillNames.Find(File.ReadAllBytes(code), 500, out string how);
        report.Line($"Nomi delle abilità: {how}{(names.Length > 0 ? $". Per controllo: 10 {names.ElementAtOrDefault(9)}, 19 {names.ElementAtOrDefault(18)}, 28 {names.ElementAtOrDefault(27)}, 81 {names.ElementAtOrDefault(80)}" : "")}");
        if (names.Length > 0) File.WriteAllLines(Path.Combine(folder, "nomi_abilita.txt"), names);
        if (Phrase(File.ReadAllBytes(code), Unfused) is { } unfused) File.WriteAllText(Path.Combine(folder, "mai_fuso.txt"), unfused);
        else report.Line("Storia delle fusioni: la frase per chi non è nato da una fusione non è dove la mette la versione USA 1.0");
        string? touch = Phrase(File.ReadAllBytes(code), TouchMe);
        if (touch != null) File.WriteAllText(Path.Combine(folder, "guanto.txt"), touch);
        else report.Line("Guanto da toccare: la scritta non è dove la mette la versione USA 1.0");
        if (Plain(File.ReadAllBytes(code), Beaten) is { } beaten) File.WriteAllText(Path.Combine(folder, "comincia_nemico.txt"), beaten);
        else report.Line("Il nemico comincia: la scritta non è dove la mette la versione USA 1.0");
        var said = Murmurs(File.ReadAllBytes(code));
        if (said.Length > 0) File.WriteAllLines(Path.Combine(folder, "burroughs.txt"), said);
        else report.Line("Che cosa dice Burroughs sul campo: le frasi non sono dove le mette la versione USA 1.0");
        var counts = Counted.Select(at => Phrase(File.ReadAllBytes(code), at)).ToArray();
        if (counts.All(c => c != null)) File.WriteAllLines(Path.Combine(folder, "contati.txt"), counts!);
        else report.Line("Quanti ne mancano a un incarico: le frasi non sono dove le mette la versione USA 1.0");
    }

    /// <summary>Quanti ne mancano a un incarico, nell'ordine di TallyKind (accanto a 0x002E8558 e 0x002E876C).</summary>
    private static readonly int[] Counted = { 0x2E86E4, 0x2E8724, 0x2E8980, 0x2E89C0, 0x2E89E0, 0x2E8944 };
    /// <summary>Che cosa dice la pagina History di chi non è nato da una fusione: sta in mezzo al disegno della pagina, in lettere larghe.</summary>
    private const int Loaded = 0x100000, Unfused = 0x1CD714;
    /// <summary>La scritta che dice di toccare il Guanto, accanto a chi lo apre (0x002D7B58).</summary>
    private const int TouchMe = 0x2D7CC4;

    /// <summary>Quella della battaglia che cominciano i nemici: in mezzo alla funzione che la mostra (0x003AE354), in lettere normali.</summary>
    private const int Beaten = 0x3AE4B4;

    /// <summary>Che cosa dice Burroughs a chi sta fermo: nove righe con la voce e il testo (0x001E2AF0). E quando c'è un'App nuova (0x002DFE88), che ha la voce 400004.</summary>
    private const int Idle = 0x447AB0, IdleRow = 0x60, IdleRows = 9, FreshApp = 0x40450C, FreshVoice = 400004;

    /// <returns>Prima l'App nuova, poi le frasi in fila: voce, spazio, testo.</returns>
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
        int ends = from[..Math.Min(from.Length, 0x31)].IndexOf((byte)0); // la copia si ferma a 0x31 lettere (0x0026CA40)
        return ends > 4 && from[..ends].IndexOfAnyExceptInRange((byte)' ', (byte)'~') < 0 ? System.Text.Encoding.ASCII.GetString(from[..ends]) : null;
    }

    private static string? Phrase(ReadOnlySpan<byte> code, int address)
    {
        var from = code[Math.Min(address - Loaded, code.Length)..];
        if (from.Length < 4 || from[0] is not (0x81 or 0x82 or (byte)'%')) return null;
        // Le lettere larghe tornano normali: il carattere del gioco le disegna strette.
        return string.Concat(GameTables.TextOf(from[..Math.Min(from.Length, 256)]).Select(c => c == '\u3000' ? ' ' : c == '\u2019' ? '\'' : c is >= '\uFF01' and <= '\uFF5E' ? (char)(c - 0xFEE0) : c));
    }

    /// <summary>Le altre famiglie sono sfondi, mappe e altri ritratti: tante, e questi menu non le usano.</summary>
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
                    image ??= files.FirstOrDefault(g => g.Name.Equals($"tex/stex/{table.Name}/{texture}.cmp", StringComparison.OrdinalIgnoreCase)).Full; // le mappine sono compresse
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
        foreach (string text in new[] { "Common/common.mbm", "SkillInfoMess.mbm", "SkillHelpMess.tbb", "BattleUI.mbm" }) // gli avvisi della battaglia
            if (files.FirstOrDefault(f => f.Name == "battle/" + text).Full is { } told) File.Copy(told, Path.Combine(folder, Path.GetFileName(text)), true);
        // Le luci di Flynn in piedi, dal fabbro e in Equip.
        if (files.FirstOrDefault(f => f.Name == "status/status.bcenv").Full is { } lamps && CgfxFile.Open(File.ReadAllBytes(lamps)) is { } air && StageLight.Read(air, figures: true) is { } light)
            File.WriteAllText(Path.Combine(folder, "status", "luci.json"), light.ToJson().ToJsonString());
        else report.Line("Luci di status: non lette");
        report.Line($"Caratteri letti: {fonts}");
        report.Line($"Famiglie di ritagli: {read} su {all}, ritagli {parts}, gruppi {groups}");
        report.Line($"Per i menu: {converted} texture su {textures}; ritagli che escono dalla loro texture: {outside}");
    }
}
