using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>What the counter knows about the buyer.</summary>
public interface ICustomer
{
    int Macca { get; set; }
    /// <summary>How many one has, including the one worn.</summary>
    int Have(int item);
    bool Wears(int item);
    void Give(int item, int many);
    void Wear(int item);
    /// <summary>Everything one has, in number order, worn clothes included.</summary>
    IEnumerable<int> Owned { get; }
    /// <summary>The goods already seen in a shop.</summary>
    ISet<int> Seen { get; }
    /// <summary>How each list was sorted last time: see <see cref="SortMenu"/>.</summary>
    IDictionary<int, int> Sorts { get; }
}

/// <summary>A row of the list.</summary>
/// <param name="Most">How many can be taken or given now: with zero the row is grey.</param>
public sealed record Shelf(Worth What, int Price, int Have, int Most, bool Worn, bool New = false, bool Sale = false);

/// <summary>
/// A shop (shopMain.cpp, from 0x003A18B8 to 0x003A604C): the greeting, what you want, the list, how many, the confirmation. The relics are taken and paid for
/// by whoever is at the counter as soon as you walk in (0x003A2E64). The sentences are those of the shop's texts, with the numbers that shop.bf says.
/// </summary>
public sealed class Counter
{
    public enum Phases { Rising, Admiring, Appraising, Paying, Greeting, Choosing, Sorting, Browsing, Arranging, Counting, Confirming, Thanking, Fitting, Leaving, Parting, Darkening, Gone }

    /// <summary>The texts: rows of shop_*.mbm, those of shop.bf.</summary>
    public const int Admires = 23, Values = 24, Greets = 25, Returns = 26, Parts = 27, BuyAsks = 28, SellAsks = 29, Thanks = 30, WearAsks = 31, SellShows = 32, BuyShows = 33, SaleGreets = 34, YesNo = 55;
    /// <summary>The menu entries: rows of table 0 of ShopTable.</summary>
    private const int Weapons = 0, Armor = 1, Goods = 2, Selling = 3;
    private static readonly (int Label, GearKind Kind)[] Kinds =
        { (4, GearKind.Sword), (5, GearKind.Gun), (6, GearKind.Bullets), (7, GearKind.Head), (8, GearKind.Body), (9, GearKind.Legs), (10, GearKind.Accessory) };
    /// <summary>From black and toward black, in steps: like the other rooms of the town.</summary>
    public const int Fades = 10;
    /// <summary>The maximum at a time (0x00230DB0).</summary>
    private const int AtOnce = 99;

    private readonly EventStage _stage;
    private readonly IReadOnlyDictionary<int, Worth> _worth;
    private readonly IReadOnlyDictionary<int, DialoguePage[]> _words;
    private readonly string[] _labels;
    private readonly ICustomer _who;
    private readonly Ware[] _wares;
    private readonly HashSet<int> _new;
    private readonly int _dear;
    private int _steps, _main, _kind;
    // The goods of each kind, in the order they were put in: on opening the shop, that of the table.
    private readonly Dictionary<int, int> _at = new();
    private readonly Dictionary<int, Worth[]> _lists = new();
    private const int ToSell = -1, SortSlot = 12;
    private int Drawer => Sells ? ToSell : (int)(Kind ?? 0);
    private Action? _then;
    private int[] _voices = Array.Empty<int>();
    private (int Label, GearKind Kind)[] _kinds = Array.Empty<(int, GearKind)>();

    public Shop Shop { get; }
    /// <summary>The shop's name: it comes in on opening (0x003A10F4), and nothing removes it.</summary>
    public TitleBar Title { get; } = new();
    public Phases Phase { get; private set; } = Phases.Rising;
    public float Dark { get; private set; } = 1;
    public Shelf[] Rows { get; private set; } = Array.Empty<Shelf>();
    /// <summary>When buying, each kind keeps its row until you leave; when selling you start again from the first.</summary>
    public int Row { get => _at.GetValueOrDefault(Drawer); private set => _at[Drawer] = value; }
    public int Count { get; private set; }
    public bool Sells { get; private set; }
    /// <summary>The tab of what is being sold: everything, weapons, protections, usable items.</summary>
    public int Tab { get; private set; }
    public const int Tabs = 4;
    /// <summary>The kinds that are bought here, in the order L and R cycle them; with fewer than two there is no cycling.</summary>
    public IReadOnlyList<GearKind> Shelves => _kinds.Select(k => k.Kind).ToArray();
    /// <summary>What is in the list; null if items, or everything.</summary>
    public GearKind? Kind { get; private set; }
    public Shelf? Picked => Row < Rows.Length ? Rows[Row] : null;
    public bool Listing => Phase is Phases.Browsing or Phases.Arranging or Phases.Counting or Phases.Confirming or Phases.Fitting or Phases.Thanking or Phases.Appraising or Phases.Leaving;
    /// <summary>By how much the money will change: in red if it goes down, in green if it goes up.</summary>
    public int Total => _owed != 0 ? _owed : Phase == Phases.Appraising ? Rows.Sum(r => r.Price * r.Have) : Phase is Phases.Counting or Phases.Confirming && Picked is { } p ? p.Price * Count * (Sells ? 1 : -1) : 0;

