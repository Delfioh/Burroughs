using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Burroughs.Events;

/// <summary>Un fotogramma della telecamera di una ripresa.</summary>
public readonly record struct CloseEye(Vector3 From, Vector3 At, float Twist, float Fov)
{
    public static CloseEye Mix(CloseEye a, CloseEye b, Func<float, float> ease, float share)
    {
        float k = ease(share);
        return new(Vector3.Lerp(a.From, b.From, k), Vector3.Lerp(a.At, b.At, k), a.Twist + (b.Twist - a.Twist) * k, a.Fov + (b.Fov - a.Fov) * k);
    }
}

/// <summary>Una delle 28 riprese pronte (event/BustUpEvent): la telecamera e i quattro posti, un valore per passo.</summary>
/// <param name="Spots">Fondale, A, B, C. Null se la ripresa non ha quel posto; una riga sola se sta fermo.</param>
public sealed record CloseCut(string Name, CloseEye[] Eyes, Vector3[]?[] Spots)
{
    public CloseEye Eye(int step) => Eyes[Math.Min(step, Eyes.Length - 1)];
    public Vector3? Spot(int place, int step) => Spots[place] is { Length: > 0 } way ? way[Math.Min(step, way.Length - 1)] : null;

    /// <summary>Come lo scrive la sonda: una riga per ripresa col nome, poi numeri in virgola mobile.</summary>
    public static CloseCut[] Read(BinaryReader file)
    {
        var cuts = new CloseCut[file.ReadInt32()];
        for (int c = 0; c < cuts.Length; c++)
        {
            string name = file.ReadString();
            var eyes = new CloseEye[file.ReadInt32()];
            for (int i = 0; i < eyes.Length; i++) eyes[i] = new(Point(file), Point(file), file.ReadSingle(), file.ReadSingle());
            var spots = new Vector3[]?[4];
            for (int s = 0; s < 4; s++)
            {
                int count = file.ReadInt32();
                if (count > 0) spots[s] = Enumerable.Range(0, count).Select(_ => Point(file)).ToArray();
            }
            cuts[c] = new(name, eyes, spots);
        }
        return cuts;
    }

    public static void Write(BinaryWriter file, IReadOnlyList<CloseCut> cuts)
    {
        void Put(Vector3 v) { file.Write(v.X); file.Write(v.Y); file.Write(v.Z); }
        file.Write(cuts.Count);
        foreach (var cut in cuts)
        {
            file.Write(cut.Name);
            file.Write(cut.Eyes.Length);
            foreach (var e in cut.Eyes) { Put(e.From); Put(e.At); file.Write(e.Twist); file.Write(e.Fov); }
            foreach (var way in cut.Spots) { file.Write(way?.Length ?? 0); foreach (var v in way ?? Array.Empty<Vector3>()) Put(v); }
        }
    }

    private static Vector3 Point(BinaryReader file) => new(file.ReadSingle(), file.ReadSingle(), file.ReadSingle());
}

/// <summary>Una lastra del palco: un personaggio in primo piano o il fondale. Le dissolvenze sono quelle di 0x002A8AB0.</summary>
public sealed class CloseCard
{
    /// <summary>Il personaggio (NpcData.tbb), oppure 0 se è un fondale.</summary>
    public int Person { get; }
    public int Backdrop { get; }
    public int Pose { get; internal set; }
    public int Dress { get; internal set; } = 1;
    public int Shade { get; internal set; } = 1;
    /// <summary>La faccia di prima, che se ne va sopra a quella nuova.</summary>
    public (int Pose, int Dress, int Shade)? Before { get; internal set; }
    public float BeforeAlpha { get; internal set; }
    public float Alpha { get; internal set; }
    /// <summary>Quanta luce prende: a zero è una sagoma nera (0x001CE8A4, 0x001CE900).</summary>
    public float Light { get; internal set; } = 1;
    public Vector3 Place { get; internal set; }
    public bool Speaks { get; internal set; } = true;
    /// <summary>Mezzo lato della lastra: 25 le figure, 150 i fondali.</summary>
    public float Half => Person == 0 ? 150 : 25;
    public bool Seen => Hold != Holds.Off && (Alpha > 0 || Before != null);

    internal enum Holds { Off, Still, Follow, Move }
    internal enum Fades { None, Leave, Replace, Face, Swap, Slide, Enter, Appear, Loom, Kindle }
    internal Holds Hold;
    internal Fades Fade;
    internal bool Shown, Known;
    internal int Slot = -1, Steps, Lasts, Moved, Moves;
    internal Vector3 From, To;
    internal Func<float, float> Ease = share => share;

