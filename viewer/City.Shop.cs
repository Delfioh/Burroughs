using Burroughs.Play;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>The city shops. What happens at the counter is in <see cref="Counter"/>; the list is drawn by <see cref="ShopView"/>.</summary>
public partial class City
{
    private Counter _counter;
    private ShopView _shop;
    private MirrorView _mirror;

    /// <summary>The buyer is the game in progress.</summary>
    private sealed class Customer : ICustomer
    {
        public int Macca { get => Story.Macca; set { Story.Now.Deeds.Add(value < Story.Macca ? Deed.Bought : Deed.Sold, Math.Abs(value - Story.Macca)); Story.Macca = Math.Clamp(value, 0, Battle.MostMacca); } }
        public int Have(int item) => Story.Now.Have(item);
        public bool Wears(int item) => Story.Now.Wears(item);
        public void Give(int item, int many) => Story.Give(item, many);
        public void Wear(int item) => Story.Now.Wear(item);
        public IEnumerable<int> Owned => Story.Bag.Where(b => b.Value > 0).Select(b => b.Key).Concat(Party.Hero?.Worn.Select(g => g.Id) ?? Array.Empty<int>()).Distinct().OrderBy(i => i);
        public ISet<int> Seen => Story.Now.Seen;
        public IDictionary<int, int> Sorts => Story.Now.Sorts;
    }

    private void Shop(int number, bool goods)
    {
        string folder = Path.Combine(_folder, "..", "negozi");
        var table = TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(folder, "ShopTable.tbb")));
        var things = TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(_folder, "..", "battaglia", "tabelle", "ItemTable.tbb")));
        var shop = Burroughs.Formats.Shop.ReadAll(table).First(s => s.Number == number && s.Goods == goods);
        var stage = _director.Stage;
        var sales = Story.Sales;
        int? offer = int.TryParse(Viewer.Argument("offerta"), out int percent) ? percent : null; // for screenshots
        Party.Gather();
        stage.Leave();
        stage.Cover(false);
        var (wall, keeper, words) = shop.Look;
        stage.Furnish(wall, keeper == 0 ? Array.Empty<CityPerson[]>() : new[] { new[] { new CityPerson(0, keeper, false, 0, 0, 0, Array.Empty<int>(), Array.Empty<int>(), "", "") } }, -1);
        Story.Now.Deeds.Add(Deed.Facilities); // 0x003A63A0
        _counter = new Counter(shop, stage, Worth.ReadAll(things), _director.ShopWords(Path.Combine(folder, words + ".mbm")), Burroughs.Formats.Shop.Labels(table), new Customer(),
            Story.Flags.Contains, q => Story.Quests.Is(q, 3), Story.Difficulty,
            Worth.Sacks(things), new Burroughs.Battle.GameRandom(uint.TryParse(Viewer.Argument("seme"), out uint seed) ? seed : (uint)System.Environment.TickCount).UpTo, shelf => offer ?? sales.Percent(number, goods, shelf));
        stage.Counter = _shop.Counter = _counter;
        GD.Print($"negozio {number}: {shop.Name}, soldi {Story.Macca}");
    }

    private void StepShop()
    {
        if (_shop.Scrolls()) _director.Play(Choice);
        _counter.Step();
        _director.Slip(_shop, above: _counter.Room == null); // at the armory whoever is behind the counter speaks only to ask, and the question is in front of the list
        if (_counter.Phase != Counter.Phases.Gone) return;
        _counter = _shop.Counter = _director.Stage.Counter = null;
        _director.Stage.Settle();
        _director.Stage.Furnish(null, Array.Empty<CityPerson[]>(), -1);
        GD.Print($"via dal negozio, soldi {Story.Macca}, borsa {string.Join(", ", Story.Bag.Where(b => b.Value > 0).Select(b => $"{_director.ThingName(b.Key)} x{b.Value}"))}");
        Arrive(_town.Map == null ? Story.Town ?? 3 : null);
    }

    private void PointShop(int kind, int which)
    {
        if (kind == ShopView.Strip) { if (_shop.Follow()) _director.Play(Choice); }
        else if (kind == ShopView.Ware) { if (_shop.Point(which)) _director.Play(Choice); }
        else if (kind == ShopView.Reply && _director.Stage.Choice is { } choice && which != choice.Chosen) Move(which - choice.Chosen);
    }

    /// <summary>The buttons at the bottom work like the real ones; on an item or an answer, A.</summary>
    private void TapShop(int kind, int which)
    {
        if (kind == ShopView.Arrow) { Move(which == 0 ? -1 : 1); return; } // how many: the up arrow adds one
        if (kind is ShopView.Up or ShopView.Down) { if (_shop.Pull(_counter.Row + (kind == ShopView.Up ? -1 : 1))) _director.Play(Choice); return; }
        if (kind == ShopView.Strip) return;
        if (kind != ShopView.Key) { Accept(); return; }
        switch (which)
        {
            case 0 or 1: Leaf(which == 0 ? -1 : 1); break;
            case 2: Compare(); break;
            case 3: Arrange(); break;
            case 4: Back(); break;
            default: Accept(); break;
        }
    }

    /// <summary>X.</summary>
    private void Arrange() { if (Camps) _camp.Arrange(); else if (_counter?.Arrange() == true) _director.Play(Confirm); }
    /// <summary>Y. The sound is by eye.</summary>
    private void Compare()
    {
        if (Camps) _camp.Second();
        else if (_tavern != null) { if (_camp != null && _tavern.Read()) _director.Play(Confirm); }
        else if (_counter?.Compare() == true) _director.Play(Confirm);
    }
    /// <summary>Right and left: one page in the list, to the bottom or to the top among the sort criteria.</summary>
    private void Page(int by) { if (Camps) _camp.Move(by, 0); else if (_counter != null && (_counter.Leap(by) || _shop.Page(by))) _director.Play(Choice); }
    private void Leaf(int by) { if (Camps) _camp.Leaf(by); else if (_counter?.Leaf(by) == true) _director.Play(BattleMenu.Tabs); }
}

