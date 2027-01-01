using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>Stock, Equip and Status: who is with us, what Flynn is wearing, what each one is made of.</summary>
public partial class CampMenu
{
    /// <summary>The pieces of equipment in the game's order (0x11..0x17). Gun and bullets are there only with flag 0x410 (0x001AE434).</summary>
    private static readonly GearKind[] Kinds = { GearKind.Sword, GearKind.Gun, GearKind.Bullets, GearKind.Head, GearKind.Body, GearKind.Legs, GearKind.Accessory };
    private const int Armed = 0x410, FirstLook = 11, FirstHelp = 15, GearShown = 9, FirstGearRow = 2, WornSign = 84;
    private static readonly int[] Titles = { 550, 551, 552, 553, 554, 555, 556 };
    /// <summary>The captions of the button sheet for L and R: Sword, Gun, Ammo, Head, Body, Legs, Acc.</summary>
    private static readonly int[] KeyWords = { 42, 43, 44, 45, 46, 47, 48 };
    private const int CurrentWord = 49;
    private static readonly Color Better = new(0x008400FF), LitBetter = new(0x72E027FF), Worse = new(0xDC0F14FF);
    private static readonly string[] Sorts = { "Slash", "Pierce", "Fire", "Ice", "Elec", "Force", "Light", "Dark" };
    /// <summary>The mark of each ailment in the icon sheet (0x002889F8).</summary>
    internal static readonly int[] Ails = { 0, 5, 6, 34, 8, 2, 1, 0, 3, 4, 19 };

    private readonly StatusPages _pages;
    private const int StockWord = 137;
    /// <summary>The Status pages, with the game's numbering (0x00293E4C): the party, the skills, what Flynn is wearing, the fusions a demon comes from, what is told about it.</summary>
    private const int All = 0, Lore = 1, Kit = 2, Past = 4, Tale = 5;
    private static readonly int[] OfHero = { All, Lore, Kit }, OfDemon = { All, Lore, Past, Tale }, OfList = { All, Lore };
    /// <summary>"Have": from the Skill list, the skills of whoever has the chosen one, in the order of their slots (0x001902C4, buttons at row 0x32 of ButtonHelpTable).</summary>
    private const int HaveWord = 134;
    /// <summary>Where the cursor was in Have: it returns there until the list moves to another one (measured in the original).</summary>
    private (Fighter Who, int Line) _had;
    private void Forget() { if (_page == Page.Skills && _leafed == All && Faced != _had.Who) _had = default; }
    private static int WordOf(int page) => page switch { All => 58, Lore => 51, Kit => 52, Past => 54, _ => 55 };
    private static int[] LeavesOf(Fighter who) => who.Hero ? OfHero : OfDemon;
    /// <summary>The Status page, where the cursor is (in the story text and in the fusions, <see cref="_over"/> is the first row in view).</summary>
    private int _leafed, _line, _over;

    private int Turned(int by) => Leaves is var all ? all[Turn(Array.IndexOf(all, _leafed), by, all.Length)] : All;

    /// <summary>R forward and L backward, going round (0x00293D64).</summary>
    private void Turn(int by)
    {
        if (_page == Page.Skills && _leafed != All) _had = (Faced, _line);
        (_leafed, _line, _over) = (Turned(by), 0, 0);
        if (_page == Page.Skills && _leafed != All && _had.Who == Faced) _line = _had.Line;
        _heard(BattleMenu.Tabs);
    }

    /// <summary>
    /// Right and left go to another one, going round: among those in the field if one started there, otherwise among all demons. Whoever does not have the page being viewed opens on the
    /// skills (measured in the original; 0x001CB928 for the edges of the grid).
    /// </summary>
    private bool Pass(int by)
    {
        if (_page is not (Page.Status or Page.Summon or Page.Target)) return Neighbour(by);
        int first = _seat < 4 ? 0 : 4, many = _seat < 4 ? 4 : Demons.Length, seat = first + Rolling.Next(_seat - first, by, many, s => At(first + s) != null);
        if (seat == _seat) return false;
        (_seat, _line, _over) = (seat, 0, 0);
        if (!LeavesOf(At(seat)).Contains(_leafed)) _leafed = Lore;
        return true;
    }

