using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>I tasti che servono davanti a un passaggio: A, la croce su e giù, B.</summary>
[Flags]
public enum Press { None = 0, Act = 1, Up = 2, Down = 4, Back = 8, Left = 16, Right = 32 }

/// <summary>I gesti di chi passa: il numero è quello dell'animazione.</summary>
public enum Gesture { Stand = 0, Jump = 5, Swept = 6, Land = 7, Crawl = 8, Leap = 13, Reach = 14, Ascend = 15, Descend = 16, Walk = 18, Climb = 21, Rise = 27, LookUp = 28, LookDown = 29 }

/// <summary>Che cosa si sente in un passo: un fruscio di panni, un piede, lo stacco di un salto con la voce, l'atterraggio con la voce, chi si attacca a una scala, un suo piolo, il vuoto in cui si cade, una colonna di luce che si accende, un varco che tira, e chi ci finisce dentro.</summary>
public enum Noise { None, Rustle, Foot, Leaves, Lands, Grips, Rung, Plunges, Lifts, Pulls, Swept }

/// <summary>Dove finisce in alto una scala a pioli, e da che parte ha la faccia.</summary>
public sealed record Ladder(int Map, int Part, Vector3 Top, float Facing)
{
    /// <summary>La più vicina; chi sale vuole la cima almeno 20 sopra di sé (0x002C8B2C).</summary>
    public static Ladder? Near(IEnumerable<Ladder>? all, Vector3 from, bool up) =>
        all?.Where(l => !up || l.Top.Y >= from.Y + 20).MinBy(l => (int)Vector3.Distance(l.Top, from));

    /// <summary>Le figure 2 e 10, che sono scale, e il segno 102, che sta dove la scala è già nel modello del luogo.</summary>
    public static IEnumerable<Ladder> Of(IEnumerable<Board> all, int map, int part) =>
        all.Where(b => b.Map == map && b.Part == part && b.Figure is (2 or 10 or 102)).Select(b => new Ladder(map, part, b.At, b.Facing));
}

/// <summary>
/// Chi passa da un punto all'altro della mappa, trenta passi al secondo. Una porta si apre con A e un confine si attraversa e basta;
/// davanti a un cunicolo, un bordo o un salto invece ci si mette prima in posa, con la croce giù o su (letto in 0x001B9670), e poi A passa
/// o B rinuncia. I tempi e le inquadrature sono misurati in Pocky, passaggio per passaggio.
/// </summary>
public sealed class Passage
{
    private enum Stage { Posing, Waiting, Going, Arriving, Leaving, Done }

    /// <summary>In che passo del gesto comincia il buio, quando si cambia posto e quanto dopo si torna liberi.</summary>
    private readonly record struct Course(Gesture Gesture, int Dark, int Cross, Gesture Arrival, int Free, int Begins);
    private static readonly Course
        Walking = new(Gesture.Walk, 1, 18, Gesture.Stand, 1, 0),
        Opening = new(Gesture.Stand, 2, 22, Gesture.Stand, 1, 0),
        Crawling = new(Gesture.Crawl, 22, 59, Gesture.Rise, 19, 2),
        Climbing = new(Gesture.Climb, 12, 30, Gesture.Rise, 19, 2),
        Ascending = new(Gesture.Ascend, Clings + 30, Clings + 48, Gesture.Rise, 19, Clings),
        Descending = new(Gesture.Descend, Clings + 30, Clings + 48, Gesture.Stand, 4, Clings),
        Falling = new(Gesture.Jump, 53, 71, Gesture.Land, 42, 2),
        Plunging = new(Gesture.Jump, int.MaxValue, LeavesGround + Closes + Closing + 2, Gesture.Jump, 1, 1),
        Lifting = new(Gesture.Stand, 95, 112, Gesture.Stand, 1, 0),
        Pulling = new(Gesture.Swept, 40, 57, Gesture.Land, 42, 0),
        Leaping = new(Gesture.Leap, int.MaxValue, LeapLasts, Gesture.Stand, 1, 1),
        Landing = new(Gesture.Jump, int.MaxValue, int.MaxValue, Gesture.Land, 38, 2);

