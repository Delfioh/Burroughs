using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>
/// A terminal: you choose where to go among those already seen and get there with a travel scene, then you can set off again or get off (0x001D98C4).
/// As in <see cref="Tavern"/> there is only the state, one step at a time; the sentences are said by the game's scripts (terminal/tmnl_scr.bf).
/// </summary>
public sealed class Terminal
{
    public enum Phases { Greeting, Choosing, Refusing, Activating, Travelling, Dimming, Arriving, Stranded, Darkening, Gone }

    /// <summary>The procedures of tmnl_scr.bf, by position: leaving, arrived, not allowed, nowhere to go.</summary>
    public const int Departs = 23, Arrived = 24, Fails = 25, Alone = 26;
    /// <summary>Steps: from black and toward black; the journey (0x17F) and the view of the one arriving (0x87), then the long darkness between the one and the other.</summary>
    public const int Fades = 10, Journey = 383, Landing = 135, LongFade = 20;
    /// <summary>The journey: for 6 steps it is dark and it cannot be skipped, then it brightens in 8. Whoever skips finds the arrival already at 120.</summary>
    private const int Blind = 6, Dawn = 8, Late = 120;

    private readonly IReadOnlyList<TerminalSpot> _all;
    private readonly ISet<int> _reached;
    private readonly Func<int, bool> _flag;
    private int _steps;
    private bool _begun, _hurried;
    private int _act, _acted;

    /// <summary>The one you are in.</summary>
    public TerminalSpot Here { get; private set; }
    public Phases Phase { get; private set; } = Phases.Greeting;
    /// <summary>Where you can go, in the game's order.</summary>
    public IReadOnlyList<TerminalSpot> Ways { get; private set; }
    public int Chosen { get; private set; }
    /// <summary>The list is there from when you can choose in it until the darkness at the end of the journey (it opens at 0x001DA268, closes at 0x001DA7C0); after a refusal it is still the same.</summary>
    public bool Listed => Phase is Phases.Choosing or Phases.Refusing or Phases.Activating or Phases.Travelling or Phases.Dimming;
    /// <summary>Once where to go is chosen, the entry stays green as long as the list is there (0x001A2CB0).</summary>
    public bool Picked => Listed && Phase != Phases.Choosing;
    /// <summary>For how many steps the list has been opening. It is the window of <see cref="SortMenu"/>: one row per step, solid in four, and until then it does not respond.</summary>
    public int Opened => Listed ? _open : 0;
    private int _open;
    public bool Ready => Phase == Phases.Choosing && _open > Math.Min(Ways.Count, 10) - 1 + SortMenu.Fades;
    /// <summary>The journey can be skipped, and the button says so.</summary>
    public bool Skippable => Phase == Phases.Travelling && _steps > Blind;
    public float Alpha(int row) => Math.Clamp((Opened - row) / (float)SortMenu.Fades, 0, 1);
    /// <summary>How dark the screen is, from zero to one.</summary>
    public float Dark { get; private set; } = 1;
    /// <summary>The name of the place: it comes in when Burroughs greets, leaves when you set off.</summary>
    public TitleBar Title { get; } = new();
    /// <summary>The steps of the shot in progress: the journey, or the arrival.</summary>
    public int Reel { get; private set; }

    /// <summary>The shots: the one leaving, the one arriving, and the still room.</summary>
    public const int Leaving = 0, Coming = 1, Still = 2;
    /// <summary>The shot on screen (0x00263BB4). Whoever skips the journey sees the arrival standing still; whoever does not stays on that of the arrival until Flynn has settled, even if Burroughs is already talking.</summary>
    public int Shot { get; private set; } = Still;
    /// <summary>Whether Flynn is visible: Flynn disappears toward the end of the journey and comes back at the end of the arrival.</summary>
    public bool Seen { get; private set; } = true;
    /// <summary>An animation of Flynn: which one, from which step, and in how many steps it is reached.</summary>
    public Action<int, int, int>? Act { get; set; }
    /// <summary>How long an animation of Flynn lasts, in steps.</summary>
    public Func<int, int>? Lasts { get; set; }
    /// <summary>Flynn's animations: standing, leaving (from step 20, 0x001DAB98), arriving.</summary>
    public const int Rests = 0, Leaps = 0x13, Lands = 0x1A;
    /// <summary>The steps of the journey at which the first two flashes burst; the other two go with the arrival sounds.</summary>
    private const int Sparks = 180, Bursts = 319;
    private const int Braced = 20, Settles = 4, Vanishes = 324, Glow = 90, Lit = 123;
    /// <summary>The arrival: the light coming down, and who appears.</summary>
    public const int Descent = 0x10001FC, Landed = 0x10000A9;
    private bool _landing;
    /// <summary>The room's light during the arrival: low, and between step 60 and 100 it rises (0x001DABE4, 0x0026389C). The game raises the ambient one together with it, from 0.1 to 0.3 (0x0026385C), but only Flynn takes it, and Flynn is not there yet.</summary>
    public float Light => !_landing || _hurried ? 1 : 0.6f + 0.4f * Math.Clamp((Reel - 60) / 40f, 0, 1);

    private void Take(int act, int from, int blend) { (_act, _acted) = (act, from); Act?.Invoke(act, from, blend); }
    private bool Acted => _acted >= (Lasts?.Invoke(_act) ?? 0);

    /// <summary>Runs a procedure of tmnl_scr.bf, given its position. As long as <see cref="Talks"/> says yes, it waits.</summary>
    public Action<int>? Play { get; set; }
    public Func<bool>? Talks { get; set; }
    public Action<int>? Sound { get; set; }
    /// <summary>A flash bursts, from 1 to 4 (`effect_editor/FLASH01`-`04`).</summary>
    public Action<int>? Strikes { get; set; }
    /// <summary>The places that we do not have yet: for now they are treated as closed. Ours, not in the original.</summary>
    public Func<TerminalSpot, bool>? Missing { get; set; }

