using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>
/// K's tavern: the board with the ranking and the new quests, the chatting, the deliveries. As in <see cref="Town"/> there is only the state, one
/// step at a time; the sentences are said by the game's scripts (quest_center). The board is 0x00385658, the delivery 0x003823E8.
/// </summary>
public sealed class Tavern
{
    public enum Phases { Rising, Announcing, Greeting, Choosing, Shutting, Looking, Ranking, Judging, Leaving, Checking, Asking, Picking, Approaching, Talking, Offering, Listing, Reading, Handing, Paying, Thanking, Refusing, Proposing, Counting, Clearing, Healing, Parting, Darkening, Gone }

    /// <summary>Steps: from black and toward black (0x003821E4, 0x00384BE0); the scene darkening behind the ranking (table at 0x00405898); the steps before A counts.</summary>
    public const int Fades = 10, Shades = 4, Unrolls = Shades + 8;
    /// <summary>How far it is from its place, step by step: the subject comes down from above (0x0029538C), rows and lists arrive from 320 pixels (0x00296528).</summary>
    private static readonly int[] Drops = { -49, -39, -30, -22, -15, -9, -4, 0 }, Comes = { 245, 175, 110, 50, 0 };
    /// <summary>The healing: how much it costs, in how many steps the total goes to zero, how many it stays there (0x00382014; the steps are measured in the original).</summary>
    public const int Fee = 100, Counts = 10, Rests = 13;
    /// <summary>Once you have chosen whom to talk to, that one turns and only then says something: meanwhile the game loads their sentences (0x00384E00, states 1-3; the steps are measured in the original).</summary>
    public const int Loads = 4;
    /// <summary>The only one you go to as long as the story is in Mikado.</summary>
    public const int Pub = 1;
    public const string Shared = "qc_common";

    /// <summary>The events that take the place of the board (table at 0x0044DAF0) and those that follow a delivery (0x0044DB24).</summary>
    private static readonly (string Name, int After, int Until)[] Boards = { ("e021_01", 35, 36), ("e060_02", 81, 82) };
    private static readonly (string Name, int[] Quests, int After, int Until, int Region)[] Triumphs =
        { ("e022_02", new[] { 101, 102, 103 }, 0, 37, 0), ("e271_01", Array.Empty<int>(), Hopeful, 448, 1) };
    /// <summary>Those that start as soon as you walk in, before K speaks (0x0044DBB0, 0x001A9A74).</summary>
    private static readonly (string Name, int[] Quests, int After, int Until, int Region)[] Entrances =
        { ("e022_02", new[] { 101, 102, 103 }, 0, 37, 0), ("e270_02", Array.Empty<int>(), 445, 446, 1), ("e271_01", Array.Empty<int>(), Hopeful, 448, 1) };

    /// <summary>The cup of hope: from when you carry it (flag 565) to when it has served (448). Full, it is flag 529.</summary>
    private const int Carried = 565, Spent = 448, Hopeful = 529;
    /// <summary>The flags that say how full it is: each applies from that percentage up (0x00287790).</summary>
    private static readonly (int From, int Flag)[] Levels = { (0, 0x535), (1, 0x534), (20, 0x533), (50, 531), (80, 530), (100, Hopeful) };

    /// <summary>Mikado, Tokyo and the places of the other two worlds (0x001A99B0).</summary>
    private int Region => RegionOf(Hall);
    private static int RegionOf(int hall) => hall switch { Pub => 0, 9 => 2, >= 10 and <= 13 => 3, _ => 1 };
    /// <summary>The scenes in quest_center/bg, one for each part of the world (table at 0x00405958, used at 0x00384388).</summary>
    public static readonly string[] Scenes = { "k2_pub", "hunter_company", "hunter_company_law", "hunter_company_chaos" };
    public static string SceneOf(int hall) => Scenes[RegionOf(hall)];

    /// <summary>How much hope there is, out of a hundred: how many quests completed among those that give it.</summary>
    public int Hope => _stage.Quests.Values.Where(q => q.Hopes).ToArray() is { Length: > 0 } all ? all.Count(q => _stage.Log.Is(q.Number, 3)) * 100 / all.Length : 0;

    private void Fill()
    {
        if (Honoured.All(q => _stage.Log.Is(q, 3))) _flags.Add(Honour);
        if (Region != 1 || !_flags.Contains(Carried) || _flags.Contains(Spent)) return;
        int hope = Hope;
        foreach (var (from, flag) in Levels) if (hope >= from) _flags.Add(flag);
    }

