using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>The quests in a save: how far each one is, and the prey already brought down (quest, demon, how many).</summary>
/// <param name="Active">The side quest taken, 0 if none.</param>
public sealed record QuestRecord(int[][] Marks, int[][] Beaten, int Active = 0, int[][]? Steps = null, int[]? Escorted = null, int Tested = 0);

/// <summary>What is written next to a quest in its list (0x001AF748).</summary>
public enum QuestBadge { None, Active, Hold, Done, Taken, Delivery, Closed, Undeliverable }

/// <summary>What color its row is: like all of them, green if it is under way, grey if there is nothing left to do.</summary>
public enum QuestInk { Plain, Lively, Faded }

/// <summary>The questions and notices of the quest screen: sentences of event/quest/QuestSys.mbm.</summary>
public enum QuestTalk { YesNo = 11, Accept = 34, Abandon = 35, Replace = 36, Taken = 37, Refused = 38, Delivered = 39, Dangerous = 40, Battles = 50, Completed = 51 }

/// <summary>The pages of a quest's card: what it is about, the counts, and what Burroughs or whoever gave it add along the way.</summary>
public enum QuestLeaf { Info, Brief, Note }

/// <summary>How far each quest is: in the game it is four bytes each (0x002ADF14 + 0x200), here the five marks the scripts look at.</summary>
public sealed class QuestLog
{
    [Flags]
    private enum Mark { Known = 1, Begun = 2, Met = 4, Done = 8, Ended = 16, New = 32, Minded = 64 }
    /// <summary>
    /// The marks as the original saves them, in ours. Bits 0 to 4 are the same; NEW is bit 5 and, when a step begins, bit 6 (0x00349310): one look takes both away (0x002543D8). Whether dropping it
    /// starts its script is in another byte (0x002904EC).
    /// </summary>
    public static int Translated(int marks, int more) => (int)((Mark)(marks & 31) | ((marks & 0x60) != 0 ? Mark.New : 0) | ((more & 4) != 0 ? Mark.Minded : 0));

    private readonly Dictionary<int, Mark> _marks = new();
    private readonly Dictionary<int, int> _steps = new();

    /// <summary>Which way Flynn leans: some quests look at it.</summary>
    public Func<int> Leaning { get; init; } = () => 0;
    /// <summary>The 32 flags from 0x500, which serve the quest taken: they are cleared when one is taken, dropped or finished.</summary>
    public Action Wipe { get; init; } = () => { };

    /// <summary>The quest enters the list (061, 0x00348C20). Deliveries start by themselves; the others are started by 062, or by the player from the menu.</summary>
    public void Give(Quest quest)
    {
        Give(quest.Number, begins: false);
        if (quest.Kind == QuestKind.Delivery) Begin(quest);
    }

    public void Give(int quest, bool begins)
    {
        _marks[quest] = Of(quest) | Mark.Known | Mark.New | (begins ? Mark.Begun : 0);
        _steps.Remove(quest); // even if it had already been done (0x00348C3C)
    }

    /// <summary>How far its story is, from one (the second of the four bytes).</summary>
    public int StepOf(int quest) => Math.Max(1, _steps.GetValueOrDefault(quest));

    /// <summary>A quest goes forward, and becomes NEW again: to the next point, or to the one given; from two down it starts over (0x00349310, 0x00349348).</summary>
    public void Advance(int quest, int? to = null)
    {
        int now = to ?? StepOf(quest) + 1;
        if (now < 2) { _steps.Remove(quest); _marks[quest] = Of(quest) & ~Mark.New; return; }
        if (now == _steps.GetValueOrDefault(quest)) return;
        _steps[quest] = now;
        _marks[quest] = Of(quest) | Mark.New;
    }

    /// <summary>Still to be looked at in the menu: it says NEW (bit 5, 0x00288930). Looking at it turns it off (0x002543D8).</summary>
    public bool Fresh(int quest) => Of(quest).HasFlag(Mark.New);
    public void Look(int quest) { if (Fresh(quest)) _marks[quest] = Of(quest) & ~Mark.New; }