    private const int Turns = 2, Frames = 10, Asks = 6, Gives = 7, LeavesGround = 21, Climbs = 12, Steps = 9, FrameStays = 7;
    /// <summary>
    /// Il salto fra due bordi dura 41 passi (0x001BE850): dieci di rincorsa, 18 in volo, poi l'atterraggio (0x002719E8). Il posto va in linea
    /// retta (0x002C9AD8): quanto si alza lo dice l'animazione.
    /// </summary>
    private const int LeapLasts = 41, LeapRises = 11, LeapFlies = 18;

    /// <summary>
    /// Quanto cresce il buio a ogni passo, e quanto cala: 16 su 255 (letto nella memoria di Pocky, *(0x447A78)+0x34; lo accende 0x00273A98). Dopo una
    /// porta o un confine si è liberi subito, e la luce torna mentre si cammina.
    /// </summary>
    public const float Dims = 16 / 255f;

    /// <summary>
    /// Una scala a pioli (i tipi 23 e 24: stati 21 e 13, 0x002D47C8 e 0x002E9B20), ventiquattro in tutto, fatte tutte e due le vie. Al secondo passo ci si trova attaccati:
    /// salendo 250 sotto la sua cima e 25 fuori, scendendo 142 sotto e 36. Poi due unità a passo finché è buio.
    /// </summary>
    private const int Clings = 2, Climbed = 2, Below = 250, Under = 142, Outward = 25, Backward = 36;
    private readonly Ladder? _ladder;
    /// <summary>Quale dei quattro suoni di un piolo.</summary>
    public int Rung => _time - Clings & 3;

    /// <summary>
    /// Una colonna di luce (il tipo 25, mappa 29; stato 35, 0x00272ED4): Flynn ci sta in mezzo e dopo dodici passi sale, prima piano e poi svelto. Il gioco ha i posti in una tabella di 98 numeri
    /// (0x0040482C): è una salita dolce ai due capi di 977 unità in 119 passi, di cui si vede la prima parte.
    /// </summary>
    private const int Lights = 12, Climbing98 = 98, Eases = 119;
    private const float Heaven = 977.2f;
    /// <summary>
    /// Un varco della mappa 22 (il tipo 26, stato 36, 0x00272FE4): tira Flynn al centro di un decimo per passo, poi se lo prende verso l'alto, di tre in più a ogni passo. Dalle zone 3 e 7, che stanno
    /// a testa in giù, intanto la telecamera si rovescia; andandoci, all'arrivo è rovesciata e dopo trentacinque passi si raddrizza, dieci gradi per volta (0x00307B7C, 0x00307C40, 0x00307D20).
    /// </summary>
    private const int Upturned = 35, Tilts = 10, Overturned = 67;
    private bool Inverted => Door.Part is 3 or 7;
    /// <summary>Di quanti gradi è rovesciata la telecamera.</summary>
    public float Roll { get; private set; }
    /// <summary>Da che parte sta l'alto per la telecamera: gira attorno all'asse più vicino a dove guarda Flynn.</summary>
    public Vector3 Overhead
    {
        get
        {
            var (sin, cos) = MathF.SinCos(Roll * Turn.Radians);
            return (int)MathF.Round(Turn.Whole(Facing) / 90) % 2 == 1 ? new(0, cos, sin) : new(sin, cos, 0);
        }
    }

    /// <summary>
    /// Un buco in cui buttarsi (il tipo 28, stato 17: 0x002EA4C0), dodici, tutti sulla mappa 21. Ci si ferma a 110; dopo A si salta dentro: in su di 8, poi 2 di meno a ogni passo, e in avanti un
    /// quarantesimo per volta. Dodici passi dopo lo stacco si sente il vuoto (0x002EAAC8), dopo trentacinque il sipario si chiude in dieci, e al buio parte lo script del buco.
    /// </summary>
    private const int Brink = 110, Whistles = 12, Closes = 35, Closing = 10;
    private readonly bool _hole;