    private string? Due((string Name, int[] Quests, int After, int Until, int Region)[] among) => among.FirstOrDefault(t => t.Region == Region
        && t.Quests.All(q => _stage.Log.Is(q, 3)) && (t.After == 0 || _flags.Contains(t.After)) && !_flags.Contains(t.Until)).Name;

    private readonly EventStage _stage;
    private readonly ISet<int> _flags;
    private readonly IReadOnlyList<Patron> _all;
    private readonly Rankings? _rankings;
    private readonly Func<int, int> _upTo;
    private readonly Slates _slates;
    private int _steps, _place = -1;
    private bool _picks;
    private Action? _then;
    private Quest? _due;
    private NextEvent? _next;

    public int Hall { get; }
    public Phases Phase { get; private set; } = Phases.Rising;
    public float Dark { get; private set; } = 1;
    /// <summary>The camera is on the board until K has said whether there are new quests (0x00385658).</summary>
    public bool AtBoard => Phase is Phases.Looking or Phases.Ranking or Phases.Judging or Phases.Leaving or Phases.Checking;
    /// <summary>The name of the place: it comes in when K speaks (0x00384A10, 0x00381FBC) and leaves as soon as a choice is made, except when going out (0x0038315C).</summary>
    public TitleBar Title { get; } = new();
    /// <summary>The ranking being looked at.</summary>
    public (string Subject, string[] Names)? Board { get; private set; }
    /// <summary>At what place Flynn is, from zero; -1 if not there.</summary>
    public int Mine { get; private set; } = -1;
    /// <summary>Flynn's name changes color every fifteen steps (0x00383920).</summary>
    public bool Winks { get; private set; }
    private int _ticks;
    /// <summary>How dark the scene behind the ranking is; on leaving, the ranking fades too.</summary>
    public float Shade => Phase switch { Phases.Ranking => Math.Min(1, _steps / (float)Shades), Phases.Judging => 1, Phases.Leaving => Math.Max(0, 1 - _steps / (float)Shades), _ => 0 };
    /// <summary>For how many steps the ranking has been coming in: it starts only once the scene is dark.</summary>
    private int Entering => Phase == Phases.Ranking ? _steps - Shades : Unrolls;
    public bool Shown => Board != null && Entering > 0;
    public int SubjectDrop => At(Drops, Entering);
    /// <summary>The two lists rise together, from below.</summary>
    public int ListRise => At(Comes, Entering);
    /// <summary>The top three arrive from the right: first the third, the second one step later, the first two later (0x00383A80).</summary>
    public int RowSlide(int place) => Entering - (2 - place) is > 0 and var n ? At(Comes, n) : 400;
    private static int At(int[] way, int step) => step < 1 ? way[0] : way[Math.Min(step, way.Length) - 1];
    public Patron[] People { get; private set; }

    /// <summary>Runs a procedure: the file, without extension, and the name. As long as <see cref="Talks"/> says yes, it waits.</summary>
    public Action<string, string>? Play { get; set; }
    public Func<bool>? Talks { get; set; }
    public Func<int, int>? Owned { get; set; }
    public Action<int, int>? Take { get; set; }
    public Func<int, string>? Named { get; set; }
    /// <summary>How much Flynn has done in a subject of the board: demons faced, fusions, recruits, relics.</summary>
    public Func<int, int>? Feats { get; set; }
    public string Hero { get; set; } = "Flynn";
    public int Seconds { get; set; }

    /// <param name="back">You had already been there: K does not greet again.</param>
    /// <param name="upTo">A random number below the given one.</param>
    public Tavern(int hall, bool back, EventStage stage, ISet<int> flags, IReadOnlyList<Patron> people, Rankings? rankings, Func<int, int> upTo, Slates? slates = null)
    {
        _slates = slates ?? new Slates();
        (Hall, _back, _stage, _flags, _all, _rankings, _upTo) = (hall, back, stage, flags, people, rankings, upTo);
        People = Patron.In(people, hall, flags.Contains);
        stage.Met = 0;
    }

