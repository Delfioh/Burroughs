using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>Il compendio dei demoni e le fusioni speciali, che dal compendio prendono chi manca.</summary>
/// <remarks>Le funzioni del gioco: 0x003A7AD8 e seguenti il compendio, 0x0029FCAC l'elenco delle speciali, Camp_MainProc (stato 0x1B) la pagina degli ingredienti.</remarks>
public partial class CampMenu
{
    private const int CompendiumCommand = 34, SpecialCommand = 43, ViewCommand = 44, RegisterCommand = 45;
    // Testi di unite.mbm
    private const int StockFull = 19, LacksDemons = 20, LacksMacca = 21;
    // Ritagli di "fusion": la pagina degli ingredienti
    private const int SpecialTitle = 331, Cells = 343, CellShade = 307, CostDigits = 347;
    // Ritagli di "commandmenu": l'elenco del compendio
    private const int BookTitle = 471, RegisterTitle = 472;
    private static readonly Color Risen = new(0x72E027FF), Sunk = new(0xDC0F14FF); // i colori di 0x0022D33C

    private int _tome, _recipeRow;
    private bool _registering;
    private int[] _entries = Array.Empty<int>();
    /// <summary>Chi si può riscrivere, e se si sta guardando com'è scritto adesso ("OLD").</summary>
    private Fighter[] _mine = Array.Empty<Fighter>();
    private bool _old;
    // Testi di bible.mbm: la domanda, le risposte; poi i rifiuti
    private const int AskSummon = 0, SummonAnswers = 1, AskRegister = 2, AskAll = 3, RegisterAnswers = 4, HasAlready = 5, NoMacca = 6, NoStock = 9;
    private SpecialFusion[] _recipes = Array.Empty<SpecialFusion>();
    private SpecialFusion _recipe;
    private Ingredient[] _parts = Array.Empty<Ingredient>();

    private bool HasCompendium => HasCathedral && Party.Grimoire != null;

    // ---- il compendio

    private void OpenBook(bool registering)
    {
        (_registering, _old) = (registering, false);
        List();
        (_page, _row, _top) = (Page.Book, 0, 0);
    }

    private void List()
    {
        _mine = _registering ? Story.Now.Changed : Array.Empty<Fighter>();
        _entries = _registering ? _mine.Select(f => f.Demon).ToArray() : Story.Now.Leafed(Story.Registered.Where(d => Party.Cathedral.Sheet(d) is { Exists: true }));
    }

    /// <summary>Si sta riscrivendo, e i tasti sono dell'elenco: Y fa vedere com'è scritto, X riscrive tutti (0x003A9AD8).</summary>
    private bool Rewrites => _registering && _page == Page.Book && _entries.Length > 0 && !Occupied;

    /// <summary>Com'è scritto, per colorare la scheda di com'è adesso; guardando com'è scritto, niente (visto in Pocky).</summary>
    private Fighter Before => _registering && !_old && _page == Page.Book && _row < _entries.Length ? Story.Now.Recorded(_entries[_row]) : null;

    /// <summary>Il demone di una riga del compendio.</summary>
    private Fighter Leafed(int row) => _registering && !_old ? _mine[row] : Story.Now.Recorded(_entries[row]) ?? _mine.ElementAtOrDefault(row);

    /// <summary>Y: com'è adesso, o com'è scritto.</summary>
    private void Look()
    {
        _old = !_old;
        _heard(BattleMenu.Decides);
    }

    private void RegisterAll()
    {
        _heard(BattleMenu.Decides);
        Question(AskAll, RegisterAnswers, null, () => { foreach (var f in _mine) Story.Now.Register(f); Rewritten(0); });
    }

    /// <summary>Chi è scritto com'è adesso esce dall'elenco.</summary>
    private void Rewritten(int row)
    {
        List();
        _row = Math.Clamp(row, 0, Math.Max(0, _entries.Length - 1));
        (_page, _top, _old) = (Page.Book, Math.Max(0, _row - RowsShown + 1), false);
    }