    public Doorway Door { get; }
    public Landing To { get; }
    /// <summary>L'arrivo è nella stessa zona: niente da caricare.</summary>
    public bool Near { get; }

    public Vector3 At { get; private set; }
    public float Facing { get; private set; }
    public Gesture Gesture { get; private set; }
    /// <summary>Da 0 a 1.</summary>
    public float Dark { get; private set; }
    public Vector3 Eye { get; private set; }
    public Vector3 Look { get; private set; }
    /// <summary>La telecamera la muove il passaggio; altrimenti è quella di sempre, dietro a chi cammina.</summary>
    public bool Framed { get; private set; }
    /// <summary>Il cartello è aperto, e aspetta A.</summary>
    public bool Asking => _stage == Stage.Waiting;
    /// <summary>In posa davanti al passaggio, o già partito: il riquadro giallo si vede.</summary>
    public bool Posed => _stage is Stage.Posing or Stage.Waiting || _stage == Stage.Going && (_ladder == null || _time < Clings) || _stage == Stage.Arriving && Near && _course.Gesture == Gesture.Jump && _time < FrameStays;
    /// <summary>
    /// I segni della mappa vivono (0x49FB45): chi va a piedi, apre una porta o sale in una colonna di luce li spegne tutti finché non è di là; in posa, su una scala, in un salto o in un varco no,
    /// e dalla cima di una scala si comincia già a esaminare quello di sopra.
    /// </summary>
    public bool Lively => _stage != Stage.Going || Door.Kind is not (DoorwayKind.Along or DoorwayKind.Up or DoorwayKind.Down or DoorwayKind.Door or DoorwayKind.Seal or DoorwayKind.Portal);
    /// <summary>Si vedono quelli col cartello aperto (0x49FB46): si spengono al primo passo dopo A (0x002E8E5C, 0x002EA84C), al secondo su una scala (0x002D4C24), e tornano all'arrivo.</summary>
    public bool Offered => _stage != Stage.Going || Door.Kind == DoorwayKind.Leap || _time < (_ladder != null ? Clings : 1);
    /// <summary>In questo passo la telecamera taglia: niente sfumatura con dov'era.</summary>
    public bool Cuts => _stage == Stage.Going && (_ladder != null && _time == Clings || Door.Kind == DoorwayKind.Portal && _time == 1);
    /// <summary>Da che parte guarda chi è in posa.</summary>
    public float Away => _away;
    /// <summary>Vero in un passo solo: chi disegna carica l'altra zona e mette Flynn all'arrivo.</summary>
    public bool Crossing { get; private set; }
    /// <summary>Che cosa si sente in questo passo.</summary>
    public Noise Noise { get; private set; }
    /// <summary>In questo passo si alza la polvere attorno ai piedi (0x0027FD54).</summary>
    public bool Dusty { get; private set; }
    /// <summary>Atterrando la terra trema: per quanti passi e quanto (0x002E97CC, 0x00271E88). Zero se non succede niente.</summary>
    public (int Steps, int By) Shock { get; private set; }
    public bool Over => _stage == Stage.Done;
    /// <summary>Se è passato, o se ci ha ripensato.</summary>
    public bool Through { get; private set; }

    private Stage _stage;
    private int _time;
    private readonly Course _course;
    private readonly Vector3 _pose;
    /// <summary>
    /// Un tombino (0x00280054): non ha un lato suo, lo si guarda da dove si è. Il gioco vorrebbe mettere chi arriva a un metro dal buco, trenta a passo, ma smette
    /// appena la spinta dei muri tocca qualcosa (0x0027F6FC), e il pavimento c'è sempre: ne fa uno solo. Misurato in Pocky da due distanze. Gesto e buio sono quelli del cunicolo.
    /// </summary>
    private readonly bool _manhole;
    private const int Stride = 30, Nearby = 60, Aside = 100, Drifts = 300, Settled = 8;
    private readonly float _away;
    private Vector3 _eyeFrom, _lookFrom;
    private Vector3 _target;
    private readonly Vector3 _from;
    private int _flown;
    private readonly Ground? _ground;
    private readonly Vector3 _eyeOld, _lookOld;