    /// <summary>On opening the menu, NEW goes away from those whose conditions are already met, completed ones included (0x0026A184).</summary>
    public void Glance() { foreach (int q in _marks.Keys.Where(q => Is(q, 2)).ToArray()) Look(q); }

    /// <summary>The menu's list (0x00189B24): the ones that are known; the main ones in the order written in their row (0x001E15EC), the others by number.</summary>
    public Quest[] Listed(IEnumerable<Quest> quests, bool main) =>
        quests.Where(q => q.Main == main && Is(q.Number, 0)).OrderBy(q => main ? q.Order : 0).ThenBy(q => q.Number).ToArray();

    /// <summary>The quest starts (0x0028F15C). Of the side quests that are not deliveries only one is held: if one is already taken, nothing happens.</summary>
    public bool Begin(Quest quest)
    {
        bool taken = !quest.Main && quest.Kind != QuestKind.Delivery;
        if (taken && Active != 0) return false;
        Begin(quest.Number);
        if (!taken) return true;
        Active = quest.Number;
        Forget(quest.Number);
        Wipe();
        return true;
    }

    /// <summary>Who is being escorted, and how many HP they have left: once the quest is finished or dropped they leave.</summary>
    public (int Demon, int Hp)? Escorted
    {
        get => _escorted;
        set { if ((_escorted, _escorted = value).Item1?.Demon != value?.Demon) Accompany(value?.Demon ?? 0); }
    }
    private (int Demon, int Hp)? _escorted;
    /// <summary>Whoever is accompanying has changed: 0 if there is nobody now.</summary>
    public Action<int> Accompany { get; init; } = _ => { };

    /// <summary>Dropping the quest taken (0x00290410): it goes back to how it was before it was taken, and the prey brought down are forgotten.</summary>
    public void Abandon()
    {
        if (Active == 0) return;
        _marks[Active] = Of(Active) & ~(Mark.Begun | Mark.Met);
        Forget(Active);
        (Active, Escorted) = (0, null); // 0x00290374
        Wipe();
    }

    /// <summary>The quest fades and disappears from the list (069, 0x00348C74): whoever follows one path loses those of the other. Those already met remain.</summary>
    /// <returns>Whether it was there.</returns>
    public bool Discard(int quest)
    {
        if (!Is(quest, 0) || Of(quest).HasFlag(Mark.Met)) return false;
        if (Active == quest) Abandon();
        _marks[quest] = Of(quest) & ~(Mark.Known | Mark.Begun | Mark.New | Mark.Minded);
        _steps.Remove(quest); // 0x00348D3C
        return true;
    }

    /// <summary>Whether dropping it starts its script (018, 0x003492D8): two quests, 210 and 211, do so only from a certain point on.</summary>
    public void Minds(int quest, bool on) => _marks[quest] = on ? Of(quest) | Mark.Minded : Of(quest) & ~Mark.Minded;

    /// <summary>The script for dropping this quest now; nothing if none starts (0x002904EC).</summary>
    public string? Quitting(Quest q) => !q.Waits || Of(q.Number).HasFlag(Mark.Minded) ? q.Quits : null;

    private void Forget(int quest) { foreach (var key in _beaten.Keys.Where(k => k.Quest == quest).ToArray()) _beaten.Remove(key); }

    public void Begin(int quest) => _marks[quest] = (Of(quest) | Mark.Known | Mark.Begun) & ~Mark.Met;

    /// <summary>A quest completed (0x00348AE4). A delivery that can be redone starts again at once.</summary>
    public void End(Quest quest)
    {
        if (!Is(quest.Number, 1)) return;
        End(quest.Number);
        if (Active == quest.Number) { (Active, Escorted) = (0, null); Wipe(); }
        else if (!quest.Main && quest.Kind == QuestKind.Delivery && quest.Repeats) Begin(quest);
    }

    /// <summary>It is no longer under way, and it is done and completed.</summary>
    public void End(int quest)
    {
        if (Of(quest).HasFlag(Mark.Begun)) _marks[quest] = Of(quest) & ~Mark.Begun | Mark.Met | Mark.Done | Mark.Ended;
    }