    private readonly bool _back;
    /// <summary>Outside Mikado the first entry is the healing, and the other three come after (0x0038315C, tables at 0x00405808 and 0x0040580B).</summary>
    public bool Heals => Region != 0;
    /// <summary>The place in the list of the board; then come the chatting and the deliveries.</summary>
    public int First => Heals ? 1 : 0;
    /// <summary>The money with the cost of the healing: it is there while you look at it, and having chosen it until it is paid or refused.</summary>
    public PurseSlide Purse { get; } = new();
    private int _counted;
    /// <summary>How much is left to pay, and how much stays in the pocket meanwhile.</summary>
    public int Owed => _counted - Fee;
    public int Left => Money - _counted;
    private int Money => _stage.Purse?.Invoke() ?? 0;
    private bool _heals;
    private bool Priced => Phase switch
    {
        Phases.Choosing => Heals && _stage.Choice is { Lettered: true, Chosen: 0 },
        Phases.Shutting => _heals,
        Phases.Proposing or Phases.Counting => true,
        _ => false,
    };
    private string Center => $"center{Hall:00}";
    private void Turn(Phases to) => (Phase, _steps) = (to, 0);
    private void Say(string file, string procedure, Phases then) { Play?.Invoke(file, procedure); Turn(then); if (then == Phases.Greeting) Title.Enter(); }
    private bool Done => Talks?.Invoke() != true;

    public bool Press()
    {
        if (Phase == Phases.Ranking) 
        {
            if (_steps < Unrolls) return false;
            // Whoever is in the ranking is not told anything.
            if (_contest) Say(Center, "qc_N_RouteReAct", Phases.Judging);
            else if (Mine >= 0) Turn(Phases.Judging);
            else Say(Center, Region == 0 ? "qc_RankOut_KBar" : "qc_RankOut_Hunter", Phases.Judging);
            return true;
        }
        return Phase is Phases.Choosing or Phases.Picking && _stage.Choice is { } choice && choice.Take() && Shut(() => Begin(choice.Chosen), Phase == Phases.Choosing && Heals && choice.Chosen == 0);
    }

    public bool Back() => Phase is Phases.Choosing or Phases.Picking && _stage.Choice is { } choice && choice.Quit() && Shut(Phase == Phases.Picking
        ? () => Say(Center, "qc_confirm", Phases.Greeting) : () => Say(Center, "qc_end", Phases.Parting));

    /// <summary>Y: the side quests, as from the menu, even if there are none. On leaving it K asks again what is needed (seen in the original).</summary>
    public bool Read()
    {
        if (Phase != Phases.Choosing || _stage.Choice is not { } choice || !choice.Quit()) return false;
        Title.Leave();
        return Shut(() => Turn(Phases.Reading));
    }

    /// <summary>The sentence and the window with the entries leave together; what was chosen starts afterwards (seen in the original).</summary>
    private bool Shut(Action then, bool heals = false)
    {
        (_picks, _then) = (Phase == Phases.Picking, then);
        _heals = heals;
        _stage.Message?.Close();
        Turn(Phases.Shutting);
        return true;
    }

    private void Begin(int chosen)
    {
        if (_picks) { (_stage.Seat, _stage.Met) = (People[chosen].Number, chosen); Turn(Phases.Approaching); return; }
        Title.Leave();
        _stage.Recalled = chosen; // 0x003833DC: coming back here the cursor is where it was
        switch (chosen - First)
        {
            case -1: Say(Center, "qc_HealingYN", Phases.Proposing); break;
            case 0:
                if (Boards.FirstOrDefault(b => _flags.Contains(b.After) && !_flags.Contains(b.Until)).Name is { } scene) Depart(scene);
                else Say(Center, Notice, Phases.Looking);
                break;
            case 1: Ask(); break;
            default:
                if (Ready.Length == 0) Say(Center, "qc_DeliveryNG", Phases.Refusing); else Say(Center, "qc_DeliveryStart", Phases.Offering);
                break;
        }
    }

    /// <summary>Who the cursor is on, from 1, until the question has closed completely (seen in the original); 0 if no choice is being made.</summary>
    public int Aimed => (Phase == Phases.Picking && _stage.Choice is { Ready: true } || Phase == Phases.Shutting && _picks) && _stage.Choice is { } c && c.Chosen < People.Length ? People[c.Chosen].Number : 0;

    private void Ask()
    {
        _stage.Seat = 0;
        People = Patron.In(_all, Hall, _flags.Contains);
        _stage.Patrons = People.Select(p => p.Name).ToArray();
        Say(Shared, "qc_NpcSelect", Phases.Asking);
    }

    private void Depart(string scene) { _next = new NextEvent(int.Parse(scene[1..4]), Name: scene); Turn(Phases.Darkening); }

    /// <summary>The deliveries that can be made here: they are chosen from the quest screen, which is there even when there is only one (0x00189C00).</summary>
    public Quest[] Ready => _stage.Quests.Values.Where(q => !q.Main && q.Kind == QuestKind.Delivery && q.Hall == Hall && _stage.Log.Is(q.Number, 1)
        && (q.Repeats || !_stage.Log.Is(q.Number, 3)) && _stage.Log.Fulfills(q, n => Owned?.Invoke(n) ?? 0, _stage.Follows)).OrderBy(q => q.Number).ToArray();

