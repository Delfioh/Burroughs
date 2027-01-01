using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Play;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// The field menu, the one opened with the Y button: skills, items, Stock, Equip and Status. It is the 3DS lower screen (320x240), with everything at the places the game's clips give,
/// put where the single-screen layout of the original puts it (config/hud_layouts.txt, "menu"; "status" and "equip" where the card is shown too).
/// </summary>
/// <remarks>The game's functions: 0x0017FE9C the menu, 0x0028BA60 the party panel, 0x001F3870 and 0x0018A2E0 the lists, 0x00262F6C what goes among the skills.</remarks>
public partial class CampMenu : Node2D
{
    private enum Page { Commands, Skills, Pockets, Things, Target, Stock, Summon, Pieces, Gear, Status, Errands, Quests, Burroughs, Saves, Sound, Apps, Cathedral, Fuse, Results, Pairs, Heirs, Newborn, Born, Tome, Book, Specials, Parts, Deeds, Topics, Search, Pick, Views, Study, Grades, Foes }

    /// <summary>A row of a list.</summary>
    /// <param name="Who">Who casts the skill; nothing for items.</param>
    private sealed record Line(string Name, int Sign, int Number, bool Grey, string Help, Fighter Who = null, Skill Skill = null, Item Item = null, Gear Gear = null, GauntletApp App = null);

    /// <summary>A command of the strip: its number, drawing, help text, and whether it responds. Disabled are those a lesson holds still, and those with nothing behind them in this engine: the latter is ours, not in the original.</summary>
    private readonly record struct Entry(int Id, int Look, string Help, bool Ready);

    /// <summary>
    /// The drawing of each command. The difficulty one is outside the row of forty-three: recognized by its lettering; the function that picks it was not found.
    /// </summary>
    private static readonly Dictionary<int, int> Looks = new()
    {
        [1] = 0, [2] = 2, [3] = 6, [4] = 10, [5] = 18, [6] = 22, [MainQuests] = 23, [SideQuests] = 26, [7] = 29, [8] = 36, [11] = 3, [12] = 4, [13] = 5, [14] = 7, [16] = 9,
        [SaveCommand] = 37, [LoadCommand] = 38, [24] = 19, [AnalyzeCommand] = 20, [26] = 21, [49] = DdsLook, [LevelCommand] = LevelLook, [41] = 41, [MidoCommand] = 29, [FuseCommand] = FusionLook, [CompendiumCommand] = 32, [ViewCommand] = 212, [RegisterCommand] = 33, [48] = 18, [47] = 42, [SearchCommand] = 30, [SpecialCommand] = 31,
    };
    private const int BuyWord = 96, LevelLook = 281, DdsLook = 253; // the first of four clips: icon, lit icon, lettering, lit lettering

    /// <summary>The commands a menu shows now: the game's table says which, using the flags. Outside a game, in the tests, all of them are there.</summary>
    private Entry[] Menu(int menu) => CampCommand.Shown(_commands, menu, f => !Story.Underway || Story.Flags.Contains(f), Bought)
        .Select(c => new Entry(c.Id, Looks.GetValueOrDefault(c.Id), c.Help, Ready(c.Id) && !Shut(c))).ToArray();

    private static bool Shut(CampCommand c) => Story.Underway && c.Locked(Story.Flags.Contains);
    /// <summary>
    /// A Burroughs lesson holds the menu still (0x00332E5C): disabled commands cannot be chosen, B does nothing and there is no way out. If the App it points at cannot be bought, or nothing
    /// is enabled, the game would stay like this forever: in that case this engine lets the player out. Ours, not in the original.
    /// </summary>
    private bool Held => _commands.Any(Shut) && Menu(CampCommand.Main).Any(c => c.Ready) && (Story.Now.Taught is not { } app || _apps.FirstOrDefault(a => a.Id == app)?.StateFor(Party.Hero?.Level ?? 1, Story.Now.AppPoints, Story.Flags.Contains, Story.Now.Apps.Contains) == AppState.Ready);
    /// <summary>When a strip is opened while something is disabled, the cursor goes to the first command that responds (0x00298D74).</summary>
    private int First(int menu, int at) => _commands.Any(Shut) ? Math.Max(0, Array.FindIndex(Menu(menu), c => c.Ready)) : at;
    /// <summary>Right and left do not move onto a command disabled by a lesson.</summary>
    private int Along(int menu, int now, int by) => Turn(now, by, Menu(menu).Length) is var to && _commands.Any(Shut) && !Menu(menu)[to].Ready ? now : to;

    /// <summary>Whether a command of the menu can be used. The Burroughs entry opens if at least one of its commands works.</summary>
    private bool Ready(int id) => id switch { TalkCommand => CanTalk, DeleteCommand => _partings != null && Demons.Length > 0, CompendiumCommand or SpecialCommand or ViewCommand or RegisterCommand => HasCompendium, 8 => HasSlots || HasApps, MidoCommand or FuseCommand or SearchCommand or PartyCommand => HasCathedral, AppCommand => HasApps, 49 or 41 or SaveCommand or LoadCommand or LevelCommand => Works(id), _ => true };

    // Clips of "commandmenu"
    private const int StripBack = 0, StripEdge = 1, FirstOfEight = 4, FirstOfEightLit = 12, FirstOfSeven = 20, FirstOfSevenLit = 27, Button = 34, ButtonLit = 35, Icon = 36, IconLit = 79, Label = 122, LabelLit = 165;
    private const int ListBack = 285, ListEdge = 286, Rules = 287, RuleShades = 297, Rows = 322, LitRows = 355, ListSkill = 366, ListThings = 414, RowsShown = 10, LongRows = 11;
    private const int Cross = 13; // the "×" sign between the digits
    // Clips of "partypanel"
    private const int EmptyPlate = 0, Frame = 2, NamePlace = 17, Face = 19, Level = 20, HpDigits = 22, MpDigits = 26, Seats = 45, Cursor = 16;
    private const int Small = 54, Framed = 66; // the small digits of NUMBERFONT, bare and with a black outline: series 1 and 2 of 0x002BE16C
    private static readonly Color Orange = new(0xF49800FF), Ink = new(0x161111FF), Grey = new(0x5A5A5AFF);

    private readonly SpriteSheet _menu, _panel, _numbers, _icons, _keys, _back, _faces, _status;
    private readonly StatusSheet _card;
    private readonly WornPanel _worn;
    private readonly Mannequin _figure;
    private readonly CardFigure _figurine;
    private readonly GameText _text, _small, _names;
    private readonly SkillBook _book;
    private readonly string[] _helps;
    private readonly CampCommand[] _commands;
    private readonly Skill[] _skills;
    private readonly IReadOnlyDictionary<int, Item> _items;
    private readonly IReadOnlyDictionary<int, Thing> _things;
    private readonly IReadOnlyDictionary<int, Gear> _gear;
    private readonly string[] _hints = Array.Empty<string>(), _papers = Array.Empty<string>();
    /// <summary>The menu sounds; those of the grid are handled separately, because they do not answer a button.</summary>
    private readonly Action<int> _heard, _sounded;
    private readonly SortPanel _sort;
    private readonly EventView _window;
    private readonly WindowBits _bits;

    private Page _page;
    private int _command, _pocket, _stock, _piece, _row, _top, _seat, _back4;
    /// <summary>Where the cursor was on each page: the game remembers it while the menu is open, except in the item lists and in Summon (measured in the original, function not found).</summary>
    private int _watched;
    private (int Row, int Top) _spell;
    private Line[] _lines = Array.Empty<Line>();
    private double _time;
    private readonly Dictionary<Fighter, double> _healed = new();

    public CampMenu() { }

