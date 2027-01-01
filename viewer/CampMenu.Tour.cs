using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// The tour of the menu screens ("giromenu N" in pilot scripts): in every state it tries every button at least once, and when none is left it goes where some remain. At the end it says which pages it never
/// opened, and where the caption on a button does not agree with what the button does.
/// </summary>
public partial class CampMenu
{
    /// <summary>How many sounds have been asked for: a button that changes nothing but makes a sound has responded.</summary>
    internal int Rings { get; private set; }
    /// <summary>Which of the six buttons at the bottom have a caption: L, R, Y, X, B, A.</summary>
    private readonly bool[] _worded = new bool[6];
    internal IReadOnlyList<bool> Worded => _worded;

    internal static readonly string[] Pages = Enum.GetNames<Page>().Where(p => p is not (nameof(Page.Foes) or nameof(Page.Sound))).ToArray(); // the first opens only in battle, the other from the title
    internal string PageName => $"{_page}";

    private static string Spotted(int row, int many) => many == 0 ? "vuoto" : row == 0 ? "prima" : row >= many - 1 ? "ultima" : "mezzo";

    /// <summary>Which state it is in, broadly: two rows in the middle of the same list are the same thing.</summary>
    internal string Stance
    {
        get
        {
            if (!Visible) return "chiuso";
            if (_lectures) return "Mido parla";
            string at = $"{_page}";
            if (Strip is var (commands, chosen)) at += chosen >= 0 && chosen < commands.Length ? $" {commands[chosen].Id}{(commands[chosen].Ready ? "" : " spento")}" : " consigli";
            else if (_page is Page.Skills or Page.Things or Page.Gear or Page.Apps) at += $" {(_page == Page.Things ? Pouch : _page == Page.Gear ? _kind : "")} {Spotted(_row, _lines.Length)}{(Picked is { Grey: true } ? " grigia" : "")}";
            else if (_page is Page.Topics or Page.Search or Page.Pick) at += $" {_row}";
            else if (_page is Page.Status or Page.Summon or Page.Target) at += At(_seat) is not { } who ? " posto vuoto" : Doubled(_seat) ? " doppio" : who.Hero ? " Flynn" : _seat < 4 ? " in campo" : " riserva";
            else if (_page == Page.Quests) at += $" {(_main ? "principali" : "secondari")} {Spotted(_row, _quests.Length)}{(_tab > 0 ? $" linguetta {Leaflets[Math.Min(_tab, Leaflets.Length - 1)]}" : "")}{(_gives ? " consegna" : "")}";
            else if (_page == Page.Saves) at += $" {(_saving ? "salva" : "carica")} {Spotted(_slot, _kept.Length)}";
            else if (_page == Page.Deeds) at += " registro";
            else if (_page == Page.Grades) at += $" {_level}";
            else if (_page == Page.Study) at += $" {Spotted(_row, _studied.Length)}";
            else at += $" {Spotted(_row, Math.Max(_results.Length, 1))}";
            if (_page == Page.Summon) at += _dropping ? " lascia" : _first >= 0 ? " scelto" : _blend != null ? $" fonde{_blend.Count}" : "";
            if (_leafed != All) at += $" pagina{_leafed}";
            if (_advice >= 0 && Strips) at += $" consiglio{_advice}";
            if (_page == Page.Book) at += _registering ? _old ? " riscrive vecchia" : " riscrive" : "";
            if (_page is Page.Results or Page.Specials) at += _listed ? " elenco" : " figurine";
            if (_page == Page.Newborn && _ready) at += " pronta";
            if (_sorting != null) at += $" ordina {Spotted(_sorting.Row, _sorting.Keys.Count())}";
            if (_side != 0) at += " fascia";
            if (_drop != null) at += " consegna in corso";
            if (_inquiry.Busy) at += $" domanda {_inquiry.Stage.Choice?.Chosen}";
            if (_rite != null) at += " rito";
            return at;
        }
    }
}

/// <summary>The one that does the tour. It is shared by all: Load rebuilds the scene, and the tour goes on.</summary>
internal static class MenuTour
{
    private const string Keys = "aqeyxrlduba"; // B last: it closes what has not been looked at yet
    private const int Tired = 25;
    private static readonly Dictionary<string, Dictionary<char, string>> Ways = new();
    private static readonly Dictionary<(string, char), int> Tries = new();
    private static readonly HashSet<string> Seen = new(), Odd = new();
    private static (string From, char Key, int Rings, bool? Word)? _last, _before;
    private const int Patience = 600;
    private static int _waits, _nudges;
    private static readonly Queue<string> Trail = new();
    private static int _pressed, _stops;

