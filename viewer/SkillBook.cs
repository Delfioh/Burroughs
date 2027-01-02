using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>Come si chiama un'abilità o un oggetto nei menu, che segno ha davanti e che cosa se ne dice. Vale in battaglia e nel menu del campo.</summary>
public sealed class SkillBook
{
    private readonly string[] _names;
    private readonly IReadOnlyDictionary<int, string> _skills, _items;
    private readonly string _strike;

    private static readonly System.Collections.Generic.Dictionary<string, SkillBook> Known = new();
    /// <summary>È sempre lo stesso libro, e lo chiedono in cinque.</summary>
    public static SkillBook Of(string folder) => Known.TryGetValue(folder = Path.GetFullPath(folder), out var one) ? one : Known[folder] = new SkillBook(folder);
    private SkillBook(string folder)
    {
        string names = Path.Combine(folder, "nomi_abilita.txt"), items = Path.Combine(folder, "ItemHelpMess.mbm"), plain = Path.Combine(folder, "BattleUI.mbm");
        _names = GameFiles.Exists(names) ? GameFiles.ReadAllLines(names) : Array.Empty<string>();
        _skills = MessageFile.Parse(GameFiles.ReadAllBytes(Path.Combine(folder, "SkillHelpMess.mbm")), (code, what) => code == 0x7D ? what switch { 14 => "\u0001", 15 => "\u0002", _ => "" } : "");
        _strike = GameFiles.Exists(plain) ? MessageFile.Parse(GameFiles.ReadAllBytes(plain), (code, what) => code == 0x7D ? $"{(char)(Holes + what)}" : "").GetValueOrDefault(0) ?? "" : "";
        string card = Path.Combine(folder, "camp.mbm");
        if (GameFiles.Exists(card)) Stranger = MessageFile.Parse(GameFiles.ReadAllBytes(card)).GetValueOrDefault(2)?.Trim() ?? "";
        if (GameFiles.Exists(card)) _card = MessageFile.Parse(GameFiles.ReadAllBytes(card), (code, what) => code == 0x7D ? $"{(char)(Holes + what)}" : "").GetValueOrDefault(0) ?? "";
        _items = GameFiles.Exists(items) ? MessageFile.Parse(GameFiles.ReadAllBytes(items), (code, what) => code == 0x7D ? what switch { 0 => "\u0001", 1 => "\u0002", _ => $"{(char)(Holes + what)}" } : "") : new Dictionary<int, string>();
    }

    /// <summary>Il nome vero, se la sonda l'ha trovato nel programma del gioco; altrimenti quello interno.</summary>
    public string NameOf(Skill s) => s.Id <= _names.Length && _names[s.Id - 1] != "" ? _names[s.Id - 1] : char.ToUpperInvariant(s.Name[0]) + s.Name[1..];

    /// <summary>Nome, segno, costo e aiuto di un'abilità qualunque: le passive, dalla 401, stanno in un'altra tabella e hanno tutte lo stesso segno (0x002B6F74).</summary>
    public (string Name, int Sign, int Cost, string Help) Look(int id, Skill active) => active != null ? (NameOf(active), SignOf(active), active.MpCost, HelpOf(active))
        : (_names.ElementAtOrDefault(id - 1) ?? "", PassiveSign, 0, (_skills.GetValueOrDefault(id) ?? "").Replace("\u0001", "").Replace("\u0002", ""));
    private const int PassiveSign = 86;

    /// <summary>Quante volte Flynn ha migliorato quell'abilità, sull'angolo del suo segno: "+2" verde, oro quando non può più salire (0x002B6F74).</summary>
    /// <param name="at">Dov'è il segno.</param>
    /// <param name="more">Quanto sta per guadagnare.</param>
    public static void Grade(CanvasItem on, SpriteSheet icons, SpriteSheet numbers, Fighter who, int skill, Vector2 at, int more = 0)
    {
        int highest = Party.Roster?.Highest(skill) ?? 0, rank = Math.Min((who?.RankOf(skill) ?? 0) + more, highest);
        if (rank <= 1) return;
        var ink = rank >= highest ? Topped : Better;
        numbers.Draw(on, Plus, at + icons.Place(icons.Numbered(1026)).Position, ink);
        numbers.Draw(on, Digit + rank - 1, at + icons.Place(icons.Numbered(1025)).Position, ink);
    }
    private const int Plus = 77, Digit = 66;
    private static readonly Color Topped = new(0xFBEB39FF), Better = new(0x72E027FF);

    public string HelpOf(Skill s) => (_skills.GetValueOrDefault(s.Id) ?? "").Replace("\u0001", ElementOf(s.Element)).Replace("\u0002", TargetOf(s.Aim));

    /// <summary>Un oggetto che cura: a chi va, e quanti se ne possono tenere.</summary>
    public string HelpOf(Item i, Skill cast) =>
        (_items.GetValueOrDefault(i.Id) ?? "").Replace("\u0001", TargetOf(cast?.Aim ?? (i.Everyone ? 3 : 2))).Replace("\u0002", $"{i.Most}");

    public string HelpOf(int thing) => string.Concat((_items.GetValueOrDefault(thing) ?? "").Where(c => c is not ('\u0001' or '\u0002') and not (>= (char)Holes and < (char)(Holes + 16))));

    /// <summary>I posti da riempire nelle descrizioni, dal numero 2 in su, tenuti in un pezzo di Unicode che nessun testo usa.</summary>
    private const int Holes = 0xE000;
    private static readonly string[] Ails = { "None", "KO", "", "", "", "Poison", "Panic", "Sleep", "Bind", "Sick" };
    private static readonly (int Kind, string Word)[] Shields = { (4, "Drain"), (3, "Repel"), (1, "Null"), (5, "Resist"), (2, "Weak") };