    public CampMenu(string all, Action<int> heard)
    {
        Material = Upscale.Sums; // the slot backgrounds are added to the rest
        string folder = Path.Combine(all, "interfaccia"), tables = Path.Combine(all, "battaglia", "tabelle");
        SpriteSheet Sheet(string name) => new(Path.Combine(folder, name));
        (_menu, _panel, _numbers, _icons, _keys, _back, _faces) = (Sheet("commandmenu"), Sheet("partypanel"), Sheet("NUMBERFONT"), Sheet("icon"), Sheet("buttonhelp"), Sheet("commonbg"), Sheet("faceiconall"));
        (_status, _card) = (Sheet("status"), new StatusSheet(folder) { Small = _figurine = new CardFigure(all) });
        AddChild(_figurine);
        (_text, _small) = (new GameText(Path.Combine(folder, "caratteri", "rodin_14_14.bcfnt")), new GameText(Path.Combine(folder, "caratteri", "rodin_12_12.bcfnt")));
        _names = new GameText(Path.Combine(folder, "caratteri", "rodin_12_12.bcfnt"), 2);
        if (GuestPane.Fits(folder)) _company = new GuestPane(folder, _small);
        (_book, _sounded, _heard) = (SkillBook.Of(folder), heard, sound => { Rings++; heard(sound); });
        _pages = new StatusPages(folder, _book);
        TbcrFile Table(string file) => TbcrFile.Parse(File.ReadAllBytes(file));
        var commands = Table(Path.Combine(folder, "CampComTable.tbb"));
        _commands = CampCommand.ReadAll(commands);
        var helps = commands.Tables[0];
        _helps = Enumerable.Range(0, helps.RowCount).Select(i => GameTables.TextOf(helps.Row(i)[4..])).ToArray();
        ReadPartings(folder);
        LoadDeeds(folder);
        ReadMido(folder);
        _folder = folder;
        string hints = Path.Combine(folder, "PartyPanelHelp.tbb");
        if (File.Exists(hints) && Table(hints).Tables[0] is var said) _hints = Enumerable.Range(0, said.RowCount).Select(i => GameTables.TextOf(said.Row(i)[1..])).ToArray();
        string papers = Path.Combine(folder, "QuestUITable.tbb");
        if (File.Exists(papers) && Table(papers).Tables[0] is var notes) _papers = Enumerable.Range(0, notes.RowCount).Select(i => GameTables.TextOf(notes.Row(i)[1..])).ToArray();
        var skills = Table(Path.Combine(tables, "SkillData.tbb"));
        (_skills, _passives) = (GameTables.Skills(skills), Passive.ReadAll(skills));
        var things = Table(Path.Combine(tables, "ItemTable.tbb"));
        (_items, _things, _gear) = (Item.ReadAll(things), Thing.ReadAll(things), Burroughs.Formats.Gear.ReadAll(things));
        _worn = new WornPanel(_status, _icons, _small, _things);
        if (Mannequin.Has(all)) AddChild(_figure = new Mannequin(all));
        ReadSlots(folder);
        ReadCathedral(folder);
        if (File.Exists(Path.Combine(folder, "SortMenuTable.tbb")) && Directory.Exists(Path.Combine(folder, "sortmenu"))) _sort = new SortPanel(folder, _text, _small);
        ReadWindow(folder);
        ReadLevels(folder);
        ReadTones(folder);
        AddCells();
        AddSheets();
        // Questions appear in the message window, above everything.
        if (Directory.Exists(Path.Combine(folder, "messagewindow")))
            AddChild(_window = new EventView(_inquiry.Stage, Sheet("messagewindow"), _bits = new WindowBits(folder), Sheet("call"), new GameText(Path.Combine(folder, "caratteri", "rodin_16_16.bcfnt")), _text, Path.Combine(all, "eventi")) { ZIndex = 1 });
        // Also above Mido's window, which belongs to the narrator.
        var over = new CanvasLayer { Layer = Director.Shelf + 1 };
        AddChild(over);
        over.AddChild(_foot = new Node2D());
        _foot.Draw += DrawSpoken;
        TextureFilter = TextureFilterEnum.Nearest;
        Visible = false;
    }

    /// <summary>Whether the probe has put there everything that is needed.</summary>
    public static bool Fits(string all) => File.Exists(Path.Combine(all, "interfaccia", "CampComTable.tbb")) && File.Exists(Path.Combine(all, "interfaccia", "faceiconall", "ritagli.ttd"));

    public bool Opened => Visible;
    /// <summary>Whether the menu button does anything. Outside a game, in the tests, always.</summary>
    public static bool Wakes => Party.Squad.Length > 0 && (!Story.Underway || Story.Flags.Contains(CampCommand.Unlocked));
    public void Close() { if (_guest) LeaveQuests(); else Visible = false; }

    private string _folder;
    public void Open() => Open(true);
    /// <param name="rings">In battle the panel comes in without the panel sound (measured in the original).</param>
    private void Open(bool rings)
    {
        Party.Gather();
        Story.Now.Unteach();
        (_page, _command, _time, Visible, _shone, _zoomed) = (Page.Commands, First(CampCommand.Main, 0), 0, true, -1, -SquadGrid.Slides);
        _healed.Clear();
        _figurine.Forget();
        (_pocket, _stock, _piece, _errand, _burroughs, _watched, _spell) = (0, 0, 0, 0, 0, 0, default);
        _place = default;
        _guest = _watches = _alone = false;
        _berths = SaveShelf.Slots;
        Log.Glance();
        _veiled = rings;
    }

    /// <summary>Flynn, whoever stands beside him, then the stock.</summary>
    private static Fighter[] Everyone() => Party.Posts.Where(p => p != null).Prepend(Party.Hero).ToArray() is var field ? field.Concat(Party.Squad.Except(field)).ToArray() : null;

    /// <summary>
    /// Everybody's skills, including the stock and passives (0x00262F6C), in the chosen order. Those nobody can use right now, or that cost too much, are grayed out (0x00298AE4).
    /// </summary>
    private Line[] Spells()
    {
        var known = Everyone().SelectMany(f => f.Skills.Select(s => (Who: f, Id: s, Active: s > 0 && s < _skills.Length ? _skills[s] : null))).Where(k => k.Active != null || _passives.ContainsKey(k.Id));
        return Shelving.Order(known, k => new(k.Id, k.Active, k.Active?.Letter ?? _passives[k.Id].Letter, k.Active == null ? 0 : k.Who.CostOf(k.Active), k.Who.Hero ? 0 : k.Who.Demon), Story.Now.Sorts).Select(k =>
        {
            var (name, sign, _, help) = _book.Look(k.Id, k.Active);
            return new Line(name, sign, k.Active == null ? 0 : k.Who.CostOf(k.Active), k.Active == null || !Castable(k.Who, k.Active), help, k.Who, k.Active);
        }).ToArray();
    }
    private IReadOnlyDictionary<int, Passive> _passives;

    /// <summary>The only field skill that does not affect anyone in the party (0x00298BD0).</summary>
    private const int EstomaSword = 140;

    private static bool Castable(Fighter who, Skill s) => s.Id == EstomaSword ? who.Standing && who.Mp >= who.CostOf(s) : s.Afield && who.Standing && who.Mp >= who.CostOf(s) && Party.Squad.Any(t => Camp.Helps(s, t));

    /// <summary>A pocket (0x0026A62C): the usable items, pouches and relics in number order, the key items. The first and the last in the chosen order.</summary>
    private Line[] Carried(int pocket) => Shelved(pocket, Story.Bag.Where(b => b.Value > 0 && _things.TryGetValue(b.Key, out var t) && pocket switch { 0 => t.Family == 1, 1 => t.Family is 9 or 10, _ => t.Family is 0 or 11 })).Select(b =>
    {
        var item = pocket == 0 ? _items.GetValueOrDefault(b.Key) : null;
        var cast = item is { Skill: > 0 } && item.Skill < _skills.Length ? _skills[item.Skill] : null;
        bool use = item != null && Party.Squad.Any(t => Eases(item, t));
        return new Line(_things[b.Key].Name, LootPanel.IconOf(_things[b.Key]), b.Value, pocket == 0 && !use, item != null ? _book.HelpOf(item, cast) : _book.HelpOf(b.Key), Item: item, Skill: cast);
    }).ToArray();

    private IEnumerable<KeyValuePair<int, int>> Shelved(int pocket, IEnumerable<KeyValuePair<int, int>> all) => pocket == Relics ? all.OrderBy(b => b.Key)
        : Shelving.Order(all.OrderBy(b => b.Key), b => (_things[b.Key], b.Value), pocket == 0 ? Shelving.Expendables : Shelving.Valuables, Story.Now.Sorts);

    private const int Relics = 1;
    /// <summary>The list that X sorts, if this page has one.</summary>
    private int? Rack => _lines.Length == 0 ? null : _page switch
    {
        Page.Skills => Shelving.Skills, Page.Gear => Shelving.SlotOf(_kind), Page.Apps => Shelving.Apps, Page.Things when Pouch != Relics => Pouch == 0 ? Shelving.Expendables : Shelving.Valuables, _ => null,
    };

    /// <summary>Which pocket is chosen: 0 usable items, 1 relics, 2 key items. Relics appear later, so the position is not enough.</summary>
    private int Pouch => Menu(CampCommand.Pockets)[_pocket].Id - 11;

    private Line Picked => _row < _lines.Length ? _lines[_row] : null;
    private bool ForAll => Picked is { } p && (p.Skill?.Reach == Reach.AllAllies || p.Skill == null && p.Item?.Everyone == true);
    private Fighter Pointed => At(_seat);

    // Commands

    /// <summary>True if the input was for the menu.</summary>
    public bool Handle(InputEvent e)
    {
        if (!Visible) return false;
        if (_bears || Shines || _leaving != null) return true; // whoever is talking has already taken the input
        if (Touches(e)) return true;
        int across = Fingers.Way(e, "ui_right") ? 1 : Fingers.Way(e, "ui_left") ? -1 : 0, down = Fingers.Way(e, "ui_down") ? 1 : Fingers.Way(e, "ui_up") ? -1 : 0;
        if (e.IsActionPressed("ui_accept")) Accept();
        else if (e.IsActionPressed("ui_cancel")) Back();
        else if (Fingers.Leafs(e) is not 0 and var by) Leaf(by);
        else if (Fingers.Compares(e)) Second();
        else if (Fingers.Sorts(e)) Arrange();
        else if (Fingers.Starts(e)) Strike();
        else if (across != 0 || down != 0) Move(across, down);
        return true;
    }

    /// <summary>A question is in front, or the band of a dropped quest, or the card is flipping: input does not belong to the list.</summary>
    private bool Occupied => _leaving != null || _lectures || Shines || !Settled || _melting >= 0 || _inquiry.Busy && !_tells || _drop != null || _side != 0;
    /// <summary>Whether a press counts right now: the automatic player waits.</summary>
    public bool Listens => _leaving == null && !_lectures && !Shines && _melting < 0 && (_inquiry.Busy && !_tells ? _inquiry.Listens : _side == 0 && Settled && (_drop?.Listens ?? _sorting?.Ready ?? true));

