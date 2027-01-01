using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Field;
using Burroughs.Formats;

namespace Burroughs.Play;

/// <summary>
/// A game: everything that stays when going from the map to the town, to a battle and to a save. A new game is a new object, and
/// nothing of the previous one remains.
/// </summary>
public sealed partial class Playthrough
{
    /// <summary>The clothes the story begins with, read in the memory of the original.</summary>
    public static readonly int[] Uniform = { 61, 420, 540, 660, 661 };
    /// <summary>How many of each item you can carry.</summary>
    public const int MostOfOne = Hoard.Most;
    private const int Prentice = 0, Fellow = 1, Master = 2;

    private readonly Func<double> _clock;
    private readonly GameRandom _dice;
    private double _before, _since;

    /// <param name="clock">The seconds going by, from any starting point.</param>
    public Playthrough(Func<double>? clock = null, uint seed = 0)
    {
        (_clock, _dice) = (clock ?? (() => 0), new GameRandom(seed));
        _since = _clock();
        SortMenu.Forget(Sorts);
        Quests = new() { Leaning = () => Leaning, Accompany = demon => { foreach (var g in Guests) this[g.Flag] = g.Demon == demon; }, Wipe = () => { for (int flag = 0x500; flag < 0x520; flag++) Flags.Remove(flag); for (int slot = 0; slot < Sentry.Slots; slot++) Flags.Remove(Sentry.FirstBeaten + slot); } };
    }

    public string HeroName { get; set; } = "Flynn";
    /// <summary>The name given to the Naraku terminal; nothing if it is still called what the table calls it.</summary>
    public string? TerminalName { get; set; }
    /// <summary>What Flynn wears when the party gathers for the first time.</summary>
    public IReadOnlyList<int> Clothes { get; set; } = Uniform;
    /// <summary>It is a real game, started or resumed from the title screen: only these are saved.</summary>
    public bool Playing { get; set; }
    /// <summary>Begin: from here it is a real game.</summary>
    public Playthrough Begin() { Playing = true; return this; }
    /// <summary>You are playing the story, and not trying a scene on its own.</summary>
    public bool Underway => Playing || Flags.Count > 0;

    public FlagSet Flags { get; } = new();
    public QuestLog Quests { get; }
    /// <summary>Who accompanies us without being in the party.</summary>
    public List<int> Beside { get; } = new();
    /// <summary>The opened chests and the crystals.</summary>
    public HoardMemory Hoarded { get; } = new();
    /// <summary>What has been discovered on the minimap of the places (<c>Mapper</c>).</summary>
    public HashSet<int> Charted { get; } = new();
    /// <summary>The maps the Gauntlet has scanned: the others do not have a name yet (<see cref="Survey"/>).</summary>
    public HashSet<int> Surveyed { get; } = new();
    /// <summary>The marks of the map already examined, by row of the door table (0x00208B00).</summary>
    public HashSet<int> Spotted { get; } = new();
    /// <summary>Which of the three camera distances has been chosen in the dungeons.</summary>
    public int Zoom { get; set; }
    /// <summary>How many times you have started again after an ending: the "Cycle" tag says one more.</summary>
    public int Cycle { get; private set; }
    public const int MostCycles = 0x270F;
    public int Macca
    {
        get => _macca;
        set { Deeds.Add(Deed.Earned, value - _macca); _macca = value; } // 0x00295EAC
    }
    private int _macca;
    /// <summary>The counts of the Play Log.</summary>
    public Deeds Deeds { get; } = new();
    /// <summary>The bag, by item number: the same on the map, in battle and in town.</summary>
    /// <summary>The Gauntlet: it is there from the start of every game, even after an ending (0x0026FBA0).</summary>
    public const int Gauntlet = 880;
    public Dictionary<int, int> Bag { get; } = new() { [Gauntlet] = 1 };
    /// <summary>The points for the Gauntlet's Apps: ten at each of Flynn's levels.</summary>
    public int AppPoints { get; set; }
    /// <summary>The Gauntlet Apps you have.</summary>
    public HashSet<int> Apps { get; } = new();
    /// <summary>The goods already seen in the shops (0x00343E44).</summary>
    public HashSet<int> Seen { get; } = new();
    public Sales Sales { get; } = new();
    /// <summary>How each list was sorted last time (0x002A0FAC). They are in the game, next to the phases of the offers.</summary>
    public Dictionary<int, int> Sorts { get; } = new();
    /// <summary>From which second of play each of those buyers wants more. The game takes one away every minute (0x00105338).</summary>
    public Dictionary<int, int> Resting { get; } = new();
    public void Rest(int who, int minutes) => Resting[who] = Seconds + minutes * 60;
    /// <summary>The random Domains undone: until which second of play they are gone; <see cref="Never"/> if they do not come back (0x0027D850).</summary>
    public Dictionary<int, int> Dens { get; } = new();
    /// <summary>The one you are in now.</summary>
    public SavedDen? Den { get; set; }
    public const int Never = -1;
    public void Doze(int den, int minutes) => Dens[den] = minutes == 0 ? Never : Seconds + minutes * 60;
    public bool Dozes(int den) => Dens.GetValueOrDefault(den) is var due && due != Never && Seconds < due;
    public bool Spent(int den) => Dens.GetValueOrDefault(den) == Never;
    /// <summary>The sentries that move, and at which stop they are.</summary>
    public Patrols Patrols { get; } = new();
    public bool Rested(int who) => Seconds >= Resting.GetValueOrDefault(who);
    /// <summary>The current offers. Every quarter hour of play they are drawn again: it is enough to ask for them often.</summary>
    public Sales SalesNow(IReadOnlyList<SaleRow> rows) { Sales.Reach(Seconds, rows, Flags.Contains, _dice.UpTo); return Sales; }
    /// <summary>How fond each demon is of us, and which have already been with us.</summary>
    public Dictionary<int, int> Fondness { get; } = new();
    public HashSet<int> Registered { get; } = new();
    /// <summary>The compendium: each demon as it was when it was written. It is written by itself the first time you have it, then only by hand (0x0029C178).</summary>
    public Dictionary<int, FighterRecord> Ledger { get; } = new();
    /// <summary>The demons beaten at least once: some fusions ask for it.</summary>
    public HashSet<int> Beaten { get; } = new();
    /// <summary>
    /// Whether an enemy's affinities are known (0x0029EC6C): you have had it (0x001A7CAC) or beaten it, at the end of the battle (0x001FD638), it or another
    /// form of it. 801 and 802 are known already at the start of the game (measured).
    /// </summary>
    public bool Knows(EnemySheet who) => who.Listed && who.Kin.Prepend(who.Id).Any(d => d is 801 or 802 || Registered.Contains(d) || Beaten.Contains(d));

    /// <summary>The terminals already seen: you can go back to them from another.</summary>
    public HashSet<int> Terminals { get; } = new();
    /// <summary>Positive or negative according to the answers given (command 07D). The game keeps it secret.</summary>
    public int Leaning { get; set; }
    /// <summary>How much you owe Charon, and how many times you have met him.</summary>
    public int Debt { get; set; }
    public int Defeats { get; set; }
    /// <summary>0 Prentice, 1 Fellow, 2 Master: you always start from the first, as in the original game.</summary>
    public int Difficulty { get; private set; }

    /// <summary>The story encounter waiting for the next enemy touched; zero if there is none (0x0026FCA0 writes it, 0x002FAF3C reads it).</summary>
    public int Ambush { get; set; }
    /// <summary>The encounter a script wants right away; zero if there is none.</summary>
    public int Duel { get; set; }
    /// <summary>The event to open on returning from a won battle.</summary>
    public string? AfterBattle { get; set; }
    /// <summary>The event that follows the battle asked for by a script, if it is won.</summary>
    public NextEvent? Sequel { get; set; }
    /// <summary>The demons beaten in the last battle, for the hunts: the count is done by whoever knows the quests.</summary>
    public List<int> Fallen { get; } = new();

