using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Burroughs.Formats;

/// <summary>Un tremolio: da che passo della sua fase, per quanti (-1 finché non ne arriva un altro) e di quanto, nello spazio della scena.</summary>
public readonly record struct Tremble(int Step, int Lasts, float Across, float Up);

/// <summary>Un lampo sul petto di chi muore: quale effetto, e di quanto è spostato.</summary>
public readonly record struct DeathFlash(string File, float Across, float Up, int Step);

/// <summary>
/// Come muore un boss: una riga della seconda tabella di battle/BossDeadTable.tbb, cercata per numero del boss e del demone (0x00337DD4), con i tempi
/// del suo modello, che stanno nella prima (0x003385DC). I modelli sono battle/dead_effect/dead_effectNN.bcmdl, tre per file: entrata, attesa in giro, uscita.
/// </summary>
public sealed class BossDeath
{
    public const int Big = 15, Small = 16;
    /// <summary>Il lato del quadrato dei più grandi, in punti del disegno (0x00340DC4). Chi non ci sta esce tagliato.</summary>
    public const int BigSide = 512;

    public int Boss { get; private init; }
    public int Demon { get; private init; }
    public int Model { get; private init; }
    /// <summary>Lo script aspetta che l'attesa sia ben avviata prima di andare avanti; senza, l'attesa fa un giro solo.</summary>
    public bool Holds { get; private init; }
    /// <summary>Se la figura e la telecamera sanno tremare (0x003DD208).</summary>
    public bool FigureTrembles { get; private init; }
    public bool ViewTrembles { get; private init; }
    /// <summary>La luce del fondale quando la tinta è piena: ferma vale mezzo.</summary>
    public Vector3 Tint { get; private init; }
    public (int Step, int Lasts) Darkens { get; private init; }
    public (int Step, int Lasts) Clears { get; private init; }
    /// <summary>Il passo dell'attesa oltre il quale lo script prosegue.</summary>
    public int Heeds { get; private init; }
    /// <summary>I due movimenti della telecamera durante l'uscita, e quando torna al suo posto (0x00345DD0).</summary>
    public CameraMove[] Moves { get; private init; } = Array.Empty<CameraMove>();
    public (int Step, int Lasts) Returns { get; private init; }
    /// <summary>Per ogni fase i tremolii della figura e quelli della telecamera.</summary>
    public Tremble[][] Figure { get; private init; } = Array.Empty<Tremble[]>();
    public Tremble[][] View { get; private init; } = Array.Empty<Tremble[]>();
    /// <summary>Il primo parte durante l'attesa, gli altri due nell'uscita.</summary>
    public DeathFlash[] Flashes { get; private init; } = Array.Empty<DeathFlash>();
    private int CentreX { get; init; }
    private int CentreY { get; init; }

    public int Starts => Model is Big or Small ? 0x106 : 0x108;
    public int Bursts => Model is Big or Small ? 0x107 : 0x109;

    /// <summary>
    /// Il quadrato di disegno che il modello porta addosso, nelle coordinate del file del demone (0x0023ABD4, 0x0023ADC4). Per i grandi i due numeri della
    /// riga sono uno spostamento dal centro della figura, per gli altri sono il centro. La bandierina a +0x98 è accesa proprio in chi ha il centro più in
    /// alto della metà, e serve al gioco per non contarlo due volte: qui non c'è bisogno.
    /// </summary>
    public (float X, float Y, float Side) Square(float x, float y, float width, float height)
    {
        float middleX = x + width / 2, middleY = y + height / 2;
        if (Model == Big) return (middleX + CentreX - BigSide / 2f, middleY + CentreY - BigSide / 2f, BigSide);
        return Around(CentreX, CentreY, x, y, width, height);
    }

    /// <summary>
    /// Il quadrato centrato su un punto del disegno, largo quanto serve perché la figura ci stia intera; 0 vuol dire a metà (0x00340A08, 0x00340C30).
    /// Vale per i boss e per i demoni di <see cref="Centres"/>.
    /// </summary>
    public static (float X, float Y, float Side) Around(int centreX, int centreY, float x, float y, float width, float height)
    {
        float middleX = x + width / 2, middleY = y + height / 2;
        float atX = centreX != 0 ? centreX : middleX, atY = centreY != 0 ? centreY : middleY;
        float side = Math.Max(width + 2 * Math.Abs(atX - middleX), height + 2 * Math.Abs(atY - middleY));
        return (atX - side / 2, atY - side / 2, side);
    }

    /// <summary>battle/devil/DeadEffectOffset.tbb: i disegni larghi o storti che cadono attorno a un punto diverso dal centro, 29 righe, per numero di disegno.</summary>
    public static Dictionary<int, (int X, int Y)> Centres(byte[] file)
    {
        var rows = TbcrFile.Parse(file).Tables[0].Bytes.ToArray();
        var all = new Dictionary<int, (int, int)>();
        for (int i = 0; i + 8 <= rows.Length; i += 8)
            all.TryAdd(ReadInt16LittleEndian(rows.AsSpan(i)), (ReadInt16LittleEndian(rows.AsSpan(i + 2)), ReadInt16LittleEndian(rows.AsSpan(i + 4))));
        return all;
    }