    /// <summary>Start: where Flynn is shown standing it changes his pose, on the other cards it swaps the portrait with the battle sprite (0x001900D8).</summary>
    public void Strike()
    {
        if (Occupied || _sorting != null) return;
        if (_figure != null && Mannequin.Poses) _figure.Next();
        else if (_figurine.Faces) _figurine.Swap();
        else return;
        _heard(BattleMenu.Decides);
    }

    /// <summary>Y: the comparison between two pieces of equipment, or dropping the accepted quest wherever the cursor is.</summary>
    public void Second()
    {
        if (Occupied || Paged && !Rewrites) return; // Y also works in the Overwrite sheets (seen in the original)
        Hushes();
        if (_page == Page.Search) { SearchUnions(); _heard(BattleMenu.Decides); return; }
        if (_page == Page.Heirs) { if (GoOn()) _heard(BattleMenu.Decides); return; }
        if (_page is Page.Results or Page.Specials) { if (_sorting == null) Switch(); return; }
        if (Rewrites) { Look(); return; }
        if (Zooms) { Zoom(); return; }
        if (_page != Page.Quests) { if (_sorting == null) Compare(); return; }
        if (_main || _gives || _sorting != null || Log.Active == 0) return;
        Pose(QuestTalk.Abandon, Board.Quests.TryGetValue(Log.Active, out var taken) ? taken : null, () => Abandon(null));
        _heard(BattleMenu.Decides);
    }

    /// <summary>The panels that close in front of the scene when the menu opens, and that open again (0x00108A14, 0x00275E98; heard in the original).</summary>
    private const int Enters = 0x25A, Quits = 0x25B;
    public void Leaf(int by)
    {
        if (Hushes() && by > 0) { _heard(BattleMenu.Decides); return; } // R removes the window
        if (Heeded != null) { if (by < 0) _heard(Reading.Flip()); return; } // L, under a line of dialogue, is auto mode
        if (Occupied || _sorting != null) return;
        if (Faced != null) { Turn(by); return; } // on empty slots L and R do nothing (measured in the original)
        if (_page == Page.Quests && Flip(by)) { _heard(BattleMenu.Tabs); return; }
        if (_page != Page.Gear || Beside(by) == _kind) return;
        OpenCloset(Beside(by));
        _heard(BattleMenu.Tabs);
    }

    public void Move(int across, int down)
    {
        if (_leaving != null) return;
        if (_lectures) { if (down != 0 && Teller.Stage.Move(down)) _heard(BattleMenu.Shifts); return; }
        if (_bears) { if (down != 0) Teller.Hear(down > 0 ? "ui_down" : "ui_up"); return; }
        if (_rite != null) { if (down > 0) _rite.Skip(); return; }
        Hushes();
        if (_inquiry.Busy) { if (down != 0 && _inquiry.Move(down)) _heard(BattleMenu.Shifts); return; }
        if (_drop != null || _side != 0 || !Settled || _melting >= 0) return;
        if (_sorting != null) { if (down != 0 ? _sorting.Move(down) : _sorting.Leap(across)) _heard(BattleMenu.Shifts); return; }
        var before = Cursors;
        if (Paged) { if (Browse(across, down) && Moved()) _heard(BattleMenu.Shifts); return; }
        if ((OfCathedral(_page) || _page == Page.Study) && _page != Page.Apps) { if (MoveCathedral(across, down) && Moved()) _heard(BattleMenu.Shifts); return; }
        int shown = _page switch { Page.Gear => GearShown, Page.Skills or Page.Things => LongRows, _ => RowsShown };
        switch (_page)
        {
            case Page.Commands when across != 0: _command = Along(CampCommand.Main, _command, across); break;
            case Page.Pockets when across != 0: _pocket = Along(CampCommand.Pockets, _pocket, across); break;
            case Page.Stock when across != 0: _stock = Along(CampCommand.Stock, _stock, across); break;
            case Page.Views when across != 0: _view = Along(CampCommand.Status, _view, across); break;
            case Page.Errands when across != 0: _errand = Along(CampCommand.Quests, _errand, across); break;
            case Page.Burroughs when across != 0: _burroughs = Along(CampCommand.Burroughs, _burroughs, across); break;
            case Page.Deeds: if (!MoveDeeds(down)) return; break;
            case Page.Grades: if (across == 0) return; _level = Rolling.Turn(_level, across, Story.Now.Grades.Length); break;
            case Page.Sound: MoveTone(across, down); return;
            case Page.Saves when down != 0: _slot = Turn(_slot, down, _kept.Length); break;
            case Page.Pieces when across != 0: _piece = Turn(_piece, across, Pieces.Length); break;
            case Page.Skills or Page.Things or Page.Gear or Page.Apps when down != 0 && _lines.Length > 1:
                (_row, _top) = Rolling.Step(_row, _top, down, _lines.Length, shown);
                Forget();
                break;
            case Page.Skills or Page.Things or Page.Gear or Page.Apps when across != 0 && _lines.Length > 1:
                (_row, _top) = Leaf(_row, _top, across, _lines.Length, shown);
                Forget();
                break;
            case Page.Quests when _quests.Length > 1:
                WalkQuests(across, down);
                break;
            case Page.Status when _leafed != All:
                if (!Browse(across, down)) return;
                break;
            case Page.Foes when across != 0 && _foes.Length > 1: _row = Turn(_row, across, _foes.Length); break; // up and down do nothing (measured with a single row)
            case Page.Status or Page.Summon or Page.Target when _page != Page.Target || !ForAll:
                var (seat, turned) = Grid.Step(_seat, Sheet, across, down, Reachable);
                if (seat == _seat) return;
                _seat = seat;
                if (turned) { _heard(BattleMenu.Tabs); return; }
                break;
            default: return;
        }
        if (Moved()) _heard(BattleMenu.Shifts);
        bool Moved() => !Rolling.Held || !Cursors.Equals(before);
    }

    /// <summary>Where all the cursors are: holding a button stops at the ends, and there the game makes no sound.</summary>
    private object Cursors => (_page, (_command, _pocket, _stock, _view, _errand, _burroughs, _slot), (_piece, _row, _top, _seat, _mido, _fuse, _tome, _level), (_face, _advice, _line, _over));

    private static int Turn(int now, int by, int many) => Rolling.Turn(now, by, many);

    private static (int Row, int Top) Leaf(int row, int top, int across, int many, int shown) => Rolling.Leaf(row, top, across, many, shown);

    public void Accept()
    {
        if (_leaving != null) return;
        if (_lectures) { Teller.Press(); return; }
        if (_bears) { Teller.Hear("ui_accept"); return; }
        if (_melting >= 0) return;
        if (!Hushes() && _window is { Hides: true }) return;
        if (_inquiry.Busy) { if (_inquiry.Listens) _heard(_inquiry.Stage.Choice != null ? BattleMenu.Decides : _inquiry.Stage.Message.Stays ? Director.Questions : BattleMenu.Shifts); _inquiry.Press(); return; }
        if (_drop != null) { if (_drop.Listens) _heard(BattleMenu.Decides); _drop.Press(); return; }
        if (_side != 0) return;
        if (_sorting != null) { Reorder(); return; }
        if (AcceptCathedral(out bool done)) { if (done) _heard(BattleMenu.Decides); return; }
        switch (_page)
        {
            case Page.Commands:
                var chosen = Menu(CampCommand.Main)[_command];
                if (!chosen.Ready || chosen.Id == 6 && (Papers == null || Board == null)) return;
                switch (chosen.Id)
                {
                    case 1:
                        (_leafed, _had) = (All, default);
                        Fill(Page.Skills, Spells());
                        _row = Math.Clamp(_spell.Row, 0, Math.Max(0, _lines.Length - 1));
                        _top = Math.Clamp(_spell.Top, Math.Max(0, _row - LongRows + 1), _row);
                        break;
                    case 2: _page = Page.Pockets; break;
                    case 3: _page = Page.Stock; break;
                    case 4: _page = Page.Pieces; break;
                    case 5: if (Menu(CampCommand.Status).Length > 1) _page = Page.Views; else OpenStatus(); break; // a single entry makes no strip (measured in the original)
                    case 6: OpenErrands(); break;
                    case MidoCommand: OpenCathedral(); break;
                    case 8:
                        if (Menu(CampCommand.Burroughs).Length == 0) return;
                        (_page, _burroughs) = (Page.Burroughs, First(CampCommand.Burroughs, _burroughs));
                        break;
                }
                break;
            case Page.Stock:
                if (!Menu(CampCommand.Stock)[_stock].Ready) return;
                OpenSummon(Menu(CampCommand.Stock)[_stock].Id == DeleteCommand);
                break;
            case Page.Pieces:
                if (Closet(Worn[_piece]).Length == 0) return;
                OpenCloset(Worn[_piece]);
                break;
            case Page.Gear:
                if (!Wear()) return;
                _heard(BattleMenu.Decides);
                _heard(Dresses);
                return;
            case Page.Summon:
                bool paired = _first >= 0;
                int away = Demons.Count(f => !Party.Posts.Contains(f));
                if (!Exchange()) _heard(BattleMenu.Leaves); // Flynn, whoever is already there, empty slots: plays the refusal sound (measured)
                else _heard(!paired || _dropping || Merges ? BattleMenu.Decides : Demons.Count(f => !Party.Posts.Contains(f)) > away ? GoesBack : Trades);
                return;
            case Page.Status when CanStock:
                _watched = _seat;
                (_page, _command, _stock) = (Page.Stock, Array.FindIndex(Menu(CampCommand.Main), c => c.Id == 3), 0);
                break;
            case Page.Status or Page.Deeds or Page.Foes: return;
            case Page.Grades: AcceptLevel(); break;
            case Page.Sound: AcceptTones(); break;
            case Page.Views: if (Menu(CampCommand.Status)[_view].Id == AnalyzeCommand) OpenStudy(); else OpenStatus(); break;
            case Page.Errands when !Menu(CampCommand.Quests)[_errand].Ready: return;
            case Page.Errands: OpenQuests(Menu(CampCommand.Quests)[_errand].Id == MainQuests); break;
            case Page.Quests:
                if (!AcceptQuest()) return;
                break;
            case Page.Burroughs:
                var order = Menu(CampCommand.Burroughs)[_burroughs];
                if (!order.Ready) return;
                Burrough(order.Id);
                break;
            case Page.Saves:
                if (!AcceptSlot()) return;
                break;
            case Page.Pockets:
                if (Carried(Pouch) is not { Length: > 0 } inside) break; // on an empty pocket A sounds as if it opened, and opens nothing (measured in the original)
                Fill(Page.Things, inside);
                break;
            case Page.Things when Pouch != 0: return; // relics and key items can only be looked at (0x003314C0)
            case Page.Skills or Page.Things:
                if (Picked is not { Grey: false }) { if (Picked != null) _heard(BattleMenu.Leaves); return; } // on a grayed entry the game plays the same sound as going back (0x0019C8D4)
                if (Picked.Skill?.Id == EstomaSword && _page == Page.Skills) { Trouble.Watch(Brandish(Picked)); return; }
                (_back4, _page, _leafed, _had) = ((int)_page, Page.Target, All, default);
                _seat = Neediest ?? 0;
                break;
            case Page.Target when _raises != null:
                if (Pointed is not { } low || Doubled(_seat) || !Serves(Picked, low)) { _heard(BattleMenu.Leaves); return; }
                _heard(BattleMenu.Decides);
                Raised(low);
                return;
            case Page.Target: _heard(Use() ? Dwells : BattleMenu.Leaves); return; // whoever is fine, the "Party" entries, empty slots: plays the refusal sound (measured)
        }
        _heard(BattleMenu.Decides);
    }