    /// <summary>The direction buttons on the Status pages.</summary>
    private bool Browse(int across, int down)
    {
        var who = Faced;
        switch (_leafed)
        {
            case Tale when down != 0:
                if (Veiled) return false;
                int over = Math.Clamp(_over + down, 0, _pages.Under(who));
                if (over == _over) return false;
                _over = over;
                return true;
            case Past:
                int many = who.Lineage.Count, x = _line % StatusPages.Across, y = _line / StatusPages.Across, rows = (many + StatusPages.Across - 1) / StatusPages.Across;
                if (across < 0 && x == 0 || across > 0 && (x == StatusPages.Across - 1 || _line >= many - 1)) return Pass(across);
                if (down != 0 && rows < 2) return false;
                _line = across != 0 ? _line + across : Math.Min(Turn(y, down, rows) * StatusPages.Across + x, many - 1);
                _over = Math.Clamp(_over, Math.Max(0, _line / StatusPages.Across - StatusPages.Down + 1), _line / StatusPages.Across);
                return true;
            case Lore or Kit when down != 0:
                int lines = _leafed == Kit ? Worn.Length : who.Skills.Length;
                if (lines < 2) return false;
                _line = Turn(_line, down, lines);
                return true;
        }
        return across != 0 && Pass(across);
    }

    /// <summary>Below the page: what the entry under the cursor does; in the fusions, race and name (0x001CC784).</summary>
    private string LeafHelp => Faced is not { } who ? null : _leafed switch
    {
        Lore when Veiled => "???",
        _ when _sorting == null && Veiled => SkillBook.Stranger,
        Lore => _line < who.Skills.Length ? _pages.Look(who.Skills[_line]).Help : null,
        Kit => On(Worn[_line]) is { } g ? _book.HelpOf(g) : null,
        _ when _sorting != null => _sort.HelpOf(_sorting),
        Past => Story.Now.Ancestors(who).Select(p => p.Key).Skip(_line).Take(1).Select(d => $"{Party.Roster?.RaceOf(d)}  {Party.NameOf(d)}").FirstOrDefault(),
        _ => SkillBook.StateOf(who),
    };

    private void DrawLeaf(Fighter who)
    {
        if (_leafed == Lore) _pages.DrawSkills(this, who, _line, Now, Handed, Veiled, Foe?.Look.Listed ?? true);
        else if (_leafed == Kit) _pages.DrawKit(this, who, Worn, _line, Now, SignOf);
        else if (_leafed == Past) _pages.DrawPast(this, who, _over);
        else _pages.DrawTale(this, who, _over, Veiled);
        if (_page is not (Page.Newborn or Page.Skills)) _pages.DrawNeighbours(this);
    }

    /// <summary>The mark of a type of piece: that of the first one in the table.</summary>
    private int SignOf(GearKind kind) => LootPanel.IconOf(_things[_gear.Values.Where(g => g.Kind == kind).Min(g => g.Id)]);

    /// <summary>The three sheets of the History boxes, and above them the Sort window.</summary>
    private readonly Node2D[] _cells = new Node2D[4];
    /// <summary>The History page is open: X sorts it, and responds even if it is empty (measured in the original).</summary>
    private bool Traced => (_page == Page.Status || Paged) && _leafed == Past && Faced != null;
    private void AddCells()
    {
        for (int i = 0; i < _cells.Length; i++)
        {
            int layer = i;
            AddChild(_cells[i] = new Node2D { TextureFilter = i == 3 ? TextureFilterEnum.Linear : TextureFilterEnum.Nearest });
            if (i is 0 or 2) _cells[i].Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
            _cells[i].Draw += () =>
            {
                if (_page != Page.Status && !Paged || _leafed != Past || _lectures || Faced is not { } who) return;
                float pixel = GetViewportRect().Size.Y / 240;
                _cells[layer].DrawSetTransform(new Vector2(4, 79.5f) * pixel, 0, new Vector2(pixel, pixel) * 0.625f);
                if (layer == 3) { if (_sorting != null) _sort.Draw(_cells[3], _sorting, _keys.Place(0).Position.Y); return; } // the Sort window is above the boxes
                _pages.DrawPast(_cells[layer], who, layer, _line, _over, Now);
            };
        }
    }

    private GearKind _kind;
    /// <summary>The slot chosen first in Summon, -1 if none has been chosen yet.</summary>
    private int _first = -1;

    // The panel's seats: Flynn, the three beside him, then all the demons, in order of arrival or in the one chosen with X, including those in the field (measured in the original).

    private static Fighter[] Arrived => Party.Squad.Where(f => !f.Hero).ToArray();
    private static Fighter[] Demons => Story.Now.Stocked(Arrived);
    /// <summary>
    /// <summary>Where X sorts the stock: among the commands, in Status, in Delete and in Summon, also after the first has been chosen, but not on empty slots (measured in the original). The entries opened from Item and Stock do not.</summary>
    /// </summary>
    private bool Stacked => _page switch { Page.Commands => true, Page.Status => _leafed == All, Page.Target => !Paged && _raises == null, Page.Summon => _blend is not { Count: 2 } && !Paged && At(_seat) != null, _ => false };