/// <summary>
/// The list of a shop: the 3DS lower screen at the places given by the clips of tex/shop, shrunk to the left as in the original on a single screen
/// (`shop` in config/hud_layouts.txt), plus the name of the establishment and the money at the top. The rows are 0x0022F364, the backgrounds 0x003A1F20 and 0x003A211C.
/// </summary>
public partial class ShopView : Control
{
    // Groups and clips of "shop"
    private const int SwordList = 0, GunList = 1, ClothesList = 2, AccessoryList = 11, GoodsList = 3, SaleList = 4, RelicList = 10, BuyMany = 8, SellMany = 9, NewSign = 5, SaleSign = 6, SaleUnderName = 245;
    private const int FirstRow = 0x27, FirstLit = 0x4F, ItemsTitle = 0x64, AllTitle = 0x61, Below = 200, Digit = 199, LeftKey = 101, RightKey = 102, LeftName = 103, RightName = 114, Bar = 57, ShortBar = 64;
    private static readonly int[] Fringe = { 71, 72, 73, 74, 75 }; // 0x0022F3E4
    /// <summary>The small captions beside L and R when selling: weapons, all, items, protections. When buying they follow the shelf: swords, guns, bullets, head, body, legs, accessories.</summary>
    private static readonly int[] TabNames = { 8, 7, 10, 9 };
    /// <summary>The yellow E on what is being worn, in the icon sheet (0x002BE6FC).</summary>
    private const int WornSign = 84;
    private static readonly Dictionary<GearKind, int> Titles = new()
        { [GearKind.Sword] = 90, [GearKind.Gun] = 91, [GearKind.Bullets] = 92, [GearKind.Head] = 93, [GearKind.Body] = 94, [GearKind.Legs] = 95, [GearKind.Accessory] = 96 };
    private static readonly Color Orange = new(0xF49800FF), Brown = new(0x7A4C00FF), Grey = new(0x5A5A5AFF), Dim = new(0x787878FF), Ink = new(0x161111FF), Better = new(0x007800FF), Worse = new(0xCC0000FF), Green = new(0x5FE61EFF);

    private readonly SpriteSheet _sheet, _numbers, _icons, _keys, _back;
    private readonly Dictionary<int, SpriteGroup> _groups;
    private readonly GameText _text, _small;
    private readonly WindowBits _bits;
    private readonly SortPanel _sort;
    private readonly SkillBook _book;
    private readonly IReadOnlyDictionary<int, Thing> _things;
    private readonly IReadOnlyDictionary<int, Item> _items;
    private readonly IReadOnlyDictionary<int, Gear> _gear;
    private readonly Skill[] _skills;
    private double _time;
    private int _top;