    /// <summary>Che cosa succede premendo un tasto davanti a questo punto; null se non è cosa sua.</summary>
    public static Passage? Begin(Doorway door, Landing? to, Press press, Walker walker, FieldCamera camera, Ground? ground = null, IEnumerable<Ladder>? ladders = null)
    {
        if (door.Kind == DoorwayKind.Hole) to = new Landing(door.Map, door.Part, 0, door.At, door.Facing); // dove si finisce lo sa il suo script
        if (to == null) return null;
        bool begins = door.Kind switch
        {
            DoorwayKind.Along or DoorwayKind.Up or DoorwayKind.Down or DoorwayKind.Warp => true,
            DoorwayKind.Door or DoorwayKind.Seal or DoorwayKind.Portal or DoorwayKind.Leap => press.HasFlag(Press.Act),
            DoorwayKind.Drop or DoorwayKind.DropFar or DoorwayKind.Crawl or DoorwayKind.CrawlToo or DoorwayKind.Hole => press.HasFlag(Press.Down),
            DoorwayKind.Climb or DoorwayKind.ClimbFar => press.HasFlag(Press.Up),
            _ => false,
        };
        return begins ? new Passage(door, to, walker, camera, ground, ladders) : null;
    }

    private Passage(Doorway door, Landing to, Walker walker, FieldCamera camera, Ground? ground, IEnumerable<Ladder>? ladders)
    {
        _ground = ground;
        (_eyeOld, _lookOld) = (camera.Eye, camera.Look);
        (Door, To, Near) = (door, to, door.ToMap == door.Map && door.ToPart == door.Part);
        (At, Facing) = (walker.Shown, walker.Facing);
        (Eye, Look, _eyeFrom, _lookFrom) = (camera.Eye, camera.Look, camera.Eye, camera.Look);
        _away = door.Kind != DoorwayKind.Leap ? Turn.Whole(door.Facing + 180) // chi salta guarda dove arriva (0x002C9B24)
            : Turn.Whole(MathF.Atan2(to.At.X - walker.Shown.X, to.At.Z - walker.Shown.Z) / Turn.Radians);
        _hole = door.Kind == DoorwayKind.Hole;
        _manhole = _hole || door.Kind == DoorwayKind.CrawlToo;
        float came = Vector3.Distance(walker.Body, door.At) < Nearby ? walker.Facing : walker.Heading;
        if (_manhole) _away = Turn.Whole(MathF.Atan2(door.At.X - walker.Body.X, door.At.Z - walker.Body.Z) / Turn.Radians);
        var ahead = Turn.Forward(_away);
        // Quanto prima del punto ci si ferma, in posa.
        _pose = door.At - ahead * (door.Kind switch { DoorwayKind.Crawl => 40, DoorwayKind.Climb or DoorwayKind.ClimbFar => 25, _ => 0 });
        if (door.Kind is DoorwayKind.ClimbFar or DoorwayKind.DropFar) _ladder = Ladder.Near(ladders, _pose, door.Kind == DoorwayKind.ClimbFar);
        if (_hole) (_came, _pose) = (door.At - ahead * Brink, door.At - ahead * Brink);
        else if (_manhole)
        {
            Vector3 aim = door.At - Turn.Forward(came) * Aside, way = aim - walker.Body, spot = way.Length() <= Stride ? aim : walker.Body + Vector3.Normalize(way) * Stride;
            ground?.Push(ref spot, walker.Body);
            (_came, _pose) = (walker.Body, spot);
        }
        switch (door.Kind)
        {
            case DoorwayKind.Portal: (_course, _stage, _target) = (Lifting, Stage.Going, door.At); break;
            case DoorwayKind.Warp:
                (_course, _stage, _target) = (Inverted ? Pulling : Pulling with { Free = Overturned }, Stage.Going, walker.Shown);
                _away = Turn.Whole(MathF.Atan2(door.At.X - walker.Shown.X, door.At.Z - walker.Shown.Z) / Turn.Radians);
                break;
            case DoorwayKind.Along or DoorwayKind.Up or DoorwayKind.Down:
                (_course, _stage) = (Walking, Stage.Going);
                // Dritto lungo il passaggio, fino a un metro oltre: arriva sempre più piano, e intanto si fa buio.
                _target = walker.Shown + ahead * (Vector3.Dot(door.At - walker.Shown, ahead) + 100);
                break;
            case DoorwayKind.Door or DoorwayKind.Seal:
                (_course, _stage) = (Opening, Stage.Going);
                _target = walker.Shown;
                break;
            case DoorwayKind.Leap:
                (_course, _stage) = (Leaping, Stage.Going);
                _target = walker.Shown;
                break;
            case DoorwayKind.Crawl or DoorwayKind.CrawlToo: _course = Crawling; break;
            case DoorwayKind.ClimbFar when _ladder != null: _course = Ascending; break;
            case DoorwayKind.DropFar when _ladder != null: _course = Descending; break;
            case DoorwayKind.Climb or DoorwayKind.ClimbFar: _course = Climbing; break;
            case DoorwayKind.Hole: _course = Plunging; break;
            default: _course = Near ? Landing : Falling; break;
        }
        _from = _target;
        Gesture = _stage == Stage.Going && door.Kind != DoorwayKind.Warp ? _course.Gesture : Gesture.Stand;
        Framed = door.Kind != DoorwayKind.Leap;
    }