    /// <summary>What 064 answers (0x0029923C): 0 if it is known, 1 if it is under way, 2 if the conditions are met, 3 if it is done, 4 if it is completed.</summary>
    public bool Is(int quest, int what) => what is >= 0 and < 5 && Of(quest).HasFlag((Mark)(1 << what));

    private readonly Dictionary<(int Quest, int Foe), int> _beaten = new();

    /// <summary>The side quest taken, only one; the script speaks of it with 060 (0x00290694). 0 if none.</summary>
    public int Active { get; set; }

    /// <summary>Games saved before 30 December 2026 had all the hunts under way together: the first one is kept.</summary>
    public void Settle(IEnumerable<Quest> quests)
    {
        foreach (var q in quests.Where(q => !q.Main && q.Kind != QuestKind.Delivery && Is(q.Number, 1)).OrderBy(q => q.Number))
            if (Active == 0) Active = q.Number;
            else if (Active != q.Number) _marks[q.Number] = Of(q.Number) & ~Mark.Begun;
    }

    /// <summary>A demon brought down counts for every hunt under way that asks for it.</summary>
    public void Slay(int foe, IEnumerable<Quest> quests)
    {
        foreach (var q in quests)
        {
            if (q.Kind != QuestKind.Hunt || !Is(q.Number, 1) || Array.FindIndex(q.Needs, n => n.What == QuestNeed.Foe && n.Number == foe) is not (>= 0 and var need)) continue;
            int now = _beaten[(q.Number, foe)] = Beaten(q.Number, foe) + 1;
            if (now > q.Needs[need].Many) continue;
            if (now == q.Needs[need].Many) _foeDone = foe; else _foePart = foe;
            _told.Add(q.Number);
        }
    }

    /// <summary>All the quests there are, to know whether any wants the thing just obtained.</summary>
    public Func<IEnumerable<Quest>> Book { get; set; } = () => Array.Empty<Quest>();
    private readonly HashSet<int> _told = new();
    private int _foeDone, _foePart, _itemDone, _itemPart;

    /// <summary>A thing has been obtained: if a delivery lacks it, on returning to the map Burroughs says so (0x003490E0).</summary>
    /// <param name="had">How many there were before.</param>
    public void Found(int item, int had, int many)
    {
        foreach (var q in Book())
        {
            if (q.Kind != QuestKind.Delivery || !Is(q.Number, 1)) continue;
            foreach (var n in q.Needs)
            {
                if (n.What != QuestNeed.Item || n.Number != item || had >= n.Many) continue;
                _told.Add(q.Number);
                if (had + many >= n.Many) _itemDone = item; else _itemPart = item;
            }
        }
    }

    /// <summary>
    /// What there is to say as soon as you return to the map (0x001A8FFC); then it is forgotten. It looks at the quests in a row and says the last one. A finished hunt also silences whoever came before (0x002E8668): its script speaks,
    /// and nothing is said about the deliveries that come after.
    /// </summary>
    public Tally? Count(Func<int, int> owned, Func<int, bool> flag, Func<int, bool>? follows = null)
    {
        Tally? says = null;
        bool caught = false;
        if (_told.Count == 0) return null;
        foreach (var q in Book().Where(q => _told.Contains(q.Number) && Is(q.Number, 1)).OrderBy(q => q.Number))
        {
            bool hunt = q.Kind == QuestKind.Hunt;
            if (!hunt && (caught || !Open(q, flag))) continue;
            var (done, part) = hunt ? (_foeDone, _foePart) : (_itemDone, _itemPart);
            var left = q.Needs.Select((n, i) => (n.Number, Left: Math.Max(0, n.Many - q.Has(i, owned, Foes(q, follows))))).ToArray();
            var missing = left.Where(n => n.Left > 0).ToArray();
            if (!left.Any(n => n.Number == (n.Left > 0 ? part : done))) continue;
            if (missing.Length == 0) { if (hunt) (caught, says) = (true, null); else says = new(q.Needs.Length > 1 ? TallyKind.AllItems : TallyKind.Obtained, done, 0); continue; }
            if (done != 0 && missing.Length > 1) { says = new(hunt ? TallyKind.DemonTypes : TallyKind.ItemTypes, done, missing.Length); continue; }
            var about = done != 0 && q.Needs.Length > 1 ? missing[0] : missing.First(n => n.Number == part);
            says = new(hunt ? TallyKind.Demon : TallyKind.Item, about.Number, about.Left);
        }
        _told.Clear();
        (_foeDone, _foePart, _itemDone, _itemPart) = (0, 0, 0, 0);
        return says;
    }