    /// <summary>Where you are going, what happens on arrival and which town screen to open.</summary>
    public (int Map, int Part, int Place)? Travel { get; set; }
    public string? OnArrival { get; set; }
    public int? Town { get; set; }
    /// <summary>Where a just reopened game resumes from; whoever puts it back on stage removes it.</summary>
    public SavedPlace? Place { get; set; }

    /// <summary>For how many seconds the game has been played.</summary>
    public int Seconds => (int)(_before + _clock() - _since);

    public void Give(int item, int many)
    {
        int had = Bag.GetValueOrDefault(item);
        if (many > 0) Quests.Found(item, had, many);
        Bag[item] = Math.Clamp(had + many, 0, MostOfOne);
    }

    /// <summary>You have never had one: in the original it is a bit at +0xF49 of the save (0x0025B920), here it is the bag, which remembers the zero of what runs out.</summary>
    public bool Fresh(int item) => !Bag.ContainsKey(item);

    /// <summary>
    /// The jailers allow going to Fellow and back (flag 1367, 0x0018BE84). In the original it is done from the settings menu.
    /// </summary>
    public bool Ease()
    {
        if (!Flags.Contains(Charon.Warned)) return false;
        return Grade(Difficulty == Prentice ? Fellow : Prentice);
    }

    /// <summary>Which ones can be chosen, in the original's order: the jailers give Fellow, an ending gives Master (0x0018B878).</summary>
    public int[] Grades => (Flags.Contains(Charon.Warned), Flags.Contains(Expert)) switch
    {
        (true, true) => new[] { Fellow, Prentice, Master }, (true, false) => new[] { Fellow, Prentice }, (false, true) => new[] { Prentice, Master }, _ => new[] { Prentice },
    };

    public bool Grade(int level)
    {
        if (level == Difficulty || !Grades.Contains(level)) return false;
        Difficulty = level;
        if (level == Fellow) Deeds.Add(Deed.GivenUp); // whoever goes to Fellow has given up once (0x0018BE74)
        return true;
    }

    // ---- the party

    /// <summary>The tables the party is born from. Without them, the party stays empty.</summary>
    public Roster? Roster { get; set; }
    /// <summary>All who follow us, Flynn and the fallen included. Empty until the party is gathered.</summary>
    public Fighter[] Squad
    {
        get => _squad;
        set { Remember(); _squad = value; }
    }
    private Fighter[] _squad = Array.Empty<Fighter>();

    /// <summary>
    /// The skills one of our demons has had, even only once: on joining the party, being born, transforming or learning them (0x0029C084 and 0x0029565C, one bit
    /// each at +0x24BC4). They are the ones that can be searched for at Mido's (0x002A043C, 0x001A14E4).
    /// </summary>
    public bool Skilled(int skill) => _skilled.Contains(skill) || Squad.Any(f => !f.Hero && (f.Skills.Contains(skill) || f.Forgotten.Contains(skill)));
    private readonly HashSet<int> _skilled = new();
    private void Remember() { foreach (var f in _squad) if (!f.Hero) { _skilled.UnionWith(f.Skills); _skilled.UnionWith(f.Forgotten); } }
    public Fighter? Hero => Squad.FirstOrDefault(f => f.Hero);
    /// <summary>How many demons are with us.</summary>
    public int Followers { get { Gather(); return Squad.Count(f => !f.Hero); } }

    /// <summary>The party is standing: the hero has at least half HP, and half the companions are alive. It is our own way of deciding when to save automatically.</summary>
    public bool Fit => Hero is { } hero && hero.Hp * 2 >= hero.MaxHp && Squad.Count(f => f.Hp > 0) * 2 >= Squad.Length;

    /// <summary>If there is no one yet, there is Flynn.</summary>
    /// <returns>True if the party was born just now.</returns>
    public bool Gather()
    {
        if (Squad.Length > 0 || Roster == null) return false;
        Squad = new[] { Roster.Hero(HeroName, Clothes) };
        return true;
    }

    /// <summary>How many you have, including the one Flynn is wearing, which is not in the bag.</summary>
    public int Have(int item) => Bag.GetValueOrDefault(item) + (Wears(item) ? 1 : 0);
    public bool Wears(int item) => Hero?.Worn.Any(g => g.Id == item) == true;

    /// <summary>Flynn puts on something he has in the bag, and puts back what he takes off.</summary>
    public bool Wear(int item)
    {
        if (Hero is not { } hero || Roster == null || Bag.GetValueOrDefault(item) < 1 || Wears(item)) return false;
        int off = Roster.Dress(hero, item);
        if (off < 0) return false;
        Give(item, -1);
        if (off > 0) Give(off, 1);
        return true;
    }

    /// <summary>The story puts on him something it has just given him, if it is his kind of thing.</summary>
    public bool Don(int item) => Roster?.GearOf(item)?.Suits(Leaning) == true && Wear(item);

    /// <summary>What Flynn would become with something on: a copy, he does not change.</summary>
    public Fighter? Trying(int item)
    {
        if (Hero is not { } hero || Roster == null) return null;
        var copy = Roster.Again(hero.Record());
        return Wears(item) || Roster.Dress(copy, item) >= 0 ? copy : null;
    }

    /// <summary>Everyone to one level, for tests.</summary>
    public void Rise(int level) { if (Roster != null) foreach (var f in Squad) f.Rise(level, Roster.Growth, _dice); }

    /// <summary>How many fight.</summary>
    public const int Fielded = 4;
    private readonly Fighter?[] _posts = new Fighter?[Fielded - 1];
    private readonly HashSet<Fighter> _met = new();

    /// <summary>
    /// The three slots next to Flynn. Who arrives takes the first empty one, except one born from a fusion; from the menu's Stock they can be changed, and a slot can stay empty (measured in the original,
    /// the function has not been read).
    /// </summary>
    public IReadOnlyList<Fighter?> Posts
    {
        get
        {
            Gather();
            for (int i = 0; i < _posts.Length; i++) if (_posts[i] is { } gone && !Squad.Contains(gone)) _posts[i] = null;
            _met.IntersectWith(Squad);
            foreach (var f in Squad) if (!f.Hero && _met.Add(f) && Array.IndexOf(_posts, null) is >= 0 and var free) _posts[free] = f;
            return _posts;
        }
    }

    /// <summary>A demon into a slot: whoever was there goes back to the stock. The same demon into its own slot goes back to the stock itself, and the slot stays empty.</summary>
    public bool Post(Fighter who, int seat)
    {
        if (who.Hero || seat < 0 || seat >= _posts.Length || !Squad.Contains(who)) return false;
        int now = Posts.ToList().IndexOf(who);
        if (now >= 0 && now != seat || now < 0 && who.Fallen) return false; // a fallen one cannot be fielded (measured in the original)
        _posts[seat] = now == seat ? null : who;
        return true;
    }

    /// <summary>
    /// A fallen demon goes back to the stock and the slot stays empty, even after the battle ends: the three bytes at +0x9194 become -1 (measured in the original). Flynn stays where he is.
    /// </summary>
    public void Bury()
    {
        _ = Posts;
        for (int i = 0; i < _posts.Length; i++) if (_posts[i] is { Fallen: true }) _posts[i] = null;
    }

    /// <summary>
    /// Who takes the field: Flynn and whoever is in the three slots. A fallen demon has already left its slot (<see cref="Bury"/>), and the stock does not replace it by itself.
    /// </summary>
    public Fighter[] Afield
    {
        get => Squad.Where(f => f.Hero).Concat(Posts.OfType<Fighter>()).ToArray();
    }

    /// <summary>Who takes the field: whoever is standing, but if it is another wave of the same battle the same ones as before stay, even Flynn on the ground.</summary>
    public Fighter[] Into(bool carries, Fighter[] before) => carries ? before : Afield;