    /// <summary>The money as it reads: when paying, the total flows into it a tenth per step (measured).</summary>
    public int Macca => _who.Macca - _owed;
    private const int Counts = 10;
    private int _owed, _share, _pours;
    private void Pay(int much) => (_who.Macca, _owed, _share, _pours) = (_who.Macca + much, much, much / Counts, Counts);

    /// <summary>Flynn's card, only in front of weapons and clothes to be bought.</summary>
    public FittingRoom? Room { get; private set; }
    /// <summary>Y: what is being worn.</summary>
    public bool Compare() { if (Phase != Phases.Browsing || Room is not { Leaves: false } room) return false; room.Toggle(); return true; }
    /// <summary>Whether what has been bought can be put on right away: it is asked after the thanks (seen in the original).</summary>
    private bool _fits;
    /// <summary>The owned count is updated once the thanks are already written, this many steps after the yes (measured).</summary>
    private const int Tallies = 27;

    private readonly IReadOnlyDictionary<int, TreasureLot> _sacks;
    private readonly Func<int, int> _upTo, _percent;
    /// <summary>Whether any of what there is is on sale: whoever is at the counter says so too (0x003A3714).</summary>
    public bool OnSale { get; }

    /// <param name="sacks">What is in the relic bags.</param>
    /// <param name="upTo">A random number from 0 to the given one, inclusive.</param>
    /// <param name="percent">How much is paid, out of a hundred, for a department (<see cref="SaleRow.Shelf"/>).</param>
    /// <param name="difficulty">On the third one everything costs triple (0x00230A34).</param>
    public Counter(Shop shop, EventStage stage, IReadOnlyDictionary<int, Worth> worth, IReadOnlyDictionary<int, DialoguePage[]> words, string[] labels, ICustomer who,
        Func<int, bool> flag, Func<int, bool> finished, int difficulty = 0, IReadOnlyDictionary<int, TreasureLot>? sacks = null, Func<int, int>? upTo = null, Func<int, int>? percent = null)
    {
        (_sacks, _upTo, _percent) = (sacks ?? new Dictionary<int, TreasureLot>(), upTo ?? (_ => 0), percent ?? (_ => 100));
        (Shop, _stage, _worth, _words, _labels, _who) = (shop, stage, worth, words, labels, who);
        _dear = difficulty == 2 ? 3 : 1;
        Title.Enter();
        _wares = shop.Wares.Where(w => w.Offered(flag, finished) && worth.ContainsKey(w.Item)).ToArray();
        // On opening they are all marked as seen, even in the lists that are not looked at: NEW lasts one visit (0x003A6340).
        _new = _wares.Where(w => w.Arrives && !who.Seen.Contains(w.Item)).Select(w => w.Item).ToHashSet();
        who.Seen.UnionWith(_new);
        OnSale = _wares.Any(w => Percent(worth[w.Item]) != 100);
    }

    private void Turn(Phases to) => (Phase, _steps) = (to, 0);

    private void Say(int line, Phases then, bool stays)
    {
        var pages = _words.GetValueOrDefault(line) ?? new[] { new DialoguePage("", "", 0) };
        string item = Picked?.What.Name ?? "", many = $"{Count}", price = $"{Math.Abs(Total)}";
        int? who = Shop.Look.Keeper is not 0 and var keeper ? keeper : null; // the window's tip points toward whoever is at the counter
        _stage.Tell(pages.Select(p => p.Put("{item}", item).Put("{many}", many).Put("{price}", price) with { Person = p.Person ?? who }).ToArray(), stays);
        Turn(then);
    }

    /// <summary>The answer has been given, and the window with the entries is leaving: whoever is at the counter reacts only afterwards (seen in the original).</summary>
    public bool Answered => _then != null;
    private bool Take(StageChoice choice, Action then) { if (choice.Take()) _then = then; return Answered; }
    private bool Quit(Action then) { if (_stage.Choice is not { } c || c.Quit()) _then = then; return Answered; }