    public int Beaten(int quest, int foe) => _beaten.GetValueOrDefault((quest, foe));

    /// <summary>A hunt just finished: it is closed by the map's script (scr_sbq_hunt_clear), not by whoever gave it.</summary>
    public Quest? Hunted(IEnumerable<Quest> quests) => quests.FirstOrDefault(Caught);

    /// <summary>Whether the prey has already fallen: it is no longer on the map, even if the script has not closed the hunt yet.</summary>
    public bool Caught(Quest q) => q.Kind == QuestKind.Hunt && q.Needs.Length > 0 && Is(q.Number, 1) && q.Met(_ => 0, foe => Beaten(q.Number, foe));

    /// <summary>Of a demon asked for, how many count: in a hunt those brought down, otherwise whether it is with us (0x002990DC).</summary>
    public Func<int, int> Foes(Quest q, Func<int, bool>? follows) => foe => q.Kind == QuestKind.Hunt ? Beaten(q.Number, foe) : follows?.Invoke(foe) == true ? 1 : 0;

    /// <summary>
    /// Whether the conditions are all met (0x00251100): 064 asks with question 5 and 063 before closing. Whoever is being accompanied must be alive; in an escort they must also
    /// be there, and that is enough. Of a challenge only how the battle ended counts.
    /// </summary>
    public bool Fulfills(Quest q, Func<int, int> owned, Func<int, bool>? follows) => q.Kind is QuestKind.Transport or QuestKind.Escort
        ? Escorted is { Hp: > 0 } : q.Kind == QuestKind.Challenge ? Passed : Escorted is not { Hp: <= 0 } && q.Met(owned, Foes(q, follows));

    /// <summary>The last challenge was won: lost or abandoned does not count (outcome 4, 0x0025116C).</summary>
    public bool Passed { get; set; }
    /// <summary>At what point of the game, in seconds, new challenges were last looked for, and how often they are looked for (0x003492A4).</summary>
    private int _tested;
    private const int TestedEvery = 900;

    /// <summary>
    /// Nobody offers the challenges: all those the story allows arrive at the counter by themselves, one check every quarter of an hour of play (0x003491C8).
    /// </summary>
    /// <returns>Whether any has arrived.</returns>
    public bool Challenged(IEnumerable<Quest> quests, Func<int, bool> flag, int seconds)
    {
        if (seconds - _tested < TestedEvery) return false;
        _tested = seconds;
        var found = quests.Where(q => q.Kind == QuestKind.Challenge && !q.Main && !Is(q.Number, 0) && Due(q, flag)).ToArray();
        foreach (var q in found) Give(q);
        return found.Length > 0;
    }

    /// <summary>The challenge taken, if there is one: from now on nothing else is done (0x003837CC, 0x001D8E5C).</summary>
    public Quest? Tried(IReadOnlyDictionary<int, Quest> quests) => quests.GetValueOrDefault(Active) is { Kind: QuestKind.Challenge, Trial: > 0 } q ? q : null;

    /// <summary>Whether it can appear on the board: it is not known yet, and the story is at the right point (0x00240B9C).</summary>
    public bool Offers(Quest q, int hall, Func<int, bool> flag) =>
        q.Hall == hall && !Is(q.Number, 0) && Due(q, flag);

    private bool Due(Quest q, Func<int, bool> flag) => (q.After == 0 || flag(q.After)) && (q.Unless == 0 || !flag(q.Unless)) && q.Follows.All(f => Is(f, 3))
        && q.Terms.Leans(Leaning()) && !q.Terms.Rivals.Any(r => Is(r, 3)) && q.Terms.Offered(flag);

