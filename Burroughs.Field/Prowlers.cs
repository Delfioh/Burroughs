using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Battle;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>Che cosa sta facendo un nemico sulla mappa, con i numeri del gioco. Gli altri servono solo agli eventi.</summary>
public enum ProwlerMood
{
    Watching = 0, Hidden = 2, Rising = 3, Choosing = 4, Strolling = 5, Alert = 6, Chasing = 7, Rounding = 8, Losing = 9, Fading = 10,
    /// <summary>Cacciato dalla spada: svanisce in metà tempo.</summary>
    Banished = 11,
    Leaving = 12, Leading = 13, LeadingRound = 14, Charging = 15, Struck = 16,
    /// <summary>Messo lì dalla storia: fermo, finché non lo si tocca.</summary>
    Posted = 17,
    /// <summary>Guardia che cambia posto: svanisce qui; se il posto nuovo non è in questa zona, resta via finché non le tocca tornarci.</summary>
    Moving = 18, Elsewhere = 19,
    /// <summary>Un agguato (<see cref="Ambush"/>): richiamato da in giro, in arrivo, richiamato da nascosto, sbuca da una porta, salta.</summary>
    Roused = 20, Answering = 21, Summoned = 22, Bursting = 24, Leaping = 25,
}

/// <summary>Le animazioni dei modelli sym: il numero è il posto nel file.</summary>
public enum ProwlerPose { Rising = 0, Standing = 1, Walking = 2, Leaping = 3, Running = 4, Struck = 5, Fading = 6 }

/// <summary>Flynn visto da loro: la figura, il corpo che la precede, dove va, se ha vicino qualcosa di mai visto, e la spada quando ferisce.</summary>
public readonly record struct Quarry(Vector3 Shown, Vector3 Body, float Heading, bool Busy = false, Blade? Cut = null, float Speed = Walker.Speed);

/// <summary>Un nemico sulla mappa: 384 byte nel gioco, qui solo quelli che contano.</summary>
public sealed class Prowler
{
    public Vector3 Birthplace, Home, At;
    public float Facing;
    public ProwlerMood Mood = ProwlerMood.Hidden;
    public ProwlerPose Pose = ProwlerPose.Standing;
    /// <summary>Quale gruppo si combatte toccandolo, e con quale sagoma si mostra.</summary>
    public int Encounter, Kind;
    /// <summary>L'incontro è uno di quelli della storia.</summary>
    public bool Staged;
    /// <summary>Chi della storia è di guardia qui; niente per chi capita.</summary>
    public Sentry? Post;
    /// <summary>È di guardia e non insegue: una volta sbucato resta fermo.</summary>
    public bool Still;
    /// <summary>Fa a turno: vedi <see cref="Sentry.Shifts"/>.</summary>
    public bool Shifts => Post?.Shifts == true;
    /// <summary>È ora che si sposti, e dove: niente se fuori da questa zona. Vedi <see cref="Prowlers.Send"/>.</summary>
    public bool Called;
    public (Vector3 At, float Facing)? Next;
    /// <summary>Se sta nell'inquadratura: chi non si vede non vede.</summary>
    public bool OnScreen;
    /// <summary>Un altro gli ha preso il posto nella caccia: rallenta e lascia perdere.</summary>
    public bool Relieved;
    /// <summary>L'ha chiamato un allarme (+0x13D): finché insegue non gli importa quanto è lontano da casa, e se un muro gli toglie Flynn non cerca l'angolo.</summary>
    public bool Rallied;
    /// <summary>Passi nello stato, passi da quando c'è, quanto aspetta fermo, quanto manca a comparire.</summary>
    public int Time, Age, Patience, Delay;
    /// <summary>Quante volte di fila un muro gli ha tolto Flynn dalla vista.</summary>
    public int Lost;
    public Vector3 Goal, Corner, Aim;
    public float Speed, TopSpeed, LeadSpeed, LeadTop, LeadFacing, ChargeFacing, Away;
    /// <summary>Quant'era lontano Flynn l'ultima volta che ha rifatto i conti.</summary>
    public float Range;
    public int Rethink, Breath, LeadRethink, LeadBreath;
    /// <summary>Fra quanto fa un verso, e fra quanto alza la polvere.</summary>
    public int Grunt, Stride;
    /// <summary>Dov'era quando la spada l'ha colpito, e di quanto trema ancora.</summary>
    public Vector3 Rooted;
    public int Shake;

    /// <summary>Il salto che sta facendo.</summary>
    public Ambush? Jump;

    public bool Visible => Mood is not (ProwlerMood.Hidden or ProwlerMood.Leaving or ProwlerMood.Elsewhere or ProwlerMood.Summoned) && !(Time == 0 && Mood is (ProwlerMood.Bursting or ProwlerMood.Leaping));
    public bool Hunting => Mood is ProwlerMood.Chasing or ProwlerMood.Rounding or ProwlerMood.Leading or ProwlerMood.LeadingRound or ProwlerMood.Charging;
    /// <summary>Ha visto Flynn: porta un bollo sopra la testa (0x001F9EC0).</summary>
    public bool Alarmed => Mood == ProwlerMood.Alert || Hunting;
}