    /// <summary>The department of a ware (0x003A49A0): bullets never go on sale.</summary>
    private int Percent(Worth w) => w.Family switch { 1 => _percent(0), >= (int)GearKind.Sword and <= (int)GearKind.Accessory => _percent(w.Family - (int)GearKind.Sword), _ => 100 };

    /// <summary>The counter's entries. Coming back to them from the kinds, without having gone through a list, whoever is at the counter stays silent (seen in the original).</summary>
    private void Main(int? says)
    {
        if (says == Greets && OnSale) says = SaleGreets;
        _voices = Shop.Goods ? new[] { Goods, Selling } : new[] { Weapons, Armor, Selling };
        if (says is { } line) Say(line, Phases.Choosing, stays: true); else Hush(Phases.Choosing);
        _stage.Propose(_voices.Select(v => _labels[v]).ToArray(), _main); // it opens together with the sentence
    }

    /// <summary>With more than one kind you choose which (0x003A38CC); with only one you go straight to the list.</summary>
    private void Sort(bool again)
    {
        _kinds = Kinds.Where(k => _voices[_main] == Weapons == (k.Label <= 6) && _wares.Any(w => _worth[w.Item].Family == (int)k.Kind)).ToArray();
        if (_kinds.Length == 0) { Main(Returns); return; }
        if (_kinds.Length == 1) { if (again) Main(Returns); else Open(0); return; }
        if (again) Say(Returns, Phases.Sorting, stays: true); else Hush(Phases.Sorting); // going forward the speech bubble closes (seen in the original)
        _stage.Propose(_kinds.Select(k => _labels[k.Label]).ToArray(), _kind);
    }

    private void Open(int kind)
    {
        (_kind, Sells, Tab, Kind) = (kind, _voices[_main] == Selling, 0, _voices[_main] is Weapons or Armor ? _kinds[kind].Kind : null);
        if (Sells) Unpack();
        Fill();
        if (Kind != null) Room = new FittingRoom();
        Browse();
    }

    /// <summary>In front of Flynn whoever is at the counter stays silent (seen in the original).</summary>
    private void Browse()
    {
        if (Room == null) { Say(Sells ? SellShows : BuyShows, Phases.Browsing, stays: true); return; }
        Hush(Phases.Browsing);
    }

    private void Hush(Phases then) { _stage.Dismiss(); Turn(then); }

    /// <summary>In what order what is being sold is lined up: items, swords, guns, bullets, head, body, legs, accessories (0x0022FE4C).</summary>
    private static readonly int[] Order = { 1, 2, 3, 8, 4, 5, 6, 7 };
    /// <summary>After the last bullet come the things that cannot be sold.</summary>
    private const int LastSold = 830, LastUsed = 60;

    private bool OnTab(Worth w) => w.Id <= LastSold && Array.IndexOf(Order, w.Family) is >= 0 and var at && Tab switch { 0 => true, 1 => at is >= 1 and <= 3, 2 => at > 3, _ => at == 0 } && (at > 0 || w.Id <= LastUsed);

    /// <summary>What is being sold is reread from the bag every time the list is opened, the tab is changed or something is sold: the chosen order is lost (0x0022FE4C).</summary>
    private void Unpack() => (_lists[ToSell], Row) = (_who.Owned.Where(_worth.ContainsKey).Select(i => _worth[i]).Where(OnTab).OrderBy(w => Array.IndexOf(Order, w.Family)).ThenBy(w => w.Id).ToArray(), 0);

    /// <summary>The list: when buying, what there is of that kind; when selling, what belongs in the tab.</summary>
    private void Fill()
    {
        if (!_lists.TryGetValue(Drawer, out var list)) list = _lists[Drawer] = _wares.Select(w => _worth[w.Item]).Where(w => Kind == null || w.Family == (int)Kind).ToArray();
        Rows = list.Select(Line).Where(r => !Sells || r.Have > 0).ToArray();
        Row = Math.Clamp(Row, 0, Math.Max(0, Rows.Length - 1));
    }

    private Shelf Line(Worth w)
    {
        int have = _who.Have(w.Id), percent = Sells ? 100 : Percent(w), price = Sells ? w.Sell : w.Buy * percent / 100 * _dear;
        bool worn = _who.Wears(w.Id);
        // What is being worn is not sold (0x00230D24), and no more is bought than one can afford and carry (0x00230DB0).
        int most = Sells ? Math.Min(AtOnce, have) - (worn ? 1 : 0) : Math.Min(Math.Min(AtOnce, price > 0 ? _who.Macca / price : AtOnce), w.Most - have);
        return new Shelf(w, price, have, Math.Max(0, most), worn, !Sells && _new.Contains(w.Id), percent != 100);
    }