    /// <summary>Armi e vestiti: potenza, colpi, elemento, bersaglio e stato; quanto cambiano le cinque statistiche; da che cosa riparano (0x002923D0).</summary>
    public string HelpOf(Gear g)
    {
        var hit = g.Strike;
        string Guards()
        {
            var said = Shields.Select(s => (s.Word, What: Enumerable.Range(0, g.Resistances.Length).Where(e => g.Resistances[e].Kind == s.Kind).Select(ElementOf).ToArray()))
                .Where(s => s.What.Length > 0).Select(s => $"{string.Join("/", s.What)}:{s.Word}").ToArray();
            return said.Length == 0 ? "None" : string.Join(" ", said);
        }
        string text = About(_items.GetValueOrDefault(g.Id) ?? "", hit, g.Aim);
        foreach (var (hole, word) in new (int, Func<string>)[]
        {
            (7, () => Change(g.Stats[0])), (8, () => Change(g.Stats[1])), (9, () => Change(g.Stats[2])), (10, () => Change(g.Stats[3])), (11, () => Change(g.Stats[4])), (12, Guards),
            (13, () => _skills.GetValueOrDefault(g.Skill) is { } does ? does.Replace("\u0001", "").Replace("\u0002", "") : "None"),
        })
            if (text.Contains((char)(Holes + hole))) text = text.Replace($"{(char)(Holes + hole)}", word());
        return text;
    }

    private static string About(string text, Strike hit, int aim)
    {
        foreach (var (hole, word) in new[] { (2, $"{hit.Power}"), (3, Times(hit)), (4, ElementOf(hit.Element)), (5, TargetOf(aim)), (6, hit.Ailment < Ails.Length ? Ails[hit.Ailment] : "") })
            text = text.Replace($"{(char)(Holes + hole)}", word);
        return text;
    }
    private static string Times(Strike hit) => hit.MinHits == hit.MaxHits ? $"{hit.MinHits}" : $"{hit.MinHits}〜{hit.MaxHits}";
    private static int AimOf(Reach reach) => reach switch { Reach.AllFoes => 1, Reach.RandomFoes => 6, _ => 0 };

    /// <summary>L'aiuto di Attack e Gun: quanti colpi, di che elemento, a chi e che stato danno (battle/BattleUI.mbm, messaggio 0).</summary>
    public string HelpOf(Strike hit) => About(_strike, hit, AimOf(hit.Reach)).Trim();

    /// <summary>
    /// Le due righe della scheda: come prende gli stati alterati (0x001F4480, al massimo 46 lettere) e com'è il suo attacco normale (camp/camp.mbm, messaggio 0).
    /// </summary>
    public static string StateOf(Fighter f)
    {
        var slots = Enumerable.Range(11, 5).Where(i => i < f.Resistances.Length).ToArray();
        string Group(string word, Func<int, bool> takes) => slots.Where(takes).Select(ElementOf).ToArray() is { Length: > 0 } some ? $"{string.Join("/", some)} {word} " : "";
        string all = Group("Nullify", i => f.Resistances[i].Kind == 1) + Group("Resistance", i => f.Resistances[i].Kind is not (1 or 2) && f.Resistances[i].Percent < 100)
            + Group("Weakness", i => f.Resistances[i].Kind == 2);
        if (all == "") all = "No Ailment Resistance";
        return About(_card, f.Strike, AimOf(f.Strike.Reach)).Replace($"{(char)(Holes + 16)}", all.Length > 46 ? all[..46] : all).Trim();
    }
    private static string _card = "";
    /// <summary>La stessa riga per chi non si conosce, tutta punti interrogativi (camp.mbm, 2).</summary>
    public static string Stranger { get; private set; } = "";

    private static string Change(int by) => by > 0 ? $"+{by}" : by < 0 ? $"-{-by}" : "±0";

    /// <summary>Le parole di 0x0024BEAC.</summary>
    private static string TargetOf(int aim) =>
        aim switch { 0 => "1 enemy", 1 => "All enemies", 2 or 7 => "1 ally", 3 or 8 => "All allies", 4 => "Self", 5 => "Everyone", 6 => "Multi-enemies", _ => "" };

    /// <summary>Le parole di 0x0024BFBC.</summary>
    private static string ElementOf(int element) => element switch
    {
        >= 0 and <= 7 => new[] { "Phys", "Gun", "Fire", "Ice", "Elec", "Force", "Light", "Dark" }[element],
        >= 11 and <= 18 => new[] { "Poison", "Panic", "Sleep", "Bind", "Sick", "Lost", "Almighty", "Heal" }[element - 11],
        _ => "",
    };

    /// <summary>Il ritaglio di "icon" per il segno dell'abilità (0x002AE54C; il gioco conta da 1000 quelli che qui cominciano da 37).</summary>
    /// <summary>Il segno di un colpo senza abilità, dall'elemento della spada, dei proiettili o del demone (0x00245060).</summary>
    public static int SignOf(int element) => element switch { 1 => 45, 2 => 37, 3 => 38, 4 => 39, 5 => 40, 6 => 42, 7 => 43, 17 => 41, _ => 44 };
    /// <summary>E il suo nome: chi colpisce con l'elemento della pistola spara (0x0025D97C, 0x00227668).</summary>
    public static string BlowOf(int element) => element == 1 ? "Shoot" : "Attack";

    public static int SignOf(Skill s) => s.Sign switch { <= 12 => 37 + s.Sign, 13 => 51, 14 => 77, 15 => 64, _ => 37 };
}