/// <summary>
/// I nemici che girano per una zona (0x00208CE8, trenta volte al secondo). Ognuno ha un posto suo: aspetta nascosto che Flynn sia
/// alla distanza giusta, sbuca, passeggia, e se lo vede gli corre dietro. Dopo dodici secondi senza novità rientra e ricomincia,
/// magari con un altro gruppo. Chi è messo lì dalla storia (<see cref="Sentry"/>) invece non si muove.
/// </summary>
public sealed partial class Prowlers
{
    private const float Step = 5, Elbow = 50, Contact = 60, BladeReach = 250, BladeWidth = 70;

    private readonly Ground _ground;
    private readonly GameRandom _random;
    private readonly Func<GameRandom, (int Encounter, int Kind)> _pick;
    private readonly IReadOnlyList<ProwlerKind> _kinds;

    /// <summary>L'ultima posizione su cui ha lavorato il giro: vedi <see cref="Stroll"/>.</summary>
    private Vector3 _last;
    /// <summary>Quanto manca alla battaglia dopo un colpo di spada, e contro chi.</summary>
    private int _struck;
    private bool _banishes;
    /// <summary>Se quel gruppo è abbastanza debole da sparire a un colpo di Estoma Sword; niente se non è attiva.</summary>
    public Func<int, bool>? Weak { get; set; }
    /// <summary>La spada ne ha colpito uno, il primo; e se lo caccia via.</summary>
    public event Action<Prowler, bool>? Cut;
    private Prowler? _victim;
    /// <summary>Una di quelle a turno è già uscita, da quando si è entrati.</summary>
    private bool _called;

    public ProwlerZone Zone { get; }
    public List<Prowler> All { get; } = new();
    /// <summary>Quanti in giro, quanti a caccia, quanti passi prima che un altro possa dare il cambio.</summary>
    public int Active, Hunters, Truce;
    /// <summary>Appena entrati, per due secondi nessuno vede niente.</summary>
    public int Grace = 60;
    public int Most { get; set; }

    /// <param name="pick">Sceglie il gruppo da incontrare e la sua sagoma.</param>
    public Prowlers(Ground ground, IReadOnlyList<ProwlerKind> kinds, ProwlerZone zone, GameRandom random, Func<GameRandom, (int Encounter, int Kind)> pick)
    {
        (_ground, _kinds, Zone, _random, _pick, Most) = (ground, kinds, zone, random, pick, zone.Most);
    }

    /// <summary>0x00253634: un gruppo a sorte, secondo i pesi della zona.</summary>
    public static int Draw(EncounterArea area, GameRandom random)
    {
        int all = area.Groups.Sum(g => g.Weight), left = all > 0 ? random.UpTo(all - 1) : 0;
        foreach (var (group, weight) in area.Groups)
            if ((left -= weight) < 0) return group;
        return 0;
    }

    /// <summary>
    /// 0x0021BDA4: entrando in una zona ogni punto ha già il suo nemico, quasi sempre nascosto. Quelli a mezza strada possono
    /// essere già in giro.
    /// </summary>
    public void Fill(IEnumerable<Vector3> places, Vector3 hero)
    {
        foreach (var place in places)
        {
            var e = new Prowler { Birthplace = place, Home = place, At = place, Facing = _random.UpTo(360) };
            All.Add(e);
            (e.Encounter, e.Kind) = _pick(_random);
            e.Patience = _random.UpTo(100) + 30;
            e.Delay = _random.UpTo(150) + 1;
            float away = Vector3.Distance(hero, place);
            if (Wary(away) is var more and > 0) e.Delay += more;
            else if (away < Zone.Start && Active < Most - 5 && MathF.Abs(hero.Y - place.Y) < 30 && _random.UpTo(100) < Zone.AtOnce)
            {
                e.Mood = ProwlerMood.Watching;
                Active++;
            }
        }
    }

    /// <summary>
    /// 0x001F9290: un nemico della storia, al suo posto. Va messo prima degli altri (<see cref="Fill"/>), perché chi è in vista conta fra quelli in giro.
    /// Se Flynn è a meno di 200 comincia nascosto come un nemico qualunque, e sbuca quando lui si allontana: è così che, rianimati da Caronte accanto a
    /// chi ci ha battuti, non si ricomincia subito. Visto anche in Pocky con Orthrus: fermi non torna mai, a tornargli a meno di 60 si combatte.
    /// </summary>
    /// <param name="away">È una che si sposta e adesso sta altrove, ma di qui passa.</param>
    public void Post(Sentry s, Vector3 hero, bool away = false)
    {
        var e = new Prowler { Birthplace = s.At, Home = s.At, At = s.At, Facing = s.Facing, Kind = s.Kind, Encounter = s.Encounter, Staged = true, Post = s, Still = !s.Watches };
        All.Add(e);
        if (away) { e.Mood = ProwlerMood.Elsewhere; return; }
        if (!s.Plain && (s.Lurks || Vector3.Distance(hero, s.At) < 200))
        {
            e.Patience = _random.UpTo(100) + 30;
            e.Delay = _random.UpTo(150) + 1;
            return;
        }
        e.Mood = s.Watches ? ProwlerMood.Watching : ProwlerMood.Posted;
        Active++;
    }