    /// <summary>What was chosen on that screen; nothing if the player went back.</summary>
    public void Pick(Quest? quest)
    {
        if (Phase == Phases.Reading) quest = null;
        else if (Phase != Phases.Listing) return;
        if ((_due = quest) == null) { Say(Center, "qc_confirm", Phases.Greeting); return; }
        _stage.Handing = new Handover(_due!.Needs.Select(n => n.What == QuestNeed.Item ? new Handed(Named?.Invoke(n.Number) ?? "", n.Many, n.Number, Owned?.Invoke(n.Number) ?? 0)
            : new Handed(_stage.DemonOf?.Invoke(n.Number) ?? "", 1, n.Number, 1, Demon: true, Lost: _stage.Astray?.Invoke(n.Number) == true)).ToArray());
        Say(Center, "qc_DeliveryItem", Phases.Handing);
    }

    /// <summary>After a delivery, made or not, the list reopens as long as there is more to deliver (0x003823E8, state 11).</summary>
    private void Again() { if (Ready.Length > 0) Turn(Phases.Listing); else Say(Center, "qc_confirm", Phases.Greeting); }

    private bool Learn()
    {
        var found = _stage.Quests.Values.Where(q => !q.Main && _stage.Log.Offers(q, Hall, _flags.Contains)).ToArray();
        foreach (var q in found) _stage.Log.Give(q);
        return found.Length > 0;
    }

    /// <summary>What the sign says: in Tokyo, when there is one, the tournament; in the other two worlds nobody keeps the ranking any more (0x00385658).</summary>
    private string Notice => (_contest = Contest) ? "qc_N_Route" : Region switch { 2 => "qc_L_Tokyo", 3 => "qc_C_Tokyo", _ => "qc_LookBoard" };

    /// <summary>
    /// Whether the Tokyo board talks about the tournament: from when the cup is there, until Flynn has won it and the result has not been removed. Before and after there are
    /// the usual subjects (0x002355AC). It applies from when the sign is looked at.
    /// </summary>
    private bool Contest => Region == 1 && _flags.Contains(Carried) && (!_flags.Contains(Spent) || !_flags.Contains(Champion) || _slates.Hunters.Has(Rankings.Tournament));
    private bool _contest;

    private void Rank()
    {
        var subjects = Region == 0 ? _rankings?.Subjects : _rankings?.HunterSubjects.Take(Rankings.Tournament).ToArray();
        if (_rankings == null || subjects!.Count == 0) { Board = null; return; }
        if (!_contest)
        {
            var slates = Region == 0 ? _slates : _slates.Hunters;
            int n = slates.Next(subjects.Count, _upTo);
            int finished = _stage.Quests.Keys.Count(q => q is >= 100 and < 400 && _stage.Log.Is(q, 3));
            int renown = Rankings.Renown(n, Feats?.Invoke(n) ?? 0, finished);
            (var names, Mine) = slates.Of(n, () => Region == 0 ? _rankings.Samurai(_flags.Contains, _upTo, renown, Hero) : _rankings.Ranked(_flags.Contains, _upTo, renown, Hero));
            Board = (subjects[n], names);
            if (Mine == 0) _stage.Sound?.Invoke(Tops);
            return;
        }
        if (_rankings.HunterSubjects.Count <= Rankings.Tournament) { Board = null; return; }
        int place = Standing();
        if (place != _place) { _place = place; _slates.Hunters.Wipe(Seconds); }
        (var hunters, Mine) = _slates.Hunters.Of(Rankings.Tournament, () => _rankings.Hunters(_flags.Contains, _upTo, place, Hero));
        Board = (_rankings.HunterSubjects[Math.Min(Rankings.Tournament + (place == 0 ? 1 : 0), _rankings.HunterSubjects.Count - 1)], hunters);
        if (place == 0) _flags.Add(Champion);
    }

    /// <summary>Flynn is first among the samurai; the flag of whoever has won the tournament.</summary>
    private const int Tops = 0x1000121, Champion = 0x424, Honour = 0x669;
    /// <summary>Three quests that, all done, make someone appear (0x003828CC, NpcRoomTable).</summary>
    private static readonly int[] Honoured = { 111, 212, 213 };

    /// <summary>Flynn's place in the tournament, from zero: it rises with hope; -1 until Flynn has the cup (0x00287790).</summary>
    private int Standing() => !_flags.Contains(Carried) ? -1 : Hope switch { <= 0 => 11 + _upTo(3), < 20 => 6 + _upTo(5), < 50 => 3 + _upTo(2), < 80 => 2, < 100 => 1, _ => 0 };