    /// <summary>Whether a delivery is still accepted (0x0028F460).</summary>
    public bool Open(Quest q, Func<int, bool> flag) => Due(q, flag) && q.Terms.Open(q.Number, flag);

    private const int Barred = 0x560;
    /// <summary>Whether it can be taken (0x0028F5A8). The one already taken can also be "taken": it is up to the caller to look.</summary>
    /// <param name="deep">In a Domain: there those that arrived with the downloaded content cannot be taken (0x0028F660, 0x00333CE0).</param>
    public bool Takes(Quest q, Func<int, bool> flag, bool deep = false) => !Kept(q, deep) && Open(q, flag) && (q.Repeats || !Is(q.Number, 3)) && !flag(Barred);

    private static bool Kept(Quest q, bool deep) => deep && q.Kind == QuestKind.Added && q.Number >= 350;

    /// <summary>The status written next to a quest, and the color of its row (0x001AF748).</summary>
    public (QuestBadge Badge, QuestInk Ink) BadgeOf(Quest q, Func<int, bool> flag, Func<int, int> owned, Func<int, bool>? follows = null, bool deep = false)
    {
        bool done = Is(q.Number, 3);
        if (q.Main) return Is(q.Number, 1) ? Active != 0 ? (QuestBadge.Hold, QuestInk.Faded) : (QuestBadge.Active, QuestInk.Lively)
            : done ? (QuestBadge.Done, QuestInk.Faded) : (QuestBadge.None, QuestInk.Plain);
        if (q.Kind == QuestKind.Delivery)
        {
            if (!Open(q, flag)) return (!q.Repeats && done ? QuestBadge.Done : QuestBadge.Undeliverable, QuestInk.Plain);
            bool ready = (!done || q.Repeats) && Enumerable.Range(0, q.Needs.Length).All(i => q.Has(i, owned, Foes(q, follows)) >= q.Needs[i].Many);
            return ready ? (QuestBadge.Delivery, QuestInk.Plain) : done ? (QuestBadge.Done, q.Repeats ? QuestInk.Plain : QuestInk.Faded) : (QuestBadge.None, QuestInk.Plain);
        }
        if (!Takes(q, flag, deep)) return (done && !Kept(q, deep) ? QuestBadge.Done : QuestBadge.Closed, QuestInk.Faded);
        return Active == q.Number ? (QuestBadge.Taken, QuestInk.Lively) : (done ? QuestBadge.Done : QuestBadge.None, QuestInk.Plain);
    }

    /// <summary>The row of event/quest/QuestUITable.tbb to write underneath (0x002906A8).</summary>
    public int HelpOf(Quest q, Func<int, bool> flag, bool deep = false)
    {
        const int Going = 0, Free = 1, FreeAgain = 2, Completed = 3, DeliveredAgain = 4, NotNow = 5, Held = 6;
        bool done = Is(q.Number, 3);
        if (q.Main) return Is(q.Number, 1) ? Active != 0 ? Held : Going : Completed;
        if (q.Kind == QuestKind.Delivery) return !done ? Going : q.Repeats ? DeliveredAgain : Completed;
        return !Takes(q, flag, deep) ? done ? Completed : NotNow : Active == q.Number ? Going : done ? FreeAgain : Free;
    }

    /// <summary>What A answers on a side quest (0x001AFEE0): the question to ask, after the one about the level when needed.</summary>
    public (bool Warns, QuestTalk Talk) Talks(Quest q, Func<int, bool> flag, int level, bool deep = false)
    {
        bool done = Is(q.Number, 3);
        if (Active == q.Number) return (false, QuestTalk.Abandon);
        if (q.Kind == QuestKind.Delivery) return (false, done && !q.Repeats ? QuestTalk.Completed : QuestTalk.Delivered);
        if (!Takes(q, flag, deep)) return (false, done && !Kept(q, deep) ? QuestTalk.Completed : QuestTalk.Refused);
        return (q.Fit > level, Active != 0 ? QuestTalk.Replace : QuestTalk.Accept);
    }