    /// <summary>
    /// È scaduto il tempo di una guardia che si sposta. Chi è nascosto, sbuca o ha appena visto Flynn finisce prima quello che sta facendo; chi insegue lascia perdere
    /// (il segno 0x20, guardato in cima a nove stati: 0x0020C2B0).
    /// </summary>
    public void Send(int slot, (Vector3 At, float Facing)? next)
    {
        foreach (var e in All) if (e.Post is { Stops.Count: > 0 } p && p.Slot == slot) (e.Called, e.Next) = (true, next);
    }

    private static bool Movable(ProwlerMood m) => m is ProwlerMood.Watching or ProwlerMood.Choosing or ProwlerMood.Strolling or ProwlerMood.Chasing or ProwlerMood.Rounding
        or ProwlerMood.Leading or ProwlerMood.LeadingRound or ProwlerMood.Charging or ProwlerMood.Posted;

    /// <summary>0x0020C2E0 e 0x0020C450: trenta passi a svanire, poi sbuca al posto nuovo, se è qui.</summary>
    private void Move(Prowler e)
    {
        if (e.Mood == ProwlerMood.Moving ? Pass(e, ProwlerPose.Fading) <= 30 : !e.Called) return;
        e.Called = false;
        if (e.Next is not { } next)
        {
            Turn(e, ProwlerMood.Elsewhere);
            (e.Patience, e.Age, e.Grunt, e.Delay, e.Relieved, e.Rallied) = (_random.UpTo(100) + 30, 0, 0, _random.UpTo(150) + 1, false, false); // 0x0020C40C
            return;
        }
        (e.At, e.Home, e.Birthplace, e.Facing) = (next.At, next.At, next.At, next.Facing);
        Turn(e, ProwlerMood.Rising); // la posa resta quella di chi svanisce ancora un passo
    }

    /// <summary>
    /// 0x00253DE0: fra quelle a turno tocca alla più vicina, e chi è nascosta conta 300 in più: per dare il cambio a chi è fuori bisogna essere più vicine di tanto.
    /// </summary>
    private bool Called(Prowler e, Quarry hero)
    {
        float Far(Prowler x) => Vector3.Distance(hero.Shown, x.At) + (x.Mood == ProwlerMood.Hidden ? 300 : 0);
        return !All.Any(x => x != e && x.Shifts && Far(x) < Far(e));
    }

    /// <summary>Più Flynn è vicino, più tardano a comparire.</summary>
    private static int Wary(float away) => away < 500 ? 300 : away < 800 ? 210 : away < 1200 ? 150 : 0;

    public void Advance(Quarry hero)
    {
        if (Grace > 0) Grace--;
        if (Truce > 0) Truce--;
        foreach (var e in All)
        {
            var from = e.At;
            if (Falls(e, hero)) { Turn(e, ProwlerMood.Struck); continue; }
            if (e.Called && Movable(e.Mood)) // chi inseguiva resta nel conto di chi insegue: è così anche nel gioco
            {
                Turn(e, ProwlerMood.Moving);
                continue;
            }
            bool works = e.Mood is not (ProwlerMood.Moving or ProwlerMood.Elsewhere or ProwlerMood.Hidden or ProwlerMood.Summoned or ProwlerMood.Fading or ProwlerMood.Banished or ProwlerMood.Leaving);
            switch (e.Mood)
            {
                case ProwlerMood.Watching: Watch(e, hero); break;
                case ProwlerMood.Hidden: Hide(e, hero); break;
                case ProwlerMood.Rising: Rise(e); break;
                case ProwlerMood.Choosing: Choose(e, hero); break;
                case ProwlerMood.Strolling: Stroll(e, hero); break;
                case ProwlerMood.Alert: Notice(e, hero); break;
                case ProwlerMood.Chasing: Chase(e, hero); break;
                case ProwlerMood.Rounding: Round(e, hero); break;
                case ProwlerMood.Losing: if (Pass(e, ProwlerPose.Standing) > (e.Shifts ? 0 : 30)) Turn(e, ProwlerMood.Fading); break;
                case ProwlerMood.Fading: if (Pass(e, ProwlerPose.Fading) > (e.Shifts ? 15 : 30)) Turn(e, ProwlerMood.Leaving); break;
                case ProwlerMood.Banished: if (Pass(e, ProwlerPose.Fading) > 15) Turn(e, ProwlerMood.Leaving); break; // 0x0020ACAC
                case ProwlerMood.Leaving: if (++e.Time > 2) Return(e, hero); break;
                case ProwlerMood.Leading: Lead(e, hero); break;
                case ProwlerMood.LeadingRound: LeadRound(e, hero); break;
                case ProwlerMood.Charging: Charge(e, hero); break;
                case ProwlerMood.Struck: Stagger(e); break;
                case ProwlerMood.Moving or ProwlerMood.Elsewhere: Move(e); break;
                case ProwlerMood.Posted: Pass(e, ProwlerPose.Standing); break;
                case ProwlerMood.Roused: Rouse(e, hero); break;
                case ProwlerMood.Summoned: Heed(e, hero); break;
                case ProwlerMood.Answering: Answer(e, hero, All.IndexOf(e)); break;
                case ProwlerMood.Bursting: Burst(e); break;
                case ProwlerMood.Leaping: Leap(e, hero); break;
            }
            if (works) _last = e.Mood == ProwlerMood.Rising ? from : e.At;
        }
        foreach (var e in All) e.Away = Vector3.Distance(hero.Shown, e.At);
    }