    private const int Times = 28, Row = 156, Name = 20;

    /// <summary>La seconda tabella dichiara righe da 124 byte, ma sono 156: 79 giuste giuste, e il gioco le scorre così (0x00337DD4).</summary>
    public static BossDeath[] ReadAll(byte[] file)
    {
        var tables = TbcrFile.Parse(file).Tables;
        var (times, rows, names) = (tables[0].Bytes.ToArray(), tables[1].Bytes.ToArray(), tables[2].Bytes.ToArray());
        var flashes = new Dictionary<int, string>();
        for (int i = 0; i + Name <= names.Length; i += Name)
            flashes[ReadInt32LittleEndian(names.AsSpan(i))] = System.Text.Encoding.ASCII.GetString(names, i + 4, Name - 4).Split('\0')[0];
        var read = new List<BossDeath>();
        for (int i = 0; i + Row <= rows.Length; i += Row)
        {
            var row = rows.AsSpan(i, Row).ToArray();
            int S(int at) => ReadInt16LittleEndian(row.AsSpan(at));
            int at = (S(4) - Big) * Times;
            if (at < 0 || at + Times > times.Length) continue;
            int T(int k) => ReadInt16LittleEndian(times.AsSpan(at + k));
            bool holds = (row[8] & 1) != 0;
            int beats = holds ? 8 : 0x10;
            Tremble[] Shakes(int from) => Enumerable.Range(0, 2).Select(k => from + k * 0x10).Where(o => S(o + 2) != 0)
                .Select(o => new Tremble(S(o), S(o + 2), S(o + 4) * 0.01f, S(o + 6) * 0.01f)).ToArray();
            read.Add(new BossDeath
            {
                Boss = S(0), Demon = S(2), Model = S(4), Holds = holds, FigureTrembles = (row[8] & 2) != 0, ViewTrembles = (row[8] & 4) != 0,
                Tint = new Vector3(row[9], row[10], row[11]) * 0.01f, Darkens = (T(0), T(2)), Clears = (T(4), T(6)), Heeds = T(0x18),
                Moves = new[] { new CameraMove(CameraMoveKind.Back, S(0xE), S(0x10), 0, S(0xC)), new CameraMove(CameraMoveKind.Closer, S(0x14), S(0x16), 0, S(0x12)) },
                Returns = (S(0x18), S(0x1A)),
                Figure = new[] { Shakes(0x1C), Shakes(0x3C), Shakes(0x5C) }, View = new[] { Shakes(0x24), Shakes(0x44), Shakes(0x64) },
                Flashes = new[] { (0x7C, 2), (0x84, 4), (0x8C, 6) }.Where(f => flashes.ContainsKey(S(f.Item1)))
                    .Select((f, k) => new DeathFlash(flashes[S(f.Item1)], S(f.Item1 + 4), S(f.Item1 + 6), T(beats + f.Item2))).ToArray(),
                CentreX = S(0x94), CentreY = S(0x96),
            });
        }
        return read.ToArray();
    }
}

/// <summary>
/// Un tremolio in corso, trenta passi al secondo (0x002580A8): a ogni passo una distanza a caso fra metà e tutta, e una delle due direzioni, a sorte, non cambia
/// lato. Negli ultimi tre passi si spegne.
/// </summary>
public sealed class Trembler
{
    private readonly Random _dice;
    private Tremble _now;
    private int _age;

    public Trembler(Random dice) => _dice = dice;

    public Vector2 At { get; private set; }

    public void Start(Tremble one) => (_now, _age, At) = (one, 0, Vector2.Zero);
    public void Stop() => Start(default);

    public void Step()
    {
        if (_now.Lasts == 0) return;
        if (_now.Lasts != -1 && _now.Lasts <= _age) { Stop(); return; }
        var most = new Vector2(_now.Across, _now.Up);
        if (_now.Lasts is not (>= -1 and <= 3) && _now.Lasts - _age <= 3) most *= (_now.Lasts - _age) * 0.25f;
        var far = new Vector2(One(most.X), One(most.Y));
        var side = new Vector2(Either(), Either());
        if (At != Vector2.Zero)
        {
            bool across = At.X == 0 || At.Y != 0 && _dice.Next(2) == 0;
            side = across ? side with { Y = At.Y > 0 ? 1 : -1 } : side with { X = At.X > 0 ? 1 : -1 };
        }
        At = far * side;
        _age++;
    }

    /// <summary>In centesimi interi, come il gioco.</summary>
    private float One(float most) => _dice.Next((int)(most * 50), (int)(most * 100) + 1) * 0.01f;
    private int Either() => _dice.Next(2) * 2 - 1;
}