    /// <summary>The experience of a quest: Flynn's level gives its size (0x00333FC4).</summary>
    public IReadOnlyList<Gain> Study(QuestPay pay)
    {
        Gather();
        if (Roster is not { Growth: var growth } || Hero is not { } hero) return Array.Empty<Gain>();
        var field = Afield;
        return growth.Study(pay.Worth(growth.Measure(hero.Level)), field, Squad.Except(field).ToArray(), _dice);
    }

    /// <summary>Flynn's level, how much is left to the next one and how much it costs.</summary>
    public (int Level, int Left, int Step) Standing
    {
        get
        {
            Gather();
            if (Roster == null || Hero is not { } hero) return (1, 0, 0);
            long step = Roster.Growth.Next(hero.Level);
            return (hero.Level, (int)(step - hero.Experience), (int)step);
        }
    }

    private const int HpRecovery = 104, MpRecovery = 100, HpBand = 678, MpBand = 683, HpWalker = 454, MpWalker = 455;
    /// <summary>How often you recover while walking. On the world map the distance counts half.</summary>
    public const float RecoversEvery = 1500;
    private float _strolled;

    /// <summary>Estoma Sword (0x001F8CD8): it is active. As long as it is, enemies weaker than Flynn vanish instead of fighting.</summary>
    public bool Estoma { get; private set; }
    private float _brandished;
    /// <summary>It ran out while walking: a map script says so.</summary>
    public bool EstomaOver { get; private set; }
    public const float EstomaLasts = 30000;
    public void Brandish() => (Estoma, EstomaOver, _brandished) = (true, false, 0);
    /// <summary>True only once, when there is something to say.</summary>
    public bool TakeEstomaOver() { bool over = EstomaOver; EstomaOver = false; return over; }
    /// <summary>Burroughs's last warning about who is waiting in a place (<see cref="Burroughs.Formats.Omen"/>), -1 if none: as long as that one holds it is not repeated.</summary>
    public int Warned { get; set; } = -1;
    /// <summary>The piles of junk already knocked down with the sword (<see cref="Burroughs.Field.Barricade"/>), by row.</summary>
    public HashSet<int> Broken { get; } = new();

    /// <summary>
    /// You have walked (0x001FAF88, 0x002FBF38): every fifteen meters, whoever has the Recovery Apps gets back some HP and MP. True if someone got some.
    /// </summary>
    public bool Stroll(float distance)
    {
        if (Estoma && (_brandished += distance) > EstomaLasts) (Estoma, EstomaOver) = (false, true); // 0x001FAFC0
        if ((_strolled += distance) <= RecoversEvery) return false;
        _strolled -= RecoversEvery;
        if (Hero is not { Hp: > 0 } hero) return false;
        int before = Squad.Sum(f => f.Hp + f.Mp);
        Recover(hero, HpRecovery, HpBand, HpWalker, f => f.MaxHp, (f, more) => f.Hp = Math.Min(f.MaxHp, f.Hp + more));
        Recover(hero, MpRecovery, MpBand, MpWalker, f => f.MaxMp, (f, more) => f.Mp = Math.Min(f.MaxMp, f.Mp + more));
        return Squad.Sum(f => f.Hp + f.Mp) != before;
    }

    /// <summary>0x003A68E0 and 0x003A6BA4: 2% with the first App, 5% with the second or with the party one, 2% more with the accessory; and the demons on the field that
    /// have the skill recover 2% of it anyway.</summary>
    private void Recover(Fighter hero, int app, int band, int skill, Func<Fighter, int> most, Action<Fighter, int> give)
    {
        bool all = Apps.Contains(app + 3);
        int share = all || Apps.Contains(app + 1) ? 5 : Apps.Contains(app) ? 2 : 0;
        int own = share + (Wears(band) ? 2 : 0);
        if (own > 0) give(hero, most(hero) * own / 100);
        foreach (var demon in Posts.OfType<Fighter>().Where(f => f.Hp > 0 && (f.Ailments & (1 << (int)Ailment.Lost)) == 0))
        {
            if (all) give(demon, most(demon) * share / 100);
            if (demon.Skills.Contains(skill)) give(demon, most(demon) * 2 / 100);
        }
    }

    /// <summary>A night in the barracks: everyone, fallen included (0x002D88A0).</summary>
    public void Rest() { Gather(); foreach (var f in Squad) f.Rest(); }

    // ---- the Apps

    /// <summary>
    /// Buys an App with points (0x0026E690): it takes effect at once. The slot ones give every demon one more box, including those already there.
    /// </summary>
    public bool Buy(GauntletApp app)
    {
        if (app.StateFor(Hero?.Level ?? 1, AppPoints, Flags.Contains, Apps.Contains) != AppState.Ready) return false;
        AppPoints -= app.Cost;
        Apps.Add(app.Id);
        Unteach();
        Widen();
        return true;
    }

    /// <summary>The Burroughs lessons that end by buying an App (0x0026E690): the flag that keeps the menu locked, and the App.</summary>
    private static readonly (int Flag, int App)[] Courses = { (0x520, Scout), (0x521, GauntletApp.Fusion), (0x527, Mapper.App) };
    /// <summary>The only App the current lesson shows (0x00329404), or nothing.</summary>
    public int? Taught => Courses.Where(l => Flags.Contains(l.Flag)).Select(l => (int?)l.App).FirstOrDefault();

    /// <summary>Once the App is bought, the lesson is over. It also applies to someone who already has the App from a game saved before this existed: otherwise the menu would stay locked forever.</summary>
    public void Unteach()
    {
        foreach (var (flag, app) in Courses) if (Apps.Contains(app)) Flags.Remove(flag);
        // In the original game one lesson ends before another begins. Two together come from a game saved when they were not yet done: the menu would be entirely off. Ours, not in the original.
        int[] all = Courses.Select(c => c.Flag).Append(ChallengeCourse).Where(Flags.Contains).ToArray();
        if (all.Length > 1) foreach (int flag in all) Flags.Remove(flag);
    }
    /// <summary>The lesson on Challenge Quests, which does not end by buying (0x00195890).</summary>
    private const int ChallengeCourse = 533;

    /// <summary>The Apps Burroughs has already mentioned, or that have been seen on the page (0x002DFE88).</summary>
    public HashSet<int> Noticed { get; } = new();
    /// <summary>Marks as seen the Apps on display and the bought ones.</summary>
    /// <returns>Whether there was a new one to buy.</returns>
    public bool Notice(IEnumerable<GauntletApp> all)
    {
        bool fresh = false;
        foreach (var app in all)
            if (!Noticed.Contains(app.Id) && app.StateFor(Hero?.Level ?? 1, AppPoints, Flags.Contains, Apps.Contains) is not AppState.Hidden and var state)
            {
                Noticed.Add(app.Id);
                fresh |= state != AppState.Owned;
            }
        return fresh;
    }
    /// <summary>What Burroughs says to someone standing still.</summary>
    public IdleTalk Idle { get; } = new();
    private double _kept;
    /// <summary>Saved, or resumed: the game counts from here (0x0026B734).</summary>
    public void Kept() => _kept = Seconds;
    /// <summary>Which line it says now.</summary>
    public int Chat() => Idle.Say(Followers == 0, Deeds[(int)Deed.Saves] == 0 ? null : (int)(Seconds - _kept), Hero is { } h && h.Hp < h.MaxHp / 2);

    private const int FirstSmoother = 12, Smoothers = 4, FirstRoom = 73, Rooms = 16;
    /// <summary>The Demon Enhancer Apps: which stat each one pushes.</summary>
    private static readonly (int App, int Stat)[] Enhancers = { (7, 0), (11, 1), (10, 2), (8, 3), (9, 4) };
    /// <summary>The App without which nobody is recruited: Burroughs shows it after the first quest, and it costs one point.</summary>
    public const int Scout = 46;
    private const int ScoutShown = 1034;

    /// <summary>The Apps apply to all demons: skill slots (0x0029CB94), MP saved (0x0029ABC0), boosted stats (0x003C26D0).</summary>
    public void Widen() { foreach (var f in Squad) if (f.Hero) f.Slots = Cathedral.OwnSlots(Apps.Contains); else Tune(f); }