    /// <summary>0x001D2F1C: chi sta entro 40 gradi dal centro dell'inquadratura si vede.</summary>
    public void See(Vector3 eye, Vector3 look)
    {
        float middle = Toward(eye, look);
        foreach (var e in All)
            e.OnScreen = MathF.Abs(Field.Turn.Between(middle, Toward(eye, e.At))) < 40 && Vector3.Dot(look - eye, e.At - eye) >= 0;
    }

    /// <summary>
    /// 0x00253BA8: la spada arriva a due metri e mezzo, 70 gradi per parte. Chi è appena sbucato si salva. Il primo colpito si volta, e
    /// sette passi dopo comincia la battaglia.
    /// </summary>
    private bool Falls(Prowler e, Quarry hero)
    {
        if (hero.Cut is not { } cut || e.Mood is ProwlerMood.Hidden or ProwlerMood.Moving or ProwlerMood.Elsewhere or ProwlerMood.Banished or ProwlerMood.Leaving or ProwlerMood.Struck || e.Mood is ProwlerMood.Summoned or ProwlerMood.Leaping || e.Mood == ProwlerMood.Answering && e.Time <= 20 || e.Mood == ProwlerMood.Bursting && e.Time <= 10 || e.Mood == ProwlerMood.Rising && e.Time <= 20) return false;
        bool Within(Vector3 at) => Vector3.Distance(at, cut.At) < BladeReach && MathF.Abs(Field.Turn.Between(cut.Facing, Toward(cut.At, at))) < BladeWidth;
        if (!Within(e.At) && !(Longer(e) && Within(e.At + Field.Turn.Forward(e.Facing) * 100))) return false;
        if (e.Hunting) Hunters--;
        if (_struck > 0) return true;
        (_struck, _victim) = (8, e);
        e.Facing = Toward(e.At, hero.Shown);
        _banishes = !e.Staged && Slight(e) && Weak?.Invoke(e.Encounter) == true; // 0x00253D3C
        Cut?.Invoke(e, _banishes);
        return true;
    }

    private void Stagger(Prowler e)
    {
        if (e.Time == 0) { (e.Rooted, e.Shake) = (e.At, 10); Cries?.Invoke(e, Groan); }
        Pass(e, ProwlerPose.Struck);
        float aside = (e.Time & 1) != 0 ? e.Shake : -e.Shake;
        e.At = e.Rooted + new Vector3(aside, 0, aside);
        if (e.Shake > 0) e.Shake--;
    }

    /// <summary>Le sagome 6 e 16 sono lunghe: corrono con la testa avanti di un metro.</summary>
    private bool Longer(Prowler e) => _kinds[e.Kind].Model is 6 or 16 && e.Pose == ProwlerPose.Running;

    /// <summary>
    /// 0x002D2A94: contro chi si combatte adesso, e chi comincia: loro se colgono Flynn alle spalle, la squadra se li ha colpiti con
    /// la spada. Chi è appena sbucato o sta svanendo non tocca. Va chiesto una volta a passo, prima di muovere tutti.
    /// </summary>
    public (Prowler Enemy, Opening First)? Touch(Vector3 hero, float facing)
    {
        if (_struck > 0)
        {
            if (--_struck != 1) return null;
            _struck = 0;
            if (!_banishes) return (_victim!, Opening.Ambush);
            Banish();
            return null;
        }
        foreach (var e in All)
        {
            if (!e.Visible || e.Mood == ProwlerMood.Rising && e.Time < 20 || e.Pose == ProwlerPose.Fading) continue;
            if (Vector3.Distance(hero, e.At) >= Contact && !(Longer(e) && Vector3.Distance(hero, e.At + Field.Turn.Forward(e.Facing) * 100) < Contact)) continue;
            Cries?.Invoke(e, Groan); // 0x002D2D18
            return (e, MathF.Abs(Field.Turn.Between(facing, Toward(hero, e.At))) > 120 ? Opening.Enemies : Opening.Drawn);
        }
        return null;
    }

    /// <summary>0x001D2E4C: niente battaglia, spariscono tutti i colpiti. Le sagome da 11 in su, e quella senza modello, restano.</summary>
    private void Banish()
    {
        foreach (var e in All) if (e.Mood == ProwlerMood.Struck && Slight(e)) Turn(e, ProwlerMood.Banished);
    }

    private static bool Slight(Prowler e) => e.Kind is > 0 and < 11;

    private static void Turn(Prowler e, ProwlerMood mood) => (e.Mood, e.Time) = (mood, 0);

