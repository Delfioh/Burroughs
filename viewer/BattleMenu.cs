using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// The battle menus. They are drawn in the coordinates of the 3DS bottom screen (320x240), in the places that the game's own clips
/// indicate, and then each piece goes where the single-screen layout says.
/// </summary>
public partial class BattleMenu : Node2D
{
    /// <summary>What to do: a skill, an item, fleeing, or the normal attack, with sword or gun.</summary>
    public sealed record Order(Skill Skill = null, Item Item = null, bool Gun = false, bool Flee = false, ParleyKind? Talk = null, bool Swap = false, bool Fuse = false);

    /// <summary>A row of the list. <paramref name="Number"/>: the MP it costs, or how many are left.</summary>
    private sealed record Choice(string Name, int Icon, int? Number, bool Grey, Reach Reach, int Element, string Help, Order Order);

    public enum Page { Quiet, Commands, Skills, Target }

    /// <summary>A command of BattleComTable: 1 Skill, 2 DDS Skill, 3 Item, 4 Talk, 5 Swap, 6 Flee, 7 Fusion, 8 Next.</summary>
    /// <param name="Flag">The flag without which it is not seen, 0 if it is always there (0x0025F2C0).</param>
    private sealed record Command(int Id, string Help, int Flag, bool Loose);

    // Clip numbers in battlelow
    private const int PartySlots = 54, PanelFrame = 1, HpLabel = 6, MpLabel = 7, HpBar = 8, MpBar = 9, NamePlace = 28, HpDigits = 29, MpDigits = 33, LevelPlate = 5, LevelDigits = 37,
        PortraitPlace = 51, PortraitBack = 455, ActiveFrame = 86, Button = 221, ButtonLit = 222, FirstIcon = 239, FirstLitIcon = 247, SevenButtons = 386, EightButtons = 393,
        Row = 114, RowNamePlace = 139, RowIconPlace = 140, RowDigits = 131, LitRow = 150, LitNamePlace = 168, LitIconPlace = 169, LitDigits = 160, Bar = 284, BarName = 302, BarIcon = 303, BarDigits = 294;
    // Labels: Skill, DDS Skill, Item, Talk, Swap, Flee, Next, Fusion
    private const int FirstLabel = 223, FirstLitLabel = 231;
    /// <summary>The list opens next to the one acting: three groups of six places.</summary>
    private static readonly int[] RowsBeside = { 179, 194, 187, 179 };
    private const int RowsShown = 6;
    // In buttleup, the top screen
    // Damage: the places of digits and words, nine clips for each party panel and then nine around an enemy
    private const int WordPlaces = 471, DigitPlaces = 475, PlacesEach = 9, EnemyPlaces = 4, DamageDigits = 113, HealDigits = 123, MpDamageDigits = 133, MpHealDigits = 143, UnitPlaces = 473, KindPlaces = 474, SmirkWord = 523;
    private const int TurnMine = 0, TurnTheirs = 1, TurnSlots = 11, CostBar = 15, Tag = 54, TagRight = 81, TagLeft = 82, TurnFigure = 4, HalfFigure = 6, HalfVeil = 7, HaloMine = 129, HaloTheirs = 130, RingMine = 2, FlashMine = 135, FlashTheirs = 136, FigureSlots = 31, PlayerRibbon = 9, EnemyRibbon = 10;

    private readonly SpriteSheet _low, _up, _numbers, _icons, _portraits;
    private readonly GameText _text, _small, _tall;
    private readonly Dictionary<string, List<HudPiece>> _layout;
    private readonly List<Command> _heroCommands = new(), _demonCommands = new();
    private readonly SkillBook _book;
    private readonly List<Piece> _pieces = new();
    private readonly Overlay _overlay;
    private string _kind = "";
    private double _time;

    private IReadOnlyList<Fighter> _side = Array.Empty<Fighter>();
    /// <summary>Ours. If they change while someone is acting, <see cref="Active"/> stays on them; if it is the one acting who leaves, on a place that is still there: Lucifer and the wind send the fourth back to the stock too.</summary>
    public IReadOnlyList<Fighter> Party
    {
        get => _side;
        set
        {
            int at = Active < _side.Count ? Array.IndexOf(value.ToArray(), _side[Active]) : -1;
            (_side, Active) = (value, at >= 0 ? at : Math.Clamp(Active, 0, Math.Max(0, value.Count - 1)));
            Settle();
        }
    }
    public Func<Fighter, string> PortraitOf = _ => null;
    public Skill[] Skills = Array.Empty<Skill>();
    public Page Now { get; private set; }
    /// <summary>
    /// Where a portrait has ended up: its center on the 3DS bottom screen, how to go from there to the window, and the piece of window
    /// that shows that screen. Null if it is not visible.
    /// </summary>
    public (Vector2 Centre, Transform2D Space, Rect2 Shown)? SeatOf(int seat)
    {
        var centre = _low.Place(PartySlots + Slot(seat)).Position + _low.Place(PortraitPlace).GetCenter();
        return _pieces.FirstOrDefault(p => p.Seats && p.Holds(centre)) is { } piece ? (centre, piece.Space, piece.GetGlobalRect()) : null;
    }
    /// <summary>The same for the small window of the one brought along: there is no panel there to cut it off, and the effects are seen whole.</summary>
    public (Vector2 Centre, Transform2D Space, Rect2 Shown)? CompanyAt =>
        _company is { Visible: true } pane && pane.Middle() is var (centre, space) ? (centre, space, GetViewportRect()) : null;
    /// <summary>EMPTY, and the veil of the empty seat: size and strength taken from photos of the original.</summary>
    private const int EmptySign = 27, EmptyPlace = 53;
    private const float EmptyLight = 0.4f;
    private static readonly Vector2 EmptySize = new(77, 128);
    public int Active { get => _active; set => (_active, _unmarked) = (value, false); }
    private int _active;

    /// <summary>The place of one next to Flynn. One who leaves leaves it empty, and the others do not move (seen in the original).</summary>
    public Func<Fighter, int> PostOf = _ => -1;
    private readonly int[] _slots = { 0, 1, 2, 3 };
    /// <summary>In which of the four panels party number <paramref name="i"/> is; after the last one, the empty panels.</summary>
    public int Slot(int i) => i is >= 0 and < 4 ? _slots[i] : i;
    private void Settle()
    {
        var left = new List<int> { 0, 1, 2, 3 };
        var posts = Party.Take(4).Select(PostOf).ToArray();
        bool known = posts.All(left.Contains) && posts.Distinct().Count() == posts.Length;
        for (int i = 0; i < 4; i++) left.Remove(_slots[i] = known ? i < posts.Length ? posts[i] : left.Except(posts).First() : i);
    }
    public TurnIcons Icons;
    /// <summary>Since when this turn's icons have been there, and since when the strip has been leaving. Infinity: not yet.</summary>
    private double _enters = double.PositiveInfinity, _retires = double.PositiveInfinity;
    /// <summary>The extra icons given (0x001E0CDC): they grow all together, without glows.</summary>
    private readonly double[] _given = new double[10];
    private bool _ribbon;

    /// <summary>A turn begins: the icons come in one at a time, with the strip of whose turn it is.</summary>
    public void Enters(bool theirs)
    {
        (_enters, _retires, _ribbon) = (_time, double.PositiveInfinity, theirs);
        Array.Fill(_given, double.NegativeInfinity);
    }
    /// <summary>Since when the party panels have been coming in; infinity, not yet.</summary>
    private double _seated = double.NegativeInfinity;
    /// <summary>They slide in from the right in ten steps, one every three (0x0028C0B8; measured in the original). On a single screen only the arrival is seen: here they appear then.</summary>
    private const int SeatsIn = 10, SeatsEvery = 3;
    public void Seats(bool come) => _seated = come ? _time : double.PositiveInfinity;
    /// <summary>A battle begins: nobody has had the hand yet.</summary>
    public void Unturned() => (_enters, Icons) = (double.PositiveInfinity, new TurnIcons(0, 0));
    /// <summary>The icons are used up: in this many seconds the strip leaves.</summary>
    public void Retires(double after) => _retires = _time + Math.Max(0, after);
    private int Since(double when) => (int)Math.Clamp((_time - when) * 30 + 1.01, -9999, 9999);
    /// <summary>Who fights alongside the party, if anyone.</summary>
    public Fighter Guest;
    /// <summary>The small face of a partner who is not a demon.</summary>
    public int GuestFace;
    private readonly GuestPane _company;
    public bool EnemyTurn { get => _theirs; set => (_theirs, _acting) = (value, false); }
    private bool _theirs;
    /// <summary>The battle goes on by itself: the panels show whose turn it is.</summary>
    public AutoMode Auto;
    /// <summary>We are fleeing, or trying to: the others stay veiled, with no halo on the one fleeing (seen in the original).</summary>
    public bool Leaving;
    private bool Alone => Leaving || Acting && !_kindly;
    /// <summary>One of ours is acting: they stay marked, and the others veiled unless it is something done to companions (0x001E0924, and measured).</summary>
    private bool Acting => Now == Page.Quiet && !EnemyTurn && !_unmarked && (Auto != AutoMode.Off || _acting);
    private bool _acting, _kindly, _unmarked;
    /// <summary>A script takes the mark off whoever is acting (0x003253D8, 0x0025CEE4); when it has finished speaking the mark comes back (0x003C7A20, seen with the Minotaur).</summary>
    public void Unmark(bool off = true) => _unmarked = off;
    /// <summary>How far the turn icons have gone out to the right, from 0 to 1.</summary>
    public Func<float> Aside = () => 0;
    /// <summary>The enemies to choose among, and where each one's head is in the window.</summary>
    public IReadOnlyList<Fighter> Enemies => AllEnemies.Where(f => f.Standing).ToArray();
    public IReadOnlyList<Fighter> AllEnemies = Array.Empty<Fighter>();
    /// <summary>Where an enemy's numbers come out; with true, the place of Block! and Miss!, which do not move aside (0x00344F2C).</summary>
    public Func<Fighter, bool, Vector2> NumbersOf = (_, _) => Vector2.Zero;
    /// <summary>The same point (0x0023CE64) carries Smirk! (0x003461F8), the mark of the one aimed at (0x00229308, 0x00229490) and the line of the name plate.</summary>
    private Vector2 ChestOf(Fighter foe) => NumbersOf(foe, true);
    /// <summary>The items one has, with how many are left.</summary>
    public IReadOnlyDictionary<Item, int> Bag = new Dictionary<Item, int>();
    /// <summary>What the one acting has chosen, and on whom. No targets means "pass".</summary>
    public event Action<Fighter, Order, IReadOnlyList<Fighter>> Chosen;
    public event Action<string> Said;
    /// <summary>Swap: who comes in and who goes out is chosen on another screen.</summary>
    public Action Swaps;
    /// <summary>What reaches the stock too: the target is chosen from the party panel. What is used, and its name.</summary>
    public Action<Order, string> Reaches;
    /// <summary>The demons that are not on the field, fallen ones included.</summary>
    public Func<IReadOnlyList<Fighter>> Reserve = Array.Empty<Fighter>;
    private IEnumerable<Fighter> Within(bool beyond) => beyond ? Party.Concat(Reserve()) : Party;
    /// <summary>Whether one can flee from here, who is in the stock and how many icons are left.</summary>
    public Func<Odds> Odds;
    /// <summary>Fusion: the same, for the two-demon fusion (Demon Fusion Lite App).</summary>
    public Action Fuses;
    private const int FusionLite = 27;
    /// <summary>How likely fleeing is. null: not possible from this battle, and the game writes 0.</summary>
    public Func<int?> FleeChance = () => null;