    public void Step(Press press)
    {
        (Crossing, Noise, Dusty, Shock) = (false, Noise.None, false, default);
        _time++;
        switch (_stage)
        {
            case Stage.Posing or Stage.Waiting: Pose(press); break;
            case Stage.Going: Go(); break;
            case Stage.Arriving:
                // Chi si rialza riaccende la luce appena arrivato (stati 0x68-0x6B), chi scende da una scala la aspetta quattro passi (0x001BF0D8).
                if (_course.Arrival == Gesture.Stand ? _ladder == null : _time > 1) Dark = MathF.Max(0, Dark - Dims);
                if (Door.Kind == DoorwayKind.Warp && _time > Upturned) Roll = MathF.Max(0, Roll - Tilts);
                Settles();
                if (_time >= _course.Free) Finish(true);
                break;
            case Stage.Leaving:
                Frame(_eyeFrom, _lookFrom, _eyeOld, _lookOld, _time / (float)Gives);
                if (_time >= Gives) Finish(false);
                break;
        }
    }

    /// <summary>
    /// I rumori di chi arriva: chi cade fa polvere al terzo passo e il tonfo al sesto se ha cambiato zona, tutto al terzo se è nella stessa; chi si è
    /// arrampicato e chi esce da un cunicolo si rialza subito, uno col tonfo e l'altro coi panni (0x002722BC, 0x00272214).
    /// </summary>
    private void Settles()
    {
        if (_course.Arrival == Gesture.Land)
        {
            Dusty = _time == 3;
            if (_time == (Near ? 3 : 6)) Noise = Noise.Lands;
            if (_time == 6) Shock = !Near ? (30, 50) : _flown > 35 ? (20, 30) : (10, 15);
        }
        else if (_time == 1) Noise = _course.Gesture switch { Gesture.Climb => Noise.Lands, Gesture.Crawl or Gesture.Ascend => Noise.Rustle, _ => Noise.None };
    }

    private void Finish(bool through) => (_stage, Through, Dark, Gesture) = (Stage.Done, through, through ? Dark : 0, Gesture.Stand);