    private static int Pass(Prowler e, ProwlerPose pose)
    {
        e.Pose = pose;
        return ++e.Time;
    }

    private void Rest(Prowler e, int upTo)
    {
        Turn(e, ProwlerMood.Watching);
        e.Patience = _random.UpTo(upTo) + 30;
    }

    private void GiveUp(Prowler e)
    {
        Hunters--;
        Turn(e, ProwlerMood.Losing);
    }

    /// <summary>0x00287E4C.</summary>
    private static float Toward(Vector3 from, Vector3 to) => Field.Turn.Whole(MathF.Atan2(to.X - from.X, to.Z - from.Z) * Field.Turn.Degrees);

    /// <summary>0x0025382C: al massimo <paramref name="step"/> gradi per volta.</summary>
    private static float Swing(float from, float to, float step)
    {
        float turn = Field.Turn.Between(from, to);
        return MathF.Abs(turn) <= step ? to : turn < 0 ? from - step : from + step;
    }

    private static float Swing(float from, Vector3 at, Vector3 goal, float step) =>
        Swing(from, MathF.Atan2(goal.X - at.X, goal.Z - at.Z) * Field.Turn.Degrees, step);

    private bool Clear(Vector3 a, Vector3 b, float up) => !_ground.Blocked(a + new Vector3(0, up, 0), b + new Vector3(0, up, 0));

    /// <summary>I tre versi di ogni sagoma: ogni tanto e quando sbuca, quando ha visto Flynn, quando la spada lo colpisce (0x00253AA0).</summary>
    public const int Mumble = 0, Shout = 1, Groan = 2;
    /// <summary>Chi fa un verso, e quale.</summary>
    public event Action<Prowler, int>? Cries;

    /// <summary>Il primo suono di ogni sagoma; gli altri due lo seguono. Ventuno sagome, due file uguali dalla seconda in poi.</summary>
    private static readonly int[] Voices = { 0x242, 0x242, 0x245, 0x248, 0x24B, 0x24E, 0x24B, 0x251, 0x254, 0x251, 0x257 };
    public static int CryOf(int kind, int which) => kind is < 0 or > 20 ? 0 : Voices[kind > 10 ? kind - 10 : kind] + which;

    /// <summary>Ogni secondo, una volta su sette, un verso.</summary>
    private void Mutter(Prowler e)
    {
        if (e.Grunt != 30) return;
        if (_random.UpTo(100) < 15) Cries?.Invoke(e, Mumble);
        e.Grunt = 0;
    }

    private void Watch(Prowler e, Quarry hero)
    {
        if (e.Shifts && !Called(e, hero)) { Turn(e, ProwlerMood.Losing); return; }
        e.Time++;
        e.Age++;
        e.Grunt++;
        e.Pose = ProwlerPose.Standing;
        if (e.Age > 360 && !e.Shifts) { Turn(e, ProwlerMood.Losing); return; }
        float sight = _kinds[e.Kind].Sight;
        var rival = !e.Shifts && Truce == 0 && Hunters > 0 ? All.FirstOrDefault(x => x.Hunting) : null;
        if (rival != null && !Outruns(e, rival, hero.Shown)) rival = null;
        bool may = (rival != null || Hunters <= 0) && e.OnScreen;
        // Chi è vicino a un punto di domanda, con l'anello largo acceso, è quasi invisibile: uno sguardo ogni mezzo secondo, e uno su cinque è buono (0x00209104).
        if (may && hero.Busy) may = e.Time % 15 == 0 && _random.UpTo(100) >= 80;
        may |= e.Shifts; // 0x00209090: vede anche di spalle, e anche se un altro è già a caccia
        if (may && Grace == 0 && MathF.Abs(hero.Shown.Y - e.At.Y) < 120 && Vector3.Distance(hero.Shown, e.At) < sight && Clear(hero.Shown, e.At, 35))
        {
            if (rival != null) { rival.Relieved = true; Truce = 90; }
            Hunters++;
            (e.Lost, e.Age, e.Grunt) = (0, 0, 0);
            Turn(e, ProwlerMood.Alert);
            return;
        }
        if (sight - 200 < Vector3.Distance(e.Home, e.At)) { Turn(e, ProwlerMood.Losing); return; }
        if (e.Time > e.Patience) { Turn(e, ProwlerMood.Choosing); return; }
        Mutter(e);
    }

    /// <summary>Se può dare il cambio a chi insegue: di solito sì, a meno che quello sia molto più lontano e lui già addosso.</summary>
    private static bool Outruns(Prowler e, Prowler rival, Vector3 hero)
    {
        if (rival.Relieved) return false;
        float his = Vector3.Distance(hero, rival.At), mine = Vector3.Distance(hero, e.At);
        return his - mine < 500 || mine > 300 && his > 400;
    }