    internal CloseCard(int person, int backdrop) => (Person, Backdrop) = (person, backdrop);

    internal void Begin(Fades fade, int lasts)
    {
        Fade = fade;
        Lasts = lasts;
        switch (fade)
        {
            case Fades.Leave: Alpha = 1; Shown = false; break;
            case Fades.Face: Alpha = BeforeAlpha = 1; break;
            case Fades.Loom: (Alpha, Light, Shown) = (0, 0, true); break;
            case Fades.Kindle: (Alpha, Light, Shown) = (1, 0, true); break;
            case Fades.Replace or Fades.Enter or Fades.Appear: Alpha = 0; Shown = true; Before = null; break;
        }
        // La prima volta che si vede, se nessuno gli ha detto che faccia fare, prende la prima.
        if (Shown && Person != 0 && Pose == 0) Pose = 1;
    }

    internal void Tick(Vector3? spot)
    {
        Known |= Alpha > 0;
        if (Hold == Holds.Follow && spot is { } here) Place = here;
        if (Hold == Holds.Move)
        {
            Moved++;
            Place = Vector3.Lerp(From, To, Ease(Moves <= 0 ? 1 : Math.Min(1, Moved / (float)Moves)));
            Drift(Moves / 3f);
            if (Moved >= Moves)
            {
                (Place, Moved) = (To, 0);
                Hold = Shown ? Holds.Follow : Holds.Off;
                if (!Shown) { Fade = Fades.None; return; }
            }
        }
        if (Fade == Fades.None) return;
        Steps++;
        float Share(float from, float lasts) => lasts <= 0 ? 1 : Math.Clamp((Steps - from) / lasts, 0, 1);
        switch (Fade)
        {
            case Fades.Leave: Alpha = 1 - Share(0, Lasts); break;
            case Fades.Replace: Alpha = Share(8, 4); break;
            case Fades.Face: BeforeAlpha = 1 - Share(0, 6); break;
            case Fades.Slide: Place = Vector3.Lerp(From, To, Share(0, Lasts)); break;
            case Fades.Enter or Fades.Appear or Fades.Loom: Alpha = Share(0, Lasts); break;
            case Fades.Kindle: Light = Share(0, Lasts); break;
        }
        if (Steps < Lasts) return;
        if (Shown && Fade != Fades.Loom) Light = 1; // chi è comparso nero lo resta finché 09F non lo illumina
        (Steps, Lasts, Fade) = (0, 0, Fades.None);
        if (Shown) (Alpha, Before, BeforeAlpha) = (1, null, 0);
        else Hold = Holds.Off;
    }

    /// <summary>Durante il volo della telecamera chi resta appare nell'ultimo terzo e chi va via sparisce nel primo.</summary>
    private void Drift(float third)
    {
        if (Shown ? Alpha >= 1 || Fade is Fades.Face or Fades.Swap or Fades.Appear || Moved < Moves - third : Alpha <= 0 || Fade == Fades.Leave) return;
        Steps++;
        float share = third <= 0 ? 1 : Math.Min(1, Steps / third);
        Alpha = Shown ? share : 1 - share;
        if (share >= 1) Steps = 0;
    }
}

/// <summary>
/// Il palco dei primi piani (comandi 085-08F, 0x002FC260): lastre dipinte a distanze diverse e una telecamera che ci si muove davanti.
/// Le riprese sono 28, il comando 087 ne sceglie una; da una all'altra la telecamera vola, e il fondale si allontana di 75.
/// </summary>
public sealed class CloseStage
{
    /// <summary>La ripresa "via tutti": resta solo il fondale, che sfuma; sopra si vede ciò che c'è in 2D.</summary>
    public const int Clear = 200;
    private const int ClearCut = 11, Pairs = 15;
    private const float Aside = 75;
    private readonly IReadOnlyList<CloseCut> _cuts;
    private readonly List<CloseCard?> _cards = new();
    private readonly CloseCard?[] _seats = new CloseCard?[4];
    private CloseCard? _backdrop;
    private CloseCut? _cut;
    private int _asked = -1, _before = -1, _step, _flight, _flown = -1;
    private bool _aside, _wasAside, _starts;
    private float _offset, _offsetFrom;
    private CloseEye _eyeFrom;
    private Func<float, float> _ease = Straight;

    public CloseStage(IReadOnlyList<CloseCut> cuts) => _cuts = cuts;

    public CloseEye Eye { get; private set; }
    public bool Open => _cut != null;
    /// <summary>La telecamera sta andando da una ripresa all'altra: chi vuole parlare aspetta.</summary>
    public bool Flying => _flight > 0;
    /// <summary>Dal più lontano al più vicino.</summary>
    public IEnumerable<CloseCard> Cards => _cards.OfType<CloseCard>().Where(c => c.Seen).OrderBy(c => c.Place.Z);