    private static int ShownOf(Counter c) => c.Kind != null ? 9 : 10;

    public bool Page(int by)
    {
        if (Counter is not { Phase: Counter.Phases.Browsing } c) return false;
        (int row, _top) = Rolling.Leaf(c.Row, _top, by, c.Rows.Length, ShownOf(c));
        return c.Jump(row);
    }

    public const int Ware = 0, Reply = 1, Key = 2, Arrow = 3, Up = 4, Down = 5, Strip = 6;
    private readonly Taps _taps = new();
    private Transform2D _to = Transform2D.Identity;
    public bool Touches(InputEvent e, Action<int, int> point, Action<int, int> tap) => _taps.Hear(e, GetViewportRect().Size.Y / 240, point, tap);

    /// <summary>The cursor onto the touched item.</summary>
    public bool Point(int row) => Counter is { Phase: Counter.Phases.Browsing } c && row != c.Row && c.Jump(row);

    /// <summary>The list under the cursor, with the bar or its arrows (0x002892C0).</summary>
    public bool Pull(int to)
    {
        if (Counter is not { Phase: Counter.Phases.Browsing } c || to < 0 || to >= c.Rows.Length || to == c.Row) return false;
        (int row, _top) = Rolling.Jump(c.Row, _top, to, c.Rows.Length, ShownOf(c));
        return c.Jump(row);
    }

    /// <summary>To where the finger is on the bar.</summary>
    public bool Follow() => Counter is { } c && Pull((int)(_taps.Depth * c.Rows.Length));

    /// <summary>A step with the finger held on an arrow of the list.</summary>
    public bool Scrolls()
    {
        bool moved = false;
        for (int many = _taps.Beats; many > 0; many--) if (_taps.Touched is Up or Down) moved |= Pull(Counter.Row + (_taps.Touched == Up ? -1 : 1));
        return moved;
    }

    private new void DrawSetTransform(Vector2 at, float turn = 0, Vector2? scale = null)
    {
        _to = new Transform2D(turn, scale ?? Vector2.One, 0, at);
        base.DrawSetTransform(at, turn, scale);
    }

    /// <summary>Up and down among the goods; empty if the list cannot be scrolled right now.</summary>
    public bool? Walk(int by)
    {
        if (Counter is not { Phase: Counter.Phases.Browsing } c) return null;
        (int row, _top) = Rolling.Step(c.Row, _top, by, c.Rows.Length, ShownOf(c));
        return c.Jump(row);
    }

    public Counter Counter { get; set; }
    public EventStage Stage { get; init; }

    public ShopView() { }