    private void Hide(Prowler e, Quarry hero)
    {
        if (Active >= Most) return;
        if (e.Shifts) // 0x00209470: senza attesa, appena non c'è più nessun'altra
        {
            if (!_called && Vector3.Distance(hero.Body, e.At) < 150 || All.Any(x => x.Shifts && x.Mood != ProwlerMood.Hidden) || !Called(e, hero)) return;
            Emerge(e);
            return;
        }
        float away = Vector3.Distance(hero.Body, e.At);
        if (away > Zone.Far)
        {
            if (e.OnScreen && Active < Most / 2) { if (_random.UpTo(100) < 30) return; }
            else if (_random.UpTo(100) < 80) return;
        }
        if (away > Zone.Middle && !e.OnScreen && _random.UpTo(99) < 100 - Zone.Seldom) return;
        float height = hero.Body.Y - e.At.Y;
        if (away < Zone.Near || MathF.Abs(height) > Zone.Height || --e.Delay > 0) return;
        Emerge(e);
    }

    private void Emerge(Prowler e)
    {
        Active++;
        _called |= e.Shifts;
        Turn(e, ProwlerMood.Rising);
        e.At = e.Home;
        e.Pose = ProwlerPose.Rising;
    }

    private void Rise(Prowler e)
    {
        e.At = e.Home;
        if (e.Time == 0) Cries?.Invoke(e, Mumble);
        if (Pass(e, ProwlerPose.Rising) <= 60) return;
        if (e.Still) { Turn(e, ProwlerMood.Posted); e.Pose = ProwlerPose.Standing; e.Patience = e.Age = e.Grunt = 0; return; } // 0x0020976C
        Turn(e, ProwlerMood.Watching);
        e.Patience = _random.UpTo(100) + 10;
        e.Age = e.Grunt = 0;
    }

    private void Choose(Prowler e, Quarry hero)
    {
        if (e.Shifts && !Called(e, hero)) { Rest(e, 30); return; }
        e.Time++;
        e.Age++;
        e.Grunt++;
        e.Pose = ProwlerPose.Walking;
        for (int i = 0; i < 3; i++)
        {
            float x = e.Home.X + _random.UpTo(500);
            e.Goal = new Vector3(x, e.Home.Y, e.Home.Z + _random.UpTo(500));
            if (!Clear(e.Goal, e.At, 35)) continue;
            var goal = e.Goal;
            for (int k = 0; k < 4; k++)
            {
                e.Goal.Y += k == 0 ? 1 : -15;
                goal = e.Goal;
                if (_ground.Settle(ref goal).Floor) break;
            }
            e.Goal = goal;
            Turn(e, ProwlerMood.Strolling);
            return;
        }
        Rest(e, 30);
    }

    private void Stroll(Prowler e, Quarry hero)
    {
        if (e.Shifts && !Called(e, hero)) { Rest(e, 30); return; }
        e.Time++;
        e.Age++;
        e.Grunt++;
        // Vorrebbe fermarsi quando Flynn è vicino, ma il gioco guarda la posizione sbagliata: quella del nemico prima di lui.
        if (e.Time > 5 && _random.UpTo(100) < 5 && Vector3.Distance(hero.Shown, _last) < 1200) { Rest(e, 100); return; }
        e.Pose = ProwlerPose.Walking;
        float left = Vector3.Distance(e.Goal, e.At);
        if (left < 30) { Rest(e, 100); return; }
        e.Facing = Swing(e.Facing, e.At, e.Goal, 8);
        var to = e.At + (e.Goal - e.At) / left * Step;
        if ((e.Time & 3) == 0 || MathF.Abs(e.Goal.Y - to.Y) > 5)
        {
            to.Y -= 5;
            if (_ground.Settle(ref to).Wall) { Rest(e, 100); return; }
        }
        if (Vector3.Distance(e.At, to) < 1) { Rest(e, 30); return; }
        e.At = to;
        Mutter(e);
    }

    private void Notice(Prowler e, Quarry hero)
    {
        if (Pass(e, ProwlerPose.Walking) == 1) Cries?.Invoke(e, Shout);
        float there = MathF.Atan2(hero.Shown.X - e.At.X, hero.Shown.Z - e.At.Z) * Field.Turn.Degrees;
        e.Facing = Swing(e.Facing, there, 15);
        if (e.Time <= 6 || MathF.Abs(Field.Turn.Between(e.Facing, there)) >= 40) return;
        e.Pose = ProwlerPose.Running;
        e.Stride = 0;
        var kind = _kinds[e.Kind];
        int roll = _random.UpTo(kind.Chase + kind.Lead + kind.Charge - 1);
        // Chi è stato radunato parte già di corsa, e va da uno a quattro più svelto degli altri (0x00209E54, 0x00209EFC, 0x00209F94).
        float More() => e.Rallied ? _random.UpTo(3) + 1 : 0;
        float start = e.Rallied ? kind.ChaseSpeed : 6;
        if (roll < kind.Chase || e.Shifts)
        {
            Turn(e, ProwlerMood.Chasing);
            (e.Speed, e.TopSpeed, e.Rethink, e.Breath) = (start, kind.ChaseSpeed + More(), 0, 180);
        }
        else if (roll < kind.Chase + kind.Lead)
        {
            Turn(e, ProwlerMood.Leading);
            // La velocità di questo inseguimento non riparte da capo: resta quella dell'ultima volta. Fa così il gioco.
            (e.Speed, e.LeadTop, e.LeadFacing, e.LeadRethink, e.LeadBreath) = (start, kind.LeadSpeed + More(), e.Facing, 0, 240);
        }
        else
        {
            Turn(e, ProwlerMood.Charging);
            e.Speed = e.TopSpeed = kind.ChargeSpeed + More();
            (e.Rethink, e.Breath) = (0, 130);
        }
    }