/// <summary>
/// Un boss che sta morendo, un passo per volta, trenta al secondo (0x003DA318): il disegno lascia il posto al modello, le crepe si accendono, resta così finché lo
/// script non lo lascia andare, e poi si spezza.
/// </summary>
public sealed class BossDying
{
    public enum Phase { Enters, Waits, Leaves, Over }

    private readonly int[] _lasts;
    private readonly Trembler _figure, _view;
    private bool _let, _heeded;
    private int _rounds, _tinting = -1, _clearing = -1;

    /// <param name="lasts">Quanti passi durano le tre animazioni.</param>
    public BossDying(BossDeath how, int[] lasts, Random dice) => (How, _lasts, _figure, _view) = (how, lasts, new Trembler(dice), new Trembler(dice));

    public BossDeath How { get; }
    public Phase Now { get; private set; }
    /// <summary>Il passo dell'animazione che si vede.</summary>
    public int At { get; private set; } = -1;
    public bool Over => Now == Phase.Over;
    /// <summary>Lo script che l'ha chiesta può andare avanti.</summary>
    public bool Heeded => Over || !How.Holds || _heeded;
    public Vector2 Figure => _figure.At;
    public Vector2 View => _view.At;
    /// <summary>La luce del fondale.</summary>
    public Vector3 Light { get; private set; } = SceneTint.Still;
    /// <summary>Di quanto la telecamera è più lontana del solito.</summary>
    public float Back { get; private set; }

    /// <summary>Lo script la lascia finire (0x003DC244): l'uscita comincia al passo dopo, senza chiudere il giro (0x002270C0, provato in Pocky).</summary>
    public void Let() => _let = true;

    /// <returns>I suoni e i lampi che partono in questo passo.</returns>
    public (int Sound, DeathFlash? Flash) Step()
    {
        if (Over) return default;
        _figure.Step();
        _view.Step();
        (int Sound, DeathFlash? Flash) said = default;
        if (++At >= _lasts[(int)Now])
        {
            if (Now == Phase.Leaves) { (Now, At) = (Phase.Over, _lasts[2]); _figure.Stop(); _view.Stop(); return said; }
            if (Now == Phase.Enters) Now = Phase.Waits; else _rounds++;
            At = 0;
        }
        else if (Now == Phase.Enters && At == 0) said.Sound = How.Starts;

        // l'attesa conta i passi di tutti i giri: chi trema dal passo zero non ricomincia a ogni giro (0x00226FE0)
        int step = Now == Phase.Waits ? _rounds * _lasts[1] + At : At;
        Trembles(step);
        if (Now == Phase.Enters && step == How.Darkens.Step) _tinting = 0;
        if (Now == Phase.Waits)
        {
            if (How.Holds) _heeded |= step >= How.Heeds; else _let |= _rounds > 0;
            if (How.Flashes.Length > 0 && How.Flashes[0].Step == step) said.Flash = How.Flashes[0];
            if (_let) (Now, At, step, said.Sound) = (Phase.Leaves, 0, 0, How.Bursts);
        }
        if (Now == Phase.Leaves)
        {
            if (step == 0) Trembles(0);
            if (step == How.Clears.Step) _clearing = 0;
            foreach (var f in How.Flashes.Skip(1)) if (f.Step == step) said.Flash = f;
            Back = Far(step);
        }
        Lights();
        return said;
    }

    private void Trembles(int step)
    {
        foreach (var t in How.Figure[(int)Now]) if (t.Step == step && How.FigureTrembles) _figure.Start(t);
        foreach (var t in How.View[(int)Now]) if (t.Step == step && How.ViewTrembles) _view.Start(t);
    }

    /// <summary>
    /// Il colore arriva piano e poi di colpo: a ogni passo il gioco divide quanto manca per i passi che restano, ma partendo sempre da mezzo (0x003454F8).
    /// Se ne va invece a passo costante (0x0034559C).
    /// </summary>
    private void Lights()
    {
        if (_clearing >= 0 && _clearing < How.Clears.Lasts) Light -= (Light - SceneTint.Still) / (How.Clears.Lasts - _clearing++);
        else if (_clearing < 0 && _tinting >= 0 && _tinting < How.Darkens.Lasts) Light = SceneTint.Still - (SceneTint.Still - How.Tint) / (How.Darkens.Lasts - _tinting++);
    }

    private float Far(int step)
    {
        float at = 0;
        foreach (var m in How.Moves) if (step >= m.Step) at += (m.Kind == CameraMoveKind.Back ? m.By : -m.By) * m.PartAt(step);
        if (How.Returns.Lasts <= 0 || step < How.Returns.Step) return at;
        return at * (1 - Math.Clamp((step - How.Returns.Step) / (float)How.Returns.Lasts, 0, 1));
    }
}