    /// <summary>Una domanda del compendio, con le parole del gioco. Senza quei testi restano le risposte.</summary>
    private void Question(int text, int answers, Fighter who, Action yes)
    {
        string Fill(int code, int n) => who == null ? "" : code switch { 0x73 => who.Name, 0x75 => Party.RaceOf(who), 0x78 => $"{Story.Now.PriceOf(who)}", _ => "" };
        var said = _bible == null ? null : Dialogue.Parse(_bible, Fill);
        string choices = _bible == null ? "Yes\nNo" : MessageFile.Parse(_bible).GetValueOrDefault(answers, "Yes\nNo");
        Ask(said?.GetValueOrDefault(text) ?? Array.Empty<DialoguePage>(), choices.Split('\n'), 0, answer => { if (answer == 0) yes(); });
    }

    private static Fighter Mine(int demon) => Demons.FirstOrDefault(f => f.Demon == demon);

    /// <summary>Si richiama pagando, o si riscrive. I rifiuti nell'ordine di 0x003A80E8.</summary>
    private bool AcceptEntry()
    {
        if (_entries.Length == 0 || Leafed(_row) is not { } shown) return false;
        int demon = shown.Demon;
        if (_registering)
        {
            var who = _mine[_row];
            Question(AskRegister, RegisterAnswers, who, () =>
            {
                if (!Story.Now.Register(who)) return;
                GD.Print($"[menu] {who.Name} riscritto nel compendio, livello {who.Level}");
                Rewritten(_row);
            });
            return true;
        }
        if (Story.Now.WhyNot(demon) is not Hindrance.None and var why)
        {
            int no = why switch { Hindrance.Macca => NoMacca, Hindrance.Owned => HasAlready, _ => NoStock };
            if (_bible != null && Dialogue.Parse(_bible).GetValueOrDefault(no) is { } said) Ask(said, Array.Empty<string>(), 0, _ => { });
            else Refused(why);
            return true;
        }
        int price = Story.Now.PriceOf(shown);
        Question(AskSummon, SummonAnswers, shown, () =>
        {
            if (Story.Now.Summon(demon) is not { } f) return;
            GD.Print($"[menu] {f.Name} {f.Level} dal compendio per {price} Macca, restano {Story.Now.Macca}");
        });
        return true;
    }

    private bool Refused(Hindrance why)
    {
        if (why == Hindrance.None) return false;
        Say(why switch { Hindrance.Macca => LacksMacca, Hindrance.Level => TooStrong, Hindrance.Owned => AlreadyThere, Hindrance.Room => StockFull, _ => LacksDemons });
        return true;
    }

    // ---- le speciali

    private bool OpenSpecials()
    {
        _recipes = Story.Now.Ranked(Party.Cathedral.Visible(Story.Now.Progress), r => r.Child, Playthrough.SpecialSlot);
        if (_recipes.Length == 0) { Say(NothingToFuse); return true; }
        (_page, _row, _top) = (Page.Specials, 0, 0);
        return true;
    }

    /// <summary>Di chi nascerebbe si dice il nome solo quando tutti gli ingredienti si sono avuti almeno una volta (testo 68).</summary>
    private static bool Known(SpecialFusion recipe) => recipe.From.All(Story.Registered.Contains);

    private bool AcceptRecipe()
    {
        (_recipeRow, _recipe) = (_row, _recipes[_row]);
        _parts = Story.Now.Ingredients(_recipe);
        (_page, _face) = (Page.Parts, 0);
        return true;
    }

    private bool AcceptParts()
    {
        if (Refused(Story.Now.WhyNot(_recipe))) return true;
        Inherit(_recipe.Child, _parts.Select(p => p.Who).ToArray());
        return true;
    }

    // ---- disegno