    public Fighter Tune(Fighter f)
    {
        (f.Slots, f.Thrift) = (Cathedral.Slots(Apps.Contains), Enumerable.Range(FirstSmoother, Smoothers).Count(Apps.Contains));
        f.Pushed = Enhancers.Where(e => Apps.Contains(e.App)).Select(e => e.Stat).ToArray();
        return f;
    }

    // ---- how demons grow

    /// <summary>What happens to one that has just leveled up, besides learning: it is decided only once, here.</summary>
    public Omens Foresee(Gain gain) => gain.Levels > 0 && !gain.Who.Hero && Roster?.Maturing is { } rules
        ? rules.Read(gain.Who, gain.From, gain.Knew, Fondness.GetValueOrDefault(gain.Who.Demon), Apps.Contains, Has, _dice) : Omens.None;

    /// <summary>At every level gained a demon grows fonder of us (0x003C27C4), and this already counts for what happens to it now (0x0018D2E0).</summary>
    public void Cherish(IEnumerable<Gain> gains)
    {
        foreach (var g in gains)
            if (!g.Who.Hero && g.Levels > 0) Fondness[g.Who.Demon] = Math.Min(Fondness.GetValueOrDefault(g.Who.Demon) + g.Levels * FondPerLevel, Negotiation.MostFond);
    }
    private const int FondPerLevel = 50;

    private bool Has(int demon) => Squad.Any(f => !f.Hero && f.Demon == demon);

    /// <summary>Which box mutates and into what; skill 0 if the roll misses, and then nothing happens.</summary>
    public (int Slot, int Skill) Mutation(Fighter who) => Roster?.Maturing?.Mutation(who, Apps.Contains, _dice) ?? (-1, 0);

    /// <summary>The skill a newly recruited demon learns with App 55.</summary>
    public int Lesson(Fighter who)
    {
        int skill = Roster?.Maturing?.Lesson(who, _dice) ?? 0;
        who.Hp = who.MaxHp;
        return skill;
    }

    /// <summary>The item a demon brings, 0 if it brings none: the script that tells it puts it in the bag.</summary>
    public int Present(Fighter who) => Roster?.Maturing?.Present(who, Apps.Contains, _dice) ?? 0;

    /// <summary>
    /// A demon transforms (0x0033BDC8): in its place a new one arrives, as it is by birth, with the previous skills in the free slots. Those that
    /// do not fit wait for the player to decide, as when learning.
    /// </summary>
    public Fighter? Evolve(Fighter who)
    {
        if (Roster is not { } roster || Maturing.Turns(who, Has) != Change.Ready) return null;
        var born = Tune(roster.Follower(who.Sheet!.Evolves));
        born.Descend(new[] { who }); // 0x001EC0CC
        born.Waiting.AddRange(who.Skills.Except(born.Skills));
        while (born.Waiting.Count > 0 && born.Skills.Length < born.Slots) born.Learn(born.Waiting[0]);
        born.Rest();
        int seat = Posts.ToList().IndexOf(who);
        Squad = Squad.Select(f => f == who ? born : f).ToArray();
        if (seat >= 0) _posts[seat] = born;
        _met.Add(born);
        Widen();
        Registered.Add(born.Demon);
        Ledger.TryAdd(born.Demon, born.Record());
        return born;
    }

    /// <summary>What that demon can teach Flynn; nothing if it has nothing to teach.</summary>
    public Whispering? Lessons(Fighter from) => Squad.FirstOrDefault(f => f.Hero) is { } hero && Roster is { } roster && from.Skills.Any(roster.Whispers)
        ? new Whispering(hero.Skills, hero.Slots, from.Skills, roster.Whispers) : null;

    /// <summary>Flynn is content: everything chosen takes effect now, together (0x001CFAB4).</summary>
    public void Whisper(Whispering said)
    {
        if (Roster is { } roster && Squad.FirstOrDefault(f => f.Hero) is { } hero) hero.Hear(said.Outcome(hero.RankOf, roster.Highest));
    }

    // ---- the compendium

    /// <summary>How many demons can be kept: eight, plus one for each Expand Stock up to twenty-four (0x0033522C).</summary>
    public int StockSize => LeastStock + Enumerable.Range(FirstRoom, Rooms).Count(Apps.Contains);
    public const int LeastStock = 8;
    public bool HasRoom => Followers < StockSize;

    public Grimoire? Grimoire { get; set; }

    /// <summary>A demon leaves (Delete). The compendium still remembers it.</summary>
    public bool Dismiss(Fighter f)
    {
        if (f.Hero || !Squad.Contains(f)) return false;
        Squad = Squad.Where(s => s != f).ToArray();
        return true;
    }

    /// <summary>A new demon in the party. The first time it also ends up in the compendium.</summary>
    public void Enroll(Fighter f)
    {
        Squad = Squad.Append(f).ToArray();
        Widen();
        Registered.Add(f.Demon);
        Ledger.TryAdd(f.Demon, f.Record());
    }

    /// <summary>Rewrites in the compendium a demon you have, as it is now.</summary>
    public bool Register(Fighter f)
    {
        if (f.Hero || !Squad.Contains(f)) return false;
        Ledger[f.Demon] = f.Record();
        return true;
    }

    /// <summary>
    /// Who can be rewritten in the compendium (0x0022D5C8, 0x002CD2CC): only those different from how they are written, by level, experience, maximum HP and MP, stats, or a skill that
    /// is not there. In party order.
    /// </summary>
    public Fighter[] Changed => Squad.Where(f => !f.Hero && (Recorded(f.Demon) is not { } was || (f.Level, f.Experience, f.MaxHp, f.MaxMp) != (was.Level, was.Experience, was.MaxHp, was.MaxMp)
        || !f.Stats.SequenceEqual(was.Stats) || f.Skills.Except(was.Skills).Any())).ToArray();

    /// <summary>A demon as it is written in the compendium, in full health. If it is from a save older than the compendium, as it is by birth.</summary>
    public Fighter? Recorded(int demon)
    {
        if (Roster is not { } roster || !Registered.Contains(demon)) return null;
        var f = Ledger.TryGetValue(demon, out var was) ? roster.Again(was) : roster.Follower(demon);
        Tune(f);
        f.Rest();
        return f;
    }

    public int PriceOf(Fighter f) => Grimoire?.Price(f, Difficulty, Apps.Contains) ?? 0;

    /// <summary>What is missing to recall it: first the money, then whether it is already here, then the room.</summary>
    public Hindrance WhyNot(int demon) => Recorded(demon) is not { } f ? Hindrance.Unknown : PriceOf(f) > Macca ? Hindrance.Macca : Squad.Any(x => !x.Hero && x.Demon == demon) ? Hindrance.Owned
        : HasRoom ? Hindrance.None : Hindrance.Room;

    /// <summary>Recalls it from the compendium, paying.</summary>
    public Fighter? Summon(int demon)
    {
        if (WhyNot(demon) != Hindrance.None || Recorded(demon) is not { } f) return null;
        Deeds.Add(Deed.OnCompendium, PriceOf(f));
        Macca -= PriceOf(f);
        Enroll(f);
        return f;
    }

    // ---- the Cathedral

    /// <summary>The rules of fusions. Without the tables there is no fusing.</summary>
    public Cathedral? Cathedral { get; set; }

    /// <summary>How far you have got, for fusions.</summary>
    public Progress Progress => new(Hero?.Level ?? 1, Flags.Contains, Beaten.Contains, Registered.Contains, id => Squad.Any(f => !f.Hero && f.Demon == id), Apps.Contains);

    /// <summary>What the child would be like, before deciding: without the gift, which comes later.</summary>
    public Fighter? Draft(int child, int[] skills)
    {
        if (Roster is not { } roster) return null;
        var draft = Tune(roster.Again(roster.Follower(child).Record() with { Skills = skills, Slots = Cathedral.Slots(Apps.Contains) }));
        draft.Rest();
        return draft;
    }