    private void Pose(Press press)
    {
        if (_time > Turns)
        {
            At += (_pose - At) * Nears;
            Facing = Turn.Whole(Facing + Turn.Between(Facing, _away) * (1 / 3f));
            if (MathF.Abs(Turn.Between(Facing, _away)) < 1) Facing = _away;
        }
        if (_time == Turns + 3) Gesture = _course.Gesture is Gesture.Climb or Gesture.Ascend ? Gesture.LookUp : Gesture.LookDown;
        if (_manhole) Peer();
        else
        {
            var (eye, look) = Close();
            Frame(_eyeFrom, _lookFrom, eye, look, _time / (float)Frames);
        }
        if (_time < Asks) return; // tre passi di posa, e dal quarto ascolta (0x002802F4, uguale nelle altre sei; misurato in Pocky al tombino)
        _stage = Stage.Waiting;
        if (press.HasFlag(Press.Act))
        {
            (_short, _askew, _posed) = (At - _pose, Turn.Between(_away, Facing), _time);
            (_stage, _time) = (Stage.Going, 0);
            (_eyeSeen, _lookSeen) = (_eyeFrom, _lookFrom);
            if (!_manhole) (_eyeFrom, _lookFrom) = (Eye, Look); // sul tombino l'inquadratura va avanti per conto suo
        }
        else if (press.HasFlag(Press.Back))
        {
            (_stage, _time, Gesture) = (Stage.Leaving, 0, Gesture.Stand);
            (_eyeFrom, _lookFrom) = (Eye, Look);
        }
    }

    /// <summary>Quanto si accosta a ogni passo: un terzo di quel che manca, in altezza un sesto (0x002E8BA0, 0x00280054).</summary>
    private static readonly Vector3 Nears = new(1 / 3f, 1 / 6f, 1 / 3f);
    /// <summary>Quanto mancava alla posa quando si è premuto A: continua ad accostarsi e a girarsi anche dopo (0x00280BF8).</summary>
    private Vector3 _short, _eyeSeen, _lookSeen;
    private float _askew;
    private int _posed;

    /// <summary>Da un punto della posa: a destra, in alto, avanti.</summary>
    private Vector3 From(float side, float up, float ahead)
    {
        var way = Turn.Forward(_away);
        return _pose + way * ahead + new Vector3(way.Z * side, up, -way.X * side);
    }

    /// <summary>
    /// Sul tombino (0x00307DE4): in otto passi guarda da dov'era Flynn prima di muoversi, poi in trecento sale di quaranta, abbassa lo sguardo di dieci e va dov'è ora.
    /// Non si ferma nemmeno dopo A. Ogni posto riletto in Pocky.
    /// </summary>
    private void Peer()
    {
        _watched++;
        Vector3 back = _came - _pose, eye = From(-113, 210, -41), look = From(0, 75, 90);
        if (_watched <= Turns + Settled) Frame(_eyeFrom, _lookFrom, eye + back, look + back, (_watched - Turns) / (float)Settled);
        else Frame(eye + back, look + back, eye + new Vector3(0, 40, 0), look - new Vector3(0, 10, 0), (_watched - Turns - Settled - 1) / (float)Drifts);
    }
    private int _watched;
    private readonly Vector3 _came;

    /// <summary>L'inquadratura della posa, da dietro la spalla.</summary>
    private (Vector3 Eye, Vector3 Look) Close() => _course.Gesture switch
    {
        Gesture.Crawl => (From(-121, 200, -70), From(0, 70, 120)),
        Gesture.Climb or Gesture.Ascend => (From(-64, 100, -64), From(0, 210, 40)),
        _ => (From(-104, 210, -38), From(0, 90, 100)),
    };

    private void Frame(Vector3 eyeFrom, Vector3 lookFrom, Vector3 eyeTo, Vector3 lookTo, float share)
    {
        share = Math.Clamp(share, 0, 1);
        (Eye, Look) = (Vector3.Lerp(eyeFrom, eyeTo, share), Vector3.Lerp(lookFrom, lookTo, share));
    }

    private void Go()
    {
        (At, Facing) = (At - _short, Turn.Whole(Facing - _askew));
        (_short, _askew) = (_short.Length() < 0.01f ? default : _short - _short * Nears, MathF.Abs(_askew) * 2 / 3 < 1 ? 0 : _askew * 2 / 3);
        Goes();
        if (_stage != Stage.Going) return;
        if (_ladder != null && _time >= Clings) (_short, _askew) = (default, 0); // sulla scala il posto è un altro
        (At, Facing) = (At + _short, Turn.Whole(Facing + _askew));
    }