    /// <summary>The journey that starts.</summary>
    public const int Launch = 0x10000A8;

    /// <param name="reached">The terminals already seen: this one ends up there too (0x00263734).</param>
    public Terminal(int number, IReadOnlyList<TerminalSpot> all, ISet<int> reached, Func<int, bool> flag)
    {
        (_all, _reached, _flag, Here) = (all, reached, flag, all[number]);
        // 0x001DAFFC: one for each of the other two Tokyos is always open, and a third from a certain point of the story.
        reached.Add(10);
        reached.Add(12);
        if (flag(631)) reached.Add(11);
        reached.Add(number);
        Ways = Open();
    }

    /// <summary>0x002FBFCC: same world, already seen, and not the one you are in. Mikado is always open.</summary>
    private TerminalSpot[] Open() => _all.Where(t => t.Number != Here.Number && t.World == Here.World && (t.Number == 0 || _reached.Contains(t.Number))).ToArray();

    /// <summary>0x001D9D9C: at certain moments of the story you cannot go back to Mikado, or cannot enter the two places of the end. The entry stays, greyed out.</summary>
    public bool Blocked(TerminalSpot to)
    {
        if (Missing?.Invoke(to) == true) return true;
        if (to.Town != null)
            return _flag(1640) && !_flag(471) || _flag(611) || (_flag(315) || _flag(416) || _flag(442)) && !_flag(396) && !_flag(472);
        return to.Map switch { 23 => _flag(500) || _flag(481), 22 => _flag(499) || _flag(472), _ => false };
    }

    private bool Done => Talks?.Invoke() != true;
    private void Turn(Phases to) => (Phase, _steps) = (to, 0);
    private void Say(int procedure, Phases then) { Play?.Invoke(procedure); Turn(then); }

    public void Move(int by)
    {
        if (Ready) Chosen = Rolling.Turn(Chosen, by, Ways.Count);
    }

    /// <summary>Skips the journey: X, B or Down (0x001DA5E4). With A nothing happens.</summary>
    public void Hurry()
    {
        if (Skippable) { _hurried = true; Turn(Phases.Dimming); }
    }

    public bool Press()
    {
        if (!Ready) return false;
        if (Blocked(Ways[Chosen])) Say(Fails, Phases.Refusing);
        else Say(Departs, Phases.Activating);
        return true;
    }

    public bool Back()
    {
        if (!Ready) return false;
        Turn(Phases.Darkening);
        return true;
    }

    public void Step()
    {
        if (!_begun) { _begun = true; Title.Enter(); Play?.Invoke(Here.Greeting); }
        _steps++;
        _acted++;
        if (Listed) _open++;
        Title.Step();
        switch (Phase)
        {
            case Phases.Greeting:
                Dark = Math.Max(0, Dark - 1f / Fades);
                if (!Done) break;
                Dark = 0;
                if (Ways.Count == 0) Say(Alone, Phases.Stranded);
                else { Turn(Phases.Choosing); _open = 0; }
                break;
            case Phases.Refusing when Done: Turn(Phases.Choosing); break;
            case Phases.Stranded when Done: Turn(Phases.Darkening); break;
            case Phases.Activating when Done:
                Sound?.Invoke(Launch);
                Title.Leave();
                (Dark, Reel, _hurried, _landing, Seen, Shot) = (1, 0, false, false, true, Leaving);
                Take(Leaps, Braced, 0);
                Turn(Phases.Travelling);
                break;
            case Phases.Travelling:
                Reel = _steps;
                if (_steps > Blind) Dark = Math.Max(0, 1 - (_steps - Blind) / (float)Dawn);
                if (_act == Leaps && Acted) Take(Rests, 0, Settles);
                if (_steps == Vanishes) Seen = false;
                if (_steps is Sparks or Bursts) Strikes?.Invoke(_steps == Sparks ? 1 : 2);
                if (_steps >= Journey) Turn(Phases.Dimming);
                break;
            case Phases.Dimming:
                if (!_hurried) Reel++;
                Dark = Math.Min(1, Dark + 1f / (_hurried ? Fades : LongFade));
                if (Dark < 1) break;
                Here = Ways[Chosen];
                Chosen = 0;
                Ways = Open();
                (Reel, Shot, Seen, _landing) = (_hurried ? Late : 0, _hurried ? Still : Coming, false, true);
                Turn(Phases.Arriving);
                break;
            case Phases.Arriving:
                Dark = Math.Max(0, Dark - 1f / (_hurried ? Fades : LongFade));
                if (Dark > 0 || !_hurried && Reel < Landing) break;
                Title.Enter();
                Say(Arrived, Phases.Greeting);
                break;
            case Phases.Darkening:
                Dark = Math.Min(1, _steps / (float)Fades);
                if (_steps >= Fades) Turn(Phases.Gone);
                break;
        }
        if (_landing) Land();
    }

    /// <summary>0x001DABE4: the arrival goes on by itself, even while Burroughs is talking.</summary>
    private void Land()
    {
        Reel++;
        if (Reel == Glow) { Sound?.Invoke(Descent); Strikes?.Invoke(3); }
        if (Reel == Lit) { Sound?.Invoke(Landed); Strikes?.Invoke(4); }
        if (Reel == Landing) { Seen = true; Take(Lands, 0, 0); }
        if (Reel <= Landing || !Acted) return;
        Take(Rests, 0, Settles);
        (Shot, _landing) = (Still, false);
    }
}