    /// <summary>0x0018A8C0.</summary>
    private const int Dwells = 0x17C;
    private async System.Threading.Tasks.Task Brandish(Line line)
    {
        Story.Now.Brandish();
        line.Who.Mp = Math.Max(0, line.Who.Mp - line.Who.CostOf(line.Skill));
        GD.Print($"[menu] {line.Name}: PM di {line.Who.Name} {line.Who.Mp}");
        _heard(Dwells);
        if (Teller != null)
        {
            _bears = true;
            await Teller.Announce();
            _bears = false;
        }
        int row = _row;
        _lines = Spells();
        _row = row;
    }

    public void Back()
    {
        if (_leaving != null) return;
        if (Heeded != null && Reading.Automatic) { _heard(Reading.Flip()); return; }
        if (_lectures) { Teller.Stage.Back(); return; }
        if (_bears) { Teller.Hear("ui_cancel"); return; }
        if (_rite != null || _melting >= 0) return;
        Hushes();
        if (_drop != null || _side != 0 || !Settled || _inquiry is { Busy: true, Listens: false }) return;
        if (Shines) return;
        if (Held && !_inquiry.Busy && _sorting == null && (Strip != null || _page is Page.Apps or Page.Quests)) return;
        bool quits = _page == Page.Commands && !_inquiry.Busy && _sorting == null;
        if (quits && _veiled) Rings++; else _heard(quits ? Quits : BattleMenu.Leaves); // when closing, the grid makes the sound
        if (_inquiry.Busy) { _inquiry.Back(); return; }
        if (_sorting != null) { _sorting = null; return; }
        if (BackCathedral()) return;
        if (_page == Page.Skills) _spell = (_row, _top);
        if (_page == Page.Status && !_visiting || _page == Page.Summon && _first < 0 && !Merges && _relief == null) _watched = _seat;
        switch (_page)
        {
            case Page.Commands: Visible = false; break;
            case Page.Saves when Bequeathed(false): break;
            case Page.Saves when _alone: Visible = false; break;
            case Page.Sound: LeaveTones(); break;
            case Page.Deeds: _left = Now; break;
            case Page.Saves or Page.Grades: _page = Page.Burroughs; break;
            case Page.Status when _leafed != All: _leafed = All; break;
            case Page.Status or Page.Foes when _watches: Visible = false; break;
            case Page.Status when _visiting: _page = Page.Cathedral; break;
            case Page.Study or Page.Status when Menu(CampCommand.Status).Length > 1: _page = Page.Views; break;
            case Page.Views or Page.Skills or Page.Pockets or Page.Stock or Page.Pieces or Page.Status or Page.Errands or Page.Burroughs: _page = Page.Commands; break;
            case Page.Quests: LeaveQuests(); break;
            case Page.Summon when _first >= 0: Unchoose(); break;
            case Page.Summon when Merges: Unblend(); break;
            case Page.Summon when _relief != null: Relieved(false); break;
            case Page.Summon: _page = Page.Stock; break;
            case Page.Gear: (_page, _piece, _compared) = (Page.Pieces, Array.IndexOf(Worn, _kind), -1); break;
            case Page.Things: _page = Page.Pockets; break;
            case Page.Target when _raises != null: Raised(null); break;
            case Page.Target: _page = (Page)_back4; break;
        }
    }

    private void Fill(Page page, Line[] lines) => (_page, _lines, _row, _top) = (page, lines, 0, 0);

    private bool Use()
    {
        if (Picked is not { } line) return false;
        var before = Party.Squad.ToDictionary(f => f, f => (f.Hp, f.Mp, f.Ailments));
        if (!ForAll && (Pointed == null || Doubled(_seat))) return false; // on the "Party" entries and on empty slots A does nothing (measured)
        var targets = ForAll ? Everyone() : new[] { Pointed };
        var served = targets.Where(t => Serves(line, t)).ToArray();
        bool done = line.Item != null ? Camp.Use(line.Item, targets, Party.Growth, Story.Now.AppPoints) : Camp.Cast(line.Who, line.Skill, targets);
        if (!done) return false;
        foreach (var f in served) _healed[f] = _time;
        if (line.Item is { Points: > 0 } card) Story.Now.AppPoints = Math.Min(Camp.MostPoints, Story.Now.AppPoints + card.Points);
        if (line.Item is { Lasting: false }) Story.Give(line.Item.Id, -1);
        GD.Print($"[menu] {line.Name}: {string.Join(", ", targets.Where(_healed.ContainsKey).Select(f => $"{f.Name} {before[f].Hp}->{f.Hp}"))}{(line.Who != null ? $", PM di {line.Who.Name} {line.Who.Mp}" : "")}");
        // When the item, or the MP, run out, the menu goes back to the list; otherwise it stays, and once the target is fine the cursor moves to the first one who needs it (measured in the original).
        string name = line.Name;
        var page = (Page)_back4;
        _lines = page == Page.Skills ? Spells() : Carried(Pouch);
        _row = Math.Clamp(line.Who != null ? Array.FindIndex(_lines, l => l.Who == line.Who && l.Name == name) : Array.FindIndex(_lines, l => l.Name == name), 0, Math.Max(0, _lines.Length - 1));
        _top = Math.Clamp(_top, Math.Max(0, _row - LongRows + 1), _row);
        if (Picked?.Name != name || line.Who is { } caster && (!caster.Standing || caster.Mp < caster.CostOf(line.Skill))) _page = page;
        else if (!ForAll && !Serves(Picked, Pointed)) _seat = Neediest ?? _seat;
        return true;
    }

    // The automatic player

    /// <summary>Whether it would do something for them: the others are disabled.</summary>
    private static bool Serves(Line l, Fighter t) => t != null && (l.Item != null ? Eases(l.Item, t) : l.Skill != null && Camp.Helps(l.Skill, t));
    private static bool Eases(Item item, Fighter t) => Camp.Helps(item, t, Party.Growth, Story.Now.AppPoints);
    /// <summary>The first one it is useful to, those in the field before the stock (measured).</summary>
    private int? Neediest => Picked is { } l && Enumerable.Range(0, 4 + Demons.Length).Where(s => !Doubled(s) && Serves(l, At(s))).ToArray() is { Length: > 0 } all ? all[0] : null;

    /// <summary>Whether the row is really needed: someone below three quarters, poisoned or fallen, whom it would help.</summary>
    private static bool Needed(Line l) => !l.Grey && Party.Squad.Any(t => Wants(l, t));
    private const int Venom = 1 << (int)Ailment.Poison;
    private static bool Purges(Line l, Fighter t) => t.Standing && (t.Ailments & Venom & ((l.Skill?.Cures ?? 0) | (l.Item?.Cures ?? 0))) != 0;
    private static bool Wants(Line l, Fighter t) => Purges(l, t) || t.HpPercent < 75 && Serves(l, t) && (l.Item == null || BattleRules.Helps(l.Item, t)) && (l.Skill == null || l.Skill.Heal > 0 || l.Skill.HealPercent > 0 || !t.Standing);
    /// <summary>Someone is walking poisoned, and there is something to cure it: no waiting for HP to drop.</summary>
    public bool CanPurge => Party.Squad.Any(t => Spells().Concat(Carried(0)).Any(l => !l.Grey && Purges(l, t)));
    public bool CanCure => Spells().Any(Needed) || Carried(0).Any(Needed);