    /// <returns>The event to go on with, in the step in which it starts. If it is over and there is none, you go back to town.</returns>
    public NextEvent? Step()
    {
        _steps++;
        Winks = (_ticks = (_ticks + 1) % 30) < 15;
        Title.Step();
        Purse.Step(Priced);
        // Here the questions do not wait for the button: once written, the entries are already there (measured in the original).
        if (_stage.Message is { Stays: true, Written: true, Asked: false } question) question.Press();
        switch (Phase)
        {
            case Phases.Rising when _steps == 1:
                Fill();
                _slates.Enter(Seconds); _slates.Hunters.Enter(Seconds);
                if (Due(Entrances) is not { } first) break;
                Turn(Phases.Gone);
                return new NextEvent(int.Parse(first[1..4]), Name: first);
            case Phases.Rising:
                Dark = Math.Max(0, 1 - _steps / (float)Fades);
                if (_steps < Fades) break;
                if (_back) Say(Center, "qc_confirm", Phases.Greeting);
                else if (_stage.Log.Challenged(_stage.Quests.Values, _flags.Contains, Seconds)) Say(Center, "qc_sysque_add", Phases.Announcing); // 0x00384A10
                else Say(Center, "qc_start", Phases.Greeting);
                break;
            case Phases.Announcing when Done: Say(Center, "qc_start", Phases.Greeting); break; // 0x003834E0
            case Phases.Greeting when Done: Turn(Phases.Choosing); break;
            case Phases.Shutting when _stage.Choice is null or { Shut: true }: _stage.Settle(); _then!(); break;
            case Phases.Looking when Done && Region > 1: Board = null; Turn(Phases.Leaving); break;
            case Phases.Looking when Done: Rank(); Turn(Phases.Ranking); break;
            case Phases.Judging when Done: Turn(Phases.Leaving); break;
            case Phases.Leaving when _steps == Shades + 1: Board = null; break;
            case Phases.Leaving when _steps > Shades + 1: Say(Center, Learn() ? "qc_GetQuest" : "qc_NoneQuest", Phases.Checking); break;
            case Phases.Checking when Done: Say(Center, "qc_confirm", Phases.Greeting); break;
            case Phases.Asking when Done: Turn(Phases.Picking); break;
            case Phases.Approaching when _steps >= Loads: Say($"n{Hall:000}", People[_stage.Met].Procedure, Phases.Talking); break;
            case Phases.Talking when Done: Ask(); break;
            case Phases.Offering when Done: Turn(Phases.Listing); break;
            case Phases.Handing when Done:
                bool given = _stage.Handing is { Given: true };
                _stage.Handing = null;
                if (!given) { Again(); break; }
                foreach (var n in _due!.Needs) if (n.What == QuestNeed.Item) Take?.Invoke(n.Number, n.Many); else _stage.Release?.Invoke(n.Number);
                _stage.Reward(_due.Number);
                Turn(Phases.Paying);
                break;
            case Phases.Paying when _stage.Rewarded(_due!.Number): _stage.Resumed?.Invoke(); Say(Center, "qc_QuestClear", Phases.Thanking); break;
            case Phases.Thanking when Done:
                Fill();
                if (Due(Triumphs) is { } scene) Depart(scene);
                else Again();
                break;
            // If there is not enough it is paid with a sentence; if there is, first it is counted, then one drinks (0x00382014).
            case Phases.Proposing when Done && _stage.Picked != 0: Say(Center, "qc_confirm", Phases.Greeting); break;
            case Phases.Proposing when Done && Money < Fee: Say(Center, "qc_HealingNoMoney", Phases.Refusing); break;
            case Phases.Proposing when Done: Turn(Phases.Counting); break;
            case Phases.Counting:
                _counted = Math.Min(_steps, Counts) * Fee / Counts;
                if (_steps >= Counts + Rests) Turn(Phases.Clearing);
                break;
            case Phases.Clearing when Purse.Seen == 0:
                _counted = 0;
                _stage.Earn?.Invoke(-Fee);
                Say(Center, "qc_Healing", Phases.Healing);
                break;
            case Phases.Healing when Done: Say(Center, "qc_confirm", Phases.Greeting); break;
            case Phases.Refusing when Done: Say(Center, "qc_confirm", Phases.Greeting); break;
            case Phases.Parting when Done: Turn(Phases.Darkening); break;
            case Phases.Darkening:
                Dark = Math.Min(1, _steps / (float)Fades);
                if (_steps <= Fades) break;
                Turn(Phases.Gone);
                return _next;
        }
        return null;
    }
}
