using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>
/// Un terminale: si sceglie dove andare fra quelli già visti e ci si arriva con una scena di viaggio, poi si può ripartire o scendere (0x001D98C4).
/// Come in <see cref="Tavern"/> c'è solo lo stato, un passo per volta; le frasi le dicono gli script del gioco (terminal/tmnl_scr.bf).
/// </summary>
public sealed class Terminal
{
    public enum Phases { Greeting, Choosing, Refusing, Activating, Travelling, Dimming, Arriving, Stranded, Darkening, Gone }

    /// <summary>Le procedure di tmnl_scr.bf, per posto: si parte, si è arrivati, non si può, non c'è dove andare.</summary>
    public const int Departs = 23, Arrived = 24, Fails = 25, Alone = 26;
    /// <summary>Passi: dal nero e verso il nero; il viaggio (0x17F) e la vista di chi arriva (0x87), poi il buio lungo fra l'uno e l'altra.</summary>
    public const int Fades = 10, Journey = 383, Landing = 135, LongFade = 20;
    /// <summary>Il viaggio: per 6 passi è buio e non si può saltare, poi si schiarisce in 8. Chi salta trova l'arrivo già a 120.</summary>
    private const int Blind = 6, Dawn = 8, Late = 120;

    private readonly IReadOnlyList<TerminalSpot> _all;
    private readonly ISet<int> _reached;
    private readonly Func<int, bool> _flag;
    private int _steps;
    private bool _begun, _hurried;
    private int _act, _acted;

    /// <summary>Quello in cui si è.</summary>
    public TerminalSpot Here { get; private set; }
    public Phases Phase { get; private set; } = Phases.Greeting;
    /// <summary>Dove si può andare, nell'ordine del gioco.</summary>
    public IReadOnlyList<TerminalSpot> Ways { get; private set; }
    public int Chosen { get; private set; }
    /// <summary>L'elenco c'è da quando ci si può scegliere fino al buio in fondo al viaggio (si apre a 0x001DA268, si chiude a 0x001DA7C0); dopo un rifiuto è ancora quello.</summary>
    public bool Listed => Phase is Phases.Choosing or Phases.Refusing or Phases.Activating or Phases.Travelling or Phases.Dimming;
    /// <summary>Scelto dove andare, la voce resta verde finché l'elenco c'è (0x001A2CB0).</summary>
    public bool Picked => Listed && Phase != Phases.Choosing;
    /// <summary>Da quanti passi l'elenco si sta aprendo. È la finestra di <see cref="SortMenu"/>: una riga per passo, piena in quattro, e fino ad allora non risponde.</summary>
    public int Opened => Listed ? _open : 0;
    private int _open;
    public bool Ready => Phase == Phases.Choosing && _open > Math.Min(Ways.Count, 10) - 1 + SortMenu.Fades;
    /// <summary>Si può saltare il viaggio, e il tasto lo dice.</summary>
    public bool Skippable => Phase == Phases.Travelling && _steps > Blind;
    public float Alpha(int row) => Math.Clamp((Opened - row) / (float)SortMenu.Fades, 0, 1);
    /// <summary>Quanto è scuro lo schermo, da zero a uno.</summary>
    public float Dark { get; private set; } = 1;
    /// <summary>Il nome del luogo: entra quando Burroughs saluta, se ne va quando si parte.</summary>
    public TitleBar Title { get; } = new();
    /// <summary>I passi della ripresa in corso: il viaggio, o l'arrivo.</summary>
    public int Reel { get; private set; }