    /// <summary>
    /// Two demons make one (0x001893FC). The parents leave; the child is born at the level of its sheet, with the chosen skills, and shows up in full health. The
    /// fusion leaves experience to the whole party. Once in a while a different one is born.
    /// </summary>
    /// <param name="skills">The skills added to its own, among those of <see cref="Cathedral.Choices"/>: as long as there is room. In all it must have at least one.</param>
    /// <returns>Nothing if it cannot be done: then nothing changes.</returns>
    public Birth? Fuse(Fighter a, Fighter b, IReadOnlyList<int> skills)
    {
        if (Roster is not { } roster || Cathedral is not { } rules || a == b || a.Hero || b.Hero || Lends(a) is false || Lends(b) is false) return null;
        int price = PriceOf(a, b);
        if (price > Macca || !HasRoom && !Squad.Contains(a) && !Squad.Contains(b)) return null;
        var now = Progress;
        int slots = Cathedral.Slots(now.Bought), child = rules.Child(a.Demon, b.Demon);
        if (rules.Judge(child, now) != Refusal.None) return null;
        int[] choices = rules.Choices(a.Skills.Concat(b.Skills), child, Around(a, b));
        if (Inherit(child, choices, skills) is not { } all) return null;

        int stray = rules.Slips(a.Demon, b.Demon, _dice, (a.Hp <= 0 ? 1 : 0) + (b.Hp <= 0 ? 1 : 0)) ? rules.Stray(a.Demon, b.Demon, child, now, _dice) : 0;
        if (stray != 0) (child, all) = (stray, rules.StraySkills(stray, choices, slots, _dice));
        Deeds.Add(Deed.OnCompendium, price);
        Macca -= price;
        return Bring(roster, rules, child, all, new[] { a, b }, stray != 0);
    }

    /// <summary>The rules for whom you may have to carry (SubQuestData.tbb).</summary>
    public Dictionary<int, Escort> Escorts { get; set; } = new();

    /// <summary>The script of a quest abandoned from the menu: it starts when the menu closes (0x002904EC).</summary>
    public string? Upset { get; set; }

    /// <summary>Who is being carried, ready for a battle; null if there is no one.</summary>
    public Fighter? Ward()
    {
        if (Quests.Escorted is not var (demon, hp) || Roster?.Follower(demon) is not { } who) return null;
        (who.Guest, who.Ward) = (true, Escorts.GetValueOrDefault(demon) ?? new Escort(demon, false, true, false, 0, 0, 0));
        who.Hp = Math.Clamp(hp, 0, who.MaxHp);
        return who;
    }

    /// <summary>The news Mido has already given: demons by their number, special recipes with a minus sign.</summary>
    public HashSet<int> Told { get; } = new();
    /// <summary>Mido's topics already heard: the others have NEW next to them (one bit each, from +0x51 of 0x002A0FAC; 0x00200410, 0x002D7804).</summary>
    public HashSet<int> Heard { get; } = new();

    /// <summary>What Mido announces on entering, only once (command 0FB, 0x0031172C): the unite.mbm message and the demon it speaks of, if there is one.</summary>
    public (int Message, int? Demon)[] News()
    {
        if (Cathedral is not { } rules) return Array.Empty<(int, int?)>();
        var (demons, recipes) = rules.Open(Progress);
        var fresh = demons.Where(Told.Add).Select(d => (2, (int?)d)).ToArray();
        var special = recipes.Where(r => Told.Add(-1 - r.Number)).Select(r => (4, (int?)r.Child)).ToArray();
        if (fresh.Length > 0) fresh = fresh.Prepend((1, null)).ToArray();
        if (special.Length > 0) special = special.Prepend((3, null)).ToArray();
        return fresh.Concat(special).ToArray();
    }

    /// <summary>The compendium list among those that are sorted, and its four criteria (0x0022D5C8).</summary>
    public const int BookSlot = 15;
    public static readonly SortKey[] BookSorts = { SortKey.Race, SortKey.Level, SortKey.Name, SortKey.Price };

    /// <summary>
    /// The compendium sheets in the chosen order: by race and then from the strongest (0x003AD084), by sheet level (0x003AC9B4), by name (0x003AAB30), from the most expensive
    /// (0x003AAAFC). In reverse everything flips, ties included.
    /// </summary>
    public int[] Leafed(IEnumerable<int> demons)
    {
        int was = Sorts.GetValueOrDefault(BookSlot);
        int Level(int d) => Recorded(d)?.Level ?? 0;
        int Price(int d) => Recorded(d) is { } f ? PriceOf(f) : 0;
        var all = demons.Distinct();
        var sorted = (SortKey)(was & 0x7F) switch
        {
            SortKey.Level => all.OrderBy(Level).ThenBy(d => d),
            SortKey.Name => all.OrderBy(d => Roster?.NameOf(d), StringComparer.OrdinalIgnoreCase),
            SortKey.Price => all.OrderByDescending(Price).ThenBy(d => d),
            _ => all.OrderBy(d => Cathedral?.Sheet(d)?.Race).ThenByDescending(d => Cathedral?.Sheet(d)?.Level).ThenBy(d => d),
        };
        return was < 0x80 ? sorted.ToArray() : sorted.Reverse().ToArray();
    }

    /// <summary>The Analyze list, and its criteria (0x003A9D44). The place is the same as the shops': that is how it is in the original game too (0x0022FBD0).</summary>
    public const int StudySlot = 12;
    public static readonly SortKey[] StudySorts = { SortKey.Race, SortKey.Level, SortKey.Hp, SortKey.Mp, SortKey.Name };