    private static float Straight(float share) => share;
    private static float Settle(float share) => MathF.Sin(share * MathF.PI / 2);
    private static float Gather(float share) => 1 - MathF.Cos(share * MathF.PI / 2);

    internal CloseCard Add(int person, int backdrop)
    {
        var card = new CloseCard(person, backdrop);
        _cards.Add(card);
        return card;
    }

    internal void Remove(CloseCard card)
    {
        _cards.Remove(card);
        for (int i = 0; i < 4; i++) if (_seats[i] == card) _seats[i] = null;
        if (_backdrop == card) _backdrop = null;
    }

    /// <summary>0x00249DA4: una lastra va a un posto.</summary>
    /// <param name="enters">Chi trova il posto libero compare in dieci passi invece che in quattro (0x002FC580, 0x00249EE4).</param>
    /// <param name="face">La faccia con cui entra, se è lui il nuovo arrivato.</param>
    internal void Put(CloseCard card, int slot, bool enters = false, (int Pose, int Dress, int Shade)? face = null)
    {
        card.Shown = true;
        card.Before = null;
        card.Slot = slot;
        switch (Seat(card, slot))
        {
            case 0:
                card.Fade = CloseCard.Fades.None;
                if (card.Hold != CloseCard.Holds.Off) card.Hold = CloseCard.Holds.Still;
                else (card.Shown, card.Alpha) = (false, 0);
                break;
            case 1: card.Begin(CloseCard.Fades.Replace, 12); card.Hold = CloseCard.Holds.Follow; break;
            case 2:
                if (face is { } looks) (card.Pose, card.Dress, card.Shade) = (Math.Max(1, looks.Pose), looks.Dress, looks.Shade);
                card.Begin(enters ? CloseCard.Fades.Enter : CloseCard.Fades.Appear, enters ? 10 : 4);
                card.Hold = CloseCard.Holds.Follow;
                break;
            default:
                card.Begin(CloseCard.Fades.Slide, 10);
                (card.Hold, card.From, card.To) = (CloseCard.Holds.Still, card.Place, Spot(slot) ?? card.Place);
                break;
        }
    }

    /// <summary>Uno viene avanti, al posto A, e l'altro passa dietro, al B (comandi 09D e 27C: 0x0031C0D0, 0x00329020). Chi dei due non c'era entra più piano.</summary>
    internal void Swap(CloseCard behind, CloseCard ahead, (int, int, int)? face = null)
    {
        int back = Array.IndexOf(_seats, behind), front = Array.IndexOf(_seats, ahead);
        bool both = back < 0 && front < 0 || back > 0 && front > 0;
        if (both || back > 0) { Put(behind, 2); Put(ahead, 1, !both, both ? null : face); }
        else { Put(ahead, 1); Put(behind, 2, true, face); }
    }

    /// <summary>Via tutti dai tre posti davanti (comando 090, 0x0031C204).</summary>
    internal void Vacate() { for (int i = 1; i < 4; i++) Seat(null, i); }

    /// <summary>Un'altra faccia: se si vede, quella di prima svanisce in 6 passi (0x002AEDCC).</summary>
    internal static void Face(CloseCard card, int pose, int dress, int shade)
    {
        pose = Math.Max(1, pose);
        if ((card.Pose, card.Dress, card.Shade) == (pose, dress, shade)) return;
        bool blends = card.Pose != 0 && card.Shown && card.Alpha > 0;
        var before = (card.Pose, card.Dress, card.Shade);
        (card.Pose, card.Dress, card.Shade) = (pose, dress, shade);
        if (!blends) return;
        card.Before = before;
        card.Steps = 0;
        card.Begin(CloseCard.Fades.Face, 6);
    }

    internal CloseCard? Of(int person) => _seats.Skip(1).FirstOrDefault(c => c != null && c.Person == person);

    /// <summary>Verso chi punta la finestra: 3 a sinistra, 4 a destra, 5 al centro (0x00403834).</summary>
    internal int Side(CloseCard card) => (_asked % 100 is var n && _asked != Clear && n >= Pairs, card.Slot) switch { (false, 1) => 4, (false, _) => 3, _ => 5 };

    internal void Light(int? person) { foreach (var c in _seats.Skip(1)) if (c != null) c.Speaks = person == null || c.Person == person; }