    /// <summary>The criteria window, if it is open.</summary>
    public SortMenu? Sorting { get; private set; }

    /// <summary>X: in what order to put the list (0x0022FBC0). Weapons can also be sorted by power.</summary>
    public bool Arrange()
    {
        if (Phase != Phases.Browsing) return false;
        var keys = Sells ? new[] { SortKey.Type, SortKey.Price, SortKey.Owned, SortKey.Effect } : new[] { SortKey.New, SortKey.Price, SortKey.Name, SortKey.Type, SortKey.Owned };
        if (Kind is GearKind.Sword or GearKind.Gun or GearKind.Bullets) keys = keys.Append(SortKey.Effect).ToArray();
        Sorting = new SortMenu(keys, _who.Sorts, SortSlot);
        Turn(Phases.Arranging);
        return true;
    }

    /// <summary>
    /// 0x003A4144. Ties stay in order of kind, in both directions. The new ones, ascending, are at the bottom: it is the very first A, descending, that brings them to the top.
    /// The chosen row stays the same, whatever ends up in it.
    /// </summary>
    private void Put(SortKey by, bool rising)
    {
        int Key(Shelf r) => by switch
        {
            SortKey.New => r.New ? 1 : 0, SortKey.Price => r.Price, SortKey.Name => r.What.Letter, SortKey.Owned => r.Have, SortKey.Effect => r.What.Effect, _ => r.What.Rank,
        };
        _lists[Drawer] = (rising ? Rows.OrderBy(Key) : Rows.OrderByDescending(Key)).ThenBy(r => r.What.Rank).Select(r => r.What).ToArray();
        Fill();
    }

    /// <summary>Right and left: to the bottom or the top of the criteria. In the list the row is known by whoever draws, who counts how many fit.</summary>
    public bool Leap(int by) => Phase == Phases.Arranging && Sorting!.Leap(by);
    public bool Jump(int row)
    {
        if (Phase != Phases.Browsing || row == Row || row < 0 || row >= Rows.Length) return false;
        Row = row;
        return true;
    }

    /// <summary>Up and down: in the choices, in the list, and in the quantity, which wraps between zero and the maximum.</summary>
    public bool Move(int by)
    {
        if (Phase == Phases.Browsing && Rows.Length > 1) { int before = Row; Row = Rolling.Turn(Row, by, Rows.Length); return Row != before; }
        if (Phase == Phases.Arranging) return Sorting!.Move(by);
        if (Phase == Phases.Counting) { Count = (Count - by + Picked!.Most + 1) % (Picked.Most + 1); return true; }
        return Phase is Phases.Choosing or Phases.Sorting or Phases.Confirming or Phases.Fitting && _stage.Move(by);
    }

    /// <summary>L and R: the other kinds of the same department, or the other tabs. Whoever is at the counter says nothing.</summary>
    public bool Leaf(int by)
    {
        if (Phase != Phases.Browsing || !Sells && (Kind == null || _kinds.Length < 2)) return false;
        if (Sells) Tab = (Tab + by + Tabs) % Tabs; else Kind = _kinds[_kind = (_kind + by + _kinds.Length) % _kinds.Length].Kind;
        if (Sells) Unpack();
        Fill();
        return true;
    }

    public bool Press()
    {
        if (Answered) return false;
        switch (Phase)
        {
            case Phases.Choosing when _stage.Choice is { } c:
                return Take(c, () =>
                {
                    (_main, _kind) = (c.Chosen, 0);
                    if (_voices[_main] is Weapons or Armor) Sort(again: false); else Open(0);
                });
            case Phases.Sorting when _stage.Choice is { } c: return Take(c, () => Open(c.Chosen));
            case Phases.Browsing when Picked is { Most: > 0 }: (Count, _steps) = (1, 0); Turn(Phases.Counting); return true;
            case Phases.Arranging when Sorting!.Press() is { } asked: Put(asked.By, asked.Rising); return true;
            case Phases.Counting when Count > 0: Ask(Sells ? SellAsks : BuyAsks, Phases.Confirming); return true;
            case Phases.Confirming when _stage.Choice is { } c:
                return Take(c, () => { if (c.Chosen != 0) Browse(); else Trade(); });
            case Phases.Fitting when _stage.Choice is { } c:
                return Take(c, () =>
                {
                    if (c.Chosen == 0) _who.Wear(Picked!.What.Id);
                    Restock();
                    Browse();
                });
            case Phases.Admiring or Phases.Paying or Phases.Thanking or Phases.Parting: _stage.Press(); return false;
            case Phases.Appraising when _steps > Fades: Say(Values, Phases.Paying, stays: false); Collect(); return true;
        }
        return false;
    }

