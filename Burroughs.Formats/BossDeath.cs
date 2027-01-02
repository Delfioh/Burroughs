using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Burroughs.Formats;

/// <summary>A shake: from which step of its phase, for how many (-1 until another one comes) and how far, in scene units.</summary>
public readonly record struct Tremble(int Step, int Lasts, float Across, float Up);

/// <summary>A flash on the chest of the one dying: which effect, and its offset.</summary>
public readonly record struct DeathFlash(string File, float Across, float Up, int Step);

/// <summary>
/// How a boss dies: a row of the second table of battle/BossDeadTable.tbb, found by boss and demon number (0x00337DD4), with the timing of its model, which is in
/// the first (0x003385DC). The models are battle/dead_effect/dead_effectNN.bcmdl, three per file: entrance, looping wait, exit.
/// </summary>
public sealed class BossDeath
{
    public const int Big = 15, Small = 16;
    /// <summary>Side of the square of the largest ones, in points of the drawing (0x00340DC4). What does not fit is cut.</summary>
    public const int BigSide = 512;

    public int Boss { get; private init; }
    public int Demon { get; private init; }
    public int Model { get; private init; }
    /// <summary>The script waits until the wait is well under way before going on; without this, the wait makes a single loop.</summary>
    public bool Holds { get; private init; }
    /// <summary>Se la figura e la telecamera sanno tremare (0x003DD208).</summary>
    public bool FigureTrembles { get; private init; }
    public bool ViewTrembles { get; private init; }
    /// <summary>Light of the background when the tint is full: at rest it is a half.</summary>
    public Vector3 Tint { get; private init; }
    public (int Step, int Lasts) Darkens { get; private init; }
    public (int Step, int Lasts) Clears { get; private init; }
    /// <summary>The step of the wait after which the script goes on.</summary>
    public int Heeds { get; private init; }
    /// <summary>The camera's two movements during the exit, and when it goes back (0x00345DD0).</summary>
    public CameraMove[] Moves { get; private init; } = Array.Empty<CameraMove>();
    public (int Step, int Lasts) Returns { get; private init; }
    /// <summary>For each phase, the shakes of the figure and those of the camera.</summary>
    public Tremble[][] Figure { get; private init; } = Array.Empty<Tremble[]>();
    public Tremble[][] View { get; private init; } = Array.Empty<Tremble[]>();
    /// <summary>The first starts during the wait, the other two in the exit.</summary>
    public DeathFlash[] Flashes { get; private init; } = Array.Empty<DeathFlash>();
    private int CentreX { get; init; }
    private int CentreY { get; init; }

    public int Starts => Model is Big or Small ? 0x106 : 0x108;
    public int Bursts => Model is Big or Small ? 0x107 : 0x109;

    /// <summary>
    /// The square of the drawing that the model carries, in the coordinates of the demon's file (0x0023ABD4, 0x0023ADC4). For large ones the row's two numbers are
    /// an offset from the center of the figure, for the others they are the center. The mark at +0x98 is set for those whose center is higher than half, so that
    /// the game does not count it twice; it is not needed here.
    /// </summary>
    public (float X, float Y, float Side) Square(float x, float y, float width, float height)
    {
        float middleX = x + width / 2, middleY = y + height / 2;
        if (Model == Big) return (middleX + CentreX - BigSide / 2f, middleY + CentreY - BigSide / 2f, BigSide);
        return Around(CentreX, CentreY, x, y, width, height);
    }

    /// <summary>
    /// The square centered on a point of the drawing, wide enough for the whole figure; 0 means halfway (0x00340A08, 0x00340C30). For bosses and for the demons in
    /// <see cref="Centres"/>.
    /// </summary>
    public static (float X, float Y, float Side) Around(int centreX, int centreY, float x, float y, float width, float height)
    {
        float middleX = x + width / 2, middleY = y + height / 2;
        float atX = centreX != 0 ? centreX : middleX, atY = centreY != 0 ? centreY : middleY;
        float side = Math.Max(width + 2 * Math.Abs(atX - middleX), height + 2 * Math.Abs(atY - middleY));
        return (atX - side / 2, atY - side / 2, side);
    }

    /// <summary>battle/devil/DeadEffectOffset.tbb: wide or uneven drawings that fall around a point other than the center, 29 rows, by drawing number.</summary>
    public static Dictionary<int, (int X, int Y)> Centres(byte[] file)
    {
        var rows = TbcrFile.Parse(file).Tables[0].Bytes.ToArray();
        var all = new Dictionary<int, (int, int)>();
        for (int i = 0; i + 8 <= rows.Length; i += 8)
            all.TryAdd(ReadInt16LittleEndian(rows.AsSpan(i)), (ReadInt16LittleEndian(rows.AsSpan(i + 2)), ReadInt16LittleEndian(rows.AsSpan(i + 4))));
        return all;
    }

    private const int Times = 28, Row = 156, Name = 20;

    /// <summary>The second table declares rows of 124 bytes, but they are 156: exactly 79, and the game walks them that way (0x00337DD4).</summary>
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
/// A shake in progress, thirty steps a second (0x002580A8): at each step a random distance between half and full, and one of the two axes, at random, does not
/// change side. It fades in the last three steps.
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

    /// <summary>In whole hundredths, like the game.</summary>
    private float One(float most) => _dice.Next((int)(most * 50), (int)(most * 100) + 1) * 0.01f;
    private int Either() => _dice.Next(2) * 2 - 1;
}

/// <summary>
/// A boss that is dying, one step at a time (0x003DA318): the drawing gives way to the model, the cracks light up, it stays like that until the script lets it go,
/// and then it breaks.
/// </summary>
public sealed class BossDying
{
    public enum Phase { Enters, Waits, Leaves, Over }

    private readonly int[] _lasts;
    private readonly Trembler _figure, _view;
    private bool _let, _heeded;
    private int _rounds, _tinting = -1, _clearing = -1;

    /// <param name="lasts">Steps of the three animations.</param>
    public BossDying(BossDeath how, int[] lasts, Random dice) => (How, _lasts, _figure, _view) = (how, lasts, new Trembler(dice), new Trembler(dice));

    public BossDeath How { get; }
    public Phase Now { get; private set; }
    /// <summary>The step of the animation on screen.</summary>
    public int At { get; private set; } = -1;
    public bool Over => Now == Phase.Over;
    /// <summary>The script that asked for it can go on.</summary>
    public bool Heeded => Over || !How.Holds || _heeded;
    public Vector2 Figure => _figure.At;
    public Vector2 View => _view.At;
    public Vector3 Light { get; private set; } = SceneTint.Still;
    /// <summary>How much farther than usual the camera is.</summary>
    public float Back { get; private set; }

    /// <summary>The script lets it end (0x003DC244): the exit starts at the next step, without closing the loop (0x002270C0, verified in the original).</summary>
    public void Let() => _let = true;

    /// <returns>The sounds and flashes that start at this step.</returns>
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

        // the wait counts the steps of all loops: a shake from step zero does not start again at each loop (0x00226FE0)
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
    /// The color arrives slowly and then all at once: at each step the game divides what is missing by the steps left, but always starting from a half (0x003454F8). It leaves at a
    /// constant rate (0x0034559C).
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