    /// <summary>The X criteria on side quests (0x001AFE68), and the list that remembers the choice.</summary>
    public static readonly SortKey[] Sorts = { SortKey.Time, SortKey.Sort, SortKey.Difficulty, SortKey.Incomplete, SortKey.Repeatable };
    public const int SortSlot = 14;

    /// <summary>In order (0x0032ACB8): ties are decided by the place written in the row, and for difficulty by the type first. Backwards everything is reversed.</summary>
    public Quest[] Sorted(IEnumerable<Quest> quests, SortKey by, bool rising)
    {
        var all = quests.OrderBy(q => by switch
        {
            SortKey.Sort => RankOf(q), SortKey.Difficulty => q.Halves, SortKey.Repeatable => q.Repeats ? 0 : 1,
            SortKey.Incomplete => Is(q.Number, 3) ? 2 : (int)q.Kind == Called ? 1 : 0, _ => 0,
        }).ThenBy(q => by == SortKey.Difficulty ? RankOf(q) : 0).ThenBy(q => q.Order).ToArray();
        return rising ? all : all.Reverse().ToArray();
    }

    /// <summary>
    /// The tabs of the card (0x0029025C): "Info" always; "Brief" if the row wants it; "Note" if the quest has gone forward at least once (0x00241D70).
    /// The last two, for side quests, only if it is under way (0x00299064), or if it is a delivery from 350 up (0x00299084): once finished, "Info" remains.
    /// </summary>
    public QuestLeaf[] Leaves(Quest q)
    {
        bool more = q.Main || Is(q.Number, 1) || q.Kind == QuestKind.Delivery && q.Number >= LateDeliveries;
        return new[] { (QuestLeaf.Info, true), (QuestLeaf.Brief, more && q.Counts), (QuestLeaf.Note, more && StepOf(q.Number) > 1) }.Where(l => l.Item2).Select(l => l.Item1).ToArray();
    }

    private const int Called = 6, LateDeliveries = 350;
    /// <summary>The order of the types (0x001F6204): the hunts first, then 6, then the deliveries.</summary>
    private static int RankOf(Quest q) => (int)q.Kind is >= 0 and < 10 and var kind ? new[] { 2, 0, 5, 6, 3, 4, 1, 7, 8, 9 }[kind] : 0;

    /// <summary>To be written in a save, and to be put back.</summary>
    public QuestRecord Record() => new(_marks.Select(m => new[] { m.Key, (int)m.Value }).ToArray(), _beaten.Select(b => new[] { b.Key.Quest, b.Key.Foe, b.Value }).ToArray(), Active,
        _steps.Select(s => new[] { s.Key, s.Value }).ToArray(), Escorted is { } e ? new[] { e.Demon, e.Hp } : null, _tested);

    public void Restore(QuestRecord? from)
    {
        _marks.Clear();
        _beaten.Clear();
        _steps.Clear();
        foreach (var s in from?.Steps ?? Array.Empty<int[]>()) _steps[s[0]] = s[1];
        Active = from?.Active ?? 0;
        (_tested, Passed) = (from?.Tested ?? 0, false);
        Escorted = from?.Escorted is [var demon, var hp] ? (demon, hp) : null;
        foreach (var m in from?.Marks ?? Array.Empty<int[]>()) _marks[m[0]] = (Mark)m[1];
        foreach (var b in from?.Beaten ?? Array.Empty<int[]>()) _beaten[(b[0], b[1])] = b[2];
    }

    private Mark Of(int quest) => _marks.GetValueOrDefault(quest);
}

/// <summary>
/// A quest's card: when it arrives (065), and every time it goes forward (06A and 276), already open on Burroughs's new note (0x00215BD8). It comes in from the right like the bust portraits, waits for the
/// button and leaves to the left; meanwhile L and R flip the tabs (state 0x1D of 0x001955BC, 0x00196B08).
/// </summary>
public sealed class QuestSheet
{
    private const int Exits = 6;
    private int? _left;
    public Quest Quest { get; }
    public DialoguePage About { get; }
    public string Task { get; }
    /// <summary>The reward written on the card: whoever has already done it sees the second one (0x0019811C).</summary>
    public QuestPay Pay { get; }
    /// <summary>How far it is moved, in pixels.</summary>
    public float Slide { get; private set; } = 400;
    public bool Over => _left > Exits;