    /// <summary>
    /// Who can be looked at in Analyze: the first 0x4FF demons, if their affinities can be known and are known (0x003A8CC0). They have the values of when they are enemies, and
    /// are in the chosen order (0x0022CB88): by race and then from the strongest (0x003AD084), from the strongest (0x003ACB24), from those with less HP or MP (0x003ACA5C, 0x003ACB64), by name
    /// (0x003AAB30). A criterion left there by a shop becomes race, and the direction stays.
    /// </summary>
    public Fighter[] Analyzed()
    {
        if (Roster == null) return Array.Empty<Fighter>();
        int was = Sorts.GetValueOrDefault(StudySlot);
        if (!StudySorts.Contains((SortKey)(was & 0x7F))) Sorts[StudySlot] = was = was & 0x80 | (int)SortKey.Race;
        var all = Roster.Foes.Where(e => e.Id is > 0 and < 0x500 && Knows(e)).Select(e => Roster.Foe(e.Id));
        IOrderedEnumerable<Fighter> Strongest(IOrderedEnumerable<Fighter> so) => so.ThenByDescending(f => Cathedral?.Sheet(f.Demon)?.Level).ThenBy(f => f.Demon);
        return Turned((SortKey)(was & 0x7F) switch
        {
            SortKey.Level => Strongest(all.OrderBy(_ => 0)),
            SortKey.Hp => Strongest(all.OrderBy(f => f.MaxHp)),
            SortKey.Mp => Strongest(all.OrderBy(f => f.MaxMp)),
            SortKey.Name => all.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase),
            _ => ByRace(all.OrderBy(_ => 0), f => f.Demon),
        }, was);
    }

    /// <summary>The stock, in all the pages that show it, and its criteria (0x0026DCB4).</summary>
    public const int StockSlot = 0;
    public static readonly SortKey[] StockSorts = { SortKey.Level, SortKey.Race, SortKey.Hp, SortKey.Mp, SortKey.Kind, SortKey.Name };

    /// <summary>
    /// The demons in the chosen order (0x0026BED8): from the strongest (0x0029226C), by race (0x001B17EC), from those with the most maximum HP or MP (0x00292200, 0x0019205C), by type and then race
    /// (0x001A8158), by name (0x001A8098). On a tie the strongest, then race, then number. In a new game you start from the strongest (0x002CF308).
    /// </summary>
    public Fighter[] Stocked(IEnumerable<Fighter> all)
    {
        int was = Sorts.GetValueOrDefault(StockSlot);
        int RaceOf(Fighter f) => Roster?.KinOf(f.Demon) ?? 0;
        IOrderedEnumerable<Fighter> Strongest(IOrderedEnumerable<Fighter> so) => so.ThenByDescending(f => f.Level).ThenBy(RaceOf).ThenBy(f => f.Demon);
        return Turned((SortKey)(was & 0x7F) switch
        {
            SortKey.Level => Strongest(all.OrderBy(_ => 0)),
            SortKey.Race => Strongest(all.OrderBy(RaceOf)),
            SortKey.Hp => Strongest(all.OrderByDescending(f => f.MaxHp)),
            SortKey.Mp => Strongest(all.OrderByDescending(f => f.MaxMp)),
            SortKey.Kind => Strongest(all.OrderBy(f => Cathedral?.Sheet(f.Demon)?.Kind).ThenBy(RaceOf)),
            SortKey.Name => all.OrderBy(f => Roster?.NameOf(f.Demon), StringComparer.OrdinalIgnoreCase),
            _ => all,
        }, was);
    }

    /// <summary>The History page of Status and its criteria (0x001CBAD0).</summary>
    public const int LineageSlot = 22;
    public static readonly SortKey[] LineageSorts = { SortKey.Race, SortKey.Summons, SortKey.Level, SortKey.Name };

    /// <summary>
    /// Who ended up in a demon's fusions, and how many times, in the chosen order (0x0032C4BC, also on opening the page: 0x001EE934): by race and then from the strongest (0x00206CBC),
    /// from those who ended up there fewer times (0x00206C38), from the strongest (0x001D1BB8), by name (0x001F61A4). It starts by race.
    /// </summary>
    public KeyValuePair<int, int>[] Ancestors(Fighter who)
    {
        int was = Sorts.GetValueOrDefault(LineageSlot);
        var all = who.Lineage.OrderBy(p => p.Key);
        return Turned((SortKey)(was & 0x7F) switch
        {
            SortKey.Race => ByRace(all.OrderBy(_ => 0), p => p.Key),
            SortKey.Summons => ByRace(all.OrderBy(p => p.Value), p => p.Key),
            SortKey.Level => ByRace(all.OrderByDescending(p => Cathedral?.Sheet(p.Key)?.Level), p => p.Key),
            SortKey.Name => all.OrderBy(p => Roster?.NameOf(p.Key), StringComparer.OrdinalIgnoreCase),
            _ => all,
        }, was);
    }

    /// <summary>The demons the search found, the special recipes, and the pairs of a demon: each has its own choice (0x0018220C, 0x001850A4, 0x00183328).</summary>
    public const int ResultSlot = 17, SpecialSlot = 18, PairSlot = 19;
    public static readonly SortKey[] ResultSorts = { SortKey.Race, SortKey.Level, SortKey.Unregistered, SortKey.Name }, PairSorts = { SortKey.Race, SortKey.Level, SortKey.Price, SortKey.Name };

    /// <summary>
    /// Who can be made, in the chosen order (0x00191CF4): by race and then from the strongest (0x00207280), by level (0x001D1C78), first those not in the compendium (0x00219624), by name
    /// (0x001F643C). On a tie race always decides. In reverse everything flips.
    /// </summary>
    public T[] Ranked<T>(IEnumerable<T> all, Func<T, int> child, int slot)
    {
        int was = Sorts.GetValueOrDefault(slot);
        var first = (SortKey)(was & 0x7F) switch
        {
            SortKey.Level => all.OrderBy(x => Cathedral?.Sheet(child(x))?.Level),
            SortKey.Unregistered => all.OrderBy(x => Registered.Contains(child(x))),
            SortKey.Name => all.OrderBy(x => Roster?.NameOf(child(x)), StringComparer.OrdinalIgnoreCase),
            _ => all.OrderBy(_ => 0),
        };
        return Turned(ByRace(first, child), was);
    }

    /// <summary>
    /// The pairs it is born from, in the chosen order (0x00196C70): the first of the two is looked at and, if that is not enough, the second, by race (0x001F5EAC), birth level (0x001B15A4)
    /// or name (0x001E1440). By price, from the cheapest, and then by race (0x001F5FB0).
    /// </summary>
    public Union[] Paired(IEnumerable<Union> all)
    {
        int was = Sorts.GetValueOrDefault(PairSlot);
        Func<Union, int> one = u => u.First.Demon, two = u => u.Second.Demon;
        IOrderedEnumerable<Union> Then(IOrderedEnumerable<Union> so, Func<Union, int> who) => ByRace((SortKey)(was & 0x7F) switch
        {
            SortKey.Level => so.ThenBy(u => Cathedral?.Sheet(who(u))?.Level),
            SortKey.Name => so.ThenBy(u => Roster?.NameOf(who(u)), StringComparer.OrdinalIgnoreCase),
            _ => so,
        }, who);
        return Turned(Then(Then(all.OrderBy(u => (SortKey)(was & 0x7F) == SortKey.Price ? PriceOf(u.First, u.Second) : 0), one), two), was);
    }

    private IOrderedEnumerable<T> ByRace<T>(IOrderedEnumerable<T> so, Func<T, int> who) =>
        so.ThenBy(x => Cathedral?.Sheet(who(x))?.Race).ThenByDescending(x => Cathedral?.Sheet(who(x))?.Level).ThenBy(who);
    private static T[] Turned<T>(IEnumerable<T> sorted, int was) => was < 0x80 ? sorted.ToArray() : sorted.Reverse().ToArray();

    /// <summary>Whether it can serve as an ingredient: it is with us, or it is a compendium sheet of one that is not there.</summary>
    private bool Lends(Fighter f) => Squad.Contains(f) || Ledger.ContainsKey(f.Demon) && !Squad.Any(s => !s.Hero && s.Demon == f.Demon);

    /// <summary>How much is paid for the ingredients that come from the compendium.</summary>
    public int PriceOf(Fighter a, Fighter b) => new[] { a, b }.Where(f => !Squad.Contains(f)).Sum(PriceOf);

    /// <summary>
    /// How the child of a mid-battle fusion would turn out (0x001D1728): the parents' skills pass on by themselves (<see cref="Cathedral.Hurried"/>),
    /// as long as there is room. Nothing if it cannot be done.
    /// </summary>
    public Fighter? Foretell(Fighter a, Fighter b) => a != b && Cathedral is { } rules && rules.Child(a.Demon, b.Demon) is not 0 and var child
        && rules.Judge(child, Progress) is not (Refusal.Barren or Refusal.Unmet) ? Draft(child, Passed(a, b, child)) : null;

    private int[] Passed(Fighter a, Fighter b, int child) => Cathedral!.Hurried(a.Skills.Concat(b.Skills), child, Around(), Cathedral.Slots(Apps.Contains));

    /// <summary>The skills of Flynn and of the demons with him, the parents removed (0x00205404).</summary>
    private IEnumerable<int> Around(params Fighter[] parents) => Squad.Where(f => f.Hero || parents.All(p => p.Demon != f.Demon)).SelectMany(f => f.Skills);

    /// <summary>What you choose from for a child: its innate ones, then the parents'.</summary>
    public int[] Offered(int child, params Fighter[] parents) => Cathedral!.Offered(parents.SelectMany(p => p.Skills), child, Around(parents));

    /// <summary>The mid-battle fusion: no accidents, and the child goes into the chosen slot. Whoever was there goes back to the stock.</summary>
    /// <param name="seat">One of the three slots next to Flynn, from 0; -1 if the child stays in the stock, and the parents' slots stay empty (measured in the original).</param>
    public Birth? Merge(Fighter a, Fighter b, int seat)
    {
        if (Roster is not { } roster || seat < -1 || seat >= _posts.Length || a.Hero || b.Hero || !Squad.Contains(a) || !Squad.Contains(b) || Foretell(a, b) is not { } draft || Cathedral!.Judge(draft.Demon, Progress) != Refusal.None) return null;
        int child = Cathedral!.Child(a.Demon, b.Demon);
        var birth = Bring(roster, Cathedral, child, Passed(a, b, child), new[] { a, b }, false, later: true);
        _ = Posts; // the parents leave theirs
        if (seat >= 0) _posts[seat] = birth.Child;
        return birth;
    }

    /// <summary>The child's skills are the chosen ones and no others (0x00183A00): at least one, as many as fit; nothing if one could not be chosen.</summary>
    private int[]? Inherit(int child, int[] choices, IReadOnlyList<int> chosen) =>
        chosen.Count >= 1 && chosen.Count <= Cathedral.Slots(Apps.Contains) && chosen.Distinct().Count() == chosen.Count && !chosen.Except(Cathedral!.Native(child)).Except(choices).Any() ? chosen.ToArray() : null;

    /// <param name="later">The experience is given at the end of the battle.</param>
    private Birth Bring(Roster roster, Cathedral rules, int child, int[] skills, IReadOnlyCollection<Fighter> parents, bool stray, bool later = false)
    {
        var born = Draft(child, skills)!;
        born.Descend(parents);
        int gift = rules.Gift(child, Apps.Contains), level = born.Level;
        Squad = Squad.Except(parents).ToArray();
        _met.Add(born); // it stays in the stock even if a slot is empty (measured in the original)
        Enroll(born);
        Deeds.Add(Deed.Fusions);
        if (stray) Deeds.Add(Deed.Accidents);
        if (later) { _gifts.Add((gift, level)); return new(born, gift, stray); }
        var was = Before.Of(Squad);
        return new(born, gift, stray) { Was = was, Gains = roster.Growth.Bestow(gift, level, Squad, _dice) };
    }

    private readonly List<(int Worth, int Level)> _gifts = new();

    /// <summary>The experience of the fusions made in battle, to give with the rewards (0x001F81EC). It is read only once.</summary>
    public (int Worth, int Level)[] TakeGifts() { var all = _gifts.ToArray(); _gifts.Clear(); return all; }

    /// <summary>The ingredients of a special recipe (0x0029BA58): who is with us, who can be recalled from the compendium, who you have never had.</summary>
    public Ingredient[] Ingredients(SpecialFusion recipe) => recipe.From.Select(d => Squad.FirstOrDefault(f => !f.Hero && f.Demon == d) is { } here ? new Ingredient(d, here, true)
        : new Ingredient(d, Recorded(d), false)).ToArray();

    /// <summary>How much it costs to recall the ingredients that are not with us.</summary>
    public int PriceOf(SpecialFusion recipe) => Ingredients(recipe).Where(i => i is { Here: false, Who: not null }).Sum(i => PriceOf(i.Who!));

    /// <summary>What is missing for a special fusion, in the order in which the game says it (0x0018588C).</summary>
    public Hindrance WhyNot(SpecialFusion recipe)
    {
        var parts = Ingredients(recipe);
        if (parts.Any(p => p.Who == null)) return Hindrance.Unknown;
        if (PriceOf(recipe) > Macca) return Hindrance.Macca;
        return Cathedral?.Judge(recipe.Child, Progress, special: true) switch
        {
            Refusal.TooStrong => Hindrance.Level,
            Refusal.Owned => Hindrance.Owned,
            Refusal.None => HasRoom || parts.Any(p => p.Here) ? Hindrance.None : Hindrance.Room,
            _ => Hindrance.Unknown,
        };
    }

    /// <summary>A special fusion: precise ingredients, the missing ones are paid for, and it never goes wrong (only 0x001893FC calls the accident).</summary>
    public Birth? Fuse(SpecialFusion recipe, IReadOnlyList<int> skills)
    {
        if (Roster is not { } roster || Cathedral is not { } rules || WhyNot(recipe) != Hindrance.None) return null;
        var parts = Ingredients(recipe);
        if (Inherit(recipe.Child, rules.Choices(parts.SelectMany(p => p.Who!.Skills), recipe.Child, Around(parts.Select(p => p.Who!).ToArray())), skills) is not { } all) return null;
        Deeds.Add(Deed.OnCompendium, PriceOf(recipe));
        Macca -= PriceOf(recipe);
        return Bring(roster, rules, recipe.Child, all, parts.Select(p => p.Who!).ToArray(), false);
    }

    /// <summary>
    /// The floor burns Flynn and the three on the field (0x0027F40C): so many percent of maximum HP, at least one, and it never kills. Then it can poison (0x0027F228) whoever
    /// does not null, repel or drain poison. The fallen or the lost do not feel it.
    /// </summary>
    /// <returns>How much HP was lost in all.</returns>
    public int Scald(int percent, int poisons, GameRandom dice)
    {
        const int venom = 11;
        int lost = Drain(Afield.Where(f => f.Standing), percent);
        if (lost > 0) Deeds.Add(Deed.Burnt, lost);
        foreach (var f in Afield.Where(f => f.Standing && !f.Has((int)Ailment.Poison)))
            if (dice.UpTo(99) < poisons && f.Against(venom).Kind is not (1 or 3 or 4)) f.Ailments |= 1 << (int)Ailment.Poison;
        return lost;
    }

    /// <summary>So many percent of maximum HP, at least one, but the last one stays.</summary>
    private static int Drain(IEnumerable<Fighter> whom, int percent)
    {
        int lost = 0;
        foreach (var f in whom)
        {
            int left = Math.Max(1, f.Hp - Math.Max(1, f.MaxHp * percent / 100));
            lost += f.Hp - left;
            f.Hp = left;
        }
        return lost;
    }

    private const int Venom = 5;
    private const float Spell = 1000;
    private float _venom = Spell;

    /// <summary>How long until the next burn.</summary>
    public Scorch Scorch { get; private set; } = new();

    /// <summary>
    /// You go back to the map from another screen: on loading, at the end of a battle, on leaving a town, a terminal, a shop or a room the counts of burns and poison
    /// start over, 100 and 1000 (0x001D2B14). Not on changing area and closing the menu. Compared with the original, one by one.
    /// </summary>
    public void Afoot() => (_venom, Scorch) = (Spell, new());

    /// <summary>
    /// Whoever is poisoned feels it while walking too (0x0025A378, 0x002565B0): 5% of maximum HP every 1000 units, every 3000 on the world map (0x001FAED0, 0x002FBD8C).
    /// The count only goes on while there is a poisoned one on the field.
    /// </summary>
    /// <returns>True when it hurts.</returns>
    public bool Ache(float distance, bool world)
    {
        var sick = Afield.Where(f => f.Has((int)Ailment.Poison)).ToArray();
        if (sick.Length == 0 || (_venom -= distance) >= 0) return false;
        _venom = world ? 3000 : Spell;
        Drain(sick.Where(f => f.Standing), Venom);
        return true;
    }

    // ---- to disk, and back from the river

    public SavedGame Record(SavedPlace? place)
    {
        static int[][] Pairs(Dictionary<int, int> of) => of.Select(p => new[] { p.Key, p.Value }).ToArray();
        Remember();
        return new(HeroName, Flags.ToArray(), Squad.Select(f => f.Record()).ToArray(), Macca, Pairs(Bag), AppPoints, Ambush, Beside.ToArray(), Pairs(Fondness), Registered.ToArray(),
            Quests.Record(), Leaning, Debt, Defeats, Seconds, Difficulty, place, Hoarded.Record(), Posts.Select(p => Array.IndexOf(Squad, p)).ToArray(), Beaten.ToArray(), Apps.ToArray(), Ledger.Values.ToArray(), Seen.ToArray(), Sales.Record(), Sorts.SelectMany(s => new[] { s.Key, s.Value }).ToArray(), Terminals.ToArray(), Charted.ToArray(), TerminalName, Spotted.ToArray(), Zoom, Deeds.Kept(), Told.ToArray(), Hoarded.Sprung.ToArray(), Resting.SelectMany(s => new[] { s.Key, s.Value }).ToArray(), false, Cycle, Hoarded.Combed.ToArray(), Hoarded.Named.ToArray(), Patrols: Patrols.Record(), Dens: Dens.SelectMany(d => new[] { d.Key, d.Value }).ToArray(), Surveyed: Surveyed.ToArray(), Den: Den, Warned: Warned, Broken: Broken.ToArray(), Noticed: Noticed.ToArray(), Chat: Idle.Next, Skilled: _skilled.ToArray(), Heard: Heard.ToArray());
    }

    /// <summary>Everything as it was in a save. Flags, bag and quests remain the same objects: whoever watches them sees the change.</summary>
    public void Resume(SavedGame from)
    {
        static void Fill(Dictionary<int, int> to, int[][] with) { to.Clear(); foreach (var p in with) to[p[0]] = p[1]; }
        (HeroName, Playing, Leaning, Macca, AppPoints) = (from.Hero, true, from.Leaning, from.Macca, from.AppPoints);
        Afoot();
        TerminalName = from.TerminalName;
        Deeds.Restore(from.Deeds); // after the money, which on loading is not a gain
        (Debt, Defeats, Difficulty, Ambush, Duel) = (from.Debt, from.Defeats, from.Difficulty, from.Ambush, 0);
        (Estoma, EstomaOver) = (false, false); // 0x001A1374: on loading a game it is no longer there
        (Travel, OnArrival, AfterBattle, Sequel, Town) = (null, null, null, null, from.Place?.Town);
        Place = from.Place is { Town: null } ? from.Place : null;
        (_before, _since) = (from.Seconds, _clock());
        Flags.Restore(from.Flags);
        Beside.Clear();
        Beside.AddRange(from.Beside);
        Fallen.Clear();
        Quests.Restore(from.Quests);
        Hoarded.Restore(from.Hoarded);
        Hoarded.Sprung.Clear();
        Hoarded.Sprung.UnionWith(from.Sprung ?? Array.Empty<int>());
        Hoarded.Combed.Clear();
        Hoarded.Combed.UnionWith(from.Combed ?? Array.Empty<int>());
        Warned = from.Warned ?? -1;
        Noticed.Clear();
        Noticed.UnionWith(from.Noticed ?? Array.Empty<int>());
        Idle.Next = Math.Clamp(from.Chat, 0, IdleTalk.Lines - 1);
        _kept = from.Seconds;
        Broken.Clear();
        Broken.UnionWith(from.Broken ?? Array.Empty<int>());
        Hoarded.Named.Clear();
        Hoarded.Named.UnionWith(from.Named ?? Array.Empty<int>());
        Fill(Bag, from.Bag);
        Bag.TryAdd(Gauntlet, 1); // older saves do not have it
        Fill(Fondness, from.Fondness);
        Registered.Clear();
        Registered.UnionWith(from.Registered);
        Ledger.Clear();
        foreach (var was in from.Ledger ?? from.Squad.Where(f => !f.Hero)) Ledger[was.Demon] = was; // whoever saved before the compendium finds there the party they have
        Told.Clear();
        Heard.Clear();
        Heard.UnionWith(from.Heard ?? Array.Empty<int>());
        Told.UnionWith(from.Told ?? Array.Empty<int>());
        Apps.Clear();
        Apps.UnionWith(from.Apps ?? Array.Empty<int>());
        Seen.Clear();
        Seen.UnionWith(from.Seen ?? Array.Empty<int>());
        Sales.Restore(from.Sales, from.Seconds);
        SortMenu.Forget(Sorts);
        foreach (var pair in (from.Sorts ?? Array.Empty<int>()).Chunk(2)) Sorts[pair[0]] = pair[1];
        Cycle = Math.Min(MostCycles, from.Cycle + (from.Cleared ? 1 : 0)); // 0x002CECD8: the cycle is counted on opening a finished game
        Patrols.Restore(from.Patrols);
        Den = from.Den;
        Dens.Clear();
        foreach (var pair in (from.Dens ?? Array.Empty<int>()).Chunk(2)) Dens[pair[0]] = pair[1];
        Resting.Clear();
        foreach (var pair in (from.Resting ?? Array.Empty<int>()).Chunk(2)) Resting[pair[0]] = pair[1];
        if (from.Ledger == null && Flags.Contains(ScoutShown)) Apps.Add(Scout); // before, you could talk without buying it
        Beaten.Clear();
        Beaten.UnionWith(from.Beaten ?? Array.Empty<int>()); // older saves did not know this
        Terminals.Clear();
        Terminals.UnionWith(from.Terminals ?? Array.Empty<int>());
        Charted.Clear();
        Charted.UnionWith(from.Charted ?? Array.Empty<int>());
        Surveyed.Clear();
        Surveyed.UnionWith(from.Surveyed ?? Enumerable.Range(1, 99)); // it was not kept before: whoever resumes does not start scanning again
        Zoom = from.Zoom;
        Spotted.Clear();
        Spotted.UnionWith(from.Spotted ?? Array.Empty<int>());
        Squad = Roster is { } roster ? from.Squad.Select(roster.Again).ToArray() : Array.Empty<Fighter>();
        _skilled.Clear();
        _skilled.UnionWith(from.Skilled ?? Ledger.Values.SelectMany(f => f.Skills)); // for those who saved before: what the compendium says
        Widen();
        Array.Clear(_posts);
        _met.Clear();
        if (from.Posts is not { } posts || Squad.Length == 0) return;
        for (int i = 0; i < _posts.Length && i < posts.Length; i++) _posts[i] = posts[i] >= 0 && posts[i] < Squad.Length ? Squad[posts[i]] : null;
        _met.UnionWith(Squad);
        Bury(); // those who saved before kept them on the field
    }

    /// <summary>
    /// The party and the bag now, to put back later: whoever trains in a challenge, or in the first battle, loses and gains nothing from it
    /// (0x001B6604: 0x97E8 bytes of party and 0x104A of bag, won or lost).
    /// </summary>
    public Action Rehearse()
    {
        var was = Record(null);
        return () =>
        {
            _macca = was.Macca;
            Bag.Clear();
            foreach (var p in was.Bag) Bag[p[0]] = p[1];
            if (Roster is not { } roster || was.Squad.Length == 0) return;
            Squad = was.Squad.Select(roster.Again).ToArray();
            for (int i = 0; i < _posts.Length && was.Posts != null && i < was.Posts.Length; i++) _posts[i] = was.Posts[i] >= 0 && was.Posts[i] < Squad.Length ? Squad[was.Posts[i]] : null;
            _met.UnionWith(Squad);
        };
    }

    /// <summary>In a training battle you fight with a lent party (0x0033B02C). First call <see cref="Rehearse"/>, otherwise your own is lost.</summary>
    public void Borrow(DrillSheet sheet)
    {
        if (Roster is not { } roster) return;
        var hero = roster.Hero(HeroName, sheet);
        var stock = sheet.Stock.Select(roster.Follower).ToArray();
        Squad = stock.Prepend(hero).ToArray();
        for (int i = 0; i < _posts.Length; i++) _posts[i] = i < sheet.Afield.Length ? stock.FirstOrDefault(d => d.Demon == sheet.Afield[i] && !_posts.Take(i).Contains(d)) : null;
        _met.UnionWith(Squad);
        _macca = sheet.Macca;
        Bag.Clear();
        foreach (var (item, many) in sheet.Bag) Bag[item] = many;
    }

    /// <summary>
    /// Lost and Charon paid: everything goes back to the last snapshot, flags included (0x00285F14). The time played, the debt and what you
    /// learned by dying stay: flags 1057, 1366 and 1367 are raised by the script, which here comes afterwards.
    /// </summary>
    public void Rewind(SavedGame to)
    {
        bool playing = Playing; // a test stays a test: it must not end up in the player's save
        Resume(to with { Debt = Debt, Defeats = Defeats, Difficulty = Difficulty, Seconds = Seconds });
        (Place, Playing) = (null, playing);
    }
}