    private void Goes()
    {
        if (_time == _course.Begins && _course.Begins > 0) Gesture = _course.Gesture;
        Dark = Math.Clamp((_time - _course.Dark + 1) * Dims, 0, 1);
        switch (_course.Gesture)
        {
            case Gesture.Walk:
                if (_time == Steps) Noise = Noise.Foot; // il fotogramma 8 della camminata (0x00274550)
                var to = At + (_target - At) * new Vector3(0.125f, 0, 0.125f);
                if (_ground != null)
                {
                    to.Y -= 10;
                    if (!_ground.Push(ref to, At)) to.Y = At.Y;
                }
                At = to;
                Facing = Turn.Whole(Facing + Turn.Between(Facing, _away) * (1 / 3f));
                break;
            case Gesture.Stand when Door.Kind == DoorwayKind.Portal: Lift(); break;
            case Gesture.Swept: Pull(); break;
            case Gesture.Stand:
                Facing = Turn.Whole(Facing + Turn.Between(Facing, _away) * (1 / 3f));
                break;
            case Gesture.Leap:
                Facing = Turn.Whole(Facing + Turn.Between(Facing, _away) * (1 / 3f));
                if (_time == LeapRises) (Noise, Dusty) = (Noise.Leaves, true);
                if (_time == LeapRises + LeapFlies + 1) (Noise, Dusty) = (Noise.Lands, true);
                _target = Vector3.Lerp(_from, To.At, Math.Clamp((_time - LeapRises) / (float)LeapFlies, 0, 1));
                At += (_target - At) * new Vector3(1 / 3f, 1 / 6f, 1 / 3f);
                break;
            case Gesture.Crawl:
                if (_time == _course.Begins) Noise = Noise.Rustle;
                if (!_manhole && _posed + _time <= Frames && Close() is var (eye, look)) Frame(_eyeSeen, _lookSeen, eye, look, (_posed + _time) / (float)Frames); // finisce di avvicinarsi
                break;
            case Gesture.Climb:
                if (_time == Climbs) (Noise, Dusty) = (Noise.Leaves, true);
                Frame(_eyeFrom, _lookFrom, From(-43, 41, -157), From(0, 238, 40), _time / 25f);
                break;
            case Gesture.Jump when _hole: Plunge(); break;
            case Gesture.Jump: Fall(); break;
            case Gesture.Ascend or Gesture.Descend: Rungs(_course.Gesture == Gesture.Ascend); break;
        }
        if (_manhole) Peer();
        if (_time < _course.Cross) return;
        if (_hole) (_stage, Crossing, Through) = (Stage.Done, true, true);
        else Cross();
    }

    private void Lift()
    {
        (At, Facing) = (Door.At, Turn.Whole(Door.Facing));
        if (_time == Lights) Noise = Noise.Lifts;
        if (_time > Lights)
        {
            float share = Math.Min(_time - Lights, Climbing98) / (float)Eases;
            At += new Vector3(0, Heaven * share * share * (3 - 2 * share), 0);
        }
        (Eye, Look) = (Door.At + Turn.Forward(Door.Facing) * 600 + new Vector3(0, 150, 0), At + new Vector3(0, 150, 0)); // 0x00307AEC
    }

    private void Pull()
    {
        int swept = _time - (Door.Part == 3 ? 24 : 16); // due passi più in là di quando comincia a tirare in su
        if (_time == 1) return;
        if (swept <= -7) Facing = Turn.Whole(Facing + Turn.Between(Facing, _away) * (1 / 3f));
        if (swept == -7) Noise = Noise.Pulls;
        if (swept == -1) Gesture = Gesture.Swept;
        if (swept == 4) Noise = Noise.Swept;
        At += (Door.At - At) * new Vector3(0.1f, swept < -6 ? 0.1f : 0, 0.1f) + new Vector3(0, Math.Max(0, swept) * 3, 0);
        if (Inverted && _time > 2) Roll = Math.Min(180, Roll + Tilts);
        // La telecamera è quella di quando si cammina: lo sguardo resta su di lui, l'occhio in alto recupera un terzo di quanto manca (misurato in Pocky, al decimo di unità).
        var shift = At - _target;
        float height = Eye.Y + (_eyeOld.Y + shift.Y - Eye.Y) / 3;
        (Eye, Look) = (_eyeOld + shift with { Y = height - _eyeOld.Y }, _lookOld + shift);
    }