    private readonly Func<QuestLeaf, DialoguePage?> _text;
    /// <summary>The tabs it has, and which one is open.</summary>
    public QuestLeaf[] Leaves { get; }
    public int Tab { get; private set; }
    /// <summary>Which way it is turning, 0 if it is still.</summary>
    public int Side { get; private set; }
    private int _turned;
    /// <summary>How far the sheet is moved while turning: it leaves to the left in five steps, the new one comes in like the windows, as in the menu.</summary>
    public int Fold => Side == 0 ? 0 : _turned < Goes ? -80 * _turned : StageChoice.Comes[Math.Min(_turned - Goes, StageChoice.Opens)];
    public const int Goes = 5;
    /// <summary>What is written in the open tab.</summary>
    public DialoguePage Page => (Leaves[Tab] == QuestLeaf.Info ? About : _text(Leaves[Tab])) ?? new DialoguePage("", "", 0);

    /// <param name="open">Which tab opens first; if it is not there, the first one.</param>
    internal QuestSheet(Quest quest, DialoguePage about, string task, QuestPay pay, QuestLeaf[]? leaves = null, QuestLeaf open = QuestLeaf.Info, Func<QuestLeaf, DialoguePage?>? text = null)
    {
        (Quest, About, Task, Pay, Leaves, _text) = (quest, about, task, pay, leaves is { Length: > 0 } ? leaves : new[] { QuestLeaf.Info }, text ?? (_ => null));
        Tab = Math.Max(0, Array.IndexOf(Leaves, open));
    }

    internal void Press() { if (Slide == 0 && Side == 0) _left ??= 0; }

    /// <returns>False if there is nothing to turn, or it is not the moment.</returns>
    internal bool Turn(int by)
    {
        if (Slide != 0 || _left != null || Side != 0 || Leaves.Length < 2) return false;
        (Side, _turned) = (Math.Sign(by), 0);
        return true;
    }

    internal void Tick()
    {
        if (Side != 0)
        {
            if (++_turned == Goes) Tab = (Tab + Side + Leaves.Length) % Leaves.Length;
            if (_turned >= Goes + StageChoice.Opens) Side = 0;
        }
        if (_left is { } left) { _left = ++left; Slide = -420 * (left / (float)Exits) * (left / (float)Exits); return; }
        if ((Slide *= 0.7f) < 1) Slide = 0;
    }
}

/// <summary>
/// A quest completed (063, 0x00213B24): the band with the name and COMPLETE, which waits for A. Then comes the tally. 0x0026A02C creates it, states 0x11, 0x12 and 0x13 of
/// 0x001955BC move it, 0x00186948 draws it; the motions are the table at 0x00402E54.
/// </summary>
public sealed class QuestEnd
{
    /// <summary>The victory music and the sound of the text (0x002CDE7C).</summary>
    internal const int Fanfare = 0x3C, Cheers = 0x25D, CheersAt = 1;
    /// <summary>How tall the band is (clip 78), and between where and where the lines bounce (placeholder 86).</summary>
    public const int Tall = 54, Top = 30, Bottom = 210, Lines = 7;
    /// <summary>The step from which it opens, how many it takes, and how many the text (0.8 and then 1) and the flash that follows it.</summary>
    public const int Starts = 1, Opens = 6, Writes = 12, Flashes = 21;
    /// <summary>From here, once the flash has passed, A sends it away (state 0x12); before that it does not count. And in how many steps it leaves (0x13).</summary>
    public const int Listens = Starts + Opens + Writes + Flashes + 1, Shuts = 6;

    public Quest Quest { get; }
    /// <summary>The steps since it started.</summary>
    public int Age { get; private set; }
    private int _left;
    private readonly Random _dice;
    private readonly (int At, int Way, int Pace)[] _lines = new (int, int, int)[Lines];

    internal QuestEnd(Quest quest) => (Quest, _dice) = (quest, new Random(quest.Number));