    /// <returns>0 durante un volo, 1 se ha preso il posto di un altro, 2 se era libero, 3 se veniva da un altro posto.</returns>
    private int Seat(CloseCard? card, int slot)
    {
        int how = 2;
        if (_seats[slot] != card || card == null)
        {
            if (card != null) for (int i = 0; i < 4; i++) if (_seats[i] == card) { _seats[i] = null; how = 3; }
            if (_seats[slot] is { } old)
            {
                Dismiss(old);
                if (how != 3) how = 1;
            }
            _seats[slot] = card;
        }
        return _flight > 0 ? 0 : how;
    }

    private void Dismiss(CloseCard card)
    {
        card.From = card.To = card.Place;
        if (_flight <= 0) { card.Begin(CloseCard.Fades.Leave, 4); card.Hold = CloseCard.Holds.Follow; card.Slot = -1; return; }
        (card.Moves, card.Moved, card.Steps, card.Fade, card.Alpha, card.Hold, card.Shown, card.Ease) = (_flight, 0, 0, CloseCard.Fades.None, 1, CloseCard.Holds.Move, false, _ease);
        card.To.Z -= Shift;
        card.Slot = -1;
    }

    /// <summary>Da quanto lontano arrivano le figure quando si torna dalla ripresa vuota, o ci si va.</summary>
    private float Shift => _aside == _wasAside ? 0 : _aside ? -Aside : Aside;

    /// <summary>Comando 087 (0x002204A8).</summary>
    internal void Cut(int number, int ease, int steps)
    {
        (_before, _asked, _wasAside, _aside) = (_asked, number, _aside, number >= 100);
        int which = number == Clear ? ClearCut : number % 100;
        if (which >= _cuts.Count) return;
        bool first = _cut == null;
        _cut = _cuts[which];
        _step = 0;
        if (first)
        {
            _offset = _aside ? Aside : 0;
            Eye = _cut.Eye(0);
            if (number == Clear) { _backdrop = _seats[0]; Seat(null, 0); }
            return;
        }
        _ease = ease switch { 1 => Settle, 2 => Gather, _ => Straight };
        (_eyeFrom, _offsetFrom, _flight, _flown, _starts) = (Eye, _offset, Math.Max(1, steps), 0, true);
        foreach (var c in _seats) if (c != null) (c.From, c.Hold) = (c.Place, CloseCard.Holds.Still);
        if (number == Clear)
        {
            _backdrop = _seats[0];
            for (int i = 1; i < 4; i++) Seat(null, i);
        }
        else if (_before == Clear && _backdrop != null) Seat(_backdrop, 0);
    }

    /// <summary>All'inizio del volo ogni lastra sa dove deve arrivare (0x00126920).</summary>
    private void TakeOff()
    {
        float to = _aside ? Aside : 0;
        for (int i = 0; i < 4; i++)
        {
            if (_seats[i] is not { } card) continue;
            if (_cut!.Spot(i, 0) is not { } spot) { Dismiss(card); _seats[i] = null; continue; }
            var from = spot;
            if (i == 0) { from.Z += _offsetFrom; spot.Z += to; }
            else if (!_aside) from.Z += Shift;
            (card.Moves, card.Moved, card.Steps, card.Hold, card.To, card.Ease) = (_flight, 0, 0, CloseCard.Holds.Move, spot, _ease);
            if (!card.Shown || card.Fade is not (CloseCard.Fades.Face or CloseCard.Fades.Swap)) card.Fade = CloseCard.Fades.None;
            if (!card.Shown)
            {
                (card.Shown, card.From) = (true, from);
                if (card.Person != 0 && card.Pose == 0) card.Pose = 1;
            }
            if (i == 0 && _asked == Clear) card.Begin(CloseCard.Fades.Leave, _flight);
            else if (_before == Clear) card.Begin(CloseCard.Fades.Appear, _flight);
        }
    }

    private Vector3? Spot(int slot)
    {
        if (slot < 0 || _cut?.Spot(slot, _step) is not { } spot) return null;
        if (slot == 0) spot.Z += _offset;
        return spot;
    }

    internal void Tick()
    {
        if (_cut == null) { foreach (var c in _cards) c?.Tick(null); return; }
        if (_flight > 0)
        {
            if (_starts) { TakeOff(); _starts = false; }
            _flown++;
            float share = Math.Min(1, _flown / (float)_flight), to = _aside ? Aside : 0;
            Eye = CloseEye.Mix(_eyeFrom, _cut.Eye(0), _ease, share);
            _offset = _offsetFrom + (to - _offsetFrom) * _ease(share);
            foreach (var c in _cards) c?.Tick(null);
            if (_flown >= _flight) (_flight, _flown) = (0, -1);
            return;
        }
        Eye = _cut.Eye(_step);
        foreach (var c in _cards) c?.Tick(Spot(c.Slot));
        _step++;
    }
}