    /// <summary>Who the cursor is pointed at, if a target is being chosen.</summary>
    public Fighter Pointed => Now == Page.Target && !Wide && Aimable is { Count: > 0 } all ? all[Math.Min(_target, all.Count - 1)] : null;

    /// <summary>One that hits everyone is confirmed all the same (measured with Maragi): they all blink, each with its mark.</summary>
    public bool Aims(Fighter f) => Now == Page.Target && (Wide ? AtFoes && Enemies.Contains(f) || !AtFoes && Party.Contains(f) && Served(f) || Picked.Reach is Reach.Everyone : f == Pointed);
    private bool Wide => Picked?.Reach is not (Reach.OneFoe or Reach.OneAlly);
    private bool AtFoes => Picked?.Reach is Reach.OneFoe or Reach.AllFoes or Reach.RandomFoes or Reach.Everyone;
    public Func<Fighter, bool> Known = _ => true;
    public Func<Fighter, string> RaceOf = _ => "";

    private int _command, _skill, _top, _target;
    /// <summary>The open list is the bag.</summary>
    private bool _bag;
    private Choice Picked => Choices is { Count: > 0 } all ? all[Math.Min(_skill, all.Count - 1)] : null;
    private bool AtFriends => Picked?.Reach is Reach.OneAlly;
    /// <summary>Among whom one chooses: the enemies, or the whole party. The cursor also goes over those who do not need it (measured), but there A does nothing (0x0019C5DC).</summary>
    private IReadOnlyList<Fighter> Aimable => AtFriends ? Party : Enemies;
    /// <summary>Whether this companion needs what has been chosen (0x0033FF9C): with "all" only those in this mask are tinted and receive it (0x0021853C).</summary>
    private bool Served(Fighter p) => Picked.Order.Item is { Skill: 0 } item ? BattleRules.Helps(item, p) : Picked.Order.Skill is { } s ? BattleRules.Helps(s, p) : p.Standing;

    /// <summary>The open list is Talk's: each offer has its App (0x0025E02C).</summary>
    private bool _talk;
    public bool Talks;
    /// <summary>An encounter with flag 24.</summary>
    public bool Rooted;
    private readonly Choice[] _offers;
    private const int FirstOffer = Burroughs.Play.Playthrough.Scout, OffersMade = 6, TalkShown = 1034;
    public Func<int, bool> Bought = _ => true, Raised = _ => true;
    private Choice[] Offers => _offers.Where((_, i) => Bought(FirstOffer + i)).ToArray();

    private IReadOnlyList<Choice> Choices => _paints ? _choicesNow ??= Listed() : Listed();
    private IReadOnlyList<Choice> Listed() => _talk ? Offers : _bag ? Items() : Moves();

    /// <summary>
    /// While drawing nothing changes, so lists and commands are built once per frame: all the panels ask for them, several times each, and they were half of our time in battle.
    /// </summary>
    private bool _paints;
    private IReadOnlyList<Choice> _choicesNow;
    private IReadOnlyList<Command> _commandsNow;
    private void Paints(Action draw)
    {
        bool was = _paints;
        _paints = true;
        try { draw(); } finally { _paints = was; }
    }

    private Choice[] Moves()
    {
        var foes = Enemies;
        var all = new List<Choice> { new(Actor.Hero ? "Attack" : SkillBook.BlowOf(Actor.Strike.Element), SkillBook.SignOf(Actor.Strike.Element), 0, false, Actor.Strike.Reach, Actor.Strike.Element, _book.HelpOf(Actor.Strike), new Order()) };
        if (Actor.Gun is { } gun) all.Add(new Choice("Shoot", SkillBook.SignOf(gun.Element), 0, false, gun.Reach, gun.Element, _book.HelpOf(gun), new Order(Gun: true)));
        all.AddRange(SkillsOf(Actor).Select(s => new Choice(NameOf(s), IconOf(s), Actor.CostOf(s), Actor.CostOf(s) > Actor.Mp || BattleRules.Idle(s, Actor, Within(s.Beyond), foes, Odds?.Invoke()), s.Reach, s.Element, HelpOf(s), new Order(s))));
        return all.ToArray();
    }

    private Choice[] Items() => Bag.Where(b => b.Value > 0 && b.Key.InBattle && Actor.Handles(b.Key)).OrderBy(b => b.Key.Shelf).ThenBy(b => b.Key.Id).Select(b =>
    {
        var (item, left) = (b.Key, b.Value);
        var cast = item.Skill > 0 && item.Skill < Skills.Length ? Skills[item.Skill] : null;
        return new Choice(item.Name, cast != null ? IconOf(cast) : 47, left, cast == null ? !Within(item.Revives).Any(p => BattleRules.Helps(item, p)) : BattleRules.Idle(cast, Actor, Within(cast.Beyond), Enemies, Odds?.Invoke()), cast?.Reach ?? (item.Everyone ? Reach.AllAllies : Reach.OneAlly),
            cast?.Element ?? 17, _book.HelpOf(item, cast), new Order(cast, item));
    }).ToArray();
    internal Fighter Actor => Party[Active];