    /// <summary>One press at a time, like someone who heals the party and then leaves.</summary>
    public void Aid()
    {
        if (_commands.Any(Shut)) { Obey(); return; }
        switch (_page)
        {
            case Page.Commands or Page.Pockets when !CanCure: Back(); break;
            case Page.Commands: Toward(_command, Spells().Any(Needed) ? 0 : 1, across: true); break;
            case Page.Pockets when Carried(0).Any(Needed): Toward(_pocket, 0, across: true); break;
            case Page.Skills or Page.Things when Array.FindIndex(_lines, Needed) is >= 0 and var row: Toward(_row, row, across: false); break;
            case Page.Target when Picked is { } line && Party.Squad.Where(t => Wants(line, t)).MinBy(t => t.HpPercent) is { } worst:
                int seat = SeatOf(worst), here = _seat;
                if (ForAll || seat == here) Accept();
                else if (seat / 4 != here / 4) Move(0, Math.Sign(seat / 4 - here / 4));
                else Move(Math.Sign(seat - here), 0);
                break;
            default: Back(); break;
        }
        void Toward(int now, int wanted, bool across) { if (now == wanted) Accept(); else if (across) Move(Math.Sign(wanted - now), 0); else Move(0, Math.Sign(wanted - now)); }
    }

    /// <summary>During a lesson the player does what it says: the cursor is already on the only thing enabled.</summary>
    private void Obey()
    {
        if (_page == Page.Quests && !_inquiry.Busy && !Held) Back();
        else if (_page == Page.Apps && !_inquiry.Busy && Picked is not { Grey: false }) Back();
        else Accept();
    }

    /// <summary>One press at a time, like someone who goes to Mido and takes the strongest suggestion, if the newborn is higher than the two given up.</summary>
    /// <param name="left">How many fusions are left to do; it goes down when one begins.</param>
    public void Blend(ref int left)
    {
        if (_commands.Any(Shut)) { Obey(); return; }
        if (_inquiry.Busy) { Accept(); return; }
        int mido = Array.FindIndex(Menu(CampCommand.Main), c => c.Id == MidoCommand);
        switch (_page)
        {
            case Page.Commands when left > 0 && mido >= 0 && Menu(CampCommand.Main)[mido].Ready: if (_command == mido) Accept(); else Move(Math.Sign(mido - _command), 0); break;
            case Page.Cathedral when left > 0 && Advice() is >= 0 and var best: if (_advice == best) Accept(); else Move(0, 1); break;
            case Page.Cathedral:
                if (left > 0) GD.Print($"[pilota] da Mido niente da fondere: {_advised.Length} consigli, soldi {Story.Macca}; {string.Join(", ", _advised.OrderByDescending(u => Party.Cathedral.Sheet(u.Child)?.Level).Take(4).Select(u => $"{u.First.Name} {u.First.Level} + {u.Second.Name} {u.Second.Level} = livello {Party.Cathedral.Sheet(u.Child)?.Level}, {Story.Now.PriceOf(u.First, u.Second)} soldi, {Party.Cathedral.Judge(u.Child, Story.Now.Progress)}"))}");
                left = 0; Back(); break;
            case Page.Heirs when _pool.Length == 0: left = 0; Back(); break;
            case Page.Heirs: if (_pool.Except(_heirs).Any() && _heirs.Count < SlotsNow) Arrange(); else Second(); break;
            case Page.Newborn: left--; Accept(); break;
            case Page.Born: if (_rite != null) Arrange(); else Accept(); break;
            default: Back(); break;
        }
        int Advice() => _advised.Select((u, i) => (u, i)).Where(x => Party.Cathedral.Judge(x.u.Child, Story.Now.Progress) == Refusal.None && Story.Now.PriceOf(x.u.First, x.u.Second) <= Story.Macca
            && Party.Cathedral.Sheet(x.u.Child)!.Level > Math.Max(x.u.First.Level, x.u.Second.Level)).OrderByDescending(x => Party.Cathedral.Sheet(x.u.Child)!.Level).Select(x => x.i).DefaultIfEmpty(-1).First();
    }

    // Drawing

    public override void _Process(double delta)
    {
        if (_still != null && !(Visible && _page == Page.Born)) { _still.QueueFree(); _still = null; }
        if (_hall != null && !InCathedral) { _hall.QueueFree(); _hall = null; }
        Sing();
        if (!Visible) { if (_spoken.Count > 0) { _spoken.Clear(); _foot?.QueueRedraw(); } _rowParts = Array.Empty<int>(); return; }
        int before = Now;
        _time += delta;
        Melting();
        if (_rite is { Over: true }) Unveil();
        for (int i = before; i < Now; i++) { StepLecture(); StepInquiry(); _sorting?.Step(); if (_drop != null) StepDrop(); StepMuster(); StepSheet(); StepShine(); StepLeaving(); }
        StepDeeds();
        QueueRedraw();
        _leaf.QueueRedraw();
        foreach (var cells in _cells) cells.QueueRedraw();
        _band.QueueRedraw();
        _shine?.QueueRedraw();
        _gleam?.QueueRedraw();
        _bought?.QueueRedraw();
        _above?.QueueRedraw();
        _levelGlow?.QueueRedraw();
        _levelFront?.QueueRedraw();
    }

    /// <summary>The height the panel sits at: below the money, as in the original (config/hud_layouts.txt, "menu").</summary>
    internal const int Low = 22;

    public override void _Draw()
    {
        if (_spoken.Count > 0) { _spoken.Clear(); _foot?.QueueRedraw(); }
        _taps.Clear();
        _gleams.Clear();
        _overs.Clear();
        _open = _page is Page.Status or Page.Summon or Page.Target;
        if (_lectures && _page != Page.Quests) { NoteKeys(); return; } // behind the lesson on quests the list stays
        var view = GetViewportRect().Size;
        float pixel = view.Y / 240, zoom = 0.88f * pixel;
        // The grid is behind. Where we do not place it the world stays, darker: ours, not in the original.
        if (!_veiled && !_guest && _rite == null && _hall == null && _melting < 0) DrawRect(new Rect2(Vector2.Zero, view), new Color(0, 0, 0, 0.45f));
        if (_page == Page.Quests) { DrawQuests(); return; }
        if (Paged) { DrawOpened(view, pixel); return; }
        if (_page == Page.Born) { DrawNewborn(view, pixel); return; }
        if (_page == Page.Sound) { DrawToneFoot(view, pixel); return; }
        if (_page is Page.Status or Page.Summon or Page.Target or Page.Gear or Page.Study or Page.Foes or Page.Saves)
        {
            if (_page is Page.Study or Page.Foes) DrawStudied(view, pixel); else if (_melting < 0) DrawCard(); // while the two melt together the field shows again above
            DrawSetTransform(new Vector2(4, 79.5f) * pixel, 0, new Vector2(pixel, pixel) * 0.625f);
            if (_page == Page.Gear) { DrawCloset(); DrawStockSort(); }
            else if (_page == Page.Saves)
            {
                if (_dusk && !_inquiry.Passing) Dim();
                DrawSlots();
            }
            else if (_page == Page.Study) DrawStudy();
            else if (_page == Page.Foes) DrawWindow();
            else if (_page == Page.Status && _leafed != All && At(_seat) is { } known) DrawLeaf(known);
            else { DrawSquad(); DrawStockSort(); }
            if (_page != Page.Status || _leafed != Tale) DrawHelp(); // the story text reaches down over the buttons
            DrawSetTransform(new Vector2(4, 221 - 221 * 0.7f) * pixel, 0, new Vector2(pixel, pixel) * 0.7f);
            _back.Draw(this, 0, new Rect2(0, 221, 320, 19), null, new Rect2(0, 221, 320, 19)); // the buttons are transparent, and the black of the frame is under here
            DrawKeys();
            if (_melting >= 0) { DrawSetTransform(new Vector2(4, 79.5f) * pixel, 0, new Vector2(pixel, pixel) * 0.625f); DrawMelting(); }
            if (_page == Page.Saves && _inquiry.Passing)
            {
                Dim();
                DrawSetTransform(new Vector2(4, 79.5f) * pixel, 0, new Vector2(pixel, pixel) * 0.625f);
                DrawBand();
            }
            if (_leaving is { Dark: > 0 and var dark }) { DrawSetTransform(Vector2.Zero, 0, Vector2.One); DrawRect(new Rect2(Vector2.Zero, view), new Color(0, 0, 0, dark)); }
            return;
        }
        _tilesAt = (new Vector2(view.X / 2 - 160 * zoom, Low * pixel), zoom);
        DrawSetTransform(_tilesAt.At, 0, new Vector2(zoom, zoom));
        _back.Draw(this, 0, new Rect2(0, 0, 320, 240), null, new Rect2(0, 0, 320, 240));
        if (OfCathedral(_page)) DrawCathedral();
        else if (_page == Page.Deeds) DrawDeeds();
        else if (_page == Page.Grades) { }
        else if (_page is Page.Skills or Page.Things) DrawList();
        else DrawSquad();
        if (_page == Page.Pieces) DrawWorn();
        if (Strip is var (commands, chosen)) DrawStrip(commands, chosen);
        DrawStockSort();
        if (_page != Page.Deeds) DrawHelp();
        DrawKeys();
    }