    private int Count => Age - Starts;
    private int Word => Count - Opens;
    private int Flash => Word - Writes;
    /// <summary>The steps since it began leaving: 0 as long as it stays.</summary>
    private int Leaves => _left > 0 ? Age - _left : 0;

    public bool Shown => Count > 0 && !Gone;
    /// <summary>How tall the band is, and how far its top and bottom edges are moved. When closing, the bottom one starts again from outside, 31 further down: that is how it is in the game.</summary>
    public (int High, int Upper, int Lower) Strip => Leaves > 0 ? (Tall - 10 * Leaves, 5 * Leaves, 31 - 5 * Leaves) : Count < Opens ? (10 * Count - 8, 31 - 5 * Count, 5 * Count - 31) : (Tall, 0, 0);
    /// <summary>How far the two halos draw together.</summary>
    public int Halo => 5 * Leaves;
    /// <summary>How far to the left everything is, while leaving.</summary>
    public int Slide => Leaves > 0 ? -80 * (Leaves - 1) : 0;
    /// <summary>How far out the name is, which comes in like the windows (0x002B9220).</summary>
    public int Name { get { int at = -320; for (int n = 0; n < Word; n++) at += Math.Max(0, 55 - 5 * n); return Math.Min(0, at); } }

    /// <summary>The text and the halos are there.</summary>
    public bool Written => Word > 0;
    /// <summary>How visible the text and the halos are, and how big the text is: it arrives triple size and shrinks to just below its size.</summary>
    public float Light => Beats.Once(Word, (0, 1, 10));
    public float Size => Leaves > 0 ? 1 - 0.2f * (Leaves - 1) : Beats.Once(Word, (3, 0.8f, 5), (0.8f, 1, 5));
    /// <summary>How far apart the text and its shadow are, once still; nothing while moving.</summary>
    public int? Depth => Leaves > 0 || Word < Writes ? null : Math.Min(2, Word - Writes + 1);
    /// <summary>The flash: how visible and how tall it is. It is added to everything.</summary>
    public (float Light, float Tall)? Glare => Flash is > 0 and <= Flashes ? (Beats.Once(Flash, (0, 1, 6), (1, 0, 14)), Beats.Once(Flash, (0, 2, 6), (2, 0, 14))) : null;

    /// <summary>The lines that go up and down while it waits, and how visible they are.</summary>
    public IEnumerable<int> Rows => Age >= Listens ? _lines.Select(l => l.At) : Array.Empty<int>();
    public float RowLight => Math.Max(0, 1 - 0.25f * Leaves);

    internal void Press() { if (Age >= Listens && _left == 0) _left = Age; }
    /// <summary>The band has passed: the tally is next.</summary>
    public bool Gone => _left > 0 && Leaves >= Shuts;
    internal int Sound => Age == CheersAt ? Cheers : 0;

    internal void Tick()
    {
        Age++;
        if (Leaves > 0) return;
        int Pace() => (20 + _dice.Next(20)) / 10;
        if (Age == Listens) for (int i = 0; i < Lines; i++) _lines[i] = (120, _dice.Next(2) == 0 ? -1 : 1, Pace());
        else if (Age > Listens)
            foreach (ref var line in _lines.AsSpan())
            {
                line.At += line.Way * line.Pace;
                if (line.Way < 0 ? line.At <= Top : line.At >= Bottom) line = (line.Way < 0 ? Top : Bottom, -line.Way, Pace());
            }
    }
}

/// <summary>A thing to deliver: an item, how many and how many one has; or a demon of the party, which may have got lost.</summary>
public readonly record struct Handed(string Name, int Many, int Number, int Held, bool Demon = false, bool Lost = false)
{
    public static implicit operator Handed((string Name, int Many, int Number, int Held) item) => new(item.Name, item.Many, item.Number, item.Held);
}

/// <summary>A delivery in progress: the things, and how it ended.</summary>
public sealed class Handover
{
    public Handed[] Items { get; }
    /// <summary>True if everything was given, false if the player changed their mind, null while it is being discussed.</summary>
    public bool? Given { get; internal set; }
    internal int At { get; set; }
    internal int Turn { get; set; }

    public Handover(params Handed[] items) => Items = items;
}