    /// <summary>The question, and under it Yes and No, which are in a single text.</summary>
    private void Ask(int line, Phases then)
    {
        Say(line, then, stays: true);
        _stage.Propose((_words.GetValueOrDefault(YesNo)?[0].Text ?? "Yes\nNo").Split('\n', StringSplitOptions.RemoveEmptyEntries), written: true);
    }

    private void Trade()
    {
        var what = Picked!.What;
        Pay(Total);
        _who.Give(what.Id, Sells ? -Count : Count);
        _fits = !Sells && what.Family is >= 2 and <= 8 && !_who.Wears(what.Id);
        Say(Thanks, Phases.Thanking, stays: false);
    }

    /// <summary>
    /// Each bag is opened on its own; identical relics that came out of identical bags are in one row, in order of bag and then of relic
    /// (0x003A442C, 0x003A07E0). The price is the relic's (0x002466DC), with the percentage of its department: the rule is there, but in the table it is always zero.
    /// </summary>
    private Shelf[] Appraise() => _who.Owned.Where(_sacks.ContainsKey).ToArray()
        .SelectMany(s => Enumerable.Range(0, _who.Have(s)).Select(_ => (Sack: s, Relic: _sacks[s].Draw(_upTo, _ => true))).ToArray())
        .Where(d => _worth.ContainsKey(d.Relic)).GroupBy(d => d).OrderBy(g => g.Key).Select(g => new Shelf(_worth[g.Key.Relic], _worth[g.Key.Relic].Sell * _percent(Shop.Goods ? 1 : 6) / 100, g.Count(), 0, false)).ToArray();

    /// <summary>Once something is sold, the list is reread; the row stays where it was (0x003A5660).</summary>
    private void Restock()
    {
        int row = Row;
        if (Sells) { Unpack(); Row = row; }
        Fill();
    }

    private void Collect()
    {
        Pay(Rows.Sum(r => r.Price * r.Have));
        foreach (int s in _who.Owned.Where(_sacks.ContainsKey).ToArray()) _who.Give(s, -_who.Have(s));
        Rows = Array.Empty<Shelf>();
    }

    public bool Back()
    {
        if (Answered) return false;
        switch (Phase)
        {
            case Phases.Choosing: return Quit(() => Say(Parts, Phases.Parting, stays: false));
            case Phases.Sorting: return Quit(() => Main(null));
            case Phases.Browsing when Kind != null: Room?.Leave(); Turn(Phases.Leaving); return true;
            case Phases.Browsing: Main(Returns); return true;
            case Phases.Arranging: Sorting = null; Turn(Phases.Browsing); return true;
            case Phases.Counting: Browse(); return true;
            case Phases.Confirming: return Quit(Browse);
            case Phases.Fitting: return Quit(Browse);
        }
        return false;
    }

    /// <summary>One step; when it is <see cref="Phases.Gone"/> you are back in town.</summary>
    public void Step()
    {
        _steps++;
        Title.Step();
        Sorting?.Step();
        if (_owed != 0) _owed = --_pours == 0 ? 0 : _owed - _share;
        Room?.Step(Picked?.What.Id);
        if (Room is { Gone: true }) Room = null; // and the name of the place goes back where it was, without coming in
        if (_then is { } then)
        {
            if (_stage.Choice is { Shut: false }) return;
            _then = null;
            then();
            return;
        }
        bool done = _stage.Message is null or { Gone: true };
        switch (Phase)
        {
            case Phases.Rising:
                Dark = Math.Max(0, 1 - _steps / (float)Fades);
                if (_steps < Fades) break;
                Sells = true;
                Rows = Appraise();
                if (Rows.Length > 0) Say(Admires, Phases.Admiring, stays: false); else Main(Greets);
                break;
            case Phases.Admiring when done: Turn(Phases.Appraising); break;
            case Phases.Paying when done: Main(Greets); break;
            case Phases.Leaving when Room is not { Out: <= FittingRoom.Speaks }: Sort(again: true); break;
            case Phases.Thanking when !done: if (_steps == Tallies) Restock(); break;
            case Phases.Thanking when _fits: Restock(); Ask(WearAsks, Phases.Fitting); break;
            case Phases.Thanking: Restock(); if (Rows.Length == 0) Main(Returns); else Browse(); break;
            case Phases.Parting when done: Turn(Phases.Darkening); break;
            case Phases.Darkening:
                Dark = Math.Min(1, _steps / (float)Fades);
                if (_steps > Fades) Turn(Phases.Gone);
                break;
        }
    }
}