    public ShopView(string all)
    {
        string folder = Path.Combine(all, "interfaccia"), tables = Path.Combine(all, "battaglia", "tabelle");
        SpriteSheet Sheet(string name) => new(Path.Combine(folder, name));
        (_sheet, _numbers, _icons, _keys, _back) = (Sheet("shop"), Sheet("NUMBERFONT"), Sheet("icon"), Sheet("buttonhelp"), Sheet("commonbg"));
        _groups = SpriteGroup.ReadAll(GameFiles.ReadAllBytes(Path.Combine(folder, "shop", "gruppi.tgd"))).ToDictionary(g => g.Id);
        (_text, _small) = (new GameText(Path.Combine(folder, "caratteri", "rodin_14_14.bcfnt")), new GameText(Path.Combine(folder, "caratteri", "rodin_12_12.bcfnt")));
        _bits = new WindowBits(folder);
        _sort = new SortPanel(folder, _text, _small);
        _book = SkillBook.Of(folder);
        var things = TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(tables, "ItemTable.tbb")));
        (_things, _items, _gear) = (Thing.ReadAll(things), Item.ReadAll(things), Gear.ReadAll(things));
        _skills = GameTables.Skills(TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(tables, "SkillData.tbb"))));
        (MouseFilter, TextureFilter) = (MouseFilterEnum.Ignore, HdPack.Filter);
    }

    public override void _Process(double delta) { _time += delta; QueueRedraw(); }

    public override void _Draw()
    {
        _taps.Clear();
        if (Counter is not { } c) return;
        var view = GetViewportRect().Size;
        float zoom = view.Y / 240, wide = view.X / zoom;
        DrawSetTransform(Vector2.Zero, 0, new Vector2(zoom, zoom));
        var room = c.Room;
        if (room == null) TitleStrip.Draw(this, _text, c.Shop.Name, c.Title);
        if (c.OnSale && room == null) Group(SaleSign, _sheet.Place(SaleUnderName).Position + new Vector2(c.Title.Offset, 0)); // 0x003A3278
        _bits.Money(this, c.Macca, c.Total, signed: true, c.Total < 0 ? Colors.Red : c.Total > 0 ? Better : Dim, Mathf.Lerp(wide - 400, -Across, room?.Purse ?? 0));
        if (c.Listing)
        {
            // At the armory as in Equip (`equip`), below the card; otherwise `shop`.
            var (corner, list) = room == null ? (new Vector2(4, 26), 0.66f) : (new Vector2(4 + room.Slide, 79.5f), 0.625f);
            DrawSetTransform(corner * zoom, 0, new Vector2(zoom, zoom) * list);
            List(c);
            if (room != null) DrawSetTransform(new Vector2(4 + room.Slide, 221 - 221 * 0.7f) * zoom, 0, new Vector2(zoom, zoom) * 0.7f);
            Keys(c);
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        if (c.Dark > 0) DrawRect(new Rect2(Vector2.Zero, view), new Color(0, 0, 0, c.Dark));
    }

    /// <summary>How far left the money goes when Flynn's card opens (measured).</summary>
    private const float Across = 250;

    /// <summary>The six buttons at the bottom: only those that do something right now (seen in the original).</summary>
    private void Keys(Counter c)
    {
        const int Ok = 23, Back = 24, Sort = 41, Current = 49, Cancel = 76, A = 11, B = 12, X = 13, Y = 14, L = 15, R = 16;
        bool picks = c.Phase == Counter.Phases.Browsing, asks = c.Phase is Counter.Phases.Confirming or Counter.Phases.Fitting;
        _back.Draw(this, 0, new Rect2(0, 221, 320, 19), null, new Rect2(0, 221, 320, 19)); // the buttons are transparent
        for (int i = 0; i < 6; i++)
        {
            var at = _keys.Place(17 + i).Position;
            _keys.Draw(this, 2, at);
            _keys.Draw(this, 3, at);
            int word = i switch
            {
                0 or 1 when picks => Beside(c, i == 0 ? -1 : 1) is { } next ? c.Sells ? TabKeys[next] : KindKeys + (Titles[c.Shelves[next]] - Titles[GearKind.Sword]) : 0,
                2 when picks && c.Room != null => Current,
                3 when picks => Sort,
                4 when picks || c.Phase is Counter.Phases.Counting or Counter.Phases.Arranging => Back,
                4 when asks => Cancel,
                5 when picks || asks || c.Phase is Counter.Phases.Counting or Counter.Phases.Arranging => Ok,
                _ => 0,
            };
            if (word == 0) continue;
            _taps.Put(_to, new Rect2(at, _keys.Laid(3).Size), Key, i);
            _keys.Draw(this, i < 2 ? 9 : 5, at);
            _keys.Draw(this, i switch { 0 => L, 1 => R, 2 => Y, 3 => X, 4 => B, _ => A }, at);
            _keys.Draw(this, word, at);
        }
    }

    /// <summary>The button words: the types in order from Sword; all, weapons, protections, items.</summary>
    private const int KindKeys = 42;
    private static readonly int[] TabKeys = { 98, 99, 100, 101 };

    /// <summary>Which tab or type comes before or after, if there is more than one.</summary>
    private static int? Beside(Counter c, int by)
    {
        int many = c.Sells ? Counter.Tabs : c.Kind == null ? 0 : c.Shelves.Count, here = c.Sells ? c.Tab : c.Kind is { } kind ? Math.Max(0, c.Shelves.ToList().IndexOf(kind)) : 0;
        return many < 2 ? null : (here + by + many) % many;
    }

    private void Group(int id, Vector2 at)
    {
        foreach (var (part, x, y) in _groups[id].Items) Part(part, at + new Vector2(x, y));
    }

    private void Part(int id, Vector2 at, Color? tint = null) => _sheet.Draw(this, id, new Rect2(at + _sheet.Laid(id).Position, _sheet.Laid(id).Size), tint);

    private void List(Counter c)
    {
        bool gear = c.Kind != null;
        bool relics = c.Phase == Counter.Phases.Appraising;
        int first = gear ? 2 : 1, shown = ShownOf(c);
        Group(relics ? RelicList : c.Sells ? SaleList : c.Kind switch { null => GoodsList, GearKind.Sword => SwordList, GearKind.Gun or GearKind.Bullets => GunList, GearKind.Accessory => AccessoryList, _ => ClothesList } /* 0x003A1F38 */, Vector2.Zero);
        if (!relics) Part(gear ? Titles[c.Kind.Value] : c.Sells ? AllTitle + c.Tab : ItemsTitle, Vector2.Zero);
        if (!relics && Beside(c, -1) is { } before && Beside(c, 1) is { } after)
        {
            int Name(int i) => c.Sells ? TabNames[i] : Titles[c.Shelves[i]] - Titles[GearKind.Sword];
            Part(LeftKey, Vector2.Zero);
            Part(LeftName + Name(before), Vector2.Zero);
            Part(RightKey, Vector2.Zero);
            Part(RightName + Name(after), Vector2.Zero);
        }
        _top = Math.Clamp(_top, Math.Max(0, c.Row - shown + 1), Math.Min(c.Row, Math.Max(0, c.Rows.Length - shown)));
        Rail.Draw(this, _taps, _to, _sheet, gear ? ShortBar : Bar, c.Rows.Length, shown, _top, Up, c.Phase == Counter.Phases.Browsing && c.Sorting == null); // where the list is (0x003A067C)
        var on = gear ? Party.Hero?.Worn.FirstOrDefault(g => g.Kind == c.Kind) : null;
        if (on != null) Row(c, new Shelf(new Worth(on.Id, on.Name, (int)on.Kind, 0, 0, 0), 0, Story.Now.Have(on.Id), 1, true), _sheet.Place(FirstRow).Position, lit: false, on, header: true);
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < shown && _top + i < c.Rows.Length; i++)
            {
                bool lit = _top + i == c.Row && !relics && c.Sorting == null; // with the sort criteria in front no row is chosen (seen in the original)
                if (lit != (pass == 1)) continue;
                if (c.Phase == Counter.Phases.Browsing) _taps.Put(_to, _sheet.Place(FirstRow + first + i), Ware, _top + i);
                Row(c, c.Rows[_top + i], _sheet.Place((lit ? FirstLit : FirstRow) + first + i).Position, lit, on, header: false);
            }
        if (c.Phase is Counter.Phases.Counting or Counter.Phases.Confirming && c.Picked is { } picked) Many(c, picked, _sheet.Place(FirstLit + first + c.Row - _top).Position);
        if (c.Sorting is { } sorting) _sort.Draw(this, sorting, _keys.Laid(0).Position.Y);
        Help(c);
        if (c.Phase is Counter.Phases.Confirming or Counter.Phases.Fitting && Stage.Choice is { } choice) Answer(choice);
    }

    /// <summary>Yes and No over the lightened list: the background is group 11 of messagewindow, the rows measured in the original.</summary>
    private void Answer(StageChoice choice)
    {
        const float top = 77, pitch = 27, wide = 320;
        float by = choice.Slide;
        float from = Math.Max(0, by), across = Math.Min(wide, by + wide) - from; // outside the list it is not visible
        if (across <= 0) return;
        _bits.Behind(this, by, choice.Alpha, wide);
        for (int i = 0; i < choice.Options.Count; i++)
        {
            bool lit = i == choice.Chosen;
            if (choice.Lettered) _taps.Put(_to, new Rect2(0, top + pitch * i, wide, pitch), Reply, i);
            float y = top + pitch * i;
            if (lit)
            {
                DrawRect(new Rect2(from, y, across, pitch - 1), new Color(0, 0, 0, choice.Alpha));
                if (choice.Lettered) DrawColoredPolygon(new[] { new Vector2(41, y + 7), new Vector2(48, y + 13), new Vector2(41, y + 19) }, Green);
            }
            if (choice.Lettered) _text.Draw(this, choice.Options[i], new Vector2(65, y + 5), lit ? Green : Ink);
        }
    }

    private void Row(Counter c, Shelf row, Vector2 at, bool lit, Gear on, bool header)
    {
        if (lit) foreach (int k in Fringe) Part(k, at);
        bool grey = row.Most < 1 && !header;
        int icon = lit ? 172 : 153, name = lit ? 173 : 154, price = lit ? 179 : 160, have = lit ? 187 : 168, power = lit ? 174 : 155;
        if (lit) Part(170, at);
        if (_things.TryGetValue(row.What.Id, out var thing)) _icons.Draw(this, LootPanel.IconOf(thing), at + _sheet.Place(icon).Position);
        if (row.Worn && !header) _icons.Draw(this, WornSign, at + _sheet.Place(icon).Position + new Vector2(0, 1));
        (lit ? _text : _small).Draw(this, row.What.Name, at + _sheet.Place(name).Position, grey ? lit ? Dim : Grey : lit ? Colors.White : Ink);
        if (row.New) Group(NewSign, at + _sheet.Place(lit ? 171 : 152).Position); // 0x0022F600
        if (row.Sale) Group(SaleSign, at + _sheet.Place(lit ? 178 : 159).Position); // 0x0022F640
        if (c.Kind != null && _gear.TryGetValue(row.What.Id, out var arm))
        {
            int worth = Merit(arm), gap = worth - (on == null ? 0 : Merit(on));
            Digits(worth, power, 4, at, header || gap == 0 ? Ink : gap > 0 ? lit ? new Color(0x72E027FF) : Better : Worse);
        }
        if (!header) Digits(row.Price, price, 8, at, lit ? null : Grey);
        Digits(row.Have, have, 2, at, lit ? Orange : Brown);
    }

    /// <summary>The number that counts for that type: the power of weapons, the HP of clothes, the MP of accessories. Green if it is better than what is worn.</summary>
    private static int Merit(Gear g) => g.Kind switch { GearKind.Sword or GearKind.Gun or GearKind.Bullets => g.Strike.Power, GearKind.Accessory => g.Mp, _ => g.Hp };

    private void Digits(int value, int first, int places, Vector2 at, Color? tint)
    {
        for (int k = 0; k < places && (k == 0 || value > 0); k++, value /= 10) _numbers.Draw(this, value % 10, at + _sheet.Place(first + k).Position, tint);
    }

    /// <summary>How many (0x003A11A4): the number turns orange when no more is possible.</summary>
    private void Many(Counter c, Shelf row, Vector2 at)
    {
        at += _sheet.Place(Below).Position;
        Group(c.Sells ? SellMany : BuyMany, at);
        Part(194, at);
        Part(195, at);
        if (c.Phase == Counter.Phases.Counting) foreach (int arrow in new[] { 194, 195 }) _taps.Put(_to, new Rect2(at + _sheet.Laid(arrow).Position, _sheet.Laid(arrow).Size).Grow(7), Arrow, arrow - 194);
        for (int v = c.Count, k = 0; k < 2 && (k == 0 || v > 0); k++, v /= 10) _numbers.Draw(this, v % 10, at + _sheet.Place(Digit).Position + new Vector2(-7 * k, 0), c.Count == row.Most ? Orange : null);
    }

    private void Help(Counter c)
    {
        _keys.Draw(this, 0, new Rect2(4, 190, 312, 30));
        _keys.Draw(this, 1, Vector2.Zero);
        if (c.Sorting is { } sorting) { _text.Draw(this, _sort.HelpOf(sorting), _keys.Place(29).Position, Ink); return; }
        if (c.Picked is not { } p) return;
        var item = _items.GetValueOrDefault(p.What.Id);
        var cast = item is { Skill: > 0 } && item.Skill < _skills.Length ? _skills[item.Skill] : null;
        _text.Draw(this, item != null ? _book.HelpOf(item, cast) : _gear.TryGetValue(p.What.Id, out var gear) ? _book.HelpOf(gear) : _book.HelpOf(p.What.Id), _keys.Place(29).Position, Ink);
    }
}