    /// <summary>Half light on everything already there (0x002155A4, black veil at 0.5).</summary>
    private void Dim()
    {
        var before = GetViewportRect().Size;
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        DrawRect(new Rect2(Vector2.Zero, before), new Color(0, 0, 0, 0.5f));
        float pixel = before.Y / 240;
        DrawSetTransform(new Vector2(4, 79.5f) * pixel, 0, new Vector2(pixel, pixel) * 0.625f);
    }

    /// <summary>Which game step we are at since the menu was opened: the beats (<see cref="Beats"/>) count these.</summary>
    private int Now => (int)Clock;
    /// <summary>The steps, with the fraction still missing to the next one: only for drawing (<see cref="Fluent"/>).</summary>
    private double Clock => _time * 30;

    /// <summary>The command strip, if this page has one, and which command is chosen.</summary>
    private (Entry[] Commands, int Chosen)? Strip => _page switch
    {
        Page.Commands => (Menu(CampCommand.Main), _command), Page.Pockets => (Menu(CampCommand.Pockets), _pocket), Page.Stock => (Menu(CampCommand.Stock), _stock),
        Page.Views => (Menu(CampCommand.Status), _view), Page.Errands => (Menu(CampCommand.Quests), _errand), Page.Burroughs => (Menu(CampCommand.Burroughs), _burroughs), Page.Pieces => (Pieces, _piece),
        Page.Cathedral => (Menu(CampCommand.Mido), _advice < 0 ? _mido : -1), Page.Fuse => (Menu(CampCommand.Fusion), _advice < 0 ? _fuse : -1), Page.Tome => (Menu(CampCommand.Compendium), _advice < 0 ? _tome : -1), _ => null,
    };

    /// <summary>The help text of Summon comes from PartyPanelHelp, that of Status is the line on states and the normal attack.</summary>
    private string Help => (Stacked || Rack != null) && _sorting != null ? _sort.HelpOf(_sorting) : Paged ? LeafHelp : (OfCathedral(_page) || _page == Page.Study) && CathedralHelp is { } said ? said : Strip is var (commands, chosen) && chosen >= 0 ? commands[chosen].Help
        : _page == Page.Grades ? LevelHelp : _page == Page.Saves ? SlotHelp : _page == Page.Sound ? ToneHelp
        : _dropping && _page == Page.Summon ? LeafHelp ?? _hints.ElementAtOrDefault(Dropped)
        : Merges ? _hints.ElementAtOrDefault(FirstOfTwo + _blend.Count)
        : _page == Page.Foes ? FacedHelp : _page == Page.Status ? At(_seat) == null ? _hints.ElementAtOrDefault(_watches ? NoneThere : NoneWatched) : LeafHelp : _page == Page.Summon ? At(_seat) is { } f ? SkillBook.StateOf(f) : _hints.ElementAtOrDefault(_himself ? 1 : 0)
        : _page == Page.Quests ? QuestHelp : Picked?.Help;

    private void DrawHelp()
    {
        _keys.Draw(this, 0, new Rect2(4, 190, 312, 30));
        _keys.Draw(this, 1, Vector2.Zero);
        var (said, at) = (Help ?? "", _keys.Place(29).Position);
        _text.Draw(this, said, at, Ink);
        // The help line saying registration is free is the only one with an asterisk, and from there on it is red (measured in the original; function not found, searched among the comparisons with 0x2A)
        if (said.IndexOf('*') is >= 0 and var star && said.LastIndexOf('\n', star) + 1 is var line)
            _text.Draw(this, said[star..], at + new Vector2(_text.Width(said[line..star]), said[..line].Count(c => c == '\n') * _text.LineHeight), Red);
    }
    private static readonly Color Red = new(0x9B0004FF);

    /// <summary>The letter of a button that does something here; the screen tour checks that this is true.</summary>
    private void Letter(int part, Vector2 at)
    {
        _worded[part switch { 15 => 0, 16 => 1, 14 => 2, 13 => 3, 12 => 4, _ => 5 }] = true;
        Key(part, at);
    }

    /// <summary>The parts of the current buttons, each with its place from L to A.</summary>
    private readonly List<(int Place, int Part, Rect2 To, Color? Paint)> _laidKeys = new();
    private int[] _rowParts = Array.Empty<int>();
    private int _rowSince, _placing;
    private void Key(int part, Vector2 at) => _laidKeys.Add((_placing, part, new Rect2(at + _keys.Place(part).Position, _keys.Place(part).Size), null));
    private void Key(int part, Rect2 to, Color? paint = null) => _laidKeys.Add((_placing, part, to, paint));

    private void NoteKeys()
    {
        _laidKeys.Clear();
        _spoken.Clear();
        SetKeys();
        var parts = _laidKeys.Select(k => k.Part).Concat(_spoken.Select(k => k.Word)).ToArray();
        if (!_rowParts.SequenceEqual(parts)) (_rowParts, _rowSince) = (parts, Now);
        _foot?.QueueRedraw();
    }

    /// <summary>"Run Search" is three buttons wide and "Change Skill" two: touching any of them works.</summary>
    private Rect2 KeyBox(int i)
    {
        int first = i == 2 && _page == Page.Search ? 0 : i == 3 && _page == Page.Newborn && _leafed == Lore ? 2 : i;
        var box = new Rect2(_keys.Place(17 + first).Position, _keys.Laid(3).Size);
        return box.Merge(new Rect2(_keys.Place(17 + i).Position, _keys.Laid(3).Size));
    }

    /// <summary>
    /// The six buttons at the bottom. When they change they all come in again, the empty ones too, one per step from L to A (<see cref="Beats.Keyed"/>, 0x002B8B78 and 0x001C0B38). In the game
    /// what counts is the row of ButtonHelpTable; here it is the parts: two screens with the same buttons do not make them come in again.
    /// </summary>
    private void DrawKeys()
    {
        if (_melting < 0) NoteKeys();
        for (int i = 0; i < 6; i++) if (_worded[i] && !_spoken.Any(s => s.Place == i)) Tappable(Touchable.Key, i, KeyBox(i));
        foreach (var (place, part, to, paint) in _laidKeys)
        {
            var (low, seen) = _leaving != null ? Beats.Dropped(_leaving.Drops(place)) : Fluent.Of(k => Beats.Keyed(k), Clock - _rowSince - place);
            if (seen > 0) _keys.Draw(this, part, to with { Position = to.Position + new Vector2(0, low) }, new Color(1, 1, 1, seen), paint: paint);
        }
    }

    /// <summary>The captions under a line of dialogue and under a question, from L to A: Auto, MW Off, Skip and Next, which work as in events; MW Off, Cancel and OK (rows 0x9E, 0x9B and 0x9D, 0x001150FC).</summary>
    private int SpokenWord(int key)
    {
        if (!_lectures && _inquiry.Passing) return 0;
        if (!_lectures && !_inquiry.Busy) return key == 5 && _drop != null ? OnwardWord : 0; // ABANDONED: row 0x1A
        if (_tells) return key switch { 1 => WindowWord, 4 => 24, 5 => 23, _ => 0 };
        var stage = _lectures ? Teller.Stage : _inquiry.Stage;
        if (stage.Choice is { } choice) return key switch { 1 => WindowWord, 4 when !_lectures || choice.Backs => CancelWord, 5 => 23, _ => 0 };
        return stage.Message == null ? 0 : key switch { 0 when !_posed || _lectures => AutoWord, 1 => WindowWord, 3 => ScrollWord, 5 when stage.Message.Page.Speaker == "" => OnwardWord, _ => 0 }; // the window of a named speaker is narrower: "Next" would stick out of it
    }
    /// <summary>The buttons that work under a line of dialogue sit on the window, which covers the strip: letter and caption, without boxes, as in the original on a single screen (`hints` in config/hud_layouts.txt).</summary>
    private readonly List<(int Place, int Letter, int Word)> _spoken = new();
    private Node2D _foot;
    private bool Awaits => !_lectures && !Reading.Automatic && _inquiry.Stage is { Message: { Written: true, Leaves: false, Asked: false }, Choice: null };
    private void DrawSpoken()
    {
        if (_window != null) _window.Hinted = _spoken.Any(s => s.Word == OnwardWord) && !_lectures;
        if (_spoken.Count == 0 || (_lectures ? Teller.Hides : _window is { Hides: true })) return;
        var view = GetViewportRect().Size;
        float pixel = view.Y / 240;
        // The band goes from edge to edge, the window of a named speaker is as wide as the game screen: on a wider screen the buttons stay with it, otherwise FFWD ends up under its A.
        bool named = (_lectures ? Teller.Stage : _inquiry.Stage).Message is { Page.Speaker: not "" };
        _foot.DrawSetTransform(new Vector2(view.X - 258 * pixel - (named ? Math.Max(0, (view.X - 400 * pixel) / 2) : 0), (221 - 221 * 0.8f) * pixel), 0, new Vector2(pixel, pixel) * 0.8f);
        foreach (var (place, letter, word) in _spoken)
        {
            var (low, seen) = Fluent.Of(k => Beats.Keyed(k), Clock - _rowSince - place);
            if (seen <= 0) continue;
            var at = _keys.Place(17 + place).Position + new Vector2(0, low);
            if (word != OnwardWord || Awaits) // the A appears when it is possible to move on, in place of the window's own
            {
                _keys.Draw(_foot, place < 2 ? 9 : 5, at, new Color(1, 1, 1, seen));
                _keys.Draw(_foot, letter, at, new Color(1, 1, 1, seen));
            }
            _keys.Draw(_foot, word, at, new Color(1, 1, 1, seen));
        }
    }
    private const int AutoWord = 27, WindowWord = 102, ScrollWord = 125, OnwardWord = 69;