    /// <summary>Finché ha fiato accelera, poi rallenta; sotto 5 smette. Falso se ha smesso.</summary>
    private bool Pace(Prowler e, ref float speed, float top)
    {
        if (e.Shifts || e.Breath >= 0 && !e.Relieved) speed = MathF.Min(top, speed + (3 + _random.UpTo(300) * 0.01f));
        else if (speed > 5) speed--;
        else return false;
        return true;
    }

    private void Chase(Prowler e, Quarry hero)
    {
        if (e.Shifts && !Called(e, hero)) { GiveUp(e); return; }
        Pass(e, ProwlerPose.Running);
        if (--e.Rethink <= 0)
        {
            if (!Pace(e, ref e.Speed, e.TopSpeed) || TooFar(e, hero.Shown)) { GiveUp(e); return; }
            if (Clear(hero.Shown, e.At, 25))
            {
                e.Lost = 0;
                e.Rethink = _random.UpTo(2) + 2;
                e.Aim = hero.Shown;
            }
            else if (!e.Rallied && GoRound(e, hero.Shown, hero.Shown, ProwlerMood.Rounding)) return; // 0x0020A210
            else (e.Lost, e.Rethink) = (e.Lost + 1, 0);
        }
        Pursue(e);
    }

    private void Round(Prowler e, Quarry hero)
    {
        if (e.Shifts && !Called(e, hero)) { GiveUp(e); return; }
        Pass(e, ProwlerPose.Running);
        bool back = false;
        if (--e.Rethink <= 0)
        {
            if (!Pace(e, ref e.Speed, e.TopSpeed) || TooFar(e, hero.Shown)) { GiveUp(e); return; }
            back = Clear(hero.Shown, e.At, 25);
            if (!back) (e.Lost, e.Rethink, e.Aim) = (0, _random.UpTo(2) + 2, e.Corner);
        }
        if (back || Vector3.Distance(e.Corner, e.At) < e.Speed)
        {
            e.Lost = e.Rethink = 0;
            Turn(e, ProwlerMood.Chasing);
            return;
        }
        Pursue(e);
    }

    /// <summary>Chi fa a turno non lascia perdere per la distanza (0x0020A1A4, 0x0020A7E8).</summary>
    private static bool TooFar(Prowler e, Vector3 hero) => !e.Shifts && (!e.Rallied && Vector3.Distance(e.Home, e.At) > 2500 || Vector3.Distance(hero, e.At) > 3000 || e.Lost > 90);

    /// <summary>Con un muro in mezzo prova i due angoli retti fra lui e Flynn: se da uno passa lo sguardo, va lì.</summary>
    private bool GoRound(Prowler e, Vector3 corner, Vector3 hero, ProwlerMood mood)
    {
        if (MathF.Abs(e.At.Y - hero.Y) >= 10) return false;
        foreach (var c in new[] { new Vector3(corner.X, corner.Y, e.At.Z), new Vector3(e.At.X, corner.Y, corner.Z) })
        {
            if (!Clear(c, e.At, 25) || !Clear(c, hero, 25)) continue;
            e.Corner = c;
            Turn(e, mood);
            return true;
        }
        return false;
    }

    private void Pursue(Prowler e)
    {
        if (!e.Shifts && --e.Breath < 0 && e.Speed > 5) e.Speed--;
        var to = e.At;
        if (e.Lost >= 15) e.Pose = ProwlerPose.Standing;
        else
        {
            e.Facing = Swing(e.Facing, e.At, e.Aim, 10);
            to += Field.Turn.Forward(e.Facing) * e.Speed;
        }
        Land(e, Apart(e, to), 9);
    }

    /// <summary>Non si montano addosso: il primo altro nemico entro 50 lo scosta di 5, anche se è nascosto.</summary>
    private Vector3 Apart(Prowler e, Vector3 to)
    {
        foreach (var other in All)
        {
            if (other == e) continue;
            float away = Vector3.Distance(e.At, other.At);
            if (away < Elbow) return to - (other.At - e.At) / MathF.Max(1, away) * Step;
        }
        return to;
    }

    private void Land(Prowler e, Vector3 to, int stride)
    {
        to.Y -= 5;
        _ground.Settle(ref to);
        e.At = to;
        if (--e.Stride <= 0) e.Stride = _random.UpTo(2) + stride; // uno sbuffo di polvere a ogni falcata
    }

    private void Return(Prowler e, Quarry hero)
    {
        Active--;
        if (!e.Staged) (e.Encounter, e.Kind) = _pick(_random);
        e.Home = e.At = e.Birthplace;
        e.Facing = _random.UpTo(360);
        Turn(e, ProwlerMood.Hidden);
        e.Pose = ProwlerPose.Standing;
        e.Relieved = e.Rallied = false;
        e.Patience = _random.UpTo(100) + 30;
        e.Age = e.Grunt = 0;
        e.Delay = _random.UpTo(120) + 30 + Wary(Vector3.Distance(hero.Shown, e.Home));
        if (e.Staged) e.Delay = 240; // 0x0020AED8: il conto di prima il gioco lo fa e lo butta
    }