    private void Plunge()
    {
        int flight = _time - LeavesGround;
        if (flight == 1) (Noise, Dusty) = (Noise.Leaves, true);
        if (flight == Whistles) Noise = Noise.Plunges;
        if (flight <= 0) return;
        At = _pose + (Door.At - _pose) * new Vector3(1, 0, 1) * MathF.Min(1, (flight - 1) / 40f) + new Vector3(0, 9 * flight - flight * flight, 0);
        Dark = Math.Clamp((flight - Closes) / (float)Closing, 0, 1);
    }

    /// <summary>
    /// Su o giù per la scala. La telecamera taglia: salendo sta 200 dietro e guarda 200 sopra chi sale, mai più bassa di com'era in posa (0x001F8C1C); scendendo sta 350 sopra
    /// e guarda giù (0x0021B90C). Poi gli va dietro, ogni volta di metà di quanto manca (0x00282314).
    /// </summary>
    private void Rungs(bool up)
    {
        if (_time == 1) Noise = Noise.Grips;
        if (_time < Clings) return;
        var out_ = Turn.Forward(_ladder!.Facing);
        if (_time == Clings)
        {
            var way = up ? Turn.Forward(_away) * -Outward : out_ * Backward;
            (At, Facing) = (_ladder.Top + way - new Vector3(0, up ? Below : Under, 0), Turn.Whole(_ladder.Facing + 180));
        }
        else
        {
            At += new Vector3(0, up ? Climbed : -Climbed, 0);
            if (_time - Clings is 11 or 28 or 41 || !up && _time - Clings == 1) Noise = Noise.Rung;
        }
        var (eye, look) = up ? (At + out_ * 200 + new Vector3(0, 10, 0), At + new Vector3(0, 200, 0)) : (At + out_ * 50 + new Vector3(0, 350, 0), At + out_ * 51);
        if (up) eye.Y = MathF.Max(eye.Y, _pose.Y + 100);
        (Eye, Look) = _time == Clings ? (eye, look) : ((Eye + eye) / 2, (Look + look) / 2);
    }

    private void Fall()
    {
        int flight = _time - LeavesGround;
        if (Near) Frame(_eyeFrom, _lookFrom, From(0, 312, -49), From(0, 14, 195), _time / 22f);
        else Frame(_eyeFrom, _lookFrom, From(0, 300, 50), From(0, 0, 250), _time / 62f);
        if (flight <= 0) return;
        if (flight == 1) (Noise, Dusty) = (Noise.Leaves, true);
        _flown = Math.Min(40, flight - 1);
        // Un salto vero: sale di 15 al primo passo, poi 2 di meno ogni volta. In avanti arriverebbe a destinazione in quaranta passi.
        float share = MathF.Min(1, (flight - 1) / 40f);
        var flat = Near ? To.At - _pose : Turn.Forward(_away) * 250;
        At = _pose + new Vector3(flat.X * share, 16 * flight - flight * flight, flat.Z * share);
        if (!Near) return;
        // Da qui la telecamera gli va dietro dall'alto.
        var way = Turn.Forward(_away);
        var (eye, look) = (At + way * 15 + new Vector3(0, 280, 0), At + way * 126 + new Vector3(0, 60, 0));
        float close = MathF.Min(1, flight / 8f);
        (Eye, Look) = (Vector3.Lerp(Eye, eye, close), Vector3.Lerp(Look, look, close));
        if (flight > 8 && At.Y <= To.At.Y || flight > 200) Cross();
    }

    private void Cross()
    {
        (_stage, _time, Crossing, Framed) = (Stage.Arriving, 0, true, false);
        (At, Facing, Gesture) = (To.At, Turn.Whole(To.Facing), _course.Arrival);
        Roll = Door.Kind == DoorwayKind.Warp && !Inverted ? 180 : 0;
    }
}