    /// <returns>Whether it has finished.</returns>
    public static bool Step(CampMenu camp, Action open, int most)
    {
        if (camp is not { Opened: true })
        {
            if (_last is { } l) { Learn(l.From, l.Key, "chiuso", true, l.Word); _last = null; }
            open();
            return camp is not { Opened: true };
        }
        string here = camp.Stance;
        if (Seen.Add(camp.PageName)) GD.Print($"[giro] pagina {camp.PageName} dopo {_pressed} tasti");
        if (_last is { } last) { Learn(last.From, last.Key, here, last.Rings != camp.Rings, last.Word); _last = null; }
        if (_pressed >= most) { Tell(); camp.Close(); return true; }
        char key = Pick(here);
        if (key == '\0' && ++_waits < Patience) { _last = _before is { } was && was.From == here ? was : null; return false; } // the ritual and the hand-ins advance by themselves
        if (key == '\0' && _nudges == 0 && ++_stops <= 3) GD.Print($"[giro] fermo dopo {_pressed} tasti: {string.Join(" > ", Trail)}; mancano {string.Join(", ", Ways.Where(w => w.Key != "chiuso" && Keys.Any(k => !w.Value.ContainsKey(k))).Select(w => w.Key))}");
        if (key == '\0' && _nudges < 40) { (_waits, key) = (Patience / 2, _nudges++ % 4 == 3 ? 'b' : 'a'); } // the newborn talks for several pages: the same button, again
        else if (key == '\0') { Tell(); camp.Close(); return true; }
        else (_waits, _nudges) = (0, 0);
        int button = "qeyxba".IndexOf(key);
        _before = _last = (here, key, camp.Rings, button < 0 ? null : camp.Worded[button]);
        _pressed++;
        Trail.Enqueue($"{here} {Name(key)}");
        if (Trail.Count > 24) Trail.Dequeue();
        Press(camp, key);
        return false;
    }

    private static void Press(CampMenu camp, char key)
    {
        switch (key)
        {
            case 'a': camp.Accept(); break;
            case 'b': camp.Back(); break;
            case 'u': camp.Move(0, -1); break;
            case 'd': camp.Move(0, 1); break;
            case 'l': camp.Move(-1, 0); break;
            case 'r': camp.Move(1, 0); break;
            case 'q': camp.Leaf(-1); break;
            case 'e': camp.Leaf(1); break;
            case 'y': camp.Second(); break;
            case 'x': camp.Arrange(); break;
        }
    }

    private static void Learn(string from, char key, string to, bool rang, bool? word)
    {
        if (!Known(from).ContainsKey(key)) Tries.Clear(); // a road already taken becomes good again: something has moved
        Known(from)[key] = to;
        bool did = from != to || rang;
        if (word is { } says && says != did) Odd.Add($"{from}: {Name(key)} {(says ? "ha la scritta e non fa niente" : $"fa qualcosa senza scritta ({to})")}");
        Known(to);
    }

    private static string Name(char key) => key switch { 'q' => "L", 'e' => "R", _ => $"{char.ToUpperInvariant(key)}" };
    private static Dictionary<char, string> Known(string at) => Ways.TryGetValue(at, out var ways) ? ways : Ways[at] = new();

    /// <summary>A button never tried here; otherwise the one leading towards the nearest place that has some.</summary>
    private static char Pick(string here)
    {
        var known = Known(here);
        foreach (char key in Keys) if (!known.ContainsKey(key)) return key;
        var first = new Dictionary<string, char> { [here] = '\0' };
        var line = new Queue<string>(new[] { here });
        while (line.TryDequeue(out string at))
        {
            if (at != "chiuso" && Keys.Any(k => !Known(at).ContainsKey(k)))
            {
                char key = first[at];
                Tries[(here, key)] = Tries.GetValueOrDefault((here, key)) + 1;
                return key;
            }
            foreach (var (key, to) in Known(at).OrderBy(w => Tries.GetValueOrDefault((at, w.Key))))
                if (!first.ContainsKey(to) && Tries.GetValueOrDefault((at, key)) < Tired) { first[to] = at == here ? key : first[at]; line.Enqueue(to); }
        }
        return '\0';
    }

    private static void Tell()
    {
        GD.Print($"[giro] {_pressed} tasti, {Ways.Count} stati, {Ways.Sum(w => w.Value.Count)} prove; mai aperte: {string.Join(", ", CampMenu.Pages.Except(Seen))}");
        GD.Print($"[giro] coda {string.Join(" > ", Trail)}");
        foreach (var (at, ways) in Ways) if (at != "chiuso" && Keys.Distinct().Where(k => !ways.ContainsKey(k)).ToArray() is { Length: > 0 } left) GD.Print($"[giro] resta {at}: {string.Concat(left)}");
        foreach (string odd in Odd.OrderBy(o => o)) GD.Print($"[giro] strano {odd}");
        foreach (string at in Ways.Keys.OrderBy(k => k)) GD.Print($"[giro] stato {at}");
    }
}
