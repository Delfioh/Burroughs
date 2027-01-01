using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Battle;

/// <summary>
/// Gli avvisi nella striscia "info" della battaglia: quali e quando. Le frasi stanno in battle/Common/common.mbm, quelle delle abilità in
/// battle/SkillInfoMess.mbm, scelte dalla terza tabella di battle/SkillHelpMess.tbb.
/// </summary>
public sealed class BattleNotices
{
    public const int FirstHit = 8, Stares = 9, LosesControl = 10, Asleep = 11, Bound = 12, Gossips = 13, Chats = 14, StillChats = 15, Ill = 19, Poisoned = 20,
        BlownAway = 22, Smirks = 25, Endures = 26, Revives = 27, FallsIll = 28, InVain = 29, Composed = 30, Swells = 31, Slays = 32, AllSmirk = 33, Broken = 34, Repelled = 35, Branded = 36, Pierces = 37;

    /// <summary>Come è andata un'abilità, dal peggio al meglio (0x003D0590): conta il migliore fra i colpiti.</summary>
    public const int Failed = 1, Full = 2, Done = 3;
    /// <summary>L'ondata dopo (0x001B638C).</summary>
    public const int Reinforced = 3;
    /// <summary>"You cannot escape from this battle!" (0x003CA724).</summary>
    public const int Barred = 5;
    /// <summary>Flynn è a terra e un demone agisce lo stesso (0x003C0788: il bit 1 degli stati di Flynn è la morte).</summary>
    public const int Alone = 21;

    /// <param name="Plain">La frase di sempre.</param>
    /// <param name="OnDone">Quella se l'effetto è riuscito.</param>
    /// <param name="OnFull">Quella se era già tutto al massimo.</param>
    /// <param name="Bits">1 e 16: ci va il nome di chi agisce; 4: solo se ha tolto qualcosa; 8: se sorridono tutti e quattro ne dice un'altra.</param>
    public readonly record struct Row(int Plain, int OnDone, int OnFull, int Bits);

    private const string Name = "\u0001";
    private readonly IReadOnlyDictionary<int, string> _common, _skills;
    private readonly Dictionary<int, Row> _rows;

    public BattleNotices(byte[] common, byte[] skills, byte[] table)
    {
        static Dictionary<int, string> Read(byte[] file) => MessageFile.Parse(file, (code, _) => code == 0x73 ? Name : "");
        (_common, _skills) = (Read(common), Read(skills));
        _rows = Rows(TbcrFile.Parse(table).Tables[2]);
    }

    /// <summary>null se la cartella estratta è di prima di questi file.</summary>
    public static BattleNotices? Open(string folder)
    {
        var files = new[] { "common.mbm", "SkillInfoMess.mbm", "SkillHelpMess.tbb" }.Select(f => Path.Combine(folder, f)).ToArray();
        return files.All(File.Exists) ? new BattleNotices(File.ReadAllBytes(files[0]), File.ReadAllBytes(files[1]), File.ReadAllBytes(files[2])) : null;
    }

    private static Dictionary<int, Row> Rows(TblTable table)
    {
        var all = new Dictionary<int, Row>();
        for (int i = 0; i < table.RowCount; i++)
        {
            var r = table.Row(i);
            int U(ReadOnlySpan<byte> s, int at) => s[at] | s[at + 1] << 8;
            if (r.Length >= 12) all.TryAdd(U(r, 0), new Row(U(r, 2), U(r, 4), U(r, 6), U(r, 8)));
        }
        return all;
    }

    /// <summary>Le frasi di chi si porta sano e salvo (event/quest/SubQuestGuest.mbm).</summary>
    public static Func<int, string, string> Company(byte[] lines)
    {
        var all = MessageFile.Parse(lines, (code, _) => code is 0x73 or 0x43 ? Name : "");
        return (number, who) => number == 0 ? "" : Said(all, number, who);
    }

    public string Of(int notice, string who = "") => Said(_common, notice, who);