    /// <summary>When sorting with the first chosen, the "Party" entry of whoever is under the cursor lights up green and stays so until the first is released (measured in the original).</summary>
    private int _echo = -1;
    private Fighter _echoes;

    /// <summary>Changes the order: the cursor stays in its place, whoever ends up there, and so does what Status remembers; whoever has already been chosen takes the mark along (0x001C7894; seen in the original in Summon and in Status).</summary>
    private void Restack(Action sort)
    {
        var (first, acts) = (_first >= 4 ? At(_first) : null, _page == Page.Target && _acts >= 4 ? At(_acts) : null);
        sort();
        if (acts != null) _acts = 4 + Array.IndexOf(Demons, acts); // the border follows the caster (measured in the original)
        if (first != null) _first = 4 + Array.IndexOf(Demons, first);
        (_echo, _echoes) = (_first >= 4 && _seat is > 0 and < 4 && At(_seat) is { } under ? 4 + Array.IndexOf(Demons, under) : -1, first);
    }
    private static Fighter At(int seat) => seat == 0 ? Party.Hero : seat is > 0 and < 4 ? Party.Posts[seat - 1] : seat >= 4 && Demons is var all && seat - 4 < all.Length ? all[seat - 4] : null;
    private static int SeatOf(Fighter f)
    {
        if (f.Hero) return 0;
        int post = Party.Posts.ToList().IndexOf(f);
        return post >= 0 ? post + 1 : 4 + Array.IndexOf(Demons, f);
    }
    /// <summary>The Stock entry of whoever is already in the field: disabled, with "Party" written on it.</summary>
    private static bool Doubled(int seat) => seat >= 4 && At(seat) is { } f && Party.Posts.Contains(f);
    /// <summary>The "Party" entry of the one just chosen: enabled, because choosing it sends that one back to the stock.</summary>
    private bool Returns(int seat) => _page == Page.Summon && _first is > 0 and < 4 && seat >= 4 && At(seat) is { } f && f == At(_first);

    /// <summary>
    /// Where the cursor can go: everywhere, empty slots included. In Summon, once the first is chosen, only on the other side (measured in the original, function not found).
    /// </summary>
    private bool Reachable(int seat) => _page != Page.Summon || _dropping || _first < 0 || _first < 4 == seat >= 4;

    // Equip

    private static GearKind[] Worn => Kinds.Where(k => k is not (GearKind.Gun or GearKind.Bullets) || Story.Flags.Contains(Armed)).ToArray();
    private Entry[] Pieces => Worn.Select(k => Array.IndexOf(Kinds, k)).Select(i => new Entry(0, FirstLook + i, _helps.ElementAtOrDefault(FirstHelp + i), true)).ToArray();
    private static Gear On(GearKind kind) => Party.Hero?.Worn.FirstOrDefault(g => g.Kind == kind);

    /// <summary>Everything owned of that type, including what is being worn (0x0029A03C), in the chosen order.</summary>
    private Line[] Closet(GearKind kind) => Shelving.Order(Story.Bag.Where(b => b.Value > 0).Select(b => b.Key).Concat(Party.Hero?.Worn.Select(g => g.Id) ?? Array.Empty<int>()).Distinct().OrderBy(i => i)
        .Where(i => _gear.TryGetValue(i, out var g) && g.Kind == kind).Select(i => _gear[i]), g => (g, _things[g.Id]), kind, Story.Now.Sorts)
        .Select(g => new Line(g.Name, LootPanel.IconOf(_things[g.Id]), Party.Have(g.Id), !g.Suits(Story.Now.Leaning), _book.HelpOf(g), Gear: g)).ToArray();

    private void OpenCloset(GearKind kind)
    {
        _kind = kind;
        Fill(Page.Gear, Closet(kind));
        _row = Math.Max(0, Array.FindIndex(_lines, l => l.Gear.Id == On(kind)?.Id));
        _top = Math.Clamp(_row, 0, Math.Max(0, _lines.Length - GearShown)); // what is being worn is the first row in view (seen in the original)
    }

    /// <summary>L and R: the previous or next type, skipping those with nothing owned (0x001AE434).</summary>
    private GearKind Beside(int by)
    {
        var kinds = Worn;
        int at = Array.IndexOf(kinds, _kind);
        for (int i = 1; i < kinds.Length; i++) if (kinds[((at + by * i) % kinds.Length + kinds.Length) % kinds.Length] is var k && Closet(k).Length > 0) return k;
        return _kind;
    }