    public BattleMenu(string folder, string layoutFile)
    {
        TextureFilter = HdPack.Filter;
        SpriteSheet Sheet(string name) => new(Path.Combine(folder, name));
        (_low, _up, _numbers, _icons, _portraits) = (Sheet("battlelow"), Sheet("buttleup"), Sheet("NUMBERFONT"), Sheet("icon"), Sheet("stbustup"));
        _text = new GameText(Path.Combine(folder, "caratteri", "rodin_12_12.bcfnt"));
        _small = new GameText(Path.Combine(folder, "caratteri", "rodin_12_12.bcfnt"), 2);
        _tall = new GameText(Path.Combine(folder, "caratteri", "rodin_14_14.bcfnt"));
        _said = Sheet("buttonhelp").Place(29).Position;
        using (var reader = new StreamReader(layoutFile)) _layout = HudLayout.Parse(reader);
        var commands = TbcrFile.Parse(GameFiles.ReadAllBytes(Path.Combine(folder, "BattleComTable.tbb")));
        foreach (var (table, to) in new[] { (commands.Tables[0], _heroCommands), (commands.Tables[1], _demonCommands) })
            for (int i = 0; i < table.RowCount; i++)
                if (table.Row(i)[1] != 0) to.Add(new Command(table.Row(i)[0], GameTables.TextOf(table.Row(i)[3..]), BitConverter.ToUInt16(table.Row(i)[0x5C..]), table.Row(i)[0x5B] != 0));
        _offers = Enumerable.Range(0, Math.Min(OffersMade, commands.Tables[2].RowCount)).Select(i =>
        {
            var row = commands.Tables[2].Row(i); // the offers to a demon: number, name, help
            return new Choice(GameTables.TextOf(row[1..]), 51, null, false, Reach.OneFoe, 17, GameTables.TextOf(row[19..]), new Order(Talk: (ParleyKind)row[0]));
        }).ToArray();
        _book = SkillBook.Of(folder);
        AddChild(_overlay = new Overlay(this));
        if (GuestPane.Fits(folder)) AddChild(_company = new GuestPane(folder, _text, fights: true));
        AddChild(_busts = new Piece.Leaf(DrawBust));
        AddChild(_bustHalo = new Piece.Leaf(DrawBustHalo) { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } });
    }
    /// <summary>While choosing, those not acting are seen at half strength (measured: 0.506). Not when choosing a companion.</summary>
    private bool Dims => HushStep > Beats.HushLasts + 4 && (Alone || _talking || Now != Page.Quiet && Settled && !(Now == Page.Target && !AtFoes));

    /// <summary>What is appearing over someone: a number, a word or both.</summary>
    private sealed record Notice(Fighter Who, int Hp, int Word, double From, double To, bool Mp = false);
    private static readonly Color MpHurt = new(0x7658DBFF), MpHealed = new(0x72E027FF);
    private const int FlashPlaces = 70, LostBar = 12, GainedBar = 13, GainedMp = 16;
    private const int Framed = 66, FramedTimes = 76; // the small digits with a border: series 2 of 0x002BE16C
    private const double NoticeLasts = Banners.NumberStays / 30.0;
    private readonly List<Notice> _notices = new();

    /// <summary>The flashes on the panels: on whom, with which colors, since when.</summary>
    private readonly List<(Fighter Who, int Hue, double From)> _flashes = new();
    /// <summary>The colors, from <see cref="StagingBook.FlashAt"/>.</summary>
    public Func<int, int, (int R, int G, int B)> FlashAt = (_, _) => default;
    /// <summary>The HP that were shown, those before the last change and when it happened.</summary>
    private readonly Dictionary<Fighter, (int Now, int Was, double From)> _seen = new();
    /// <summary>The HP and MP written on the panel in the last frame, and those that stay there until the hit arrives.</summary>
    private readonly Dictionary<Fighter, (int Hp, int Mp)> _shown = new();
    private readonly List<(Fighter Who, double Until, int Hp, int Mp)> _late = new();
    private (int Hp, int Mp) Shown(Fighter f) => _late.Where(l => l.Who == f && l.Until > _time).Select(l => ((int, int)?)(l.Hp, l.Mp)).FirstOrDefault() ?? (f.Hp, f.Mp);

    /// <summary>Shows how it went. Returns how many seconds are needed to watch it.</summary>
    /// <param name="flash">The action's flash, counted from the hit.</param>
    /// <param name="after">By how many steps each hit waits (<see cref="Staging.NumberWaits"/>); if missing, three more for each one already taken.</param>
    /// <param name="words">How many steps after the hit the word starts, or before if negative.</param>
    public double Tell(ActionResult result, SeatFlash? flash = null, int[] after = null, int words = 0, int pays = 0)
    {
        double latest = _time;
        double Says(double at) => Math.Max(_time, at + (words + Banners.WordComes) / 30.0);
        var struck = new Dictionary<Fighter, int>();
        var bodies = new Dictionary<Fighter, (int Hp, int Mp)>();
        void Counts(Fighter on, int hp, int mp, double from)
        {
            // on the panel HP and MP change one step before the number appears (measured in the original with Maragion, a photo at every step)
            if (bodies.TryGetValue(on, out var had) || _shown.TryGetValue(on, out had))
            {
                if ((hp | mp) != 0) _late.Add((on, from - 1 / 30.0, had.Hp, had.Mp));
                bodies[on] = (Math.Clamp(had.Hp + hp, 0, on.MaxHp), Math.Clamp(had.Mp + mp, 0, on.MaxMp));
            }
            // First HP, then MP in their place (measured in the original, 12 steps later)
            double next = hp != 0 ? from + Banners.MpAfter / 30.0 : from;
            if (hp != 0) _notices.Add(new Notice(on, hp, 0, from, mp != 0 ? next : from + NoticeLasts));
            if (mp != 0) _notices.Add(new Notice(on, mp, 0, next, next + NoticeLasts, true));
            latest = Math.Max(latest, mp != 0 ? next : from);
        }
        for (int i = 0; i < result.Hits.Count; i++)
        {
            var hit = result.Hits[i];
            if (hit.Back) { Counts(hit.On, hit.Hp, hit.Mp, latest + Banners.BackAfter / 30.0); continue; }
            int nth = struck[hit.On] = struck.TryGetValue(hit.On, out int before) ? before + 1 : 0;
            double at = _time + (after?[i] ?? nth * 3) / 30.0, seen = at + Banners.NumberComes / 30.0;
            latest = Math.Max(latest, seen);
            // The game's words: Critical!, Weak!, Block!, Miss!
            int word = hit.Outcome switch { Outcome.Critical => 467, Outcome.Weak => 468, Outcome.Blocked => 469, // one who reflects or drains has its own sphere, and no word (0x003CD74C, seen in the original)
                Outcome.Missed => 470, _ => 0 };
            Counts(hit.On, hit.Hp, hit.Mp, seen);
            if (word != 0) _notices.Add(new Notice(hit.On, 0, word, Says(at), seen + NoticeLasts));
            if (flash is { } f && hit.Hp != 0 && (hit.On == Guest || Party.Contains(hit.On))) _flashes.Add((hit.On, f.Hue, at + Math.Max(0, f.Step) / 30.0));
        }
        // one who pays with their own HP loses them at the last move of the staging, without a number (0x003D5564)
        if (result.Paid is { } paid && pays > 0 && (bodies.TryGetValue(paid.On, out var full) || _shown.TryGetValue(paid.On, out full))) _late.Add((paid.On, _time + pays / 30.0, full.Hp, full.Mp));
        foreach (var f in result.Smirks) { (_smirks[f], _grins) = (latest + 0.7, true); _quiet.Remove(f); }
        return latest - _time + Banners.Settles / 30.0 + (result.Smirks.Count > 0 ? 0.7 : 0);
    }

    /// <summary>How many seconds are left before the last number fades: until then the camera stays where it is (0x00345FB0).</summary>
    public double NumbersLeft => Math.Max(0, _notices.Where(n => n.Hp != 0).Select(n => n.To - _time).DefaultIfEmpty(0).Max());

    /// <summary>Draws one's notices, with the digits and words in the places <paramref name="group"/>.</summary>
    private void DrawNotices(CanvasItem on, Fighter f, int group, Vector2 at, Vector2? still = null)
    {
        foreach (var n in _notices)
        {
            if (n.Who != f || _time < n.From || _time > n.To) continue;
            float age = (float)(_time - n.From), left = (float)(n.To - _time);
            float Grows(IReadOnlyList<float> by) => Fluent.Of(k => by[Math.Clamp(k, 0, by.Count - 1)], age * 30.0);
            var tint = new Color(1, 1, 1, Math.Min(Math.Min(1, 0.2f + Fluent.Step(age * 30) * 0.3f), left * 30 / Banners.NumberFades));
            if (n.Hp != 0)
            {
                var digits = new List<int>();
                for (int v = Math.Abs(n.Hp); v > 0 && digits.Count < 5; v /= 10) digits.Add(v % 10);
                // Red DAMAGE, yellow RECOVERY; purple and green are the MP ones. The digits lean against HP and each grows around its own center.
                int last = group * PlacesEach;
                var late = at + new Vector2(Grows(Banners.Late), 0);
                bool hurt = n.Hp < 0;
                _low.Draw(on, (hurt ? 463 : 465) + (n.Mp ? 1 : 0), new Rect2(late + _low.Place(UnitPlaces + last).GetCenter() - _low.Place(463).Size / 2, _low.Place(463).Size), tint);
                int kind = hurt ? 461 : 462;
                _low.Draw(on, kind, new Rect2(late + _low.Place(KindPlaces + last).GetCenter() - _low.Place(kind).Size / 2, _low.Place(kind).Size), tint, null, n.Mp ? hurt ? MpHurt : MpHealed : null);
                for (int i = digits.Count - 1; i >= 0; i--)
                {
                    var place = _low.Laid(DigitPlaces + last + i);
                    var size = place.Size * Grows(Banners.Grown);
                    _numbers.Draw(on, (n.Mp ? hurt ? MpDamageDigits : MpHealDigits : hurt ? DamageDigits : HealDigits) + digits[i], new Rect2(at + place.GetCenter() - size / 2, size), tint);
                }
            }
            if (n.Word == 0) continue;
            var word = _low.Place(n.Word).Size;
            float scale = Math.Min(1, 72 / word.X) * Grows(Banners.Shrunk);
            var middle = _low.Place(WordPlaces + group * PlacesEach).GetCenter();
            if (group == EnemyPlaces && n.Word is 467 or 468) middle.X = _low.Place(WordPlaces + group * PlacesEach).Position.X + 32; // Weak! and Critical! are aligned to the left
            _low.Draw(on, n.Word, new Rect2((n.Word is 469 or 470 ? still ?? at : at) + middle - word * scale / 2, word * scale), tint);
        }
    }

    // Smirk, and the other states on the panel

    /// <summary>Since when each one has had the Smirk, or since it is seen that they have it.</summary>
    private readonly Dictionary<Fighter, double> _smirks = new();
    private const int SmirkBurst = 527, SmirkPlace = 457, FirstStatePlace = 39, StatesShown = 6, StateBack = 9, StateCount = 11;
    private static readonly Color Lit = new(0xFFB416FF);
    /// <summary>How much the sheet that lights up the portrait lets through (panel_32; measured, 0.54).</summary>
    private const float GlowLight = 0.54f;

    /// <summary>It comes to them now: to watch it without waiting for chance.</summary>
    public void Smirks(Fighter f) { (_smirks[f], _grins) = (_time, true); _quiet.Remove(f); }
    /// <summary>In auto only the portrait is seen changing color, shortly after the hit.</summary>
    public void SmirksQuietly(Fighter f) { _smirks[f] = _time + Banners.BriefGrins / 30.0; _quiet.Add(f); }
    private readonly HashSet<Fighter> _quiet = new();
    /// <summary>A Smirk that has arrived and not sounded yet.</summary>
    private bool _grins;
    public Action<int> Hears;

    private int? Smirked(Fighter f)
    {
        if (!_smirks.TryGetValue(f, out double from)) return null;
        int step = (int)Math.Floor((_time - from) * 30 + 0.01) + 1;
        return _quiet.Contains(f) && step > 0 ? step + SmirkMark.Settled - 1 : step;
    }

    /// <summary>One who already had it when watching began has already finished showing it; one who no longer has it, once the caption is over, is forgotten.</summary>
    private void FollowSmirks()
    {
        if (_time >= _halves) { _halves = double.PositiveInfinity; Hears?.Invoke(Banners.HalfSound); }
        // The sound is from when it is received (0x0034617C).
        if (_grins && _smirks.Values.Any(from => from <= _time && from > _time - 0.5)) { _grins = false; Hears?.Invoke(SmirkMark.Sound); }
        foreach (var f in Party.Concat(AllEnemies))
            if (Smirked(f) is not { } step) { if (f.Smirking) _smirks[f] = _time - SmirkMark.Settled / 30.0; }
            else if (!f.Smirking && step >= SmirkMark.Settled || !f.Standing) { _smirks.Remove(f); _quiet.Remove(f); }
    }

    /// <summary>The states of one of mine, in the game's order: 1 is the fallen one. The Smirk is there from when its caption has arrived.</summary>
    private int[] Signs(Fighter f) => StatesOf(f).Where(s => s != 1 || !_falls.TryGetValue(f, out var fall) || _time >= fall.Cross).Where(s => s != (int)Ailment.Smirk || SmirkMark.Signed(Smirked(f) ?? SmirkMark.Settled)).ToArray();
    internal static IEnumerable<int> StatesOf(Fighter f) => Enumerable.Range(1, StateCount - 1).Where(s => s == 1 ? f.Fallen : (f.Ailments & 1 << s) != 0);

    /// <summary>The tint the game gives the portrait for each state (0x002B0788); with more than one, in turn.</summary>
    private static readonly uint[] Tints = { 0xFFFFFFFF, 0x5A5A5AFF, 0xFFFFFFFF, 0xFF5400FF, 0xFFFFFFFF, 0xB252CEFF, 0xF721F9FF, 0x52DEE7FF, 0xEFD629FF, 0x7E620CFF, 0xFFFFFFFF };
    internal static Color TintOf(Fighter f, int step) => TintOf(StatesOf(f).ToArray(), step);
    private static Color TintOf(int[] states, int step) => states is { Length: > 0 } all ? TintOf(all[SmirkMark.Shift(step, all.Length)]) : Colors.White;
    internal static Color TintOf(int state) => new(Tints[state]);

    /// <summary>The Smirk caption, and a column with the state icons (0x00261398).</summary>
    private void DrawStates(CanvasItem on, Fighter f, Vector2 at)
    {
        if (Smirked(f) is { } step)
        {
            if (SmirkMark.Dark(step) is > 0 and var dark) _low.Draw(on, PortraitBack, at, new Color(1, 1, 1, dark));
            var icon = _low.Place(FirstStatePlace + 2 * StatesOf(f).TakeWhile(s => s != (int)Ailment.Smirk).Count()).Position;
            var centre = _low.Place(SmirkPlace).Position;
            var (scale, light, x, y) = SmirkMark.Word(step, false, ((int)(icon.X - centre.X), (int)(icon.Y - centre.Y)));
            DrawSmirk(on, at + centre + new Vector2(x, y), scale, light);
        }
        var states = Signs(f);
        for (int i = 0; i < states.Length && i < StatesShown; i++)
        {
            var place = at + _low.Place(FirstStatePlace + 2 * i).Position;
            _icons.Draw(on, StateBack, place);
            _icons.Draw(on, CampMenu.Ails[states[i]], place);
        }
    }

    private void DrawSmirk(CanvasItem on, Vector2 centre, float scale, float light)
    {
        var size = _low.Place(SmirkWord).Size * scale;
        if (light > 0) _low.Draw(on, SmirkWord, new Rect2(centre - size / 2, size), new Color(1, 1, 1, light));
    }

    /// <summary>The burst: twice, as in the game, and additive.</summary>
    private void DrawBurst(CanvasItem on, Fighter f, Vector2 centre, Vector2 zoom)
    {
        if (Smirked(f) is not { } step || SmirkMark.Burst(step, f.Enemy) is not { Light: > 0 } burst) return;
        var size = _low.Place(SmirkBurst).Size * burst.Scale;
        on.DrawSetTransform(centre * zoom, burst.Turn, zoom);
        for (int i = 0; i < 2; i++) _low.Draw(on, SmirkBurst, new Rect2(-size / 2, size), new Color(1, 1, 1, burst.Light));
        on.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    /// <summary>
    /// If the piece of screen being drawn shows a single panel, which one. On the 3DS the panels sit side by side and one's halo touches the next; here they are stacked, and that border
    /// became a green line in another one's place (seen on a phone).
    /// </summary>
    private int? _only;
    private bool Here(int slot) => _only is not { } only || only == slot;
    private int? Single(HudPiece piece)
    {
        if (piece.Width > EmptySize.X * 1.5f) return null;
        float middle = piece.X + piece.Width / 2f;
        return Enumerable.Range(0, 4).MinBy(k => Math.Abs(_low.Place(PartySlots + k).Position.X + EmptySize.X / 2 - middle));
    }

    /// <summary>Above the panels, additive: the bursts, and the yellow of those with the Smirk.</summary>
    private void DrawGlows(CanvasItem on)
    {
        for (int i = 0; i < Party.Count && i < 4; i++)
        {
            var at = _low.Place(PartySlots + Slot(i)).Position;
            DrawBurst(on, Party[i], at + _low.Place(SmirkPlace).Position, Vector2.One);
            if (Party[i].Smirking && SmirkMark.Glow(Smirked(Party[i]) ?? 0) is > 0 and var glow)
                on.DrawRect(new Rect2(at + _low.Place(PortraitPlace).Position, _low.Place(PortraitPlace).Size), new Color(Lit.R * glow, Lit.G * glow, Lit.B * glow, GlowLight));
        }
        if (ToFriends) DrawAims(on);
        else if (Active is >= 0 and < 4 && Active < Party.Count && (Acting || _talking || Now != Page.Quiet && Settled)) DrawHalo(on, Slot(Active));
        DrawFlashes(on);
    }

    private bool ToFriends => Now == Page.Target && !AtFoes;
    private const int AimTint = 459, AimHalo = 74, AimPlaces = 82, ActorPlaces = 90;

    /// <summary>Choosing among companions: a still frame on the one acting; on the one indicated a still green and a pulsing halo (0x0025CEE4).</summary>
    private void DrawAims(CanvasItem on)
    {
        for (int k = 0; k < 4 && Active is >= 0 and < 4 && Here(Slot(Active)); k++) _low.Draw(on, ActiveFrame + k, _low.Place(ActorPlaces + Slot(Active)).Position);
        for (int i = 0; i < Party.Count && i < 4; i++)
        {
            if (!Aims(Party[i]) || !Here(Slot(i))) continue;
            _low.Draw(on, AimTint, _low.Place(AimPlaces + Slot(i)).Position);
            DrawHalo(on, Slot(i));
        }
    }

    /// <summary>The pulsing halo, also on the one acting (0x0025F538). While they act the game uses the tall one, 78-81 (0x002DC0B8): our panels do not stretch.</summary>
    private void DrawHalo(CanvasItem on, int slot)
    {
        if (!Here(slot)) return;
        var at = _low.Place(AimPlaces + slot).Position;
        for (int k = 0; k < 4; k++) _low.Draw(on, AimHalo + k, at, new Color(1, 1, 1, Fluent.Of(Beats.Lit, Clock)));
    }

    public void Open(Page page)
    {
        Now = page;
        _target = Math.Clamp(_target, 0, Math.Max(0, Aimable.Count - 1));
        Arrange();
    }

    /// <summary>
    /// It is the turn of the one acting now: the menu opens already in the Skill list, on Attack. The first time in each of our turns the
    /// command strip comes in from the right; between one of mine and the next it just changes (measured in the original, 0x0019CA50).
    /// </summary>
    public void Begin(bool enters)
    {
        (_command, _target, _acting) = (0, 0, false);
        Array.Clear(_places);
        _came = enters ? _time : double.NegativeInfinity;
        List(false, false);
    }

    /// <summary>Since when the command strip has been coming in, and since when the list has been appearing.</summary>
    private double _came = double.NegativeInfinity, _listed = double.NegativeInfinity;
    private static int Since(double then, double now) => double.IsNegativeInfinity(then) ? int.MaxValue / 2 : (int)((now - then) * 30 + 0.01);
    private int Came => Since(_came, _time);
    private int ListedFor => Since(_listed, _time);
    /// <summary>The strip has come in completely.</summary>
    private bool Settled => Came >= Beats.Entered(CommandsOf(Actor).Count);
    /// <summary>The list is seen in full, and responds.</summary>
    private bool Listening => Settled && ListedFor >= Beats.Listed(Math.Min(RowsShown, Choices.Count));

    /// <summary>A choice is awaited, and the keys respond.</summary>
    public bool Ready => Now != Page.Quiet && Settled && (Now != Page.Skills || Listening);

    /// <summary>Where the cursor was in each list: as long as it is the same one's turn, the game remembers it (measured).</summary>
    private readonly (int Skill, int Top)[] _places = new (int, int)[3];
    private int Shelf => _talk ? 2 : _bag ? 1 : 0;

    private void List(bool bag, bool talk)
    {
        (_bag, _talk) = (bag, talk);
        (_skill, _top) = _places[Shelf];
        _skill = Math.Clamp(_skill, 0, Math.Max(0, Choices.Count - 1));
        _top = Math.Clamp(_top, Math.Max(0, _skill - RowsShown + 1), _skill);
        _listed = _time;
        Open(Page.Skills);
    }

    /// <summary>From the list to the commands: to the previous one with B, to the one next to it with right and left.</summary>
    private void Leave(int step)
    {
        _places[Shelf] = (_skill, _top);
        (_bag, _talk) = (false, false);
        _command = Mathf.PosMod(_command + step, CommandsOf(Actor).Count);
        Open(Page.Commands);
    }

    /// <summary>DDS Skill and Fusion arrive later in the story: until they are there, the game does not show them (seen in the original).</summary>
    /// <remarks>Item only to those who can use items (0x00292BB8). Talk disappears in encounters with flag 24 (+0x5B of the table, 0x0025F2F8).</remarks>
    private IReadOnlyList<Command> CommandsOf(Fighter f) => !_paints ? Offered(f) : f == Actor ? _commandsNow ??= Offered(f) : Offered(f);
    private IReadOnlyList<Command> Offered(Fighter f) => (f.Hero ? _heroCommands : _demonCommands).Where(c => c.Id != 2 && (c.Id != 3 || f.Handles()) && !(c.Loose && Rooted) && (c.Id != 7 || Fuses != null && Bought(FusionLite)) && (c.Flag == 0 || Raised(c.Flag))).ToArray();
    private Skill[] SkillsOf(Fighter f) => f.Skills.Where(s => s < Skills.Length && Skills[s] != null).Select(s => Skills[s]).ToArray();

    /// <summary>The key sounds: moving, entering a list, deciding, going back. Seen going by in the original.</summary>
    public const int Shifts = 0x16C, Decides = 0x16D, Leaves = 0x16E;
    /// <summary>L and R, from one tab to another (0x0018844C Equip, 0x0018F560 Status, 0x001955BC and 0x001AFB08 quests, 0x0022FBC0 shops).</summary>
    public const int Tabs = 0x16F;
    public Action<int> Heard;

    /// <summary>True if the key was for the menu.</summary>
    public bool Handle(InputEvent e)
    {
        var (page, at) = (Now, (_command, _skill, _target));
        bool ours = Touches(e) || Take(e);
        if (!ours || page == Page.Quiet) return ours;
        // Going forward always sounds like a decision; moving to the command next to it like a movement, even from the list (0x0019C8D4, 0x0029F868).
        if (Now == page || page == Page.Skills && Now == Page.Commands && _command != at._command) { if (at != (_command, _skill, _target)) Heard?.Invoke(Shifts); }
        else Heard?.Invoke(Now != Page.Quiet && Now < page ? Leaves : Decides);
        return true;
    }

    private bool Take(InputEvent e)
    {
        if (Now == Page.Quiet || Party.Count == 0) return false;
        bool left = Fingers.Way(e, "ui_left"), right = Fingers.Way(e, "ui_right"), up = Fingers.Way(e, "ui_up"), down = Fingers.Way(e, "ui_down");
        bool ok = e.IsActionPressed("ui_accept") && e is not InputEventKey { Keycode: Key.Space };
        bool back = e.IsActionPressed("ui_cancel") || e is InputEventKey { Pressed: true, Keycode: Key.Backspace };
        int step = right || down ? 1 : left || up ? -1 : 0, across = right ? 1 : left ? -1 : 0, along = down ? 1 : up ? -1 : 0;
        if (!Ready) return true; // it is still coming in
        switch (Now)
        {
            case Page.Commands:
                var commands = CommandsOf(Actor);
                if (across != 0) _command = Rolling.Turn(_command, across, commands.Count);
                else if (ok) Choose(commands[_command]);
                else if (back && _command > 0) _command = 0; // B takes back to Skill, and there it does nothing more (seen in the original)
                else return false;
                break;
            case Page.Skills:
                int count = Choices.Count;
                if (across != 0) Leave(across);
                else if (along != 0) { (_skill, _top) = Rolling.Step(_skill, _top, along, count, RowsShown); }
                else if (back) Leave(0);
                else if (ok) Aim();
                else return false;
                break;
            case Page.Target:
                if (step != 0) { if (!Wide) _target = Mathf.PosMod(_target + step, Aimable.Count); } // the name plate does not reopen: 0x002EB24C
                else if (back) { Now = Page.Skills; Arrange(); }
                else if (ok) Confirm();
                else return false;
                break;
        }
        Refresh();
        return true;
    }

    private void Choose(Command c)
    {
        bool talk = c.Id == 4 && Talks;
        if (talk && Offers.Length == 0) { Said?.Invoke("Talking needs an App: Burroughs, App, Scout"); return; }
        if (c.Id == 1 || talk) List(false, talk);
        else if (c.Id == 3)
        {
            if (Items().Length == 0) { Said?.Invoke("The bag is empty"); return; }
            List(true, false);
        }
        else if (c.Id == 6) Chosen?.Invoke(Actor, new Order(Flee: true), Array.Empty<Fighter>()); // it can always be chosen, even with "Chance of escape: 0%"
        else if (c.Id == 5) Swaps?.Invoke();
        else if (c.Id == 7) Fuses?.Invoke();
        else if (c.Id == 8) Chosen?.Invoke(Actor, null, Array.Empty<Fighter>());
        else Said?.Invoke("This command is not available yet");
    }

    private void Aim()
    {
        if (Picked.Grey) { Heard?.Invoke(Leaves); Said?.Invoke(_bag || Picked.Number <= Actor.Mp ? "Nobody needs it now" : "Not enough MP"); return; }
        if (Reaches != null && Picked.Order is var order && (order.Skill?.Beyond ?? order.Item is { Revives: true, Everyone: false }))
        {
            _places[Shelf] = (_skill, _top);
            Reaches(order, Picked.Name);
            return;
        }
        _target = Math.Min(_target, Math.Max(0, Aimable.Count - 1));
        // With Flynn down, what removes an ailment starts from the first demon that needs it (0x002185E4).
        if (AtFriends && Picked.Order.Skill is { Kind: 3, Cures: not 0 } && Party.Any(p => p.Hero && p.Fallen) && Party.ToList().FindIndex(p => !p.Hero && Served(p)) is >= 0 and var first) _target = first;
        (Now, _aimed) = (Page.Target, _time);
        Arrange();
    }

    private void Confirm()
    {
        if (AtFriends && !Served(Pointed)) return;
        IReadOnlyList<Fighter> targets = Picked.Reach switch
        {
            Reach.OneFoe or Reach.OneAlly => new[] { Aimable[Math.Min(_target, Aimable.Count - 1)] },
            Reach.AllFoes or Reach.RandomFoes => Enemies,
            Reach.AllAllies => Party.Where(Served).ToArray(),
            _ => Party.Concat(Enemies).Where(p => p.Standing).ToArray(),
        };
        (_acting, _kindly) = (Picked.Order.Talk == null, ToFriends);
        Chosen?.Invoke(Actor, Picked.Order, targets);
    }

    // Layout

    private string Kind => Now switch { Page.Target when AtFoes => "target", Page.Quiet when _talking || _told => "parley", Page.Quiet => "action", _ => "battle" };

    private bool _talking;
    /// <summary>Talking to an enemy: the party is seen, 28 pixels higher and dimmed except who is talking; the turn icons are not (`parley` in config/hud_layouts.txt, 0x001F417C; seen in the original).</summary>
    public bool Talking { get => _talking; set { _talking = value; Arrange(); } }
    private bool _told;
    /// <summary>A script says something: the party stays where it is in negotiations, but the one who was acting stays marked (seen in the original with the Minotaur).</summary>
    public bool Told { get => _told; set { if (_told == value) return; _told = value; Arrange(); } }
    /// <summary>A script has taken away the strip and the turn icons (21D, 0x0028C214): the portraits stay.</summary>
    public bool Bare;

    /// <summary>A number and a flash on the panel of one of ours, without an action: the negotiation.</summary>
    public void Counts(Fighter on, int hp, int mp, int hue, int after = 0)
    {
        double at = _time + after / 30.0, next = hp != 0 && mp != 0 ? at + Banners.MpAfter / 30.0 : at;
        if (hp != 0) _notices.Add(new Notice(on, hp, 0, at, mp != 0 ? next : at + NoticeLasts));
        if (mp != 0) _notices.Add(new Notice(on, mp, 0, next, next + NoticeLasts, true));
        Lights(on, hue, after);
    }
    /// <summary>A word on the panel of one of ours, without an action.</summary>
    public void Says(Fighter on, int word) => _notices.Add(new Notice(on, 0, word, _time, _time + NoticeLasts));
    public void Lights(Fighter on, int hue, int after = 0) => _flashes.Add((on, hue, _time + after / 30.0));

    /// <summary>A red veil over the panels for three steps: the negotiation takes a life (0x003DDDF8, measured in the original; there it covers the whole bottom screen).</summary>
    public void Reddens() => _reddens = _time;
    private double _reddens = double.NegativeInfinity;

    private void Arrange()
    {
        if (Kind != _kind || _pieces.Count == 0)
        {
            foreach (var p in _pieces) p.QueueFree();
            _pieces.Clear();
            _kind = Kind;
            foreach (var one in _layout.GetValueOrDefault(_kind) ?? new List<HudPiece>())
            {
                var piece = new Piece(this, one);
                AddChild(piece);
                _pieces.Add(piece);
            }
        }
        Refresh();
    }

    public void Refresh()
    {
        foreach (var p in _pieces) p.Refresh();
        _overlay.QueueRedraw();
        if (_company != null) _company.Picture = GuestFace;
        _company?.Follow(Guest is { Standing: true } && Aside() <= 0 ? Guest : null, 0, Dims && !GuestActs ? 0.5f : 1);
        _busts.QueueRedraw();
        _bustHalo.QueueRedraw();
        _company?.Shines(Busted() != null || GuestActs ? Fluent.Of(Beats.Lit, Clock) : 0, _flashes.Where(f => f.Who == Guest && _time >= f.From).Select(Flashing).FirstOrDefault());
    }

    public override void _Process(double delta)
    {
        (_choicesNow, _commandsNow) = (null, null);
        _time += delta;
        _notices.RemoveAll(n => _time > n.To);
        _flashes.RemoveAll(f => _time > f.From + StagingBook.FlashLasts / 30.0);
        _late.RemoveAll(l => l.Until <= _time);
        foreach (var f in Party)
        {
            int hp = (_shown[f] = Shown(f)).Hp;
            if (!_seen.TryGetValue(f, out var known)) _seen[f] = (hp, hp, double.NegativeInfinity);
            else if (known.Now != hp) _seen[f] = (hp, known.Now, _time);
        }
        foreach (var (f, fall) in _falls.ToArray())
            if (!f.Fallen && !_melts.Contains(f) || !f.Hero && (Beats.Emptied(Since(fall.Cross, _time)) >= 1 && !Party.Contains(f) || Party.Where((p, i) => p != f && Slot(i) == fall.Slot).Any())) _falls.Remove(f);
        foreach (var (slot, c) in _crossings.ToArray()) if (c.How is Crossing.In or Crossing.Empties && Beats.SeatStill(Since(c.From, _time))) _crossings.Remove(slot);
        FollowSmirks();
        Scrolls();
        foreach (var p in _pieces) { p.Settle(); p.Visible = Aside() <= 0; } // on a single screen: on the 3DS the menu is below and the panel above
        Refresh();
    }

    /// <summary>How big a 3DS pixel is in the window.</summary>
    private float Pixel => GetViewportRect().Size.Y / 240;

    /// <summary>A piece of the layout: it clips the bottom screen and lays it on the window.</summary>
    private partial class Piece : Control
    {
        private readonly BattleMenu _menu;
        private readonly HudPiece _where;
        private readonly Inside _inside;
        private readonly Leaf _glow, _notes;

        public Piece(BattleMenu menu, HudPiece where)
        {
            (_menu, _where) = (menu, where);
            ClipContents = true;
            MouseFilter = MouseFilterEnum.Ignore;
            AddChild(_inside = new Inside(this));
            if (where.Under)
            {
                _inside.AddChild(_glow = new Leaf(Glows) { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } });
                _inside.AddChild(_notes = new Leaf(menu.DrawPartyNotices));
            }
            Settle();
        }

        private void Glows(CanvasItem on)
        {
            _menu._only = _menu.Single(_where);
            try { _menu.DrawGlows(on); }
            finally { _menu._only = null; }
        }

        public void Refresh()
        {
            _inside.QueueRedraw();
            float lit = 1 - Fluent.Of(Beats.Hush, _menu.HushTime);
            _inside.SelfModulate = new Color(lit, lit, lit);
            _glow?.QueueRedraw();
            _notes?.QueueRedraw();
        }

        public void Settle()
        {
            if (!_menu.IsInsideTree()) return;
            var part = new Rect2(_where.X, _where.Y, _where.Width, _where.Height);
            // "fit": only what is drawn counts, and it stays attached to its corner
            if (_where.Fit) part = _menu.ListArea(); // the whole list: the original cuts its bottom at 92 pixels and redraws it, small, together with the buttons
            float pixel = _menu.Pixel, scale = _where.Scale * pixel;
            var window = _menu.GetViewportRect().Size;
            Size = part.Size;
            Scale = new Vector2(scale, scale);
            Position = new Vector2(_where.Across * (window.X - part.Size.X * scale) + _where.MoveX * pixel, _where.Down * (window.Y - part.Size.Y * scale) + _where.MoveY * pixel);
            _inside.Position = -part.Position;
        }

        public bool Seats => _where.Under;
        public bool Lists => _where.Fit;
        public bool Holds(Vector2 at) => new Rect2(_where.X, _where.Y, _where.Width, _where.Height).HasPoint(at);
        public Transform2D Space => _inside.GetGlobalTransform();

        /// <summary>One more sheet above the panel, with its own blend mode.</summary>
        public partial class Leaf : Node2D
        {
            private readonly Action<CanvasItem> _draw;
            public Leaf(Action<CanvasItem> draw) => _draw = draw;
            public override void _Draw() => _draw(this);
        }

        private partial class Inside : Node2D
        {
            private readonly Piece _piece;
            public Inside(Piece piece) => _piece = piece;
            public override void _Draw()
            {
                SpriteSheet.Frame = new Rect2(-Position, _piece.Size).Grow(1);
                try
                {
                    _piece._menu.Paints(() =>
                    {
                        if (_piece._where.Under) _piece._menu.DrawParty(this);
                        else if (_piece._where.Over) _piece._menu.DrawMenus(this, _piece._where.Fit);
                        else _piece._menu.DrawHelp(this);
                    });
                }
                finally { SpriteSheet.Frame = null; }
            }
        }
    }

    // Bottom screen

    /// <summary>Who has just fallen: their panel, and when the cross appears on it. It stays to fade even after they have left the party.</summary>
    private readonly Dictionary<Fighter, (int Slot, double Cross)> _falls = new();
    public void Falls(Fighter f, int after)
    {
        int at = Party.ToList().IndexOf(f);
        if (at is >= 0 and < 4) _falls.TryAdd(f, (Slot(at), _time + after / 30.0));
    }
    /// <summary>
    /// A new battle: nothing of the previous one is left. One who loses and goes back finds the party of the snapshot, which are other objects; the fallen Flynn from before, who never leaves by himself,
    /// stayed drawn on top of the living one (seen on a phone).
    /// </summary>
    public void Anew()
    {
        _falls.Clear();
        _melts.Clear();
        _crossings.Clear();
        _late.Clear();
        _shown.Clear();
        _seen.Clear();
        _flashes.Clear();
        _notices.Clear();
    }

    /// <summary>The two that fuse vanish like one who has fallen, without the cross, and the seat stays empty (0x0019CE30, with its sound; measured in the original).</summary>
    private readonly HashSet<Fighter> _melts = new();
    public void Melts(Fighter f)
    {
        _melts.Add(f);
        Falls(f, 0);
    }
    /// <summary>What happens to a panel during a switch.</summary>
    public enum Crossing { Out, Blank, In, Empties, Sinks }
    private readonly Dictionary<int, (Crossing How, double From)> _crossings = new();
    public void Crosses(int slot, Crossing how) => _crossings[slot] = (how, _time);
    private (float Down, float Seen) Crossed(int slot, bool empty)
    {
        if (Since(_seated, _time) < SeatsIn + SeatsEvery * slot) return (0, 0);
        if (!_crossings.TryGetValue(slot, out var c)) return (0, 1);
        double step = Past(c.From);
        return c.How switch
        {
            Crossing.Out => empty ? (0, 0) : Fluent.Of(Beats.SeatDown, step, 0.5f),
            Crossing.In => empty ? (0, 0) : Fluent.Of(Beats.SeatUp, step, 0.5f),
            Crossing.Empties => empty ? Fluent.Of(Beats.SeatEmpties, step, 0.5f) : (0, 1),
            Crossing.Sinks => empty ? Fluent.Of(Beats.SeatDown, step, 0.5f) : (0, 1),
            _ => (0, 0),
        };
    }
    private float Left(Fighter f) => !f.Hero && _falls.TryGetValue(f, out var fall) ? Fluent.Of(Beats.Fallen, Past(fall.Cross)) : 1;

    /// <summary>Who has a panel: the party, and whoever is leaving. The first number is the place in the party, -1 if no longer in it.</summary>
    private IEnumerable<(int At, Fighter Who, int Slot)> Seated() => Party.Take(4).Select((f, i) => (i, f, Slot(i))).Concat(_falls.Where(g => !Party.Contains(g.Key)).Select(g => (-1, g.Key, g.Value.Slot)));

    private void DrawParty(CanvasItem on)
    {
        foreach (var (i, f, slot) in Seated())
        {
            var at = _low.Place(PartySlots + slot).Position;
            if (SpriteSheet.Hidden(new Rect2(at, EmptySize + new Vector2(0, EmptySize.Y)).Grow(12))) continue; // each panel shows only one of them
            var (down, there) = Crossed(slot, false);
            if (Left(f) * there <= 0) continue;
            at.Y += down * EmptySize.Y;
            bool dim = (i != Active || GuestActs) && !_crossings.ContainsKey(slot);
            Show((dim && Dims ? 0.5f : 1) * Left(f) * there);
            _low.Draw(on, PortraitBack, at);
            DrawPortrait(on, f, new Rect2(at + _low.Place(PortraitPlace).Position, _low.Place(PortraitPlace).Size));
            for (int k = 0; k < 4; k++) _low.Draw(on, PanelFrame + k, at);
            var (hp, mp) = Shown(f);
            bool low = f.Low(hp);
            var seen = _seen.GetValueOrDefault(f, (hp, hp, double.NegativeInfinity));
            // how much what is being chosen would cost (seen in the original); some skills are paid with HP (0x0019B69C)
            var spell = i == Active && Now is (Page.Skills or Page.Target) && Picked?.Order is { Skill: { } asked, Item: null } ? asked : null;
            int cost = spell != null ? Math.Min(f.CostOf(spell), f.Mp) : 0, blood = spell is { Dies: true } ? f.Hp : spell is { Exhausts: true } ? f.Hp - 1 : 0;
            var gain = ToFriends && Aims(f) ? BattleRules.Gain(Party[Active], Picked.Order.Skill, Picked.Order.Item, f) : default;
            DrawBar(on, HpBar, low ? 11 : 10, at, hp, f.MaxHp, seen.Item2, seen.Item3, blood, gain.Hp);
            DrawBar(on, MpBar, 14, at, mp, f.MaxMp, cost: cost, gain: gain.Mp);
            _low.Draw(on, HpLabel, at);
            _low.Draw(on, MpLabel, at);
            var plate = _low.Place(NamePlace);
            _small.Draw(on, f.Name, at + plate.Position + new Vector2((int)(plate.Size.X - _small.Width(f.Name)) / 2, 0), Colors.White); // 0x002608B0
            DrawNumber(on, hp, HpDigits, 4, at, 0, StatusSheet.InkOf(f, hp));
            DrawNumber(on, mp, MpDigits, 4, at, 0);
            _low.Draw(on, LevelPlate, at);
            DrawNumber(on, f.Level, LevelDigits, 2, at, 0);
            DrawStates(on, f, at);
        }
        // The empty seats: a white veil and the caption. They do not dim while choosing (seen in the original).
        Show(1);
        var taken = Seated().Where(s => Left(s.Who) > 0).Select(s => s.Slot).ToHashSet();
        for (int slot = 0; slot < 4; slot++)
        {
            if (taken.Contains(slot)) continue;
            float seen = _falls.Values.Where(g => g.Slot == slot).Select(g => Fluent.Of(Beats.Emptied, Past(g.Cross))).DefaultIfEmpty(1).Min();
            var (down, there) = Crossed(slot, true);
            if ((seen *= there) <= 0) continue;
            var at = _low.Place(PartySlots + slot).Position + new Vector2(0, down * EmptySize.Y);
            on.DrawRect(new Rect2(at, EmptySize), new Color(1, 1, 1, EmptyLight * seen));
            Show(seen);
            _low.Draw(on, EmptySign, at + _low.Place(EmptyPlace).GetCenter());
        }
        Show(1);
        if (Since(_reddens) is >= 1 and < 4) on.DrawRect(new Rect2(0, 0, 320, 240), new Color(158 / 255f, 21 / 255f, 0, 0.67f));
    }

    /// <summary>Last, above all the panels: their places are already on the whole screen.</summary>
    private void DrawPartyNotices(CanvasItem on)
    {
        foreach (var (_, f, slot) in Seated()) DrawNotices(on, f, slot, Vector2.Zero);
    }

    /// <summary>The panel of one who is hit or healed lights up: half the color, added to what is there (0x00261EF0).</summary>
    private void DrawFlashes(CanvasItem on)
    {
        foreach (var (_, f, slot) in Seated())
            foreach (var flash in _flashes)
                if (flash.Who == f && Here(slot) && _time >= flash.From) on.DrawRect(_low.Laid(FlashPlaces + slot), Flashing(flash));
    }
    private Color Flashing((Fighter Who, int Hue, double From) flash)
    {
        var (r, g, b) = FlashAt(flash.Hue, (int)((_time - flash.From) * 30 + 0.01) + 1);
        return new Color(r / 510f, g / 510f, b / 510f);
    }

    // The turn of the one brought along: the bottom screen dims, except their small window, and for a story partner the portrait passes by

    private double _hushed = double.NegativeInfinity;
    private string _bust;
    /// <summary>In auto no veil and no portrait: the highlight passes from the party to their small window (seen in the original).</summary>
    public bool GuestActs;
    /// <param name="bust">Their portrait in "stbustup"; null if none is seen, as for the candle that burns away.</param>
    public void Hushes(string bust = null) => (_hushed, _bust, _acting) = (_time, bust, false);
    private double HushTime => _hushed < 0 ? 999 : Math.Min(999, (_time - _hushed) * 30 + 0.01) + 1;
    private int HushStep => _hushed < 0 ? 999 : (int)Math.Min(999, (_time - _hushed) * 30 + 0.01) + 1;
    private (float Away, float Seen)? Busted() => _bust == null ? null : BustNow();
    private (float, float)? BustNow()
    {
        double step = Math.Min(999, (_time - _hushed) * 30 + 0.01) + 1;
        return Beats.Bust((int)step) == null ? null : Beats.Bust((int)step + 1) == null ? Beats.Bust((int)step) : Fluent.Of(k => { var (away, seen) = Beats.Bust(k).Value; return ((float)away, seen); }, step);
    }
    private readonly Node2D _busts, _bustHalo;
    /// <summary>Where the portrait passes: next to the party column and smaller, the place is ours. On the 3DS it is above the small window, where for us the fighting happens.</summary>
    private static readonly Vector2 BustAt = new(112, 100);
    private const float BustScale = 0.62f;
    private void SeatBust(CanvasItem on) => on.DrawSetTransform((BustAt - _low.Place(BustBack).Position * BustScale) * Pixel, 0, Vector2.One * BustScale * Pixel);
    private const int BustBack = 436, BustFrame = 437, BustHalo = 443, BustWindow = 441;

    private void DrawBust(CanvasItem on)
    {
        if (Busted() is not { } bust) return;
        SeatBust(on);
        var (at, seen) = (new Vector2(bust.Away, 0), new Color(1, 1, 1, bust.Seen));
        void Draws(int id) { var laid = _low.Laid(id); _low.Draw(on, id, new Rect2(laid.Position + at, laid.Size), seen); }
        on.DrawRect(new Rect2(_low.Laid(BustBack).Position + at, _low.Laid(BustBack).Size), seen); // added to what is there, and on screen it is always white (seen in the original)
        var window = _low.Laid(BustWindow);
        _portraits.DrawPortrait(on, _bust, new Rect2(window.Position + at, window.Size), seen, new Vector2(8, 8));
        for (int k = 0; k < 4; k++) Draws(BustFrame + k);
    }
    private void DrawBustHalo(CanvasItem on)
    {
        if (Busted() is not { } bust) return;
        SeatBust(on);
        for (int k = 0; k < 4; k++) _low.Draw(on, BustHalo + k, new Vector2(bust.Away, 0), new Color(1, 1, 1, Fluent.Of(Beats.Lit, Clock) * bust.Seen));
    }

    private void DrawPortrait(CanvasItem on, Fighter f, Rect2 window)
    {
        if (PortraitOf(f) is { } name) _portraits.DrawPortrait(on, name, window, TintOf(Signs(f), Step));
    }

    /// <summary>The bar clips are two pixels wide and get stretched: the panel leaves 69 free.</summary>
    /// <remarks>
    /// When HP change, the lost piece stays orange, or the gained one green: still for ten steps, then it goes away in ten (0x002BEAE4).
    /// </remarks>
    private void DrawBar(CanvasItem on, int track, int fill, Vector2 at, int now, int max, int was = -1, double since = double.NegativeInfinity, int cost = 0, int gain = 0)
    {
        var place = _low.Place(track);
        int Long(int points) => points <= 0 || max <= 0 ? 0 : Math.Max(1, (int)(69f * Math.Min(points, max) / max));
        void Fill(int part, float from, float to) { if (to > from) _low.Draw(on, part, new Rect2(at + place.Position + new Vector2(from, 0), to - from, place.Size.Y)); }
        _low.Draw(on, track, new Rect2(at + place.Position, 69, place.Size.Y));
        float full = Long(now), old = was < 0 ? full : Long(was);
        float gone = Math.Clamp(Fluent.Step(Math.Min(100, (_time - since) * 30 + 0.01)) - 9, 0, 10);
        float Cut(float part) => Options.Fluid ? part : (int)part;
        if (old > full) Fill(LostBar, full, old - Cut((old - full) * gone / 10));
        if (old < full) { Fill(GainedBar, old, full); full = old + Cut((full - old) * gone / 10); }
        Fill(fill, 0, full);
        if (cost > 0) Fill(CostBar, Long(now - cost), full);
        if (gain > 0) Fill(track == MpBar ? GainedMp : GainedBar, full, Math.Max(full + 1, Long(now + gain))); // what would come back, at least one pixel (0x002BEBFC)
    }

    /// <summary>The price in MP, or for an item how many there are: with the "×" in front and four places further on (0x0025DF34, 0x0025ED08).</summary>
    private void Amount(CanvasItem on, int number, Vector2 at, int digits)
    {
        if (!_bag) { DrawNumber(on, number, digits, 4, at, Framed); return; }
        DrawNumber(on, number, digits + 4, 3, at, Framed);
        _numbers.Draw(on, FramedTimes, at + _low.Place(digits + 7).Position);
    }

    /// <summary>A number in its places, from the right: units, tens, hundreds.</summary>
    private void DrawNumber(CanvasItem on, int value, int firstPlace, int places, Vector2 at, int firstDigit, Color? tint = null)
    {
        for (int i = 0; i < places; i++, value /= 10)
        {
            _numbers.Draw(on, firstDigit + value % 10, at + _low.Place(firstPlace + i).Position, tint);
            if (value < 10) return;
        }
    }

    private void DrawMenus(CanvasItem on, bool list)
    {
        // With one of ours as target the buttons stay, still as with the list open (seen in the original); for an enemy there is the grid (0x002F159C) and they are not seen.
        if (!list && (Now is Page.Commands or Page.Skills || Now == Page.Target && !AtFoes)) DrawCommands(on, Now != Page.Commands);
        if (list && Now == Page.Skills) DrawSkills(on);
        if (Now == Page.Target) DrawPicked(on);
    }

    /// <summary>Which game step we are at: the beats (<see cref="Beats"/>) count these.</summary>
    private int Step => (int)Clock;
    /// <summary>The steps, with the part still to go to the next one: only for drawing (<see cref="Fluent"/>).</summary>
    private double Clock => _time * 30;
    private double Past(double then) => double.IsNegativeInfinity(then) ? int.MaxValue / 2 : (_time - then) * 30 + 0.01;
    private double MarkedFor => (_time - _aimed) * 30 - Beats.AimWaits;

    private static int FirstButton(int many) => many % 2 == 1 ? SevenButtons + (7 - many) / 2 : EightButtons + (8 - many) / 2;

    private void DrawCommands(CanvasItem on, bool asleep)
    {
        var commands = CommandsOf(Actor);
        // the game has two rows of places, one for odd numbers and one for even ones, both centered
        int first = FirstButton(commands.Count);
        for (int i = 0; i < commands.Count; i++)
        {
            var at = _low.Place(first + i).Position + new Vector2(Fluent.Of(k => Beats.Enters(k, i), Past(_came)), 0);
            int look = commands[i].Id switch { 7 => 7, 8 => 6, var id => id - 1 };
            bool lit = i == _command && Settled;
            // With the list open the button stays down and no longer pulses (measured).
            float glow = lit && !asleep ? 1 + Fluent.Of(Beats.Lit, Clock) : 1;
            if (lit && !asleep) at.Y -= Fluent.Of(Beats.Lift, Clock);
            _low.Draw(on, lit ? ButtonLit : Button, at, new Color(glow, glow, glow));
            _low.Draw(on, (lit ? FirstLitIcon : FirstIcon) + look, at);
            _low.Draw(on, (lit ? FirstLitLabel : FirstLabel) + look, at);
        }
    }

    private Rect2 ListArea()
    {
        if (Now != Page.Skills) return new Rect2();
        var area = _low.Place(RowsBeside[Math.Min(Slot(Active), 3)]);
        int shown = Math.Min(RowsShown, Choices.Count);
        return new Rect2(area.Position.X - 9, area.Position.Y - 8, Choices.Count > RowsShown ? 170 : 164, shown * 16 + 14); // the bar sticks out by a few pixels
    }

    private void DrawSkills(CanvasItem on)
    {
        var all = Choices;
        int first = RowsBeside[Math.Min(Slot(Active), 3)];
        for (int pass = 0; pass < 2; pass++) // the chosen row is taller and covers its neighbors: last
            for (int i = 0; i < RowsShown && _top + i < all.Count; i++)
            {
                bool lit = _top + i == _skill && Listening;
                float seen = Fluent.Of(k => Beats.Row(k, i), Past(_listed));
                if (seen <= 0) continue;
                Show(seen);
                if (lit != (pass == 1)) continue;
                var s = all[_top + i];
                var at = _low.Place(first + i).Position;
                var ink = s.Grey ? new Color(0.5f, 0.5f, 0.5f) : lit ? Colors.White : new Color(0.1f, 0.1f, 0.12f);
                if (lit)
                {
                    at -= new Vector2(9, 8);
                    _low.Draw(on, LitRow, at);
                    _low.Draw(on, LitRow + 2, new Rect2(at + new Vector2(16, 0), 132, 30));
                    _low.Draw(on, LitRow + 1, at);
                    _low.Draw(on, LitRow + 3, at);
                    int line = LitRow + (_tapping.Down && _under == (Spot.Row, _skill) ? 5 : 4); // green while the finger is held on it (seen in the original)
                    _low.Draw(on, line, at);
                    _low.DrawShine(on, LitRow + 6, line, at, Fluent.Of(Beats.BattleShine, Clock, 60));
                    _low.Draw(on, LitRow + 7, at);
                    _icons.Draw(on, s.Icon, at + _low.Place(LitIconPlace).Position);
                    Grade(s, at + _low.Place(LitIconPlace).Position);
                    _tall.Draw(on, s.Name, at + _low.Place(LitNamePlace).Position, ink);
                    if (s.Number is { } number) { if (!_bag) _low.Draw(on, 158, at); Amount(on, number, at, LitDigits); }
                }
                else
                {
                    for (int k = 0; k < 3; k++) _low.Draw(on, Row + k, at);
                    _icons.Draw(on, s.Icon, at + _low.Place(RowIconPlace).Position);
                    Grade(s, at + _low.Place(RowIconPlace).Position);
                    _text.Draw(on, s.Name, at + _low.Place(RowNamePlace).Position, ink);
                    if (s.Number is not { } number) continue;
                    _low.Draw(on, 117, at);
                    _low.Draw(on, 118, at);
                    if (!_bag) _low.Draw(on, 119, at);
                    Amount(on, number, at, RowDigits);
                }
            }
        Show(1);
        if (all.Count > RowsShown && Listening) // arrows and bar, together with the chosen row (0x0025EFCC, 0x00290C38); the one under the finger is green
        {
            var at = _low.Place(first + RowsShown).Position;
            var held = _tapping.Down ? _under.What : Spot.None;
            foreach (int k in new[] { held == Spot.Up ? 125 : UpArrow, held == Spot.Down ? 126 : DownArrow, 127 }) _low.Draw(on, k, at);
            var rod = _low.Laid(128);
            float tall = Math.Max(1, (int)(rod.Size.Y / all.Count * RowsShown)), down = _top + RowsShown >= all.Count ? rod.Size.Y - tall : (int)(rod.Size.Y / all.Count * _top);
            _low.Draw(on, held == Spot.Bar ? 129 : 128, new Rect2(at + rod.Position + new Vector2(0, down), new Vector2(rod.Size.X, tall)));
        }
        void Grade(Choice s, Vector2 at) { if (s.Order?.Skill is { } skill && !_bag) SkillBook.Grade(on, _icons, _numbers, Actor, skill.Id, at); }
    }

    /// <summary>How much of what is drawn from here on is seen.</summary>
    private void Show(float seen) => (_low.Seen, _numbers.Seen, _icons.Seen, _portraits.Seen, _text.Seen, _small.Seen, _tall.Seen) = (seen, seen, seen, seen, seen, seen, seen);

    private void DrawPicked(CanvasItem on)
    {
        _low.Draw(on, Bar, Vector2.Zero);
        _low.Draw(on, Bar + 1, Vector2.Zero);
        _low.Draw(on, Bar + 2, Vector2.Zero);
        _low.Draw(on, 289, Vector2.Zero); // the little square to close (0x002F173C)
        _icons.Draw(on, Picked.Icon, _low.Place(BarIcon).Position);
        if (Picked.Order?.Skill is { } skill && !_bag) SkillBook.Grade(on, _icons, _numbers, Actor, skill.Id, _low.Place(BarIcon).Position);
        _tall.Draw(on, Picked.Name, _low.Place(BarName).Position, Colors.White);
        if (Picked.Number is not { } number) return;
        if (!_bag) _low.Draw(on, 287, Vector2.Zero);
        Amount(on, number, Vector2.Zero, BarDigits);
    }

    private void DrawHelp(CanvasItem on)
    {
        string help = Now == Page.Commands ? CommandsOf(Actor)[_command].Help.Replace("%d", $"{FleeChance() ?? 0}").Replace('％', '%') : Picked?.Help ?? "";
        _tall.Draw(on, help, _said, Colors.White, Colors.Black); // in 14, as in the field menu; white with an outline because here the light panel is not there
    }
    /// <summary>Where the help starts: piece 29 of the keys, the same as the field menu's.</summary>
    private readonly Vector2 _said;

    private string NameOf(Skill s) => _book.NameOf(s);

    /// <summary>What to write on the label while acting, and with what sign in front.</summary>
    public string TitleOf(Fighter who, Skill s, Order o) => o?.Item?.Name ?? (s != null ? NameOf(s) : who.Hero ? o?.Gun == true ? "Shoot" : "Attack" : SkillBook.BlowOf(who.Strike.Element));
    public int SignOf(Fighter who, Skill s, Order o) => s != null ? IconOf(s) : o?.Item != null ? 47 : SkillBook.SignOf((o?.Gun == true && who.Gun is { } gun ? gun : who.Strike).Element);

    private string HelpOf(Skill s) => _book.HelpOf(s);
    private static int IconOf(Skill s) => SkillBook.SignOf(s);

    // Top screen: Press Turn icons, cursor, affinities

    private partial class Overlay : Node2D
    {
        private readonly BattleMenu _menu;
        private Piece.Leaf _sparks, _tag;
        public Overlay(BattleMenu menu) => _menu = menu;
        public override void _Ready()
        {
            AddChild(_tag = new Piece.Leaf(_menu.DrawTagSheet) { ShowBehindParent = true });
            AddChild(_sparks = new Piece.Leaf(_menu.DrawHalving) { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } });
        }
        public override void _Draw() { _menu.DrawTop(this); _sparks.QueueRedraw(); _tag.Scale = Vector2.One * _menu.Pixel; _tag.QueueRedraw(); }
    }

    private (int From, int To, double At) _spent;

    /// <summary>The icons beyond those left go away: before there were <paramref name="had"/>.</summary>
    public void Spent(TurnIcons had)
    {
        _spent = (Icons.Total, had.Total, _time);
        for (int i = had.Total; i < Icons.Total && i < 10; i++) _given[i] = _time;
        for (int i = Icons.Whole; i < Math.Min(had.Whole, Icons.Total) && i < 10; i++) _halved[i] = _time;
        if (Icons.Halved(had)) _halves = _time + Banners.IconWaits / 30.0;
    }

    private double _aimed;
    /// <summary>When the icon becoming half has to sound.</summary>
    private double _halves = double.PositiveInfinity;
    /// <summary>When each icon became half: its turning counts from there.</summary>
    private readonly double[] _halved = new double[10];

    private double Since30(double when) => (_time - when) * 30;
    private Beats.IconEntry Entering(int i) => Options.Fluid ? Beats.IconEnters(Since30(_enters) + 1.01 - i * Beats.IconEvery) : Beats.IconEnters(Since(_enters) - i * Beats.IconEvery);

    /// <summary>For how many steps the icon has been starting to become half.</summary>
    private int Turned(int icon) => (int)((_time - _halved[icon]) * 30) - Banners.IconWaits;

    /// <summary>The flash of the one becoming half: it adds to what is below.</summary>
    private void DrawHalving(CanvasItem on)
    {
        float pixel = Pixel;
        for (int i = Icons.Whole; i < Icons.Total && i < 10; i++)
        {
            var flash = (Scale: 0f, Light: 0f, Turn: 0f);
            if ((flash = Fluent.Of(Beats.HalfFlash, Since30(_halved[i]) - Banners.IconWaits, 2)).Light <= 0) continue;
            var icon = new Vector2(GetViewportRect().Size.X - 400 * pixel, 0) + _up.Place(TurnSlots + i).GetCenter() * pixel;
            on.DrawSetTransform(icon, EnemyTurn ? -flash.Turn : flash.Turn, new Vector2(pixel, pixel) * flash.Scale);
            _up.Draw(on, EnemyTurn ? FlashTheirs : FlashMine, Vector2.Zero, new Color(1, 1, 1, flash.Light));
        }
        for (int i = 0, entered = Since(_enters); entered > 0 && i < Icons.Total && i < 10; i++) // the glows of those coming in
        {
            var entry = Entering(i);
            var at = new Vector2(GetViewportRect().Size.X - (400 - 120 * Aside()) * pixel, 0) + _up.Place(TurnSlots + i).GetCenter() * pixel;
            void Lit(int part, float scale, float light)
            {
                if (light <= 0) return;
                on.DrawSetTransform(at, 0, new Vector2(pixel, pixel) * scale);
                _up.Draw(on, part, _up.Laid(part), new Color(1, 1, 1, light));
            }
            Lit(EnemyTurn ? HalfVeil + 1 : HalfVeil, entry.GlowScale, entry.Glow);
            Lit(EnemyTurn ? RingMine + 1 : RingMine, entry.RingScale, entry.Ring);
        }
        on.DrawSetTransform(Vector2.Zero);
        foreach (var f in AllEnemies) DrawBurst(on, f, ChestOf(f) / pixel, new Vector2(pixel, pixel));
    }

    private int Marked => (int)((_time - _aimed) * 30) - Beats.AimWaits;
    /// <summary>The pointer on the enemies is seen.</summary>
    private bool Marking => Now == Page.Target && AtFoes && Marked >= 0;
    public bool Marks(Fighter foe) => Marking && Aims(foe);

    /// <summary>The name plate is on a sheet of its own, clipped: it unrolls from the body outward.</summary>
    private void DrawTagSheet(CanvasItem on)
    {
        var sheet = on.GetCanvasItem();
        if (!Marking || Wide || Pointed is not { } foe) { RenderingServer.CanvasItemSetClip(sheet, false); return; }
        float pixel = Pixel, wide = GetViewportRect().Size.X / pixel - 400, body = ChestOf(foe).X / pixel, shown = Fluent.Of(Beats.TagShown, MarkedFor);
        bool right = body <= 210 + wide / 2;
        float far = right ? _up.Place(TagRight).Position.X + wide + _up.Place(TagLeft).Size.X : _up.Place(TagLeft).Position.X, to = body + (far - body) * shown;
        RenderingServer.CanvasItemSetCustomRect(sheet, true, new Rect2(Math.Min(body, to), 0, Math.Abs(to - body), 240));
        RenderingServer.CanvasItemSetClip(sheet, shown < 1);
        DrawTag(on, foe, pixel);
    }

    private void DrawTop(Node2D on)
    {
        float pixel = Pixel;
        if (!_talking && !Bare && Since(_enters) is >= 1 and var entered) DrawIcons(on, pixel, entered);
        on.DrawSetTransform(Vector2.Zero, 0, new Vector2(pixel, pixel));
        foreach (var f in AllEnemies)
        {
            if (Smirked(f) is { } smirk)
            {
                var (scale, light, _, _) = SmirkMark.Word(smirk, true);
                DrawSmirk(on, ChestOf(f) / pixel, scale, light);
            }
            DrawNotices(on, f, EnemyPlaces, NumbersOf(f, false) / pixel, NumbersOf(f, true) / pixel);
        }
        if (!Marking || Enemies.Count == 0) return;
        int type = Picked.Order.Skill?.Kind ?? 0;
        foreach (var foe in Enemies.Where(Aims).Take(5)) // the game marks five at most (0x002293B0)
        {
            var (kind, pierced) = BattleRules.Facing(foe, Picked.Element, type, Actor);
            var (mark, word) = Beats.Aim(Known(foe), kind, pierced, foe.Smirking, foe.HpPercent < 20, Step);
            var body = ChestOf(foe) / pixel;
            // Under the mark, the shield: only if it is what reflects (0x002295D8). It is seen also on those one does not know.
            if (kind == 3 && (type == 0 ? foe.Tetrakarn : foe.Makarakarn))
            {
                var (light, turn) = Fluent.Of(k => { var (lit, by) = Beats.Shield(k); return (lit, (float)by); }, MarkedFor);
                if (light < 0) light = 0;
                _up.DrawShield(on, body, type == 0 ? new Color(0.8235f, 0.4314f, 0.2353f) : new Color(0.2353f, 0.4314f, 0.8235f), light, Mathf.DegToRad(turn));
            }
            _up.Draw(on, mark, body);
            if (word is { } w) _up.Draw(on, w, body);
        }
    }

    /// <summary>The top right corner: whose turn it is and how many icons they have left. Before a turn begins there is nothing.</summary>
    private void DrawIcons(Node2D on, float pixel, int entered)
    {
        // the places are for a screen 400 wide: here we stay attached to the right side
        on.DrawSetTransform(new Vector2(GetViewportRect().Size.X - (400 - 120 * Aside()) * pixel, 0), 0, new Vector2(pixel, pixel));
        var (aside, above) = Beats.RibbonOut(Math.Max(Beats.RibbonTakes + 1 - Fluent.Step(Since30(_enters) + 1.01), Fluent.Step(Math.Clamp(Since30(_retires), -9999, 9999) + 0.01)));
        if (aside < 50) _up.Draw(on, _ribbon ? EnemyRibbon : PlayerRibbon, new Vector2(aside, above));
        Beats.IconEntry Entry(int i) => Entering(i);
        float Given(int i) => Math.Clamp(Fluent.Step(Math.Clamp(Since30(_given[i]) + 1.01, -9999, 9999)) / 4f, 0, 1);
        // The half ones are the last (0x001F52E8): a still figure, a veil that comes and goes, another rhombus for half of the round, and a ring that widens.
        for (int i = 0; i < Icons.Total && i < 10; i++)
        {
            var icon = _up.Place(TurnSlots + i).GetCenter();
            int turn = Turned(i) - Beats.HalfStarts;
            double turning = (_time - _halved[i]) * 30 - Banners.IconWaits - Beats.HalfStarts;
            bool half = i >= Icons.Whole && turn >= 0;
            int halo = EnemyTurn ? HaloTheirs : HaloMine;
            void Grown(int part, float scale, float light) => _up.Draw(on, part, new Rect2(icon + _up.Laid(part).Position * scale, _up.Laid(part).Size * scale), new Color(1, 1, 1, light));
            var entry = Entry(i);
            if (Math.Min(entry.Rhomb, Given(i)) is < 1 and var small) { if (small > 0) Grown(EnemyTurn ? TurnTheirs : TurnMine, small, 1); }
            else if (half && turn % Beats.HalfRound < Beats.HalfGlows) Grown(halo, 1, 1);
            else _up.Draw(on, EnemyTurn ? TurnTheirs : TurnMine, icon);
            if (half)
            {
                Grown(EnemyTurn ? HalfVeil + 1 : HalfVeil, 1, Fluent.Of(Beats.HalfVeil, turning)); // 0x001E0D7C
                var (scale, light) = Fluent.Of(Beats.HalfRing, turning, 0.5f);
                if (light > 0) Grown(halo, scale, light);
            }
        }
        for (int i = 0; i < Icons.Total && i < 10; i++) // in front of everything: the neighbors' halos do not cover them
        {
            if (Entry(i) is not { Figure: true } entry) continue;
            int figure = entry.Still || i >= Icons.Whole && Turned(i) >= Beats.HalfStarts ? HalfFigure : TurnFigure + Beats.Pose(Step);
            var at = _up.Place(FigureSlots + i).GetCenter();
            if (Given(i) is < 1 and var size) _up.Draw(on, figure, new Rect2(at + _up.Laid(figure).Position * size, _up.Laid(figure).Size * size));
            else _up.Draw(on, figure, at);
        }
        float left = Fluent.Of(Banners.SpentIcon, (_time - _spent.At) * 30 - Banners.IconWaits);
        for (int i = _spent.From; left > 0 && i < _spent.To && i < 10; i++)
        {
            Rect2 Grown(int part, Vector2 at) => new(at + _up.Place(part).Position * left, _up.Place(part).Size * left);
            _up.Draw(on, EnemyTurn ? TurnTheirs : TurnMine, Grown(EnemyTurn ? TurnTheirs : TurnMine, _up.Place(TurnSlots + i).GetCenter()));
            _up.Draw(on, TurnFigure, Grown(TurnFigure, _up.Place(FigureSlots + i).GetCenter()));
        }
    }

    /// <summary>Level, race and name of the one aimed at, on the side where there is room, and the line that reaches them (0x002EB39C, 0x00342B54, 0x00343094).</summary>
    private void DrawTag(CanvasItem on, Fighter target, float pixel)
    {
        float wide = GetViewportRect().Size.X / pixel - 400;
        var body = ChestOf(target) / pixel;
        bool right = body.X <= 210 + wide / 2;
        var at = _up.Place(right ? TagRight : TagLeft).Position;
        at = new Vector2(right ? at.X + wide : at.X, _up.Place(TagLeft).Position.Y);
        var end = new Vector2(right ? at.X : at.X + _up.Place(TagLeft).Size.X, at.Y + 10);
        // it goes out straight for 16 pixels, then goes to the body; if it is wider than tall, the elbow moves until the last stretch is at 45 degrees
        float knee = end.X + (right ? -16 : 16), high = Math.Abs(end.Y - body.Y);
        if (Math.Abs(knee - body.X) > high) knee = body.X + (right ? high : -high);
        var ink = new Color(target.HpPercent < 20 ? 0xD81010FF : 0x72E027FF); // the colors of clips 107 and 110
        on.DrawPolyline(new[] { body, new Vector2(knee, end.Y), end }, ink, 1);
        at.Y += Fluent.Of(Beats.Sway, MarkedFor);
        _up.Draw(on, Tag, at);
        for (int digit = 0, level = target.Level; digit < 2 && (level > 0 || digit == 0); digit++, level /= 10) _numbers.Draw(on, level % 10, at + _up.Place(69 + digit).Position);
        _small.Draw(on, RaceOf(target), at + _up.Place(71).Position, Colors.Black);
        _small.Draw(on, target.Name, at + _up.Place(72).Position, Colors.White);

    }
}