    /// <summary>L'elenco del compendio: livello, razza, nome e quanto costa. Riscrivendo si vede chi si ha adesso, in verde o in rosso rispetto a ciò che c'è scritto.</summary>
    private void DrawBook()
    {
        ListPaper();
        Headed(_entries.Length);
        _menu.Draw(this, _registering ? RegisterTitle : BookTitle, Vector2.Zero);
        foreach (int k in new[] { 477, 478, 479, 473, 474, 475, 476 }) _menu.Draw(this, k, Vector2.Zero);
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < RowsShown && _top + i < _entries.Length; i++)
            {
                bool lit = _top + i == _row && _sorting == null;
                if (lit != (pass == 1)) continue;
                int demon = _entries[_top + i];
                Tappable(Touchable.Line, _top + i, _menu.Place(Rows + 1 + i));
                var at = _menu.Place((lit ? LitRows : Rows) + 1 + i).Position;
                if (lit) DrawLit(at);
                var (kept, mine) = (Story.Now.Recorded(demon), Mine(demon));
                var f = Leafed(_top + i);
                if (f == null) continue;
                var ink = lit ? Colors.White : Ink;
                var (level, cost) = (Colors.White, Colors.White);
                int price = Story.Now.PriceOf(f);
                if (_registering && !_old && kept != null) (level, cost) = (Against(f.Level, kept.Level), Against(price, Story.Now.PriceOf(kept)));
                DrawFace(false, demon, true, at + _menu.Place(lit ? 495 : 481).Position);
                Count(f.Level, lit ? 496 : 482, 2, at, level);
                DrawRace(demon, lit ? 498 : 484, at, lit, lit ? ink : Earth);
                (lit ? _text : _small).Draw(this, f.Name, at + _menu.Place(lit ? 499 : 485).Position, ink);
                Count(price, lit ? 500 : 486, 8, at, cost);
                if (!_registering && mine != null) _menu.Draw(this, lit ? 494 : 480, at); // è già con noi
            }


        static Color Against(int now, int then) => now > then ? Risen : now < then ? Sunk : Colors.White;
    }

    private void Count(int value, int place, int places, Vector2 at, Color? ink = null)
    {
        for (int k = 0; k < places && (k == 0 || value > 0); k++, value /= 10) _numbers.Draw(this, value % 10, at + _menu.Place(place + k).Position, ink);
    }

    /// <summary>Gli ingredienti, fino a quattro, e quanto si paga per quelli che vengono dal compendio (0x00215C6C). Di chi non si è mai avuto si vedono razza e livello, non il nome.</summary>
    private void DrawParts()
    {
        Group(6);
        DrawChild(_recipe.Child, _face == 0, Known(_recipe));
        foreach (int k in new[] { SpecialTitle, 332, 333, 334, 335, 336, 337, 338, 339, 340 }) Part(k, Vector2.Zero);
        _union.DrawShine(this, 342, 340, Vector2.Zero, Fluent.Of(Beats.Shine, Clock, 60));
        for (int i = 0; i < _parts.Length && i < 4; i++)
        {
            var at = Spot(Cells + i, Vector2.Zero);
            var (demon, who) = (_parts[i].Demon, _parts[i].Who);
            Part(CellShade + i % 2, at);
            Part(309, at);
            _small.Draw(this, who?.Name ?? "???", Spot(313, at), _face == i + 1 ? Risen : Colors.White);
            _small.Draw(this, Party.RaceNamed(demon), Spot(314, at), Orange);
            Digits(who?.Level ?? Party.Cathedral.Sheet(demon)!.Level, 311, 2, at);
            DrawMember(demon, Spot(310, at), _face == i + 1, who != null);
        }
        int cost = Story.Now.PriceOf(_recipe);
        Digits(cost, CostDigits, 8, Vector2.Zero, cost > Story.Now.Macca ? Sunk : Colors.White);
    }
}