    /// <summary>The second sound of changing equipment (0x00188BA4).</summary>
    private const int Dresses = 0x25F;
    /// <summary>
    /// The equipment changes and one stays in the list, with the E moving (measured). What belongs to the other side (0x00299874) has a gray name, and A sounds like going back;
    /// on what is already worn A is silent (0x00188A7C).
    /// </summary>
    private bool Wear()
    {
        if (Picked?.Gear is not { } g) return false;
        if (!g.Suits(Story.Now.Leaning)) { _heard(BattleMenu.Leaves); return false; }
        if (!Party.Wear(g.Id)) return false;
        GD.Print($"[menu] indosso {g.Name}: PV {Party.Hero.Hp}/{Party.Hero.MaxHp}, potenza {Party.Hero.Strike.Power}");
        _lines = Closet(_kind);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Flynn has changed equipment: on the field the model must be dressed again.</summary>
    public Action Changed { get; set; }

    // Summon

    private const int DeleteCommand = 16, Dropped = 8; // PartyPanelHelp: read on the empty slots (measured in the original)
    /// <summary>Delete: in the same panel one chooses whom to dismiss.</summary>
    private bool _dropping;
    private IReadOnlyDictionary<int, DialoguePage[]> _partings;

    private void ReadPartings(string folder)
    {
        string file = Path.Combine(folder, "partypanel.mbm");
        if (File.Exists(file)) _partings = Dialogue.Parse(File.ReadAllBytes(file), (code, _) => code == 0x73 ? "{demon}" : null);
    }

    /// <summary>
    /// It asks, and the demon leaves: question and answers are from partypanel (NkmDelete). Which slots the game lets one choose has not been read completely (0x001C46EC): here
    /// all demons, in the field and in the stock.
    /// </summary>
    private bool Drop()
    {
        if (_seat == 0 || Doubled(_seat) || At(_seat) is not { } who) return false;
        Ask(new[] { _partings[0][0].Put("{demon}", who.Name) }, _partings[1][0].Text.Split('\n'), 0, answer =>
        {
            if (answer != 0 || !Story.Now.Dismiss(who)) return;
            GD.Print($"[menu] se ne va {who.Name}, restano {Demons.Length} demoni");
            if (Demons.Length == 0) { _page = Page.Stock; return; }
        }, waits: true); // the line waits for A, it starts from "Delete", and afterwards the cursor stays where it was, even if the slot is empty (measured in the original)
        return true;
    }

    /// <summary>The first one of the stock that is not in the field.</summary>
    private static int Spare => Enumerable.Range(4, Demons.Length).FirstOrDefault(s => !Doubled(s), Demons.Length > 0 ? 4 : 0);

    /// <summary>In Status the A button leads to Stock, and Summon and Delete start from the one being viewed (<see cref="OpenSummon"/>). From Mido they do not.</summary>
    private bool CanStock => !_visiting && !_watches && _leafed == 0 && Menu(CampCommand.Main).Any(c => c is { Id: 3, Ready: true }) && Menu(CampCommand.Stock).Length > 0;
    /// <summary>When the panel opens, the cursor frame arrives two steps after the last button of the strip (measured in the original).</summary>
    private const int Shows = 12;
    private int _shows;

    /// <summary>
    /// There is a single cursor for Status, Summon and Delete, and it stays where it was even after leaving. If nothing can be chosen there, Summon looks in the stock, from the page in view, and then among the seats in
    /// the field; Delete the other way round (0x0028AB8C, modes 4 and 15; tried in the original).
    /// </summary>
    private void OpenSummon(bool dropping = false)
    {
        (_page, _first, _dropping, _leafed) = (Page.Summon, -1, dropping, All);
        var (posts, stock) = (Enumerable.Range(1, 3), Enumerable.Range(4, Demons.Length));
        if (!Opens(_seat = _watched)) _seat = (dropping ? posts.Concat(stock) : stock.Where(s => s >= Grid.First(Sheet)).Concat(posts)).FirstOrDefault(Opens, 1);
        _shows = Now + Shows;

        bool Opens(int seat) => seat > 0 && (seat < 4 ? !dropping || At(seat) != null : At(seat) != null && !Doubled(seat) && (dropping || !Lies(seat)));
    }

    /// <summary>
    /// A demon of the stock and a seat beside Flynn are chosen, in either order: the swap is immediate. Someone in the field and their own entry in the
    /// Stock: they go back to the stock and the seat stays empty. The rest does not respond. Once the first is chosen the cursor jumps to the other side: to the entry of the one
    /// chosen, to the first of the stock if the seat is empty, to the first seat if one started from the stock (all measured in the original, on the field and in battle).
    /// </summary>
    private bool Exchange()
    {
        if (_dropping) return Drop();
        if (_blend != null) return Blend();
        if (_first < 0)
        {
            if (_seat == 0 || Doubled(_seat) || _seat >= 4 && At(_seat) == null || Lies(_seat) || Calls(_seat)) return false;
            (_first, _echo) = (_seat, -1);
            _seat = Opposite;
            return true;
        }
        if (_first < 4 == _seat < 4 || Doubled(_seat) && !Returns(_seat) || Calls(_seat)) return false;
        int post = Math.Min(_first, _seat);
        if (post == 0 || At(Math.Max(_first, _seat)) is not { } who || Lies(Math.Max(_first, _seat))) return false;
        if (_defers) Called = (who, post - 1);
        else if (!Party.Post(who, post - 1)) return false;
        GD.Print($"[menu] in campo: {string.Join(", ", Party.Posts.Select(p => p?.Name ?? "vuoto"))}");
        (_first, _seat) = (-1, _first < 4 ? post : Spare); // having started from the stock, it returns to the first free one over there (measured)
        if (_relief != null) Relieved(true);
        return true;
    }

    private const int Trades = 0x171, GoesBack = 0x172; // who comes in, who goes back to the stock (measured)

    /// <summary>Where the cursor jumps when the first has been chosen.</summary>
    private int Opposite => _first >= 4 ? Calls(1) ? 2 : 1 : At(_first) is { } f ? 4 + Array.IndexOf(Demons, f) : Math.Max(4, Spare);

    /// <summary>B with the first already chosen: back to choosing, with the cursor on that one; if it is a demon swapping itself, it leaves.</summary>
    private void Unchoose()
    {
        if (_himself) { Relieved(false); return; }
        (_seat, _first) = (_first, -1);
    }

    /// <summary>A demon asked for Swap: it can only swap itself, and is already chosen.</summary>
    private bool _himself;
    /// <summary>The seat of whoever has the turn, in Swap and in Fusion: it has a still frame (0x0021308C); -1 outside battle.</summary>
    private int _acts = -1;

    private Action<bool> _relief;
    /// <summary>Invitation asked for it: the fallen can be chosen too, and get back up on coming in.</summary>
    private bool _rouses;
    /// <summary>A skill asked for it: the chosen one comes in when the move is performed, not at once.</summary>
    private bool _defers;
    /// <summary>A demon casting Sabbatma or Invitation cannot choose itself: it is disabled, and A plays the refusal sound (measured in the original).</summary>
    private bool Calls(int seat) => _defers && _acts > 0 && At(_acts) is { } who && At(seat) == who;
    /// <summary>Who was chosen with Sabbatma or Invitation, and their seat: if it is already theirs, they go back to the stock.</summary>
    public (Fighter Who, int Seat) Called { get; private set; }
    /// <summary>Whoever is down in the stock cannot be deployed, neither from the menu nor with Swap or Sabbatma: they are disabled, and A does nothing (measured in the original).</summary>
    private bool Lies(int seat) => _page == Page.Summon && !_dropping && _blend == null && !_rouses && seat >= 4 && At(seat) is { Standing: false };

    /// <summary>The same panel in battle, for the Swap command: one swap only, then it closes. Says whether the swap happened.</summary>
    /// <param name="who">Who asked for Swap. With Flynn the cursor starts from the first of his, not from the stock as in the field menu (measured in the original).</param>
    /// <param name="call">Sabbatma or Invitation (which also works on the fallen): the chosen one is left in <see cref="Called"/>.</param>
    public void Relieve(Fighter who, Action<bool> done, Skill call = null)
    {
        Open(false);
        (_relief, _defers, _rouses, Called) = (done, call != null, call is { Heal: > 0 }, default);
        OpenSummon();
        _acts = SeatOf(who);
        _seat = Calls(1) ? 2 : 1;
        if (_himself = !who.Hero && call == null) { _first = SeatOf(who); _seat = Opposite; }
    }

    private Action<Fighter> _raises;

    /// <summary>
    /// The same panel for whoever revives a fallen one in battle: the choice is between Flynn and all demons, and whoever does not need it is disabled. The demon gets back up in the stock,
    /// and putting it back in the field takes Swap (measured in the original with the Revival Bead).
    /// </summary>
    /// <param name="done">Who was chosen, or null if one went back.</param>
    public void Raise(string name, Item item, Skill skill, Fighter who, Action<Fighter> done)
    {
        Open(false);
        _raises = done;
        Fill(Page.Target, new[] { new Line(name, 0, 0, false, null, item == null ? who : null, skill, item) });
        (_leafed, _had, _acts) = (All, default, SeatOf(who));
        _seat = Neediest ?? 0;
    }

    private void Raised(Fighter on)
    {
        var done = _raises;
        (_raises, _acts) = (null, -1);
        Close();
        done(on);
    }

    // Fusion in the middle of battle

    private const int FirstOfTwo = 3; // PartyPanelHelp: the first demon, the second, the slot
    private List<Fighter> _blend;
    private Fighter _promised;

    /// <summary>Mido's lines, in partypanel (0x001C3ED4): the slot where to put the child, who is too strong, who is already owned, what produces nothing.</summary>
    private const int WhereTo = 2, NotYet = 3, OneAlready = 4, NoMatch = 5;
    private void Tell(int text) => Ask(_partings[text], Array.Empty<string>(), 0, _ => { });

    /// <summary>With the two chosen and the card confirmed, the slot is chosen: the parents have "Fuse" written on them.</summary>
    private bool _lodging;
    /// <summary>While the slot is being chosen Mido explains without stopping anyone. On the 3DS this is on the other screen; here it covers the panel, and goes away at the first press: ours, not in the original.</summary>
    private bool _tells;
    /// <summary>Since when the two have been fusing; -1 if they are not.</summary>
    private int _melting = -1;
    private int _cradle;

    private bool Hushes()
    {
        if (!_tells) return false;
        _tells = false;
        _inquiry.Hush();
        return true;
    }

    /// <summary>
    /// The same panel for Fusion (0x001C5A58, 0x0026CC2C): two demons, of the party or of the stock, the card of the newborn, then the slot where to put it. B goes back by
    /// one choice. Once the slot is chosen the panel stays until it is closed with <see cref="Fulfil"/> (measured in the original).
    /// </summary>
    public void Merge(Action<bool> done)
    {
        Open(false);
        (_relief, _blend, _promised, _rouses, _defers, _lodging, _tells, _melting, _ready) = (done, new(), null, false, false, false, false, -1, false);
        (_page, _first, _seat, _dropping, _acts, _leafed, _face, _line, _over) = (Page.Summon, -1, 1, false, 0, All, 0, 0, 0);
    }

    private bool Merges => _blend != null;
    private bool Weds(int seat) => At(seat) is { } f && _blend?.Contains(f) == true;

    private bool Blend()
    {
        if (_lodging)
        {
            // One of the three seats, or the Stock entry of a parent: there the child stays in the stock, and the two seats stay empty.
            if (_seat == 0 || _seat >= 4 && !Weds(_seat)) return false;
            (_cradle, _melting) = (_seat < 4 ? _seat - 1 : -1, Now);
            var done = _relief;
            _relief = null;
            done(true);
            return true;
        }
        if (_seat == 0 || At(_seat) is not { } who || _blend.Any(b => b.Demon == who.Demon)) return false; // not the same race: plays the refusal sound
        if (_blend.Count == 1 && (_promised = Story.Now.Foretell(_blend[0], who)) == null)
        {
            GD.Print($"[menu] {_blend[0].Name} e {who.Name}: {Party.Cathedral.Judge(Party.Cathedral.Child(_blend[0].Demon, who.Demon), Story.Now.Progress)}");
            Tell(NoMatch);
            return true;
        }
        _blend.Add(who);
        if (_blend.Count == 2) Present();
        return true;
    }

    /// <summary>The card of the demon that would be born, opened on the skills; right and left go to the two, L and R to the other pages.</summary>
    private void Present()
    {
        (_draft, _child, _lodging) = (_promised, _promised.Demon, false);
        (_page, _leafed, _face, _line, _over) = (Page.Newborn, Lore, 0, 0, 0);
    }

    /// <summary>A on the card: here the game says if it cannot be done (0x001C7078), otherwise it moves on to the slot. The cursor stays on the second.</summary>
    private bool Lodge()
    {
        switch (Party.Cathedral.Judge(_child, Story.Now.Progress))
        {
            case Burroughs.Play.Refusal.TooStrong: Tell(NotYet); return true;
            case Burroughs.Play.Refusal.Owned: Tell(OneAlready); return true;
        }
        (_page, _leafed, _line, _over, _lodging) = (Page.Summon, All, 0, 0, true);
        Tell(WhereTo);
        _tells = true;
        return true;
    }

    /// <summary>The two fuse and the panel closes: the newborn is in the stock, until the battle calls it.</summary>
    public (Fighter[] Parents, Fighter Child, int Seat)? Fulfil()
    {
        var (parents, seat) = (_blend.ToArray(), _cradle);
        Hushes();
        var birth = Story.Now.Merge(parents[0], parents[1], -1);
        (_blend, _promised, _lodging, _melting, _first, _acts) = (null, null, false, -1, -1, -1);
        Close();
        if (birth == null) { GD.PrintErr("[menu] fusione non riuscita"); return null; }
        GD.Print($"[menu] fusione: {parents[0].Name} + {parents[1].Name} = {birth.Child.Name} liv {birth.Child.Level}, abilità {string.Join(",", birth.Child.Skills)}");
        return (parents, birth.Child, seat);
    }

    /// <summary>B: the last choice is removed, or it leaves.</summary>
    private void Unblend()
    {
        if (_blend.Count == 0) { Relieved(false); return; }
        if (_lodging) { Present(); return; }
        _promised = null;
        _blend.RemoveAt(_blend.Count - 1);
    }

    private bool Marked(int seat) => _page == Page.Summon && (seat == _first || !_lodging && Weds(seat) || seat == _echo && _first >= 4 && At(_first) == _echoes);

    private void Relieved(bool swapped)
    {
        var done = _relief;
        (_relief, _blend, _promised, _himself, _first, _acts, _rouses, _defers) = (null, null, null, false, -1, -1, false, false);
        _lodging = false;
        Close();
        done(swapped);
    }

    // Drawing

    private void DrawCard()
    {
        var view = GetViewportRect().Size;
        float pixel = view.Y / 240;
        var hero = Party.Hero;
        var trial = _page == Page.Gear && Picked?.Gear is { } g ? Party.Trying(g.Id) : null;
        var who = _page == Page.Gear ? trial ?? hero : _page == Page.Saves ? _penned[_slot] : _promised ?? At(_seat);
        bool stands = _page is Page.Gear or Page.Saves && _figure != null;
        if (_leaving is { Gone: true }) return;
        _card.Away = _leaving?.Away ?? 0;
        if (who != null) _card.Draw(this, pixel, view.X / pixel, who, Party.RaceOf(who), Party.Lacks(who), _page == Page.Gear ? hero : null, stands: stands, kept: _page == Page.Saves, heals: Forecast(who, true).Gain);
        else _card.Frame(this, pixel, view.X / pixel);
        if (Merges && _page == Page.Summon) _card.Turn(this, pixel, view.X / pixel, _lodging ? 0 : 1 + _blend.Count, false);
        if (_page == Page.Saves && who == null) DrawNothing(view, pixel);
        if (_page is not (Page.Gear or Page.Saves)) return;
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        if (stands && who != null && _leaving is not { Stands: false }) { _figure.Wear(who.Worn.Select(g => g.Id)); _figure.Draw(this, view); }
        if (_compared < 0 || _page != Page.Gear) return;
        DrawSetTransform(new Vector2(view.X / pixel - 400, 0) * pixel, 0, new Vector2(pixel, pixel));
        _worn.Draw(this, hero, new Vector2(Math.Max(0, 160 - 80 * (int)((_time - _compared) * 30)), 0), _kind);
    }

    /// <summary>Since when, with Y, what is worn has been shown; negative if not shown. It comes in from the right in three steps and vanishes at once, as at the armory.</summary>
    private double _compared = -1;

    /// <summary>Y. The sound is by eye.</summary>
    public void Compare()
    {
        if (_page != Page.Gear) return;
        _compared = _compared < 0 ? _time : -1;
        _heard(BattleMenu.Shifts);
    }

    /// <summary>What is being worn, above the strip: the same clips as the card, moved (measured).</summary>
    private void DrawWorn() => _worn.Draw(this, Party.Hero, new Vector2(-146, -70));

    /// <summary>The Equip list: at the top what is being worn, then nine rows (0x001AE434, 0x002841F0, 0x002DAF8C).</summary>
    private void DrawCloset()
    {
        void Part(int id, Vector2 at) => _menu.Draw(this, id, new Rect2(at + _menu.Laid(id).Position, _menu.Laid(id).Size));
        int kind = Array.IndexOf(Kinds, _kind);
        bool blade = _kind is GearKind.Sword or GearKind.Bullets, gun = _kind == GearKind.Gun, cloth = !blade && !gun;
        // Groups 4 and 5: background, orange header, rows.
        foreach (int k in new[] { 285, 286, 313 }) Part(k, Vector2.Zero);
        if (cloth) { Part(582, Vector2.Zero); Part(583, Vector2.Zero); }
        for (int k = 289; k <= 296; k++) Part(k, Vector2.Zero);
        for (int k = 299; k <= 308; k++) Part(k, Vector2.Zero);
        foreach (int k in new[] { 309, 314, 315, Titles[kind], 573, 581 }) Part(k, Vector2.Zero);
        foreach (int k in blade ? new[] { 574, 576 } : gun ? new[] { 575, 577, 578 } : new[] { 579, 580 }) Part(k, Vector2.Zero);
        if (Beside(-1) is var before && before != _kind) { Part(557, Vector2.Zero); Part(559 + Array.IndexOf(Kinds, before), Vector2.Zero); }
        if (Beside(1) is var after && after != _kind) { Part(558, Vector2.Zero); Part(566 + Array.IndexOf(Kinds, after), Vector2.Zero); }
        if (_lines.Length > GearShown)
        {
            Part(344, Vector2.Zero);
            var rod = _menu.Laid(346);
            _menu.Draw(this, 345, new Rect2(rod.Position + new Vector2(0, rod.Size.Y * _top / _lines.Length), new Vector2(rod.Size.X, rod.Size.Y * GearShown / _lines.Length)));
            Part(340, Vector2.Zero);
            Part(341, Vector2.Zero);
        }
        var on = On(_kind);
        if (on != null && _lines.FirstOrDefault(l => l.Gear.Id == on.Id) is { } worn) Row(worn, _menu.Place(Rows).Position, lit: false);
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < GearShown && _top + i < _lines.Length; i++)
            {
                bool lit = _top + i == _row && _sorting == null;
                if (pass == 0) Tappable(Touchable.Line, _top + i, _menu.Place(Rows + FirstGearRow + i));
                if (lit == (pass == 1)) Row(_lines[_top + i], _menu.Place((lit ? LitRows : Rows) + FirstGearRow + i).Position, lit);
            }

        void Row(Line line, Vector2 at, bool lit)
        {
            var g = line.Gear;
            if (lit) DrawLit(at);
            var ink = lit ? Colors.White : Ink;
            // The places for swords, guns and clothes: three equal series, normal row and chosen row.
            int first = (blade, gun, lit) switch { (true, _, false) => 584, (true, _, true) => 598, (_, true, false) => 613, (_, true, true) => 625, (_, _, false) => 638, _ => 652 };
            if (lit) Part(first++, at);
            var icon = at + _menu.Place(first).Position;
            _icons.Draw(this, line.Sign, icon);
            if (g.Id == on?.Id) _icons.Draw(this, WornSign, icon + new Vector2(0, 1)); // 0x002BE548
            (lit ? _text : _small).Draw(this, line.Name, at + _menu.Place(first + 1).Position, line.Grey ? Grey : ink);
            int next = first + 2;
            if (cloth)
            {
                Digits(g.Hp, next, 5, at, Tone(g.Hp, on?.Hp ?? 0));
                Digits(g.Mp, next + 5, 5, at, Tone(g.Mp, on?.Mp ?? 0));
                Digits(line.Number, next + 10, 2, at, ink);
                return;
            }
            Digits(g.Strike.Power, next, 4, at, Tone(g.Strike.Power, on?.Strike.Power ?? 0));
            string sort = gun ? g.Aim switch { 1 => "All", 6 => "Multi", _ => "Single" } : g.Strike.Element == 17 ? "Almighty" : Sorts.ElementAtOrDefault(g.Strike.Element) ?? "";
            (lit ? _text : _small).Draw(this, sort, at + _menu.Place(next + 4).Position, ink);
            if (gun)
            {
                string shots = g.Strike.MinHits == g.Strike.MaxHits ? $"{g.Strike.MaxHits}" : $"{g.Strike.MinHits}-{g.Strike.MaxHits}";
                (lit ? _text : _small).Draw(this, shots, at + _menu.Place(next + 7).Position, ink);
                Digits(line.Number, next + 8, 2, at, ink);
                return;
            }
            if (g.Strike.Ailment > 0 && g.Strike.Ailment < Ails.Length) _icons.Draw(this, Ails[g.Strike.Ailment], at + _menu.Place(next + 5).Position + new Vector2(24, 0));
            Digits(line.Number, next + 10, 2, at, ink);

            Color Tone(int value, int was) => value == was ? ink : value < was ? Worse : lit ? LitBetter : Better;
        }
        void Digits(int value, int place, int places, Vector2 at, Color ink)
        {
            for (int k = 0; k < places && (k == 0 || value > 0); k++, value /= 10) _numbers.Draw(this, value % 10, at + _menu.Place(place + k).Position, ink);
        }
    }
}