    private void SetKeys()
    {
        Array.Clear(_worded);
        for (int i = 0; i < 6; i++)
        {
            _placing = i;
            var at = _keys.Place(17 + i).Position;
            if (i < 3 && _page == Page.Search && !Occupied)
            {
                // "Run Search" is three buttons wide, and yellow: the color is measured in the original, where a light passes over it.
                if (i > 0) continue;
                foreach (int k in new[] { 78, 79, 80 }) Key(k, new Rect2(at + _keys.Laid(k).Position, _keys.Laid(k).Size), new Color(1, 0.93f, 0.35f));
                foreach (int k in new[] { 81, 82, 83 }) Key(k, new Rect2(at + _keys.Laid(k).Position, _keys.Laid(k).Size));
                _worded[2] = true;
                foreach (int k in new[] { 5, 14 }) Key(k, at + new Vector2(_keys.Laid(87).Position.X, 0));
                Key(RunWord, at);
                continue;
            }
            if (i is 2 or 3 && _page == Page.Newborn && _ready && _leafed == Lore && !Occupied)
            {
                // "Change Skill" is two buttons wide, yellow like "Run Search".
                if (i == 3) continue;
                foreach (int k in new[] { 129, 130, 131 }) Key(k, new Rect2(at + _keys.Laid(k).Position, _keys.Laid(k).Size), new Color(1, 0.93f, 0.35f));
                foreach (int k in new[] { 108, 109, 110 }) Key(k, new Rect2(at + _keys.Laid(k).Position, _keys.Laid(k).Size));
                _worded[3] = true;
                foreach (int k in new[] { 5, 13, ChangeWord }) Key(k, at);
                continue;
            }
            var box = new Rect2(at, _keys.Laid(3).Size);
            Key(2, box);
            Key(3, box);
            if (SpokenWord(i) is not 0 and var said)
            {
                _spoken.Add((i, i switch { 0 => 15, 1 => 16, 3 => 13, 4 => 12, _ => 11 }, said));
                if (i >= 4) _worded[i] = true; // L, R and X are heard by the reader, not by the menu: the screen tour does not try them
                continue;
            }
            // Only the buttons that do something here: L and R change equipment type, B goes back, A chooses.
            if (i < 2 && _page == Page.Gear && _sorting == null && Beside(i == 0 ? -1 : 1) is var kind && kind != _kind)
            {
                Key(9, at);
                Letter(i == 0 ? 15 : 16, at);
                Key(KeyWords[Array.IndexOf(Kinds, kind)], at);
            }
            if (i < 2 && Faced != null && _sorting == null && !Occupied)
            {
                Key(9, at);
                Letter(i == 0 ? 15 : 16, at);
                Key(_page == Page.Skills && _leafed == All ? HaveWord : WordOf(Turned(i == 0 ? -1 : 1)), at);
            }
            if (i is 2 or 3 && _page == Page.Heirs)
            {
                Key(5, at);
                Letter(i == 2 ? 14 : 13, at);
                Key(i == 2 ? NextWord : RecommendWord, at);
            }
            if (i == 2 && _page == Page.Gear && _sorting == null)
            {
                Key(5, at);
                Letter(14, at);
                Key(CurrentWord, at);
            }
            if ((_page == Page.Quests ? QuestWord(i) : _page is Page.Search or Page.Sound && i == 3 && !Occupied ? ResetWord : Rewrites && i == 2 ? _old ? NewWord : OldWord : i == 2 && Zooms ? _shrunk ? ZoomIn : ZoomOut : i == 2 && _page is Page.Results or Page.Specials && !Occupied && _sorting == null ? SwitchWord
                : Rewrites && i == 3 && !Paged ? AllWord : (Sortable && !Paged || Traced || Stacked || Rack != null && !Paged) && !Occupied && _sort != null && i == 3 && _sorting == null ? SortWord : 0) is not 0 and var word)
            {
                if (i < 2) Key(9, at);
                else Key(5, at);
                Letter(i switch { 0 => 15, 1 => 16, 2 => 14, 3 => 13, _ => 11 }, at);
                Key(word, at);
            }
            if (i < 4 || i == 5 && !((Traced || Stacked) && _sorting != null) && (_page == Page.Status && !CanStock || _page is Page.Foes or Page.Deeds || _page == Page.Study && _sorting == null || _page == Page.Quests || Paged && _page != Page.Newborn || _page == Page.Things && Pouch != 0 && _sorting == null) || Occupied) continue;
            Key(5, at);
            Letter(i == 4 ? 12 : 11, at);
            Key((i, _page) switch { (4, Page.Newborn) when _leafed == Lore => CancelWord, (4, _) => 24, (5, _) when _sorting != null => 23, (_, Page.Status) => StockWord, (_, Page.Newborn) => FusionWord, (_, Page.Apps) => BuyWord, (_, Page.Book) when !_registering => SummonWord, _ => 23 }, at);
        }
    }