    /// <summary>Mira dove Flynn sarà, non dov'è: fino a 40 passi avanti, meno quando è già a tiro.</summary>
    private void Lead(Prowler e, Quarry hero)
    {
        Pass(e, ProwlerPose.Running);
        if (!e.Rallied && Vector3.Distance(e.Home, e.At) > 1800) { GiveUp(e); return; }
        float away = Vector3.Distance(hero.Body, e.At);
        if (--e.LeadRethink <= 0)
        {
            if (!Pace(e, ref e.LeadSpeed, e.LeadTop)) { GiveUp(e); return; }
            e.Range = away;
            float beside = MathF.Abs(Field.Turn.Between(hero.Heading, Toward(hero.Body, e.At)));
            e.Aim = hero.Body + Field.Turn.Forward(hero.Heading) * hero.Speed * MathF.Min(40, away / MathF.Max(1, MathF.Abs(hero.Speed - e.LeadSpeed)));
            if (_ground.Blocked(e.Aim + new Vector3(0, 25, 0), hero.Body + new Vector3(0, 25, 0), out var wall)) e.Aim = wall;
            if (away > 1200 || (away < 500 ? beside < 80 : e.LeadSpeed > 15 && Vector3.Distance(e.At, e.Aim) < away)) e.Aim = hero.Body;
            if (away > 3000 || e.Lost > 90) { GiveUp(e); return; }
            if (Clear(e.Aim, e.At, 25)) (e.Lost, e.LeadRethink) = (0, _random.UpTo(2) + 2);
            else
            {
                e.Lost++;
                e.LeadRethink = 0;
                var ahead = e.At + Field.Turn.Forward(Toward(e.At, hero.Body)) * 100;
                if (Clear(ahead, e.At, 25)) e.Aim = ahead;
                else
                {
                    if (e.Rallied || !GoRound(e, hero.Shown, hero.Body, ProwlerMood.LeadingRound)) e.Pose = ProwlerPose.Standing;
                    return;
                }
            }
        }
        Intercept(e, hero);
    }

    private void LeadRound(Prowler e, Quarry hero)
    {
        Pass(e, ProwlerPose.Running);
        if (!e.Rallied && Vector3.Distance(e.Home, e.At) > 1800) { GiveUp(e); return; }
        bool back = false;
        if (--e.LeadRethink <= 0)
        {
            if (!Pace(e, ref e.LeadSpeed, e.LeadTop)) { GiveUp(e); return; }
            e.Range = Vector3.Distance(hero.Body, e.At);
            e.Aim = e.Corner;
            if (e.Range > 3000 || e.Lost > 90) { GiveUp(e); return; }
            back = Clear(hero.Body, e.At, 25);
            if (!back) (e.Lost, e.Rethink) = (0, _random.UpTo(2) + 2);
        }
        if (back || Vector3.Distance(e.Corner, e.At) < e.LeadSpeed)
        {
            e.Lost = e.Rethink = 0;
            Turn(e, ProwlerMood.Leading);
            return;
        }
        Intercept(e, hero);
    }

    private void Intercept(Prowler e, Quarry hero)
    {
        if (--e.LeadBreath < 0 && e.LeadSpeed > 5) e.LeadSpeed--;
        if (Vector3.Distance(e.Aim, e.At) > 1) e.LeadFacing = Swing(e.LeadFacing, e.At, e.Aim, 10);
        if (e.Range < 400 || e.Lost > 15) e.Facing = Swing(e.Facing, e.At, hero.Body, 5);
        else
        {
            e.Facing = Swing(e.Facing, e.LeadFacing, 5);
            if (MathF.Abs(Field.Turn.Between(e.Facing, e.LeadFacing)) > 10 && e.LeadSpeed > 5) e.LeadSpeed--; // 0x0027F150: girando da tutt'e due le parti
        }
        Land(e, Apart(e, e.At + Field.Turn.Forward(e.LeadFacing) * e.LeadSpeed), 9);
    }

    /// <summary>Prende la mira per otto passi e poi va dritto: se c'è un muro davanti lascia perdere.</summary>
    private void Charge(Prowler e, Quarry hero)
    {
        Pass(e, ProwlerPose.Running);
        if (e.Rethink < 8)
        {
            e.Aim = hero.Shown;
            e.ChargeFacing = Toward(e.At, hero.Shown);
            e.Rethink++;
        }
        if (--e.Breath < 0 || e.Relieved) { GiveUp(e); return; }
        e.Facing = Swing(e.Facing, e.ChargeFacing, 15);
        if (!Clear(e.At, e.At + Field.Turn.Forward(e.ChargeFacing) * 100, 25)) { GiveUp(e); return; }
        Land(e, e.At + Field.Turn.Forward(e.Facing) * e.Speed, 5);
    }
}