    /// <summary>Le riprese: chi parte, chi arriva, e la sala ferma.</summary>
    public const int Leaving = 0, Coming = 1, Still = 2;
    /// <summary>La ripresa a schermo (0x00263BB4). Chi salta il viaggio vede l'arrivo da fermo; chi no resta su quella dell'arrivo finché Flynn non si è posato, anche se Burroughs già parla.</summary>
    public int Shot { get; private set; } = Still;
    /// <summary>Se Flynn si vede: sparisce verso la fine del viaggio e torna alla fine dell'arrivo.</summary>
    public bool Seen { get; private set; } = true;
    /// <summary>Un'animazione di Flynn: quale, da che passo, e in quanti passi ci si arriva.</summary>
    public Action<int, int, int>? Act { get; set; }
    /// <summary>Quanto dura un'animazione di Flynn, in passi.</summary>
    public Func<int, int>? Lasts { get; set; }
    /// <summary>Le animazioni di Flynn: in piedi, chi parte (dal passo 20, 0x001DAB98), chi arriva.</summary>
    public const int Rests = 0, Leaps = 0x13, Lands = 0x1A;
    /// <summary>I passi del viaggio in cui scoppiano i primi due lampi; gli altri due vanno coi suoni dell'arrivo.</summary>
    private const int Sparks = 180, Bursts = 319;
    private const int Braced = 20, Settles = 4, Vanishes = 324, Glow = 90, Lit = 123;
    /// <summary>L'arrivo: la luce che scende, e chi compare.</summary>
    public const int Descent = 0x10001FC, Landed = 0x10000A9;
    private bool _landing;
    /// <summary>La luce della sala mentre si arriva: bassa, e fra il passo 60 e il 100 sale (0x001DABE4, 0x0026389C). Quella di fondo il gioco la alza insieme, da 0,1 a 0,3 (0x0026385C), ma la prende solo Flynn, che non c'è ancora.</summary>
    public float Light => !_landing || _hurried ? 1 : 0.6f + 0.4f * Math.Clamp((Reel - 60) / 40f, 0, 1);

    private void Take(int act, int from, int blend) { (_act, _acted) = (act, from); Act?.Invoke(act, from, blend); }
    private bool Acted => _acted >= (Lasts?.Invoke(_act) ?? 0);

    /// <summary>Esegue una procedura di tmnl_scr.bf, dato il suo posto. Finché <see cref="Talks"/> dice di sì, si aspetta.</summary>
    public Action<int>? Play { get; set; }
    public Func<bool>? Talks { get; set; }
    public Action<int>? Sound { get; set; }
    /// <summary>Scoppia un lampo, da 1 a 4 (`effect_editor/FLASH01`-`04`).</summary>
    public Action<int>? Strikes { get; set; }
    /// <summary>I luoghi che da noi non ci sono ancora: per ora si trattano come chiusi. Nostro, non del gioco.</summary>
    public Func<TerminalSpot, bool>? Missing { get; set; }

    /// <summary>Il viaggio che parte.</summary>
    public const int Launch = 0x10000A8;

    /// <param name="reached">I terminali già visti: ci finisce anche questo (0x00263734).</param>
    public Terminal(int number, IReadOnlyList<TerminalSpot> all, ISet<int> reached, Func<int, bool> flag)
    {
        (_all, _reached, _flag, Here) = (all, reached, flag, all[number]);
        // 0x001DAFFC: uno per ciascuna delle altre due Tokyo è sempre aperto, e un terzo da un certo punto della storia.
        reached.Add(10);
        reached.Add(12);
        if (flag(631)) reached.Add(11);
        reached.Add(number);
        Ways = Open();
    }

    /// <summary>0x002FBFCC: stesso mondo, già visto, e non quello in cui si è. Mikado è sempre aperto.</summary>
    private TerminalSpot[] Open() => _all.Where(t => t.Number != Here.Number && t.World == Here.World && (t.Number == 0 || _reached.Contains(t.Number))).ToArray();

    /// <summary>0x001D9D9C: in certi momenti della storia non si torna a Mikado, o non si entra nei due luoghi della fine. La voce resta, in grigio.</summary>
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

    /// <summary>Salta il viaggio: X, B o Giù (0x001DA5E4). Con A non succede niente.</summary>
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

    /// <summary>0x001DABE4: l'arrivo va avanti per conto suo, anche mentre Burroughs parla.</summary>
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