    private void DrawStrip(Entry[] commands, int chosen)
    {
        _menu.Draw(this, StripBack, Vector2.Zero);
        _menu.Draw(this, StripEdge, Vector2.Zero);
        // Two rows of places, of eight and of seven: with an even number of commands it is the row of eight.
        var (plain, bright, places) = commands.Length % 2 == 0 ? (FirstOfEight, FirstOfEightLit, 8) : (FirstOfSeven, FirstOfSevenLit, 7);
        int first = (places - commands.Length) / 2;
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < commands.Length; i++)
            {
                bool lit = i == chosen;
                if (lit != (pass == 1)) continue;
                var at = _menu.Place((lit ? bright : plain) + first + i).Position;
                var tint = new Color(1, 1, 1, commands[i].Ready ? 1 : 0.5f); // the button stays as it is (measured in the original)
                Tappable(Touchable.Strip, i, new Rect2(at + _menu.Laid(Button).Position, _menu.Laid(Button).Size));
                if (lit) at.Y -= Fluent.Of(Beats.Lift, Clock);
                float glow = lit ? 1 + Fluent.Of(Beats.Lit, Clock) : 1;
                _menu.Draw(this, lit ? ButtonLit : Button, at, new Color(glow, glow, glow));
                bool apart = commands[i].Look >= FusionLook;
                _menu.Draw(this, apart ? commands[i].Look + (lit ? 1 : 0) : (lit ? IconLit : Icon) + commands[i].Look, at, tint);
                _menu.Draw(this, apart ? commands[i].Look + (lit ? 3 : 2) : (lit ? LabelLit : Label) + commands[i].Look, at, tint);
            }
    }

    private void ListPaper()
    {
        _menu.Draw(this, ListBack, Vector2.Zero);
        _menu.Draw(this, ListEdge, Vector2.Zero);
        for (int i = 0; i < RowsShown; i++) { _menu.Draw(this, Rules + i, Vector2.Zero); _menu.Draw(this, RuleShades + i, Vector2.Zero); }
    }

    /// <summary>With buttons, the bar and arrows stay white, and both arrows are there even at an end (seen in the original); the green ones, 335, 336 and 339, are for touch users.</summary>
    private void ListSlider(int many, int shown = RowsShown)
    {
        if (many > shown) Track(337, 333, many, shown);
    }

    /// <summary>App, Analyze and the compendium have the orange band with the column names; the scroll bar starts lower, and is there even if all the rows fit (seen in the original).</summary>
    private void Headed(int many)
    {
        for (int k = 309; k <= 312; k++) _menu.Draw(this, k, Vector2.Zero);
        Track(671, 667, many, RowsShown);
    }

    private void Track(int bed, int arrows, int many, int shown)
    {
        _menu.Draw(this, bed, Vector2.Zero);
        var track = _menu.Place(bed + 1);
        float part = track.Size.Y * Math.Min(shown, many) / Math.Max(many, 1);
        _menu.Draw(this, bed + 1, new Rect2(track.Position + new Vector2(0, (track.Size.Y - part) * _top / Math.Max(many - shown, 1)), track.Size.X, part));
        _menu.Draw(this, arrows, Vector2.Zero);
        _menu.Draw(this, arrows + 1, Vector2.Zero);
    }

    private void DrawList()
    {
        bool spells = _page == Page.Skills;
        ListPaper();
        _menu.Draw(this, 307, Vector2.Zero);
        _menu.Draw(this, 308, Vector2.Zero);
        _menu.Draw(this, spells ? ListSkill : ListThings + Pouch, new Vector2(9, 0));
        ListSlider(_lines.Length, LongRows);
        // Each list has its own places: those of the normal row and those of the chosen row, which is taller.
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < LongRows && _top + i < _lines.Length; i++)
            {
                bool lit = _top + i == _row && _sorting == null; // with the sort criteria in front no row is chosen (seen in the original)
                if (lit != (pass == 1)) continue;
                var line = _lines[_top + i];
                var at = _menu.Place((lit ? LitRows : Rows) + i).Position;
                Tappable(Touchable.Line, _top + i, _menu.Place(Rows + i));
                if (lit) DrawLit(at);
                else for (int part = 0; part < 3; part++) _menu.Draw(this, (spells ? 367 : 417) + part, at); // the number box
                var ink = line.Grey ? Grey : lit ? Colors.White : Ink;
                if (spells) DrawFace(line.Who, at + _menu.Place(lit ? 380 : 371).Position);
                if (lit) _menu.Draw(this, spells ? 378 : 426, at);
                if (line.Sign >= 0) _icons.Draw(this, line.Sign, at + _menu.Place(spells ? lit ? 381 : 372 : lit ? 427 : 420).Position);
                if (spells) SkillBook.Grade(this, _icons, _numbers, line.Who, line.Skill?.Id ?? 0, at + _menu.Place(lit ? 381 : 372).Position);
                (lit ? _text : _small).Draw(this, line.Name, at + _menu.Place(spells ? lit ? 382 : 373 : lit ? 428 : 421).Position, ink);
                if (spells) _menu.Draw(this, lit ? 379 : 370, at);
                int digits = spells ? lit ? 383 : 374 : lit ? 429 : 422;
                for (int v = line.Number, k = 0; k < 3 && (k == 0 || v > 0); k++, v /= 10) _numbers.Draw(this, v % 10, at + _menu.Place(digits + k).Position);
                if (!spells) _numbers.Draw(this, Cross, at + _menu.Place(digits + 3).Position);
            }
    }

    /// <summary>The background of the chosen row, with the light running under it.</summary>
    private void DrawLit(Vector2 at)
    {
        foreach (int k in new[] { 349, 347, 348, 350, 351 }) _menu.Draw(this, k, k == 349 ? new Rect2(at + new Vector2(16, 0), 266, 30) : new Rect2(at + _menu.Laid(k).Position, _menu.Laid(k).Size));
        _menu.DrawShine(this, 353, 351, at, Fluent.Of(Beats.Shine, Clock, 60));
    }

    /// <summary>The face takes the tint of the ailment it has, or of all of them in turn (0x0028DE84).</summary>
    private void DrawFace(Fighter f, Vector2 at, float seen = 1) => DrawFace(f.Hero, f.Demon, true, at, BattleMenu.TintOf(f, Now) with { A = seen });

    // The ailment mark covers "Lv." (0x0033C3F0, clip 18, or 80 in the small box): with two or more they rotate, twenty steps still and four in which one leaves to the left and the next comes in.
    private const int SignPlace = 18, SmallSign = 80, SignStep = 13, SignStill = 20, SignTurn = 24;
    private void DrawSign(Fighter f, Vector2 at, int place, Color? tint = null)
    {
        var states = BattleMenu.StatesOf(f).ToArray();
        if (states.Length == 0) return;
        int now = SmirkMark.Shift(Now, states.Length), gone = states.Length < 2 ? 0 : 3 * Math.Max(0, Now % SignTurn - SignStill);
        var room = _panel.Laid(place);
        void One(int state, int left)
        {
            var full = _icons.Laid(Ails[states[state]]);
            var spot = new Rect2(at + room.Position + full.Position + new Vector2(left, 0), full.Size);
            var seen = left == 0 ? spot : spot.Intersection(new Rect2(at + room.Position, room.Size));
            if (seen.Size.X > 0) _icons.Draw(this, Ails[states[state]], seen, tint, new Rect2(seen.Position - spot.Position, seen.Size));
        }
        One(now, -gone);
        if (Now % SignTurn > SignStill - 1 && states.Length > 1) One((now + 1) % states.Length, SignStep - gone);
    }

    private void DrawFace(bool hero, int demon, bool standing, Vector2 at, Color? tint = null)
    {
        // 32x16 each, sixteen per row, by picture number; from 512 on in the second sheet. Flynn has his own.
        if (!hero) DrawPicture(Party.PictureOf(demon), at, standing ? tint : new Color(0.5f, 0.5f, 0.5f, tint?.A ?? 1));
        else _faces.Draw(this, 1, new Rect2(at, 32, 16), standing ? tint : new Color(0.5f, 0.5f, 0.5f, tint?.A ?? 1), new Rect2(0, 0, 32, 16));
    }

    private void DrawPicture(int picture, Vector2 at, Color? tint = null) => _faces.Draw(this, picture < 512 ? 0 : 3, new Rect2(at, 32, 16), tint, new Rect2(picture % 16 * 32, picture % 512 / 16 * 16, 32, 16));

    private void DrawStockSort() { if ((Stacked || Rack != null) && _sorting != null) _sort.Draw(this, _sorting, _keys.Place(0).Position.Y); }

    private static readonly Color SeatGrey = new Color(0x787878FF) * 0.7058824f, SeatGreen = new(0x72E027FF);
    /// <summary>The background of a seat is added to what is under it: gray, or green if it is under the cursor or chosen, even if it is empty (0x0025205C, clips 0 and 1).</summary>
    private void DrawSeat(Vector2 at, bool lit, float force)
    {
        DrawGround(new Rect2(at, 77, 39));
        DrawRect(new Rect2(at, 77, 39), Upscale.Summed(lit ? SeatGreen : SeatGrey, force));
    }

    /// <summary>Where the world shows behind (<see cref="_open"/>), under each seat goes its piece of the lower screen's gray background: added to the world the seat would turn white. Ours, not in the original, for the single screen.</summary>
    private void DrawGround(Rect2 where) { if (_open) _back.Draw(this, 0, where, null, where); }
    private bool _open;

    /// <param name="force">Half for whoever cannot be chosen: it applies to each part, one by one (0x00212594).</param>
    private void DrawMember(Fighter f, Vector2 at, bool aimed, bool chosen, bool doubled, bool fuses = false, float force = 1)
    {
        var tint = new Color(1, 1, 1, force);
        DrawSeat(at, aimed || chosen, force);
        _panel.Draw(this, Frame, at, tint);
        var name = _panel.Place(NamePlace);
        _names.Draw(this, f.Name, at + name.Position + new Vector2(Math.Max(0, (name.Size.X - _names.Width(f.Name)) / 2), 0), (f.Fallen ? Worse : Colors.White) * tint); // red only for whoever is down (0x00252300)
        _panel.Draw(this, 3, at, tint);
        for (int v = f.Level, k = 0; k < 2 && v > 0; k++, v /= 10) _numbers.Draw(this, v % 10, at + _panel.Place(Level + k).Position, tint);
        DrawFace(f, at + _panel.Place(Face).Position, doubled ? 0.32f * force : force); // 0x002521CC
        if (doubled || fuses)
        {
            _panel.Draw(this, fuses ? Fuses : 12, at, tint); // "Party"
            if (aimed && _melting < 0) _panel.Draw(this, Cursor, at, new Color(1, 1, 1, Fluent.Of(Beats.Seat, Clock)));
            return;
        }
        _panel.Draw(this, 4, at, tint);
        // Before confirming, the bars show how it will go: in green how much comes back, in orange how much it costs.
        var (gain, cost) = Forecast(f, aimed);
        Bar(at, f.Low(Math.Min(f.MaxHp, f.Hp + gain)) ? 7 : 5, 8, f.Hp, Math.Min(f.MaxHp, f.Hp + gain), f.MaxHp, tint);
        Bar(at, 9, 10, Math.Max(0, f.Mp - cost), f.Mp, f.MaxMp, tint);
        Number(f.Hp, HpDigits, 4, at, (StatusSheet.InkOf(f) ?? Colors.White) * tint);
        Number(f.Mp, MpDigits, 4, at, tint);
        DrawSign(f, at, SignPlace, tint);
        if (_healed.TryGetValue(f, out double when) && _time - when < 0.6) DrawRect(new Rect2(at, 77, 39), new Color(0.3f, 0.9f, 1, (float)(0.6 - (_time - when)))); // the color is the original's, the duration by eye
        if (aimed && _melting < 0) _panel.Draw(this, Cursor, at, new Color(1, 1, 1, Fluent.Of(Beats.Seat, Clock)));
    }

    /// <summary>How much HP comes back and how much MP it costs, for whoever is under the cursor.</summary>
    private (int Gain, int Cost) Forecast(Fighter f, bool aimed) =>
        (aimed && _page == Page.Target && Picked is { } p ? p.Item != null && p.Skill == null ? Camp.Worth(p.Item, f) : p.Skill != null && Camp.Helps(p.Skill, f) ? Camp.Worth(p.Who ?? f, p.Skill, f) : 0 : 0,
        _page == Page.Target && Picked is { Item: null, Skill: { } s, Who: { } who } && who == f ? f.CostOf(s) : 0);

    private void Number(int value, int firstPlace, int places, Vector2 at, Color? tint)
    {
        for (int i = 0; i < places; i++, value /= 10)
        {
            _numbers.Draw(this, Framed + value % 10, at + _panel.Place(firstPlace + i).Position, tint);
            if (value < 10) return;
        }
    }
}