    private static string Said(IReadOnlyDictionary<int, string> from, int number, string who) => (from.GetValueOrDefault(number) ?? "").Replace(Name, who).Trim();

    /// <summary>
    /// Come comincia il turno di uno (0x003D30CC). Chi agisce ne dice una sola, la prima che gli tocca, e il marchio solo dal turno dopo
    /// (0x003C06AC).
    /// </summary>
    /// <param name="alone">Se Flynn è a terra.</param>
    /// <param name="chat">Se è distratto: i turni che gli restavano, questo compreso, e quanti erano all'inizio.</param>
    public static int? Turn(Fighter f, Will will, bool whim, (int Left, int Of) chat, bool alone = false)
    {
        bool Has(Ailment a) => f.Has((int)a);
        if (will == Will.Acts) return Has(Ailment.Third) ? Branded : Has(Ailment.Sick) ? Ill : Has(Ailment.Poison) ? Poisoned : f.Swollen > 0 ? Swells : alone && !f.Enemy && !f.Hero && !f.Guest ? Alone : null;
        if (Has(Ailment.Sleep)) return Asleep;
        if (Has(Ailment.Bind)) return Bound;
        if (chat.Left > 0) return chat.Of < 2 ? Gossips : chat.Left == 2 ? Chats : StillChats;
        return whim ? LosesControl : Stares;
    }

    /// <summary>Che cosa dice un'abilità finita (0x003459E0). null: niente.</summary>
    public string? After(Skill? skill, ActionResult result, string who, bool allSmirk)
    {
        // la 37 prende il posto della sua, se l'azione non ha fatto altro che danno (0x00345A80)
        if (skill?.Shifts != true && result.Hits.Any(h => h.Pierced)) return Of(Pierces);
        if (skill == null || !_rows.TryGetValue(skill.Id, out var row)) return null;
        int how = How(skill, result);
        int which = Pick(row, how);
        if (which == 0 || (row.Bits & 4) != 0 && result.Hits.All(h => h.Outcome == Outcome.Nothing)) return null;
        if ((row.Bits & 8) != 0 && allSmirk) return Of(AllSmirk);
        return Said(_skills, which, (row.Bits & 0x11) != 0 ? who : "") is { Length: > 0 } text ? text : null;
    }

    /// <summary>1 niente, 2 la sua e 3 la sua; se la riga lì è vuota vale quella di sempre.</summary>
    public static int Pick(Row row, int how) => how switch
    {
        Failed => 0, Full => row.OnFull != 0 ? row.OnFull : row.Plain, Done => row.OnDone != 0 ? row.OnDone : row.Plain, _ => row.Plain,
    };

    /// <summary>Un potenziamento (tipo 4) riesce sempre, anche se era già tutto al massimo (0x003CE9A8): il gioco dice lo stesso che è salito.</summary>
    public static int How(Skill skill, ActionResult result) => result.Hits.Select(h => h.Outcome switch
    {
        Outcome.Missed => Failed, Outcome.Blocked or Outcome.Absorbed => 0, _ => h.Full && skill.Kind != 4 ? Full : Done,
    }).DefaultIfEmpty(0).Max();

    /// <summary>
    /// Chi ha appena preso lo Smirk (0x003CB610), se non l'aveva già; se dopo ce l'hanno tutti e quattro quelli in campo, una frase per tutti
    /// (0x003CBA14).
    /// </summary>
    public static IEnumerable<(int Notice, Fighter? Who)> Grins(IEnumerable<Fighter> fresh, IReadOnlyList<Fighter?> party)
    {
        var some = fresh.Distinct().ToArray();
        if (some.Any(f => !f.Enemy) && AllOf(party)) return some.Where(f => f.Enemy).Select(f => (Smirks, (Fighter?)f)).Append((AllSmirk, null));
        return some.Select(f => (Smirks, (Fighter?)f));
    }

    public static bool AllOf(IReadOnlyList<Fighter?> party) => party.Count == 4 && party.All(f => f is { Standing: true, Smirking: true });
}
