using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>The event to run next: by procedure number or by name.</summary>
public sealed record NextEvent(int Event, int Procedure = 0, string? Name = null);

/// <summary>A close-up picture. The number is that of tex/stex/bg.</summary>
public sealed class StagePicture
{
    public int Number { get; }
    public float Alpha { get; internal set; } = 1;
    internal float Pace;
    internal StagePicture(int number) => Number = number;
}

public enum FigureKind
{
    /// <summary>Standing inside the map or on the battlefield, where the camera looks (0A9 and 0AC, 0x0030A0B8).</summary>
    InWorld,
    /// <summary>Standing in front of a picture.</summary>
    Standing,
    /// <summary>Bust portrait (tex/stex/bustup).</summary>
    Bust,
    /// <summary>Calling on the gauntlet, inside a window (tex/ConnectChar2D).</summary>
    Call,
}

/// <summary>A drawn character. Full-length ones have their own animations (event/npcgtix/npcNNN.bin), bust portraits change face.</summary>
public sealed class StageFigure
{
    public int Number { get; }
    public FigureKind Kind { get; }
    /// <summary>How far it is moved sideways, in pixels. For bust portraits 0 is left, 1 right, 2 center.</summary>
    public int Side { get; private set; }
    /// <summary>By how many pixels per step it goes back to its place (08F, 0x001DFC00): when still it does not move, and once arrived it stays there.</summary>
    internal int Glide;
    /// <summary>It is a demon, and the number is its own: the drawing it has in battle is used.</summary>
    public bool Demon { get; internal init; }
    /// <summary>What the texts call it: a demon is its number with a minus in front, in sixteen bits (0x00252488).</summary>
    public int Name => Demon ? (ushort)-Number : Number;
    /// <summary>Inside the map: how many tenths of the distance between the camera and what it looks at it is to the right (0x001A7898).</summary>
    public float Aside { get; internal init; }
    /// <summary>Inside the map: how far in front of what the camera looks at it is.</summary>
    public float Nearer { get; internal init; }
    public float Alpha { get; internal set; } = 1;
    /// <summary>Whoever is silent, when the text says who is talking, is at half light (0x002B7510).</summary>
    public bool Speaks { get => _speaks || Demon && Number is >= 873 and <= 875; internal set => _speaks = value; } // those three never darken
    private bool _speaks = true;
    public int Pose { get; private set; } = 1;
    /// <summary>The previous face and how much of it is still visible: it goes in 6 steps.</summary>
    public (int Pose, float Share) Before { get; private set; }
    /// <summary>Side bust portraits come in from 48 pixels further out.</summary>
    public float Slide { get; private set; }
    /// <summary>The gauntlet window opens from the center, brightening as it grows; on closing it just fades (0x00285948).</summary>
    public float Scale => Kind == FigureKind.Call && Pace > 0 ? Alpha : 1;
    /// <summary>For how many steps it has been there: the LIVE text and the running light keep time with it.</summary>
    public int Age { get; private set; }
    /// <summary>The LIVE text comes and goes in 30 steps (0x0026E910). Burroughs does not have it: this is not a call, Burroughs lives there.</summary>
    public float Live => Kind != FigureKind.Call || Number == Navigator ? 0 : 0.5f + Math.Abs(Age % 30 - 15) / 30f;
    /// <summary>Where the band of light going down the window is: 160 pixels in 150 steps.</summary>
    public float Sweep => -10 + 160 * (Age % 150) / 150f;
    private const int Navigator = 2;
    internal float Pace;
    internal bool Leaves;

    internal StageFigure(int number, int side, FigureKind kind = FigureKind.InWorld, int pose = 1)
    {
        (Number, Side, Kind, Pose) = (number, side, kind, pose);
        if (kind == FigureKind.Call) (Alpha, Pace) = (0, 0.265f); // 0x00327634
        if (kind is FigureKind.InWorld or FigureKind.Standing) (Alpha, Pace) = (0, 1 / 4f); // 0x0030A118, 0x00286110
        if (kind != FigureKind.Bust) return;
        if (side == 2) (Alpha, Pace) = (0, 1 / 4f); // 0x0031BDD0
        else Slide = side == 0 ? -48 : 48;
    }

    /// <summary>Which way the message window points: groups of 0x002860B4 and, for whoever is on the map, 0x0030A0B8.</summary>
    public int Tail => Kind switch
    {
        FigureKind.Call => 5,
        FigureKind.Bust => Side switch { 0 => 3, 1 => 4, _ => 5 },
        FigureKind.Standing => Side switch { <= -100 => 16, <= -60 => 3, >= 100 => 17, >= 40 => 4, < 0 => 18, _ => 5 },
        _ => Aside switch { <= -4 => 16, <= -3 => 3, >= 3 => 17, >= 1.5f => 4, < 0 => 18, _ => 5 },
    };

    internal void Face(int pose)
    {
        if (pose == Pose || Kind != FigureKind.Bust) return;
        Before = (Pose, 1);
        Pose = pose;
    }

    internal void Tick()
    {
        Alpha = Math.Clamp(Alpha + Pace, 0, 1);
        Age++;
        if (Glide != 0 && Side != 0 && Alpha > 0) Side = Math.Sign(Side + Glide) == Math.Sign(Side) ? Side + Glide : 0;
        if (Kind == FigureKind.Call && Pace > 0) Pace = Alpha >= 1 ? 0 : Pace * 0.77f; // 0x001DFCDC
        if (Math.Abs(Slide *= 0.7f) < 1) Slide = 0; // 0x001DFCB0
        if (Before.Share > 0) Before = (Before.Pose, Math.Max(0, Before.Share - 0.166f));
    }
}

/// <summary>
/// The awakening (command 025, 0x00222428): two eyelids that open, blink twice and open again, under a white that fades.
/// </summary>
/// <param name="Lid">How far each eyelid is moved off the screen: 40 is shut, -180 is out.</param>
/// <param name="White">How much the white covers.</param>
public readonly record struct Waking(int Lid, float White)
{
    public const int Lasts = 300, Shut = 40, Wide = -180;

    public static Waking At(int step)
    {
        int lid = Shut;
        foreach (var (from, lasts, closes) in new[] { (15, 120, false), (136, 6, true), (143, 7, false), (195, 4, true), (200, 6, false), (207, 4, true), (212, 45, false) })
        {
            if (step < from) break;
            int t = Math.Min(lasts, step - from), a = closes ? Wide : Shut, b = closes ? Shut : Wide;
            lid = a - a * t / lasts + b * t / lasts;
        }
        float white = step < 15 ? 1 : step < 203 ? 1 - 0.4f * Math.Min(1, (step - 15) / 202f) : step < 240 ? 0.6f + 0.1f * Math.Min(1, (step - 203) / 8f) : 0.7f * Math.Max(0, 1 - (step - 240) / 60f);
        return new(lid, white);
    }
}

/// <summary>
/// The smoke fade (SmokeFade, 0x001AD5F8): a white that covers everything and, under it, the smoke added on. The timings are in
/// event/smoke_fade.tbl, four per row: opening, smoke delay, closing, delay.
/// </summary>
/// <param name="White">How much the white covers.</param>
/// <param name="Smoke">How visible the smoke is.</param>
public readonly record struct SmokeFade(float White, float Smoke)
{
    /// <summary>On closing the game starts the smoke from here, and not from the table's delay: it looks like an oversight, and because of it it lasts 30 steps longer.</summary>
    private const int ClosingFrom = 50;

    public static SmokeFade At(ReadOnlySpan<int> times, bool closes, int step)
    {
        static float Share(int whole, int now) => now <= 0 ? 0 : now >= whole ? 1 : now / (float)whole;
        return closes ? new(Share(times[2], step), step < times[3] ? 0 : Share(times[2] - times[3], step - ClosingFrom))
            : new(1 - Share(times[0], step), step < times[1] ? 1 : 1 - Share(times[0] - times[1], step - times[1]));
    }

    public static int[][] Read(ReadOnlySpan<byte> table)
    {
        var rows = new int[table.Length / 16][];
        for (int r = 0; r < rows.Length; r++)
        {
            rows[r] = new int[4];
            for (int i = 0; i < 4; i++) rows[r][i] = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(table[(r * 16 + i * 4)..]);
        }
        return rows;
    }
}

/// <summary>A line of dialogue in progress: the window opens, writes two letters per step, waits for the button, goes to the next page or closes.</summary>
public sealed class StageMessage
{
    /// <summary>Steps to open, before writing and to close, and letters written at every step. Measured in the original.</summary>
    public const int Opens = 8, Pauses = 2, Closes = 6, Letters = 2;
    /// <summary>The narrator's band goes off before the window has closed.</summary>
    private const int Dims = 4;
    private readonly DialoguePage[] _pages;
    private int _page, _steps, _closing = -1;

    internal StageMessage(DialoguePage[] pages, bool narrates = false, bool stays = false, bool explains = false, bool open = false) =>
        (_pages, Narrates, Stays, Explains, _steps) = (pages, narrates, stays, explains, open ? Opens + 1 : 0);
    /// <summary>It is a question: once read it stays open, until it is answered.</summary>
    public bool Stays { get; }
    public bool Asked { get; private set; }
    internal void Close() { if (_closing < 0) _closing = 0; }
    /// <summary>The voices of a Horde talking in chorus; null if only one is talking.</summary>
    public ChoirVoice[]? Choir { get; internal init; }
    /// <summary>How big a voice's bubble is: it reaches full size before it is fully visible, and on leaving it does not shrink.</summary>
    public float Grown(ChoirVoice voice) => _closing >= 0 ? 1 : Math.Clamp((_steps - voice.Late) / (float)Events.Choir.Grows, 0, 1);
    /// <summary>How visible a voice's bubble is.</summary>
    public float Heard(ChoirVoice voice) => _closing >= 0 ? Math.Clamp((Events.Choir.Leaves - _closing) / (Events.Choir.Leaves - 1f), 0, 1) : Math.Clamp((_steps - voice.Late) / (float)Events.Choir.Clears, 0, 1);
    /// <summary>The steps since it has been there.</summary>
    public int Steps => _steps;
    public bool Leaving => _closing >= 0;
    private bool Sung => Choir!.All(v => _steps >= v.Late + Events.Choir.Comes);
    /// <summary>Closed from outside, without anybody saying anything else afterwards.</summary>
    internal bool Sent { get; set; }
    /// <summary>It leaves by itself: there is no A underneath.</summary>
    public bool Leaves { get; internal set; }
    /// <summary>The text appears all at once.</summary>
    internal bool Whole { get; set; }
    /// <summary>The game says it and not a character: the band at the bottom, full width.</summary>
    public bool Narrates { get; }
    /// <summary>The instructions for the player: a panel in the middle of the screen, with the scene darkened behind (command 043).</summary>
    public bool Explains { get; }
    /// <summary>How much the instructions darken everything. In battle (260) not at all: there only what is behind the icons is darkened, and only a little.</summary>
    public float Shade { get; internal init; } = 0.53f;
    /// <summary>Which way the window points; null if the speaker is not visible.</summary>
    public int? Tail { get; internal set; }
    public DialoguePage Page => _pages[_page];
    internal IEnumerable<int> Lines => _pages.Select(p => p.Voice);
    public int Shown { get; private set; }
    public bool Written => Shown >= Page.Text.Length;
    /// <summary>It is all written, and waits for the button.</summary>
    public bool Waits => _closing < 0 && (Choir != null || _steps >= Opens + Pauses) && Written;
    /// <summary>Once a question has been written the game already moves to the next command (state 4 of 0x00286928, measured in e029_03): whoever opens the answers is the one waiting for A.</summary>
    internal bool Put => Stays && Waits && _page == _pages.Length - 1;
    public float Alpha => _closing >= 0 ? Math.Max(0, 1 - _closing / (float)(Narrates ? Dims : Closes)) : Math.Min(1, _steps / (float)Opens);
    internal bool Gone => _closing >= Closes;
    /// <summary>The window grows from the center.</summary>
    public float Growth => _closing >= 0 ? 1 : Math.Min(1, _steps / (float)Opens);
    /// <summary>The name plate arrives from the left, overshoots the mark by 10 pixels and comes back.</summary>
    public int PlateShift => _closing >= 0 || _steps >= Opens ? 0 : _steps == Opens - 1 ? 5 : 35 * _steps - 200;
    /// <summary>The tip pops out last.</summary>
    public float TailGrowth => _closing >= 0 ? 0 : Math.Clamp((_steps - Opens + 1) / 3f, 0, 1);

    /// <returns>True when writing starts: that is where the voice begins, not at the opening (measured in the original, 11 steps after the command).</returns>
    internal bool Advance()
    {
        if (_closing >= 0) { _closing++; return false; }
        if (Choir != null)
        {
            _steps++;
            if (Sung) Shown = Page.Text.Length;
            return _steps == 1;
        }
        int lead = Page.Voice > 0 ? Lead : 0;
        bool speaks = ++_steps > Opens + Pauses - lead && !_begun;
        if (speaks) (_begun, _holds) = (true, Math.Max(0, lead - (Opens + Pauses + 1 - _steps)));
        if (_steps <= Opens + Pauses - (Whole ? 1 : 0)) return speaks; // whole, it appears together with the entries
        if (_holds-- > 0) return speaks;
        Shown = Whole ? Page.Text.Length : Math.Min(Page.Text.Length, Shown + Letters);
        return speaks;
    }
    private bool _begun;
    private int _holds;
    /// <summary>By how many steps the voice precedes the letters (<see cref="EventStage.Leads"/>).</summary>
    internal int Lead { get; set; }

    /// <summary>The button: finishes writing, or goes on.</summary>
    /// <returns>True if it has moved to another page.</returns>
    internal bool Press()
    {
        if (_closing >= 0 || (Choir != null ? !Written : _steps < Opens + Pauses)) return false;
        if (!Written) { Shown = Page.Text.Length; return false; }
        if (_page + 1 < _pages.Length) { _page++; (Shown, _holds) = (0, Page.Voice > 0 ? Lead : 0); return true; }
        if (Stays) { Asked = true; return false; }
        _closing = 0;
        return false;
    }
}

/// <summary>A choice among the rows of a text (command 005).</summary>
public sealed class StageChoice
{
    /// <summary>
    /// The window, which is one and the same for scripts, tavern, shops and town rooms, comes in empty from the right in ten steps (0x002B9220) and in four leaves to the left (0x002BF9F0), one to
    /// close: as long as it is moving no button counts. Coming in it fades in, an eighth per step; going out it does not (measured: counter and value at `+122` and `+E4`). Then on the questions of command 005 A does not answer for another ten (`+5E`, 0x001151C4, 0x00114BC8), unless
    /// the cursor is moved, which resets the wait (0x00114B60). B does not wait.
    /// </summary>
    public const int Opens = 10, Pauses = 10, Shuts = 5, Clears = 8;
    /// <summary>How far it is from its place, in pixels of the bottom screen, 320 wide.</summary>
    public static readonly int[] Comes = { 320, 265, 215, 170, 130, 95, 65, 40, 20, 5, 0 };
    private const int Away = -320, Leaves = 80;
    private readonly bool _backs;
    private int _steps, _wait, _shuts;

    /// <param name="backs">Whether B counts as the last entry.</param>
    /// <param name="pauses">Whether A waits a while longer, with the window open.</param>
    /// <param name="written">Whether it opens only when the sentence above is all written.</param>
    public StageChoice(string[] options, bool backs = false, bool pauses = false, bool written = false, int chosen = 0)
    {
        (Options, _backs, _wait, Waits) = (options, backs, pauses ? Pauses : 0, written);
        Point(chosen);
    }
    public IReadOnlyList<string> Options { get; }
    /// <summary>Whether B answers.</summary>
    public bool Backs => _backs;
    public int Chosen { get; private set; }
    internal bool Waits { get; }
    public bool Taken { get; private set; }
    /// <summary>Answered, and the window has left: only now does something happen.</summary>
    public bool Shut => _shuts >= Shuts;
    public int Slide => Taken ? Math.Max(Away, -Leaves * _shuts) : Comes[Math.Min(_steps, Opens)];
    public float Alpha => Math.Min(1, _steps / (float)Clears);
    /// <summary>The texts are there only with the window still.</summary>
    public bool Lettered => _steps >= Opens && !Taken;
    /// <summary>Whether A answers now.</summary>
    public bool Ready => Lettered && _wait == 0;

    internal void Tick() { if (Taken) _shuts++; else if (_steps++ >= Opens && _wait > 0) _wait--; }
    private void Point(int at) => Chosen = (at % Options.Count + Options.Count) % Options.Count;
    internal bool Move(int by)
    {
        if (!Lettered || Options.Count < 2) return false;
        Point(Chosen + by);
        _wait = 0;
        return true;
    }
    /// <returns>True if the answer has been taken just now.</returns>
    internal bool Take() => Ready && (Taken = true);
    /// <summary>You leave without answering: the window closes all the same.</summary>
    internal bool Quit() => Lettered && (Taken = true);
    /// <summary>B: the last entry (0x00114C80).</summary>
    internal bool Back()
    {
        if (!_backs || !Lettered) return false;
        Chosen = Options.Count - 1;
        return Taken = true;
    }
}

/// <summary>
/// The gauntlet to be touched (command 05E): it opens, waits for the touch, works, says it has finished and turns white. The timings are the states of 0x00221214:
/// five stages of eight to open, during which it cannot be touched; 9 after the touch, 91 of work, 9 of transition, 57 with the work finished, the white in 30, and another 11.
/// </summary>
public sealed class StageEngage
{
    public const int Opens = 5 * 8, Works = 9, Turns = Works + 91, Ends = Turns + 9, Whitens = Ends + 57, Whites = 30, Lasts = Whitens + Whites + 11;
    internal const int Touches = 0x10000CD;
    private int _age;
    private int? _since;

    public bool Touched => _since != null;
    public bool Working => _since >= Works;
    public bool Finished => _since >= Ends;
    /// <summary>The state of 0x00221214: opens, waits, touched, works, moves on, has finished, turns white.</summary>
    public int Phase => _since switch { null => _age < Opens ? 0 : 1, < Works => 2, < Turns => 3, < Ends => 4, < Whitens => 5, _ => 6 };
    /// <summary>The five stages in which it opens, of eight steps each.</summary>
    public int Opening => Math.Min(_age / 8, 4);
    /// <summary>The steps since the state, or the stage of the opening, began.</summary>
    public int Step => Phase switch { 0 => _age % 8, 1 => _age - Opens, 2 => _since!.Value, 3 => _since!.Value - Works, 4 => _since!.Value - Turns, 5 => _since!.Value - Ends, _ => _since!.Value - Whitens };
    /// <summary>The steps since it has been there.</summary>
    public int Age => _age;
    /// <summary>How white the screen is.</summary>
    public float White => Math.Clamp(((_since ?? 0) - Whitens) / (float)Whites, 0, 1);
    internal bool Over => _since >= Lasts;
    /// <returns>True if it has been touched just now.</returns>
    public bool Touch()
    {
        if (_age < Opens || Touched) return false;
        _since = 0;
        return true;
    }
    public void Tick() { _age++; if (_since != null) _since++; }
}

/// <summary>
/// The gauntlet scans the place just entered (0E7, 0x00272C40): Flynn raises it, the place's card opens in front of Flynn, then
/// darkness and walking resumes. The shot and the model are supplied by whoever hosts the scene.
/// </summary>
public sealed class StageScan
{
    public const int Lasts = 332, Darkens = 10, Black = 3, Rests = 16, Pose = 33;
    /// <summary>Before raising the arm Flynn stands still: the gesture starts at step 20 of state 0x41 (0x001BD728). In the original twenty-two steps from the command (e508_15).</summary>
    public const int Waits = 22;
    /// <summary>The steps since it started.</summary>
    public int Age { get; internal set; }
    /// <summary>The "Activating..." panel in place of the minimap: it comes in from the right in eight steps, and two steps after the darkness starts it leaves to the left (0x00265120, 0x002652C0; motions 5 and 6 at 0x00404ACC).</summary>
    /// <returns>How far it is moved, or nothing if it has gone.</returns>
    public int? Aside => Age < Slides ? Wide - Wide * Age / Slides : Age - Lasts - 2 is var gone && gone <= 0 ? 0 : gone < Slides ? -Wide * gone / Slides : null;
    private const int Slides = 8, Wide = 320;
    /// <summary>The lit squares, two opposite pairs going round the eight of the border: they advance every four steps (0x0039BF20).</summary>
    public (int Bright, int Soft)[] Lights { get { int n = (Age + 1) / 4 % 8; return new[] { (n, (n + 1) % 8), ((n + 4) % 8, (n + 5) % 8) }; } }
    /// <summary>The sounds and when they start: the first is the gesture, the others the sign, the grid and the card.</summary>
    internal static readonly (int At, int Sound)[] Sounds = { (2, 0x1000179), (45, 0x10001FD), (45, 0x1000202), (156, 0x1000201), (240, 0x10001FE) };
}

/// <summary>
/// What the scripts command: pictures, fades, the 3D scene, messages, voices, music, movies, and on the map Flynn, the camera and who appears. Here there is only the state, one
/// step at a time; whoever draws looks at it and answers the questions (is the scene ready? has the movie finished?). Every command carries the address
/// of the game's function. The commands it does not know do nothing and end up in <see cref="Unknown"/>.
/// </summary>
public sealed class EventStage : ICommands
{
    /// <summary>The handles of the pictures: in the game they are opaque numbers, what matters is that they are not small.</summary>
    private const int Handles = 0x200000;
    private readonly List<StagePicture?> _pictures = new();
    private readonly List<StageFigure?> _figures = new();
    private const int FigureHandles = 0x300000, CardHandles = 0x400000;
    private readonly List<CloseCard?> _cards = new();
    private float _lifts;
    /// <summary>At the next question B counts as the last entry (0x002118CC).</summary>
    private bool _backs;
    private bool _settled;

    public ISet<int> Flags { get; init; } = new FlagSet();
    public IEnumerable<StagePicture> Pictures => _pictures.OfType<StagePicture>();
    /// <summary>The curtain in front of everything: 0 is open. The message windows are above it.</summary>
    public float Curtain { get; private set; }
    public bool White { get; private set; }
    /// <summary>The fall among the clouds (event/oc).</summary>
    public bool Scene { get; private set; }
    public int Music { get; private set; }
    /// <summary>A command has changed the music: which one (0 none), in how many steps it rises and in how many the previous one goes down.</summary>
    public Action<int, int, int>? Tuned { get; set; }
    /// <summary>The music stops where it is (0DD), or that of the place comes back, resuming from there (0DE).</summary>
    public Action? Paused { get; set; }
    public Action? Resumed { get; set; }
    /// <summary>Where you are going you arrive in silence, until something happens over there (the third dream, e054_02).</summary>
    public bool Unsung { get; set; }
    /// <summary>In how many steps a piece of music goes away when another arrives (0x0032C94C) and when it is turned off (083).</summary>
    public const int MusicYields = 45, MusicEnds = 15;

    private const int CallOpens = 0x171, CallCloses = 0x172; // 0x001DFC54, 0x001DFD2C

    private bool Tune(int music, int rises, int falls)
    {
        Music = music;
        Tuned?.Invoke(music, Math.Max(0, rises), Math.Max(0, falls));
        return true;
    }
    public StageMessage? Message
    {
        get => _message;
        private set
        {
            _message = value;
            if (value == null) return;
            value.Lead = Leads;
            if (value.Lines.Where(v => v > 0).ToArray() is { Length: > 0 } voices) Foresees?.Invoke(voices);
        }
    }
    private StageMessage? _message;
    /// <summary>The voices about to be needed, all those of a text as soon as it opens: whoever plays them prepares them meanwhile.</summary>
    public Action<int[]>? Foresees { get; set; }
    /// <summary>
    /// Ours, not in the original: how many steps a sound takes to come out of the speakers. The voice is sent that much earlier, while the window is opening, and on turning the page the letters wait:
    /// this way they are heard and read together. Zero in comparisons.
    /// </summary>
    public int Leads { get; set; }
    public int? Movie { get; private set; }
    /// <summary>Which counter the door that started the script leads to (command 0DB).</summary>
    public int Booth { get; set; }
    /// <summary>Whose name is being asked: 0 the protagonist.</summary>
    public int? Naming { get; private set; }
    /// <summary>The last thing typed that is not Flynn's name: the terminal's, or a word somebody is waiting for.</summary>
    public string Typed { get; private set; } = "";
    public const int Compares = 0x084;
    /// <summary>What is being typed (0x002CDB6C).</summary>
    public const int NamesHero = 0, NamesTerminal = 1;
    /// <summary>The event and the procedure the script has asked for after itself.</summary>
    public NextEvent? Next { get; private set; }
    /// <summary>The map, the area and the landing, and the procedure to run as soon as you arrive.</summary>
    public (int Map, int Part, int Place)? Travel { get; private set; }
    public (int Event, string Procedure)? OnArrival { get; private set; }
    /// <summary>Books a story encounter (command 0C4): the next enemy touched, whoever it is, leads to that one.</summary>
    public Action<int>? Ambush { get; set; }
    /// <summary>That encounter is fought at once (0D6).</summary>
    public Action<int>? Duel { get; set; }
    /// <summary>The event to go on with once the battle is won, when the script says so together with the encounter (045).</summary>
    public Action<NextEvent?>? Sequel { get; set; }
    /// <summary>The companions following Flynn: 3 Jonathan, 4 Walter, 5 Isabeau. One of them comes into battle (078, 079).</summary>
    public List<int> Beside { get; init; } = new();
    /// <summary>The script has opened the field menu (0C5): it opens as soon as the script has finished. Whoever has the menu reads it.</summary>
    public bool Camps { get; set; }
    /// <summary>
    /// Flynn's token on the world map: how it is (0EC: 1 walks, 2 shrinks, 3 grows back, 4 not there), from where to where it flies (0E9, area and point;
    /// area 0 is where it is), whether it is still flying (0EA), and the area where it is set down (0EB).
    /// </summary>
    public Action<int>? Token { get; set; }
    public Action<(int Part, int Place), (int Part, int Place)>? Fly { get; set; }
    public Func<bool>? Flying { get; set; }
    public Action<int, int>? Land { get; set; }
    public List<int> Unknown { get; } = new();
    /// <summary>Warns of an unknown command: number, procedure and instruction. Even if it repeats.</summary>
    public Action<int, string, int>? Puzzled { get; set; }

    public IEnumerable<StageFigure> Figures => _figures.OfType<StageFigure>();
    /// <summary>From the band of a completed quest to the end of the tally everyone disappears, outright, and then comes back (063: 0x00221C60, 0x002D652C, and 0x00295780 for the talking demon).</summary>
    public bool Cleared => _closing == Closing.Pays;
    /// <summary>The figures that are visible.</summary>
    public IEnumerable<StageFigure> Shown => Cleared ? Array.Empty<StageFigure>() : Figures;
    /// <summary>The animation Flynn has to play and in how many steps it is reached; null when Flynn acts alone.</summary>
    public (int Number, float Blend)? Pose { get; private set; }
    /// <summary>The shot in progress: map/mNNN/camNNN_nn.bccam.</summary>
    public (int Map, int Shot)? Filmed { get; private set; }
    /// <summary>Where an event's still camera looks from, and in which direction in degrees. Flynn is then not visible.</summary>
    public (Vector3 From, float Facing)? View { get; private set; }
    /// <summary>Whoever talks to someone on the map looks them in the face: the game decides it, not the script.</summary>
    public void Regard((Vector3 From, float Facing) view) => View = view;
    public SmokeFade Smoke { get; private set; }
    /// <summary>A veil spread over the scene, separate from the curtain: true if it is white, null if there is none.</summary>
    public bool? Veil { get; private set; }
    public float VeilAlpha { get; private set; } = 1;
    /// <summary>The color of the veil, when it is not white or black (016).</summary>
    public (byte R, byte G, byte B)? VeilTint { get; private set; }
    /// <summary>The procedure that follows the next battle, said before starting it (0E0, 0x003240B4).</summary>
    private NextEvent? _ahead;
    /// <summary>A demon joins the party without negotiation (201, 0x0030ADE8).</summary>
    public Action<int>? Joins { get; set; }
    public StageChoice? Choice { get; private set; }
    /// <summary>The last answer given. After a question of the map the game looks at this, not at the script's result (0x00297674).</summary>
    public int Picked { get; private set; }
    public StageEngage? Engage { get; private set; }
    /// <summary>A demon is being talked to, to recruit it or to get something from it.</summary>
    public Negotiation? Parley { get; set; }
    /// <summary>Which way Flynn leans.</summary>
    public Func<int> Leaning { get; set; } = () => 0;
    /// <summary>In battle: what its scripts can ask in addition.</summary>
    public BattleCues? Battle { get; set; }
    /// <summary>The gauntlet scanning the place.</summary>
    public StageScan? Scan { get; private set; }
    /// <summary>The card of a quest, while it is being read.</summary>
    public QuestSheet? Sheet { get; private set; }
    /// <summary>A quest just completed.</summary>
    public QuestEnd? Ended { get; private set; }
    /// <summary>The script asks for the town: which screen, or null for the previous one (0F9, 0F8).</summary>
    public (int? Map, int How)? Town { get; private set; }
    /// <summary>The script asks for the tavern, or another place where quests are taken (059): which one, and whether you had already been there.</summary>
    public (int Hall, bool Back)? Hall { get; set; }
    /// <summary>The shop a script opens (0F7): the number, and whether it sells items.</summary>
    public (int Number, bool Goods)? Market { get; set; }
    /// <summary>The counter you are at.</summary>
    public Counter? Counter { get; set; }
    /// <summary>An event taking place in that establishment: it is seen behind (032, 033).</summary>
    public int? Inside { get; private set; }
    /// <summary>Who can be chosen when asked whom to talk to (0FE).</summary>
    public string[] Patrons { get; set; } = Array.Empty<string>();
    /// <summary>Whom you talked to last: the cursor goes back there (0x00222F38, kept by 0x0038516C).</summary>
    public int Met { get; set; }
    /// <summary>What is being delivered (0FD).</summary>
    public Handover? Handing { get; set; }
    /// <summary>The answer of a town script (0FA).</summary>
    public int? Reply { get; set; }
    /// <summary>The name plate of the money, or of an item, at the top right.</summary>
    public SideTag? Tag { get; private set; }
    /// <summary>The gauntlet is searching, or receiving something.</summary>
    public SearchWindow? Search { get; private set; }
    /// <summary>The backdrop of a town room: it is under the pictures, and scripts do not remove it.</summary>
    public int? Wall { get; private set; }
    /// <summary>The eyelids opening: null when they are not there.</summary>
    public Waking? Eyes { get; private set; }
    /// <summary>The stage of the close-ups, when a script opens it.</summary>
    public CloseStage? Close { get; private set; }
    /// <summary>The 28 shots of the close-ups.</summary>
    public IReadOnlyList<CloseCut> Cuts { get; set; } = Array.Empty<CloseCut>();
    public IReadOnlyList<int[]> SmokeTimes { get; set; } = Array.Empty<int[]>();

    /// <summary>How far the quests are, and what they ask for.</summary>
    public QuestLog Log { get; init; } = new();
    public IReadOnlyDictionary<int, Quest> Quests { get; set; } = new Dictionary<int, Quest>();
    /// <summary>The long text of a quest (event/quest/questNNN.mbm).</summary>
    public Func<Quest, DialoguePage?>? About { get; set; }
    /// <summary>The note for that point of its story: the sentence with that number, in the same file (0x002900B0).</summary>
    public Func<Quest, int, DialoguePage?>? Noted { get; set; }
    /// <summary>The task, when it has to be composed (<see cref="Quest.Phrase"/>).</summary>
    public Func<Quest, string?>? Asked { get; set; }
    /// <summary>The stock sentences of the quests (event/quest/QuestSys.mbm): 0 "has been accepted", with {0} in place of the name.</summary>
    public IReadOnlyDictionary<int, DialoguePage[]> Notices { get; set; } = new Dictionary<int, DialoguePage[]>();
    /// <summary>The items a quest can give at random.</summary>
    public IReadOnlyList<QuestLot> Lots { get; set; } = Array.Empty<QuestLot>();
    /// <summary>A quest paid: the items.</summary>
    public Action<QuestPaid>? Paid { get; set; }
    /// <summary>The results screen of a quest, once the band has passed: the host opens it, and the function it returns says when it has been closed.</summary>
    public Func<QuestPaid, Func<bool>>? Tally { get; set; }
    private QuestPaid? _due;
    private Func<bool>? _tallied;

    /// <summary>The texts of the event in progress.</summary>
    public IReadOnlyDictionary<int, DialoguePage[]> Lines { get; set; } = new Dictionary<int, DialoguePage[]>();
    /// <summary>Is the 3D scene ready? If nobody answers, yes.</summary>
    public Func<bool>? SceneReady { get; set; }
    /// <summary>Is the shot still in progress? If nobody answers, no.</summary>
    public Func<bool>? Filming { get; set; }
    /// <summary>Puts Flynn back on a landing.</summary>
    public Action<int, int, int>? Place { get; set; }
    /// <summary>A sound effect.</summary>
    public Action<int>? Sound { get; set; }
    /// <summary>A sound effect that the script can stop later: it says with which number to call it back.</summary>
    public Func<int, int>? Ring { get; set; }
    /// <summary>The Play Log counts: which one, by how much, and whether instead only the highest is kept.</summary>
    public Action<int, int, bool>? Deeds { get; set; }
    /// <summary>What Mido has to announce: the message, the race and the name. It is there only while Mido is talking.</summary>
    public Func<IEnumerable<(int Message, string Race, string Name)>>? News { get; set; }
    /// <summary>Stops an effect started by <see cref="Ring"/>.</summary>
    public Action<int>? Silence { get; set; }
    /// <summary>One of the six voices of the prologue: row of snd/voice_pan.tbl.</summary>
    public Action<int>? Speak { get; set; }
    /// <summary>The voice of a line, snd/voice/nnnnnn.bcwav, and its manner (<see cref="Burroughs.Formats.VoiceManner"/>).</summary>
    public Action<int, int>? Voice { get; set; }
    /// <summary>The voice is cut off: it happens on pressing A when the text is already all written (0x0010EDD4; the game does it if the first bit of the option is on, and by default it is).</summary>
    public Action? Hush { get; set; }
    /// <summary>Money received (207).</summary>
    public Action<int>? Earn { get; set; }
    /// <summary>How much money Flynn has (206).</summary>
    public Func<int>? Purse { get; set; }
    /// <summary>A random number from zero to the given one, inclusive (00B). If nobody answers, zero.</summary>
    public Func<int, int>? Dice { get; set; }
    /// <summary>For how many seconds the game has been played, and which difficulty (234, 262).</summary>
    public Func<int>? Played { get; set; }
    /// <summary>How much a shop gives for that thing: whoever buys in the street pays triple (272, 0x002466DC).</summary>
    public Func<int, int>? Selling { get; set; }
    /// <summary>For how many minutes of play that buyer wants nothing else (0ED), and whether they want some now (0EE).</summary>
    public Action<int, int>? Rest { get; set; }
    public Func<int, bool>? Rested { get; set; }
    /// <summary>A stat of Flynn, from 0 strength to 4 luck: whoever puts it to the test asks for it (258).</summary>
    public Func<int, int>? Stat { get; set; }
    public Func<int> Difficulty { get; set; } = () => 0;
    /// <summary>How much is owed to Charon (05C, 05D), and how much Charon would ask now (233).</summary>
    public Func<int>? Debt { get; set; }
    public Action<int>? Owe { get; set; }
    public Func<int>? Price { get; set; }
    /// <summary>How the defeat ends (232): one you go back, zero it is over.</summary>
    public int? Verdict { get; set; }
    /// <summary>The whole party rests (07B).</summary>
    public Action? Heal { get; set; }
    /// <summary>The map noises silenced by a script (0F3, 0x002FE9A8).</summary>
    public bool Hushed { get; private set; }
    /// <summary>An item and how many: if fewer than zero, they are taken away.</summary>
    public Action<int, int>? Give { get; set; }
    /// <summary>A demon joins because the story wants it; and whether one of ours is in shape (nothing: not there).</summary>
    public Action<int>? Recruit { get; set; }
    public Func<int, bool?>? Ready { get; set; }
    /// <summary>The story is over: back to the title.</summary>
    public bool Over { get; private set; }
    /// <summary>How much it costs to be healed in a bar; how much you lean once a side is chosen; the map of the Domains.</summary>
    private const int HealFee = 100, Sworn = 800, Domains = 24;
    /// <summary>How many of an item one has; whether a demon is with us; whether there is room for that many more.</summary>
    public Func<int, int>? Count { get; set; }
    public Func<int, bool>? Follows { get; set; }
    public Func<int, bool>? Room { get; set; }
    /// <summary>Flynn puts something on.</summary>
    public Action<int>? Dress { get; set; }
    /// <summary>The ground shakes: for how many steps and by how much.</summary>
    public Action<int, int>? Quake { get; set; }
    /// <summary>From here the picture on screen freezes and will dissolve into the battle (030).</summary>
    public Action<bool>? Weaves { get; set; }
    /// <summary>A passage that is known from now on: no more question mark (0x0027D67C).</summary>
    public Action<uint>? Acquaints { get; set; }
    /// <summary>The number the texts say (F878): set by whoever opens them, or by the script (042).</summary>
    public int Number { get; set; }
    /// <summary>The item a demon is bringing as a gift.</summary>
    public int Offering { get; set; }
    /// <summary>Flynn's disposition shifts, toward law or toward chaos (07D).</summary>
    public Action<int>? Lean { get; set; }

    public EventStage() { }
    /// <param name="white">Whether one arrives from a fade into white, as from the title.</param>
    public EventStage(bool white) => (White, Curtain) = (white, white ? 1 : 0);

    public void Press()
    {
        if (Engage is { } glove) { if (glove.Touch()) Sound?.Invoke(StageEngage.Touches); }
        else if (Sheet is { } sheet) sheet.Press();
        else if (Ended is { } ended) ended.Press();
        else if (Choice is { } choice) { if (choice.Take()) Hush?.Invoke(); } // 0x00114E0C
        else if (Message is { } m)
        {
            if (m.Waits && !m.Stays) Hush?.Invoke(); // on opening the answers the voice goes on: whoever answers stops it
            if (m.Press()) Say(m);
        }
    }

    /// <summary>B in front of a question: the last entry, if whoever asked it allows it. In front of the card with a new note it closes it, like A (0x00196B08).</summary>
    public void Back() { if (Sheet is { Leaves.Length: > 1 } sheet) sheet.Press(); else if (Choice?.Back() == true) Hush?.Invoke(); }

    /// <summary>Moves to the choice above or below.</summary>
    /// <returns>False if there is nothing to choose.</returns>
    public bool Move(int by)
    {
        return Choice?.Move(by) == true;
    }

    /// <summary>A town room: the backdrop and who is there, lit only whoever is about to be chosen; null removes it.</summary>
    public void Furnish(int? wall, IReadOnlyList<CityPerson[]> people, int chosen)
    {
        if (wall != Wall) _figures.Clear();
        Wall = wall;
        var here = people.SelectMany(p => p).OrderBy(p => p.Depth).ToArray();
        for (int i = 0; i < _figures.Count; i++) if (_figures[i] is { } f && !here.Any(p => p.Figure == f.Number)) _figures[i] = null;
        foreach (var p in here)
            if (!Figures.Any(f => f.Number == p.Figure)) _figures.Add(p.Bust ? new StageFigure(p.Figure, 2, FigureKind.Bust) : new StageFigure(p.Figure, p.Side, FigureKind.Standing));
        Favor(people, chosen);
    }

    /// <summary>A question of the town, which no script asks: the band at the bottom and the entries open together, and the texts appear whole at the end (seen in the original).</summary>
    public void Ask(string text, StageChoice choice)
    {
        Message = new StageMessage(new[] { new DialoguePage("", text, 0) }, narrates: true, stays: true);
        Message.Whole = true;
        Choice = choice;
    }
    /// <summary>Only one is lit, or all; with a place that does not exist, nobody.</summary>
    private void Favor(IReadOnlyList<CityPerson[]> people, int chosen)
    {
        foreach (var f in Figures) f.Speaks = chosen < 0 || chosen < people.Count && people[chosen].Any(p => p.Figure == f.Number);
    }

    /// <summary>A sentence said by whoever is at the counter: this too does not come from a script, but the texts are the game's.</summary>
    internal void Tell(DialoguePage[] pages, bool stays) => (Message, Choice) = (new StageMessage(pages, stays: stays), null);

    /// <summary>The entries to choose under a sentence already said.</summary>
    /// <param name="written">Whether the entries wait for the sentence to be finished.</param>
    internal void Propose(string[] options, int chosen = 0, bool written = false) => Choice = new StageChoice(options, written: written, chosen: chosen);

    internal void Put(StageMessage? message, StageChoice? choice) => (Message, Choice) = (message, choice);

    public void Settle() => (Message, Choice) = (null, null);
    /// <summary>Nobody says anything else: the window closes calmly.</summary>
    public void Dismiss() { Choice = null; if (Message is { } m) { m.Sent = true; m.Close(); } }
    /// <summary>A curtain dropped or raised from outside, between an event and the town.</summary>
    public void Cover(bool dark) => (White, Curtain, _lifts) = (false, dark ? 1 : 0, 0);
    /// <summary>Covered in white, as the battle had been left: if no script gives orders, it reopens by itself.</summary>
    public void Blanch() => (White, Curtain, _lifts) = (true, 1, 1 / 10f);
    public bool Blanched => White && Curtain >= 1;
    /// <summary>The music of where you are.</summary>
    public void Tune(int music) => Music = music;

    /// <summary>The script leads to a terminal (0x002F670C).</summary>
    public int? Terminal { get; private set; }
    public int? TakeTerminal() { var to = Terminal; Terminal = null; return to; }
    public (int? Map, int How)? TakeTown() { var to = Town; Town = null; return to; }
    public void MovieEnded() => Movie = null;
    public void Named(string? typed = null) => (Typed, Naming) = (typed ?? Typed, null);
    /// <summary>The executor takes the request and removes it.</summary>
    public NextEvent? TakeNext() { var next = Next; Next = null; return next; }
    public (int Map, int Part, int Place)? TakeTravel() { var to = Travel; Travel = null; return to; }
    public (int Event, string Procedure)? TakeArrival() { var on = OnArrival; OnArrival = null; return on; }

    /// <summary>
    /// Once a script is finished, even if another one follows, the game takes away everything it had put on stage (0x0019F608): the close-ups (0x002F5988), the figures and the
    /// pictures (0x002E1FB4), the veil (0x0031BFCC), the fall (0x0031ECB0), and closes the window (0x00289984). Only the curtain remains.
    /// </summary>
    public void Sweep()
    {
        _figures.Clear();
        _pictures.Clear();
        _cards.Clear();
        (Close, Veil, VeilTint, VeilAlpha, Scene) = (null, null, null, 1, false);
        Trembles.Start(0, 0);
        CloseTrembles.Start(0, 0);
        if (Message is { Gone: false } open) open.Close();
    }

    /// <summary>The event is over: back to walking, and the map reopens from black in ten steps (measured).</summary>
    public void Leave()
    {
        (Pose, Filmed, View, Smoke, Message, _settled, Seat) = (null, null, null, default, null, false, 0); // 0x002A7530: the window's tip goes back to the middle too
        _figures.Clear();
        _cards.Clear();
        (Eyes, Close, Veil, Choice, Engage, Tag, Sheet, Ended, Scan, Search) = (null, null, null, null, null, null, null, null, null, null);
        Trembles.Start(0, 0);
        CloseTrembles.Start(0, 0);
        if (Curtain > 0) _lifts = 1 / 10f;
    }

    /// <summary>Puts on stage a battle effect with its number, or with 0 removes them; says how many steps it lasts.</summary>
    public Func<int, int>? Flare { get; set; }
    private readonly List<int> _flares = new();

    /// <summary>How much pictures and figures shake, in pixels, and the plates of the close-ups.</summary>
    private readonly Random _whim = new();
    public SceneTremor Trembles { get; } = new(new Random());
    public SceneTremor CloseTrembles { get; } = new(new Random());

    /// <summary>The speed lines behind the figures (command 0A7, FILTER10), as long as they last.</summary>
    public ScreenFilter? Streaks { get; private set; }
    private int _linesLeft;
    private readonly Random _dice = new();
    private const float Flash = 0.8f;

    /// <summary>What goes on by itself, after the script.</summary>
    public void Tick()
    {
        for (int i = 0; i < _flares.Count; i++) if (_flares[i] > 0) _flares[i]--;
        Trembles.Tick();
        CloseTrembles.Tick();
        if (Streaks != null)
        {
            Streaks.Step();
            if (--_linesLeft <= 0 || Streaks.Over) Streaks = null;
        }
        foreach (var p in Pictures) p.Alpha = Math.Clamp(p.Alpha + p.Pace, 0, 1);
        foreach (var f in Figures) f.Tick();
        for (int i = 0; i < _figures.Count; i++) if (_figures[i] is { Leaves: true, Alpha: 0 }) _figures[i] = null;
        Close?.Tick();
        Battle?.Tick();
        if (Choice is not { Waits: true } || Message is not { Written: false }) Choice?.Tick();
        Engage?.Tick();
        if (Tag?.Tick() is > 0 and var clink) Sound?.Invoke(clink);
        if (Tag is { Gone: true }) Tag = null;
        Search?.Tick();
        if (Search is { Gone: true }) Search = null;
        Sheet?.Tick();
        if (Ended is { } ended)
        {
            ended.Tick();
            if (ended.Sound is not 0 and var sound) Sound?.Invoke(sound);
            if (ended.Sound == QuestEnd.Cheers) Tuned?.Invoke(QuestEnd.Fanfare, 0, MusicYields); // 0x0032C94C does not look at the 60 passed to it
        }
        if (_lifts > 0 && (Curtain = Math.Max(0, Curtain - _lifts)) == 0) _lifts = 0;
        if (Close is not { Flying: true } && Message is { } m && m.Advance()) Say(m);
        if (Message is { Sent: true, Gone: true }) Message = null;
    }

    /// <summary>A page begins: the voice, who is talking, the faces.</summary>
    private void Say(StageMessage m)
    {
        if (m.Page.Voice > 0) Voice?.Invoke(m.Page.Voice, m.Page.Manner);
        Turn(m);
    }

    /// <summary>Faces and lights change at once, even if the window is waiting for the end of a flight.</summary>
    private void Turn(StageMessage m)
    {
        foreach (var face in m.Page.Faces ?? Array.Empty<DialogueFace>())
        {
            if (Close?.Of(face.Person) is { } near) CloseStage.Face(near, face.Pose, face.Dress, face.Shade);
            else foreach (var f in Figures) if (f.Name == face.Person) f.Face(face.Pose);
        }
        if (m.Page.Person is { } lit) Light(lit == 0 ? null : lit); // even if a bust portrait is talking: whoever is behind goes dark, and stays dark (0x00118E3C; e695_03 in the original)
        if (Battle?.Speaker != null) { m.Tail = Middle; return; } // the demon stands in the middle
        if (m.Page.Person is { } who)
        {
            _points = who == 0 ? null : Close?.Of(who) is { } card ? Close.Side(card) : Figures.LastOrDefault(f => f.Name == who && (f.Alpha > 0 || f.Pace > 0))?.Tail ?? Nowhere;
        }
        m.Tail = (_points ?? (_barside && Seat == Rightmost ? 4 : Middle)) is not Nowhere and var way ? way : null;
    }

    private const int Middle = 5, Nowhere = 2, Rightmost = 6;
    /// <summary>
    /// Which way the window points, as the last text naming someone said (0x00108018): whoever is not in the scene removes it, whoever is 0 puts it back in the middle. It stays so for the later texts too,
    /// which name nobody; if nobody has said it, it is in the middle (0x001AA144), and in the Tokyo bars to the right for the last place (0x003823C8).
    /// </summary>
    private int? _points;
    private bool _barside;
    /// <summary>At what place the speaker sits in an establishment, from 1; 0 elsewhere.</summary>
    public int Seat { get => _seat; set => (_seat, _points) = (value, null); }
    private int _seat;

    /// <summary>The speaker stays lit and the others dark; with nothing they all light up: the narrator's texts said with 006 and 04E do so, and no others (0x00201040, 0x00220458).</summary>
    public void Light(int? who)
    {
        Close?.Light(who);
        foreach (var f in Figures) f.Speaks = who == null || f.Name == who;
    }

    private bool Talk(Script s, bool narrates, bool stays = false, bool explains = false, float shade = 0.53f, bool system = false, bool choir = false, bool held = false, bool lights = false)
    {
        if (s.Elapsed == 0)
        {
            bool open = Parley is { Keeps: true } && Message is { Gone: false, Narrates: false } && !narrates;
            Message = Pages(s.Int(0), system) is { Length: > 0 } pages ? new StageMessage(pages, narrates, stays, explains, open) { Shade = shade, Choir = choir ? Events.Choir.Of(Events.Choir.Voices(Battle?.Standing?.Invoke() ?? 100), _whim) : null } : null;
            if (narrates) { if (lights) Light(null); _points = null; } // 0x001ECBA4; not 021, 026 and 051
            if (Message is { } said) Turn(said);
        }
        if (Message is { Asked: true } || !held && Message is { Put: true }) return true;
        if (Message is { Gone: false }) return false;
        Message = null;
        return true;
    }

    /// <summary>Mido's news, one window after another.</summary>
    private bool Announce(Script s)
    {
        if (s.Elapsed == 0)
        {
            var pages = (News?.Invoke() ?? Array.Empty<(int, string, string)>())
                .SelectMany(n => (Lines.GetValueOrDefault(n.Message) ?? Array.Empty<DialoguePage>()).Select(p => p.Put("{race}", n.Race).Put("{name}", n.Name))).ToArray();
            Message = pages.Length > 0 ? new StageMessage(pages, narrates: false) : null;
            if (Message is { } said) Turn(said);
        }
        if (Message is { Gone: false }) return false;
        Message = null;
        return true;
    }

    /// <summary>In a negotiation the texts are the demon's, or the game's narrating, and contain names and figures of the moment.</summary>
    private DialoguePage[]? Pages(int number, bool system) => Parley != null ? Parley.Line(number, system)
        : Lines.GetValueOrDefault(number)?.Select(p => p.Put("{number}", $"{Number}").Put("{typed}", Typed)).Select(p => Handing == null ? p.Put("{many}", $"{Number}") : p).ToArray(); // the price of the healing; in a delivery it is how many are given

    /// <summary>The commands of someone talking with a demon; nothing if the command works as usual.</summary>
    private bool? Bargain(int command, Script s)
    {
        if (Parley is not { } parley) return null;
        switch (command)
        {
            case 0x003 or 0x123: return Talk(s, narrates: false, stays: parley.Keeps, choir: command == 0x123);
            case 0x143 or 0x144: return Talk(s, narrates: true, system: true); // 0x002E4250, 0x00211824
            case 0x149: return Choose(s, system: true); // 0x002CD754
            default: return parley.Run(command, s, Flags);
        }
    }

    /// <summary>The quest starts, and the narrator says so (0x00222F4C).</summary>
    private bool Accept(Script s) => Announce(s, 0, () => { if (Quests.GetValueOrDefault(s.Int(0)) is { } begun) Log.Begin(begun); else Log.Begin(s.Int(0)); });

    /// <summary>What has happened to a quest, written in a window.</summary>
    private bool Announce(Script s, int notice, Action happens)
    {
        if (s.Elapsed == 0)
        {
            happens();
            string name = Quests.GetValueOrDefault(s.Int(0))?.Name ?? "";
            Message = Notices.TryGetValue(notice, out var pages) ? new StageMessage(pages.Select(p => p.Put("{0}", name)).ToArray(), narrates: true) : null;
        }
        if (Message is { Gone: false }) return false;
        Message = null;
        return true;
    }

    private bool Examine(Script s)
    {
        if (s.Elapsed == 1) Straightens?.Invoke();
        bool done = Examine(s.Elapsed, s.Int(0) == 1);
        if (done) Surveys?.Invoke();
        return done;
    }

    /// <summary>The place you are in now is known (0E7, 0x001BD774).</summary>
    public Action? Surveys { get; set; }

    /// <summary>A script has asked for the scan: whoever is out of place goes back to it, at step 1 (0x001BD5F4).</summary>
    public Action? Straightens { get; set; }

    /// <summary>The scan, one step at a time, without a script too: on arriving at certain places the game does it by itself (state 0x41 of 0x001B7E78).</summary>
    /// <param name="dark">0E7 with 1: at the end the screen stays black, and the script gives the light back (0x00272E6C). Compared with the original in e070_01.</param>
    /// <returns>Whether it is over.</returns>
    public bool Examine(int step, bool dark = false)
    {
        if ((step -= StageScan.Waits) < 0) return false;
        if (step == 0) (Scan, Pose) = (new StageScan(), (StageScan.Pose, 0));
        if (Scan is { } scan)
        {
            scan.Age = step;
            foreach (var (at, sound) in StageScan.Sounds) if (at == step) Sound?.Invoke(sound);
            if (step >= StageScan.Lasts) (White, _lifts, Curtain) = (false, 0, Math.Min(1, (step - StageScan.Lasts) / (float)StageScan.Darkens));
            if (step >= StageScan.Lasts + StageScan.Darkens + StageScan.Black) (Scan, Pose, _lifts) = (null, null, dark ? 0 : 1 / 10f);
        }
        return step >= StageScan.Lasts + StageScan.Darkens + StageScan.Rests;
    }

    private bool Present(Script s, bool news = false)
    {
        if (s.Elapsed == 0) Show(s.Int(0), news);
        if (Sheet is { Over: false }) return false;
        Sheet = null;
        return true;
    }

    /// <summary>The card of a quest.</summary>
    /// <param name="news">It goes forward: it opens on the new note.</param>
    public void Show(int number, bool news = false) => Sheet = Quests.GetValueOrDefault(number) is { } quest
        ? new QuestSheet(quest, About?.Invoke(quest) ?? new DialoguePage("", "", 0), Asked?.Invoke(quest) ?? quest.Task, quest.Pay(Log.Is(quest.Number, Done)), Log.Leaves(quest), news ? QuestLeaf.Note : QuestLeaf.Info,
            leaf => leaf == QuestLeaf.Note ? Noted?.Invoke(quest, Log.StepOf(quest.Number)) : Counted?.Invoke(quest)) : null;
    /// <summary>How much one has of what a quest asks for: the Brief tab.</summary>
    public Func<Quest, DialoguePage?>? Counted { get; set; }
    /// <summary>L and R in front of a card: the tab next to it.</summary>
    public bool Leaf(int by) => Sheet?.Turn(by) == true;

    /// <summary>The name of an item, of a demon and of Flynn; a demon leaving the party, and whether it has got lost.</summary>
    public Func<int, string>? ThingOf { get; set; }
    public Func<int, string>? DemonOf { get; set; }
    public Func<string>? HeroOf { get; set; }
    public Action<int>? Release { get; set; }
    public Func<int, bool>? Astray { get; set; }

    /// <summary>Whether everything for a quest is there (0x00251100): for one that does not exist, no.</summary>
    public bool Fulfilled(int number) => Quests.GetValueOrDefault(number) is { } quest && Log.Fulfills(quest, n => Count?.Invoke(n) ?? 0, Follows);

    /// <summary>Delivers what a quest asks for: the items are taken away, the demons leave us (0x002140F4).</summary>
    public void Yield(Quest quest)
    {
        foreach (var (what, number, many) in quest.Needs)
            if (what == QuestNeed.Item) Give?.Invoke(number, -many); else if (what == QuestNeed.Foe) Release?.Invoke(number);
    }

    /// <summary>The entry chosen last time at this counter: the cursor starts again from there.</summary>
    public int Recalled { get; set; }
    /// <summary>A mark of the minimap is uncovered: which floor, and which number.</summary>
    public Action<int, int>? Charts { get; set; }

    /// <summary>
    /// Who talks when Flynn wakes up (06B, 0x002F6038): at random one of those walking alongside, or Burroughs, who is 2 and has two chances. With someone to bring to safety
    /// it is always Burroughs.
    /// </summary>
    private int Waker()
    {
        const int burroughs = 2;
        if (Log.Escorted != null || Beside.Count == 0) return burroughs;
        int roll = Dice?.Invoke(Beside.Count + 1) ?? Beside.Count;
        return roll < Beside.Count ? Beside[roll] : burroughs;
    }

    /// <summary>The quest taken is dropped, and it is said (067, 0x00223090).</summary>
    private bool GiveUp(Script s)
    {
        const int abandoned = 2;
        if (s.Elapsed == 0)
        {
            if (Log.Active == 0) return true;
            Notify(abandoned, Quests.GetValueOrDefault(Log.Active)?.Name);
        }
        if (Message is { Gone: false }) return false;
        Message = null;
        Log.Abandon();
        return true;
    }

    /// <summary>Where command 063 is: the states of the original, with how many things have already been given and which quests are discarded.</summary>
    private enum Closing { Asks, Answers, Cancels, Delivers, Pays, Discards }
    private Closing _closing;
    private int _handed;
    private Queue<int> _discards = new();

    /// <summary>
    /// A quest closing (063, 0x00213B24). If something is missing it answers 0 and stays open. A delivery made to someone, or whoever was being accompanied, is given one thing at a
    /// time, asking: saying no answers 2. Then the reward, and it answers 1; if it was the one taken, whoever follows another path of it is lost.
    /// </summary>
    private bool Conclude(Script s)
    {
        const int cancelled = 12, discarded = 16, one = 58, all = 59;
        int number = s.Int(0);
        var quest = Quests.GetValueOrDefault(number);
        if (s.Elapsed == 0)
        {
            if (quest == null || !Fulfilled(number)) { s.Answer(0); return true; }
            (_handed, _discards) = (0, new());
            if (quest.Kind is QuestKind.Delivery or QuestKind.Transport) Request(quest); else Settled(number);
        }
        switch (_closing)
        {
            case Closing.Asks when Message is null or { Asked: true }:
                Offer(Notices.GetValueOrDefault((int)QuestTalk.YesNo)?.SelectMany(p => p.Text.Split('\n')).ToArray() ?? Array.Empty<string>());
                _closing = Closing.Answers;
                break;
            case Closing.Answers when Choice is null or { Shut: true }:
                bool gives = Choice is not { Chosen: > 0 };
                Settle();
                if (!gives) { Notify(cancelled); _closing = Closing.Cancels; }
                else if (quest!.Kind == QuestKind.Transport) Settled(number);
                else if (++_handed < quest.Needs.Length) Request(quest);
                else
                {
                    Yield(quest);
                    Notify(_handed > 1 ? all : one, who: HeroOf?.Invoke());
                    _closing = Closing.Delivers;
                }
                break;
            case Closing.Cancels when Message is null or { Gone: true }: Message = null; s.Answer(2); return true;
            case Closing.Delivers when Message is null or { Gone: true }: Message = null; Settled(number); break;
            case Closing.Pays:
                bool taken = Log.Active == number;
                if (!Rewarded(number)) break;
                if (taken) _discards = new(Quests.Values.Where(q => q.Terms.Rivals.Contains(number) && Log.Is(q.Number, 0)).Select(q => q.Number).OrderBy(n => n));
                _closing = Closing.Discards;
                break;
        }
        if (_closing != Closing.Discards || Message is { Gone: false }) return false;
        Message = null;
        if (_discards.TryDequeue(out int lost)) { Notify(discarded, Quests[lost].Name); Log.Discard(lost); return false; }
        s.Answer(1);
        return true;
    }

    private void Settled(int number) { Reward(number); _closing = Closing.Pays; }

    /// <summary>The question about one of the things to give (0x00213E8C): "Hand over", with the number if there is more than one; of someone accompanied or of a demon, the name.</summary>
    private void Request(Quest quest)
    {
        const int single = 8, several = 9, demon = 10;
        _closing = Closing.Asks;
        if (quest.Kind == QuestKind.Transport) { Notify(single, DemonOf?.Invoke(Log.Escorted?.Demon ?? 0), stays: true); return; }
        if (quest.Needs.Length == 0) { Message = null; return; }
        var (what, number, many) = quest.Needs[_handed];
        if (what == QuestNeed.Item) Notify(many == 1 ? single : several, ThingOf?.Invoke(number), many, stays: true);
        else Notify(demon, DemonOf?.Invoke(number), stays: true);
    }

    private void Notify(int notice, string? what = null, int many = 1, string? who = null, bool stays = false)
    {
        Message = Notices.TryGetValue(notice, out var pages)
            ? new StageMessage(pages.Select(p => p.Put("{0}", what ?? "").Put("{what}", what ?? "").Put("{many}", $"{many}").Put("{who}", who ?? "")).ToArray(), narrates: true, stays: stays) : null;
        if (Message is { } said) Turn(said);
    }

    /// <summary>The band of a completed quest, and then the tally. <see cref="Rewarded"/> is asked until it says yes.</summary>
    public void Reward(int number) => (Ended, _tallied, _due) = (Quests.GetValueOrDefault(number) is { } quest ? new QuestEnd(quest) : null, null, null);

    /// <summary>Two of the questions of 064: whether it is done, and whether everything it asks for is there (0x0029923C).</summary>
    private const int Done = 3, All = 5;

    /// <summary>The reward is decided before marking the quest as done (0x00213D48, then 0x00214388), and it is drawn at random only once.</summary>
    private QuestPaid Due(Quest quest)
    {
        var pay = quest.Pay(Log.Is(quest.Number, Done));
        return new QuestPaid(quest, pay, pay.Goods(Lots, n => Dice?.Invoke(n) ?? 0));
    }

    public bool Rewarded(int number)
    {
        if (Ended is { Gone: false }) return false;
        if (Ended is { } end)
        {
            _due ??= Due(end.Quest);
            if (!(_tallied ??= Tally?.Invoke(_due) ?? (() => true))()) return false;
            Earn?.Invoke(_due.Pay.Macca);
            Paid?.Invoke(_due);
        }
        if (Quests.GetValueOrDefault(number) is { } over) Log.End(over); else Log.End(number);
        Ended = null;
        return true;
    }

    /// <summary>A question already written and its answers; whoever asked it makes the choice themselves.</summary>
    private bool Offer(string[] options, int chosen = 0)
    {
        if (options.Length > 0) Choice = new StageChoice(options, backs: true, chosen: chosen); // 0x00201CB4
        return true;
    }

    private string[] Options(int line) => Lines.GetValueOrDefault(line) is { } pages ? pages.SelectMany(p => p.Text.Split('\n')).Where(o => o.Trim() != "").ToArray() : Array.Empty<string>();

    /// <summary>
    /// The delivery, one thing at a time (0x00201998): what they were looking for, which item and how many or which demon with "Deliver" and "Cancel", and the thanks. A demon
    /// that has got lost cannot be given: they say so, and it ends there.
    /// </summary>
    private bool Deliver()
    {
        const int looks = 101, named = 102, demon = 103, thanks = 105, farewell = 106, lost = 110, choice = 100;
        if (Handing is not { Given: null } hand) return true;
        if (hand.At >= hand.Items.Length) { hand.Given = true; return true; }
        void Speak(int line, bool stays = false)
        {
            var (name, many) = (hand.Items[hand.At].Name, hand.Items[hand.At].Many);
            Message = Lines.TryGetValue(line, out var pages)
                ? new StageMessage(pages.Select(p => p.Put("{item}", name).Put("{many}", $"{many}")).ToArray(), stays: stays) : null;
            if (Message is { } said) Turn(said);
        }
        switch (hand.Turn)
        {
            case 0: Speak(looks); hand.Turn++; break;
            case 1 when Message is null or { Gone: true } && hand.Items[hand.At].Lost: Speak(lost); hand.Turn = 5; break;
            case 1 when Message is null or { Gone: true }: Speak(hand.Items[hand.At].Demon ? demon : named, stays: true); hand.Turn++; break;
            case 2 when Message is null or { Asked: true }:
                Offer(Options(choice));
                if (!hand.Items[hand.At].Demon) Tag = new(hand.Items[hand.At].Number, hand.Items[hand.At].Held); // 0x00201DFC
                hand.Turn++;
                break;
            case 3 when Choice is null or { Shut: true }:
                bool gives = Choice is not { Chosen: > 0 };
                Tag = null; // it stays still while the window leaves, then vanishes all at once (measured in the original)
                Settle();
                if (!gives) { hand.Given = false; return true; }
                Speak(hand.Items[hand.At].Demon ? farewell : thanks);
                hand.Turn++;
                break;
            case 4 when Message is null or { Gone: true }: Message = null; (hand.At, hand.Turn) = (hand.At + 1, 0); break;
            case 5 when Message is null or { Gone: true }: Message = null; hand.Given = false; return true;
        }
        return false;
    }

    private bool _put;
    /// <summary>The question stays open until it is answered, then they close together.</summary>
    private bool Choose(Script s, bool system = false)
    {
        if (s.Elapsed == 0) _put = false;
        if (!_put)
        {
            if (Message is { Stays: true, Asked: false, Leaving: false }) return false; // the answers open with A (0x001150D4)
            _put = true;
            var options = Pages(s.Int(0), system) is { } pages ? pages.SelectMany(p => p.Text.Split('\n')).Where(o => o.Trim() != "").ToArray() : Array.Empty<string>();
            if (options.Length == 0) { s.Answer(0); return true; }
            Choice = new StageChoice(options, _backs, pauses: true);
            _backs = false;
        }
        if (Choice is { Taken: true } made)
        {
            if (Parley is not { Keeps: true }) Message?.Close(); // the sentence closes while the window leaves
            if (!made.Shut) return false;
            s.Answer(Picked = made.Chosen);
            Choice = null;
            if (Parley is { Keeps: true }) return true;
        }
        if (Choice != null || Message is { Gone: false }) return false;
        Message = null;
        return true;
    }

    private bool Draw(Script s, bool closes)
    {
        const int lasts = 10;
        (Veil, VeilTint, VeilAlpha) = (s.Int(0) != 0, null, Math.Min(1, s.Elapsed / (float)lasts));
        if (!closes) VeilAlpha = 1 - VeilAlpha;
        if (s.Elapsed < lasts) return false;
        if (!closes) (Veil, VeilAlpha) = (null, 1);
        return true;
    }

    private CloseCard? Card(int handle) => handle - CardHandles is >= 0 and var i && i < _cards.Count ? _cards[i] : null;

    private bool Bring(Script s, CloseCard card)
    {
        _cards.Add(card);
        s.Answer(CardHandles + _cards.Count - 1);
        return true;
    }

    private bool Drop(int handle)
    {
        if (Card(handle) is not { } card) return true;
        Close?.Remove(card);
        _cards[handle - CardHandles] = null;
        return true;
    }

    /// <param name="side">Bust portraits always come in from the same side: their second number is the face (0x001ED280).</param>
    private bool Enlist(Script s, FigureKind kind, int? side = null, bool demon = false)
    {
        _figures.Add(new StageFigure(s.Int(0), side ?? s.Int(1), kind, kind == FigureKind.Bust ? s.Int(1) : 1) { Demon = demon });
        s.Answer(FigureHandles + _figures.Count - 1);
        return true;
    }

    /// <summary>A fade asked from outside: in n steps, or at once.</summary>
    private static (float Alpha, float Pace) Fade(int steps, bool comes) =>
        steps == 0 ? (comes ? 1 : 0, 0) : (comes ? 0 : 1, (comes ? 1f : -1f) / steps);

    private StagePicture? Picture(int handle) => handle - Handles is >= 0 and var i && i < _pictures.Count ? _pictures[i] : null;

    private StageFigure? Figure(int handle) => handle - FigureHandles is >= 0 and var i && i < _figures.Count ? _figures[i] : null;

    private bool Whiten(Script s, bool closes)
    {
        int steps = s.Int(0);
        (White, _lifts) = (true, 0);
        float share = steps <= 0 ? 1 : Math.Min(1, s.Elapsed / (float)steps);
        Curtain = closes ? share : 1 - share;
        return closes ? s.Elapsed > steps : s.Elapsed >= steps;
    }

    private bool Smother(Script s)
    {
        if (s.Int(0) is not (>= 0 and var row) || row >= SmokeTimes.Count) return true;
        bool closes = s.Int(1) != 0;
        var times = SmokeTimes[row];
        if (!closes || s.Elapsed == 0) (Curtain, _lifts) = (0, 0);
        Smoke = SmokeFade.At(times, closes, s.Elapsed);
        int lasts = closes ? 50 + times[2] - times[3] : times[0];
        if (s.Elapsed <= lasts) return false;
        Smoke = default;
        if (closes) (White, Curtain) = (true, 1);
        return true;
    }

    /// <summary>
    /// Where you find yourself after a fight wanted by a script started from a point of the map: in front of that point in any case (0D0, 0x002EB59C),
    /// or only if you did not win (0D6 and 0CF, 0x002EB634). The other two commands do not touch the place. 0x001B8260 puts you back.
    /// </summary>
    public enum Footing { Here, Outside, OutsideUnlessWon }

    public Footing After { get; private set; }

    private void Defy(int command, int encounter)
    {
        After = command switch { 0x0D0 => Footing.Outside, 0x0D6 or 0x0CF => Footing.OutsideUnlessWon, _ => Footing.Here };
        Duel?.Invoke(encounter);
    }

    /// <summary>A fade. In the game brightening lasts n steps, closing n + 1: measured.</summary>
    private bool Shade(Script s, bool closes)
    {
        int steps = s.Int(1);
        White = s.Int(0) == 1;
        _lifts = 0;
        float share = steps <= 0 ? 1 : Math.Min(1, s.Elapsed / (float)steps);
        Curtain = closes ? share : 1 - share;
        return closes ? s.Elapsed > steps : s.Elapsed >= steps;
    }

    /// <summary>The commands of the name plate, the same in events and negotiations; nothing if there is also something else to do.</summary>
    private bool? Tagged(int command, Script s)
    {
        int Macca() => Parley?.World.Macca ?? Purse?.Invoke() ?? 0;
        switch (command)
        {
            case 0x017 or 0x01C: Tag = new(null, Macca(), s.Int(0)); return true; // 0x00310794, 0x00321D8C: with what is coming in or going out
            case 0x208: Tag = new(null, Macca()); return true; // 0x002E4238
            case 0x20E: Tag = new(s.Int(0), Parley?.World.Count(s.Int(0)) ?? Count?.Invoke(s.Int(0)) ?? 0); return true; // 0x002DC04C
            // With a second line still to be paid 209 waits for the name plate to have left (0x0029CEE4, type 0xB; 5 steps in the original, 60 times out of 60), 20F never.
            case 0x209 or 0x20F: Tag?.Leave(); return command == 0x20F || Tag is not { Total: not (null or 0) }; // 0x002F1430, 0x002E4234
            case 0x20B or 0x210: return Tag is not { Busy: true }; // 0x0030B96C, 0x002ED3E0
            case 0x207: if (Tag is { Item: null } purse) purse.Run(s.Int(0)); return null; // 0x002E3A58
            case 0x20D: // 0x002DB9D0
                if (Tag is not { Item: not null } bag) return null;
                Sound?.Invoke(SideTag.Goods);
                bag.Run(s.Int(1));
                return null;
            default: return null;
        }
    }

    public bool Run(int command, Script s)
    {
        if (Tagged(command, s) is { } tagged) return tagged;
        if (Bargain(command, s) is { } settled) return settled;
        switch (command)
        {
            case 0x000: s.Answer(Flags.Contains(s.Int(0)) ? 1 : 0); return true;
            case 0x001: Flags.Add(s.Int(0)); return true;
            case 0x002: Flags.Remove(s.Int(0)); return true;
            // A horde talking in chorus: in the story battles (0x0030B828) and in LegionScr, where the table gives the sentence (0x002F7C64).
            case 0x003 or 0x235 or 0x25B: return Talk(s, narrates: false, choir: command != 0x003);
            case 0x004: return Talk(s, narrates: false, stays: true); // 0x001DC808
            case 0x041: // 0x002ED50C: the window closes, and it waits until it is gone
                if (Message is not { Gone: false } open) { Message = null; return true; }
                open.Close();
                return false;
            case 0x04F when News != null: return true; // the row of the page is written by the page
            case 0x04F: return Talk(s, narrates: false, stays: true, held: true); // 0x002ED47C: the question is asked by the caller
            case 0x071: s.Answer(Offering); return true; // 0x003237A0
            case 0x020: _backs = true; return Talk(s, narrates: false, stays: true); // 0x002118A0: like 004, but B answers the question
            case 0x005: return Choose(s); // 0x001DC7B4
            case 0x006 or 0x026: return Talk(s, narrates: true, lights: command == 0x006); // 0x001ECBA4, 0x001ECA84
            case 0x27A or 0x27B: // 0x002D7AE4, 0x00309FDC: like 003 and 004, in the bars
                _barside = true;
                bool said = Talk(s, narrates: false, stays: command == 0x27B);
                _barside = false;
                return said;
            case 0x207: Earn?.Invoke(s.Int(0)); return true; // 0x002E3A64
            case 0x206: s.Answer(Purse?.Invoke() ?? 0); return true;
            case 0x00B: s.Answer(Dice?.Invoke(s.Int(0)) ?? 0); return true; // 0x001B4B98
            case 0x042: if (s.Int(0) == 24) Number = s.Int(1); return true; // 0x00211934: the others are names, and the battle knows them
            case 0x05C: s.Answer(Debt?.Invoke() ?? 0); return true;
            case 0x05D: Owe?.Invoke(s.Int(0)); return true;
            case 0x233: // 0x00318A14: the price becomes a debt at once
                int price = Price?.Invoke() ?? 1;
                Owe?.Invoke(price);
                s.Answer(price);
                return true;
            case 0x232: Verdict = s.Int(0); return true; // 0x00312BD8
            case 0x234: s.Answer(Played?.Invoke() >= Charon.LongPlay ? 1 : 0); return true;
            case 0x262: s.Answer(Difficulty()); return true;
            case 0x141: s.Answer(s.Int(1) <= s.Int(0) && s.Int(0) <= s.Int(2) ? 1 : 0); return true; // 0x002DBFA8
            case 0x019: s.Answer(0); return true; // the 3DS Play Coins: there are none here, so one pays in Macca
            case 0x07B: Heal?.Invoke(); return true; // 0x002D88A0
            case 0x06B: s.Answer(Waker()); return true;
            case 0x022: // 0x001C2980
                if (Search == null) Sound?.Invoke(SearchWindow.Opens);
                Search ??= new(s.Int(0));
                return true;
            case 0x023: // 0x002008B4: waits for it to have left
                if (Search == null) return true;
                if (s.Elapsed == 0) Sound?.Invoke(SearchWindow.Closes);
                Search.Dismiss();
                return false;
            // Sounds and counts of the defeat (22F, 230, 269, 06E).
            case 0x22F or 0x230 or 0x269: return true;
            case 0x0F3: Hushed = s.Int(0) != 0; return true;
            case 0x20C: s.Answer(Count?.Invoke(s.Int(0)) ?? 0); return true; // 0x002DBFE8
            case 0x200: s.Answer(Follows?.Invoke(s.Int(0)) == true ? 1 : 0); return true; // 0x0030B578
            case 0x1FF: s.Answer(Room?.Invoke(s.Int(0)) != false ? 1 : 0); return true; // 0x002FFF90
            case 0x05F: Recruit?.Invoke(s.Int(0)); return true; // 0x002CD6BC
            case 0x035: s.Answer(Ready?.Invoke(s.Int(0)) switch { null => -1, true => 0, false => 1 }); return true; // 0x0022100C
            case 0x0FC: s.Answer(HealFee); return true; // 0x002E2900
            case 0x01D: Over = true; return true; // 0x002CD85C: the end, with the credits
            case 0x0CD: Travel = (Domains, s.Int(0), 0); return true; // 0x002EEE5C: into a Domain
            case 0x0F4: if (s.Int(0) == 0x164F) Travel = (101, 5, 0); return true; // 0x002CDA4C: the only number it knows leads to Tokyo, in front of map 17
            // The battle effects (`EffectProcess`): their bank, the file EV_NNN, put on stage, waited for and removed.
            case 0x0BB or 0x0BF: return true; // 0x002D874C, 0x002FE158: here there is nothing to prepare or to wait for to load
            case 0x081: s.Answer(s.Int(0)); return true; // 0x002F5EC8
            case 0x0BD: _flares.Add(Flare?.Invoke(s.Int(0)) ?? 0); s.Answer(_flares.Count); return true; // 0x0031C00C
            case 0x0BE: return _flares.ElementAtOrDefault(s.Int(0) - 1) <= 0; // 0x00324010
            case 0x0BC: _flares.Clear(); Flare?.Invoke(0); return true; // 0x00221E60
            case 0x05B: Dress?.Invoke(s.Int(0)); return true; // 0x001ED3B0
            case 0x055: Terminal = s.Int(0); return true; // 0x002F670C
            // 0x002231FC and 0x0031C418: goes forward (0x00349310, 0x00349348), and the card is shown until it is closed.
            case 0x06A or 0x276:
                if (s.Elapsed == 0) Log.Advance(s.Int(0), command == 0x276 ? s.Int(1) : null);
                return Present(s, news: true);
            case 0x0DB: s.Answer(Booth); return true; // the counter of the armory whose door has been opened
            case 0x0DC: Market = (s.Int(0), false); return true;
            case 0x0F1: return true; // 0x0030A868
            case Compares: s.Answer(string.Equals(Typed, s.Text(0), StringComparison.Ordinal) ? 1 : 0); return true; // 0x002CD6E4
            case 0x0EF: Quake?.Invoke(s.Int(0), s.Int(1)); return true; // 0x00222894, 0x00287C44
            case 0x080: Trembles.Start(s.Int(0) switch { 0 => 2, 1 => 4, _ => 6 }, s.Int(1)); return true; // 0x0018BF54
            case 0x092: CloseTrembles.Start(s.Int(0) switch { 0 => 0.5f, 1 => 1, _ => 3 }, s.Int(1)); return true; // 0x002220A8
            case 0x0F0: Music = 0; Resumed?.Invoke(); return true; // 0x002FE8E4: the music of the place comes back (0x0027D35C), or that of the world map (0x00266C58)
            case 0x0F2: return true; // 0x002FB1F8: rebuilds the walls of the area according to the flags: here Field.Lay, when they change
            case 0x09D or 0x27C: // who comes forward, and in the second one with which face the new one comes in
                if (Card(s.Int(0)) is { } behind && Card(s.Int(1)) is { } ahead) Close?.Swap(behind, ahead, command == 0x09D ? null : (s.Int(2), s.Int(3), s.Int(4)));
                return true;
            case 0x090: Close?.Vacate(); return true;
            case 0x01B: // 0x001ED32C: a white flash under the messages, up to eight tenths; from the ninth step it goes, and twenty-one steps are waited
                (Veil, VeilTint, VeilAlpha) = (true, null, s.Elapsed < 9 ? Flash * s.Elapsed / 10f : Math.Max(0, Flash * (1 - (s.Elapsed - 9) / 12f)));
                if (s.Elapsed < 21) return false;
                (Veil, VeilAlpha) = (null, 1);
                return true;
            case 0x0A7: (Streaks, _linesLeft) = (new ScreenFilter(10, _dice), s.Int(0)); return true; // 0x002FE1B4
            case 0x20D: Give?.Invoke(s.Int(0), s.Int(1)); return true; // 0x002DB9D0
            case 0x021: _backs = true; return Talk(s, narrates: true, stays: true); // 0x00221168
            case 0x051: return Talk(s, narrates: true, stays: true); // 0x001ECB34
            case 0x038: if (int.TryParse(s.Text(1), out int spoken)) Voice?.Invoke(spoken, s.Int(0)); return true; // 0x001ED4D4: a voice by name
            case 0x007 or 0x053: return Shade(s, closes: true); // 0x002C9C58 the top screen; 007 both
            case 0x008 or 0x052: return Shade(s, closes: false); // 0x0021E8F0
            case 0x00C: return s.Elapsed >= s.Int(0);
            case 0x024: return Smother(s); // 0x002CF0A0
            case 0x025: // 0x0020087C
                if (s.Elapsed == 0) (Curtain, _lifts) = (0, 0);
                Eyes = Waking.At(s.Elapsed);
                if (s.Elapsed <= Waking.Lasts) return false;
                Eyes = null;
                return true;
            case 0x03B: return Tune(s.Int(0), s.Int(1), MusicYields); // 0x001DCFBC
            case 0x03C: return Music != s.Int(0) || Tune(0, 0, s.Int(1)); // 0x001DD008
            case 0x03E: if (Ring is { } ring) s.Answer(ring(s.Int(0))); else Sound?.Invoke(s.Int(0)); return true; // 0x001AB860
            case 0x03F: Silence?.Invoke(s.Int(0)); return true; // 0x001AB87C
            case 0x0FB: return Announce(s); // 0x0031172C
            case 0x06E: Deeds?.Invoke(s.Int(0), s.Int(1), false); return true; // 0x00202050
            case 0x06F: Deeds?.Invoke(s.Int(0), s.Int(1), true); return true; // 0x002CDDD8
            case 0x03D: return Tune(s.Int(0), s.Int(1), MusicYields); // 0x00211E90: like 03B, on a volume of its own that does not matter here
            case 0x046 or 0x047: return Draw(s, closes: command == 0x047); // 0x001ED46C and its opposite
            case 0x048: (Veil, VeilTint, VeilAlpha) = (s.Int(0) != 0, null, 1); return true; // 0x002D886C
            case 0x049: (White, Curtain, _lifts) = (s.Int(0) == 1, 1, 1f / Math.Max(1, s.Int(1))); return true; // 0x002F49C8
            case 0x04C: return Whiten(s, closes: true); // 0x002FB54C
            case 0x04D: return Whiten(s, closes: false); // 0x002F4A2C
            case 0x056: (Veil, VeilTint) = (null, null); return true; // 0x002221B0
            case 0x016: // 0x002CD880: a veil of that color, in that many steps; it stays until removed
                var tint = (uint)s.Int(0);
                (Veil, VeilTint, VeilAlpha) = (true, ((byte)tint, (byte)(tint >> 8), (byte)(tint >> 16)), Math.Min(1, s.Elapsed / (float)Math.Max(1, s.Int(1))));
                return VeilAlpha >= 1;
            case 0x08F: if (Figure(s.Int(0)) is { } gliding) gliding.Glide = -(gliding.Side / Math.Max(1, s.Int(1))); return true; // 0x0030A3D4
            case 0x0E0: Sequel?.Invoke(_ahead = new(s.Int(0), Name: s.Text(1))); return true;
            case 0x0ED: Rest?.Invoke(s.Int(0), s.Int(1)); return true; // 0x0031C34C
            case 0x0EE: s.Answer(Rested?.Invoke(s.Int(0)) != false ? 1 : 0); return true; // 0x0031C314
            case 0x272: s.Answer(Selling?.Invoke(s.Int(0)) ?? 0); return true; // 0x002FEBB4
            case 0x258: s.Answer(Stat?.Invoke(s.Int(0)) ?? 0); return true; // 0x002F7BCC
            case 0x201: Joins?.Invoke(s.Int(0)); return true;
            case 0x057 or 0x0C6: Next = new(s.Int(0), Name: s.Text(1)); return true; // 0x002012EC, 0x002E289C
            case 0x036: Speak?.Invoke(s.Int(0)); return true; // 0x002CD910: only waits for the voice to be loaded
            case 0x03A: return true; // 0x002D7ADC: in the game it does nothing
            case 0x043: return Talk(s, narrates: false, explains: true); // 0x001C291C
            case 0x044: // 0x001ED3F4: marks it as seen and plays it
                if (s.Elapsed == 0) { Flags.Add(0x800 + s.Int(0)); Movie = s.Int(0); }
                return Movie == null;
            case 0x04A: Next = new(s.Int(0), s.Int(1)); return true; // 0x001ED3C8
            case 0x050: // 0x002CDB6C
                if (s.Elapsed == 0) Naming = s.Int(0);
                return Naming == null;
            case 0x05E: // 0x001ECC08
                if (s.Elapsed == 0) Engage = new StageEngage();
                if (Engage is { Over: false }) return false;
                (Engage, Message, White, Curtain, _lifts) = (null, null, true, 1, 0); // the white stays: whoever comes next removes it
                (White, Curtain, _lifts) = (true, 1, 0);
                return true;
            case 0x061: if (Quests.GetValueOrDefault(s.Int(0)) is { } given) Log.Give(given); else Log.Give(s.Int(0), begins: false); return true; // 0x002143B0
            case 0x031: // 0x0030A960, 0x00381CF0: all the quests that board can offer now arrive
                var fresh = Quests.Values.Where(q => !Log.Is(q.Number, 0) && Log.Offers(q, s.Int(0), Flags.Contains)).ToArray();
                foreach (var q in fresh) Log.Give(q);
                s.Answer(fresh.Length > 0 ? 1 : 0);
                return true;
            case 0x062: return Accept(s); // 0x00222F4C
            case 0x063: return Conclude(s); // 0x00213B24
            case 0x069: return Announce(s, 16, () => Log.Discard(s.Int(0))); // 0x002143CC
            case 0x064: s.Answer((s.Int(1) == All ? Fulfilled(s.Int(0)) : Log.Is(s.Int(0), s.Int(1))) ? 1 : 0); return true; // 0x002E291C
            case 0x065: return Present(s); // 0x002CDD1C
            case 0x067: return GiveUp(s);
            case 0x018: Log.Minds(s.Int(0), s.Int(1) == 1); return true; // 0x003492D8
            case 0x060: s.Answer(Log.Active); return true; // 0x00311328
            case 0x059: Hall = (s.Int(0), s.Int(1) != 0); return true; // 0x002FEB44
            case 0x032: Inside = s.Int(0); return true; // 0x00317F34: the same establishment as 059, but without a menu
            case 0x033: Inside = null; return true; // 0x0031C3E0
            // The window of the entries, and the entries: the script ends there, and the screen takes care of choosing.
            case 0x02D: s.Answer(Recalled); return true; // 0x002E28E8
            case 0x02C: return Offer(Options(s.Int(0)), s.Int(1)); // 0x001ECAD8
            case 0x0FD: return Deliver();
            case 0x0FE: return Offer(Patrons, Met); // 0x00222F18
            case 0x07D: Lean?.Invoke(unchecked((short)s.Int(0))); return true;
            case 0x082: return Tune(s.Int(0), 0, MusicYields); // 0x001C34AC
            case 0x083: return Tune(0, 0, MusicEnds); // 0x001C34CC
            case 0x0DD: Paused?.Invoke(); return true; // 0x002EF21C
            case 0x0DE: Resumed?.Invoke(); return true; // 0x0030A878
            case 0x085: Close ??= new CloseStage(Cuts); return true; // 0x00222134
            case 0x086: Close = null; _cards.Clear(); CloseTrembles.Start(0, 0); return true; // 0x002012AC
            case 0x087: Close?.Cut(s.Int(0), s.Int(1), s.Int(2)); return true; // 0x002D8818
            case 0x088: return Close is not { Flying: true };
            case 0x089: // 0x002D87E0
                Close ??= new CloseStage(Cuts);
                var back = Close.Add(0, s.Int(0));
                Close.Put(back, 0);
                return Bring(s, back);
            case 0x08A or 0x08C: return Drop(s.Int(0)); // 0x002EE9C8, 0x002FE184
            case 0x08B: Close ??= new CloseStage(Cuts); return Bring(s, Close.Add(s.Int(0), 0)); // 0x002EE9F8
            case 0x08D: if (Card(s.Int(0)) is { } put) Close?.Put(put, s.Int(1)); return true; // 0x002E231C
            // 0x0030A428. On someone who has not been seen yet the request is lost: the first face is being loaded (measured in the original, e005_01).
            case 0x08E: if (Card(s.Int(0)) is { Known: true } made) CloseStage.Face(made, s.Int(1), 1, 1); return true;
            case 0x0AE or 0x0AF: // 0x00310CB4, 0x0030A498
                int lasts = command == 0x0AE ? 10 : 20;
                if (s.Elapsed == 0 && Card(s.Int(0)) is { } fades)
                {
                    fades.Begin(command == 0x0AE ? CloseCard.Fades.Leave : CloseCard.Fades.Appear, lasts);
                    if (command == 0x0AF) fades.Hold = CloseCard.Holds.Follow;
                }
                return s.Elapsed >= lasts;
            case 0x093: return true;
            case 0x094: _pictures.Clear(); _figures.Clear(); Trembles.Start(0, 0); return true; // 0x001C3420: the whole layer, including whoever nobody has dismissed
            case 0x095: _pictures.Add(new StagePicture(s.Int(0))); s.Answer(Handles + _pictures.Count - 1); return true; // 0x001A0F1C
            case 0x096: if (Picture(s.Int(0)) != null) _pictures[s.Int(0) - Handles] = null; return true;
            case 0x097: return Enlist(s, FigureKind.Standing); // 0x001AB7E8
            case 0x0A0: return Enlist(s, FigureKind.Standing, demon: true); // 0x00221F28: a demon, with the drawing it has in battle (0x002523D0)
            case 0x099: return Enlist(s, FigureKind.Bust, side: 1); // 0x001ED280
            case 0x09B: Sound?.Invoke(CallOpens); return Enlist(s, FigureKind.Call, side: 0); // 0x002F5F38
            case 0x09A when Figures.LastOrDefault(f => f.Kind is FigureKind.Bust or FigureKind.Call) is { Kind: FigureKind.Call } hangs: // 0x00211C50: waits for the window to be gone
                if (!hangs.Leaves) Sound?.Invoke(CallCloses);
                (hangs.Pace, hangs.Leaves) = (-0.1f, true);
                return false;
            case 0x098 or 0x09A: // 0x001DCF20; 0x00211C50 applies to the last bust portrait that came in
                if ((command == 0x098 ? Figure(s.Int(0)) : Figures.LastOrDefault(f => f.Kind == FigureKind.Bust)) is { } gone) (gone.Pace, gone.Leaves) = (-1 / 4f, true);
                return true;
            case 0x0A1 or 0x0A2: // 0x00211CE4, 0x00221EBC
                if (Picture(s.Int(0)) is { } shown) (shown.Alpha, shown.Pace) = Fade(s.Int(1), command == 0x0A1);
                return true;
            case 0x0A4 or 0x0A5:
                if (Figure(s.Int(0)) is { } someone) (someone.Alpha, someone.Pace) = Fade(s.Int(1), command == 0x0A4);
                return true;
            case 0x0A6 or 0x0B5: if (Figure(s.Int(0)) is { } unseen) (unseen.Alpha, unseen.Pace) = (0, 0); return true; // 0x001AB7C0, 0x001AB830
            case 0x0A3: if (Picture(s.Int(0)) is { } hidden) (hidden.Alpha, hidden.Pace) = (0, 0); return true;
            case 0x0A9 or 0x0AC: // 0x001ED2E4 and 0x002E226C: the second is 15 units nearer
                _figures.Add(new StageFigure(s.Int(0), 0) { Aside = s.Float(1), Nearer = command == 0x0AC ? 15 : 0 });
                s.Answer(FigureHandles + _figures.Count - 1);
                return true;
            case 0x0AB or 0x0AD: // 0x00211D44, 0x002F5F60, 0x00317CDC: like 0A9 and 0AC, but it is a demon
                _figures.Add(new StageFigure(s.Int(0), 0) { Aside = s.Float(1), Nearer = command == 0x0AD ? 15 : 0, Demon = true });
                s.Answer(FigureHandles + _figures.Count - 1);
                return true;
            case 0x0D4: return true; // 0x0030A8AC: rereads who is on the map after touching the flags; here we always look
            case 0x0C0: return true; // 0x002CDB0C: once the event is over you go back to the map screen, and we are already there
            case 0x010 or 0x011: return true; // 0x0020EAB0, 0x0020EA80: printouts for the game's developers
            case 0x0AA: if (Figure(s.Int(0)) is { } leaving) (leaving.Pace, leaving.Leaves) = (-1 / 4f, true); return true; // 0x00211DF4
            case 0x0B0: Light(null); return true; // 0x001A0F4C
            case 0x0B3: // 0x00211D8C
                if (Figure(s.Int(0)) is { } coming) (coming.Alpha, coming.Pace) = s.Int(1) == 0 ? (1f, 0f) : (0f, 1f / s.Int(1));
                return true;
            case 0x07E: s.Answer(Leaning() <= -Sworn ? 1 : 0); return true; // 0x002D8854, 0x0024DE30: by now on the side of chaos
            case 0x07F: s.Answer(Leaning() >= Sworn ? 1 : 0); return true; // 0x00222198: or on that of law
            case 0x07C: s.Answer(Leaning() switch { >= 9 => 1, <= -9 => 2, _ => 0 }); return true; // 0x002F6000, 0x00247344: toward law, toward chaos, neither of the two
            // With nothing to see: 02B resets three scratch counters (0x002D8B40), 279 tells the loader that the music has already started (0x0031074C), 091 turns on a mark on the bust portraits (0x0031C1AC).
            case 0x02B or 0x279 or 0x091: return true;
            case 0x0A8 or 0x09F: // 0x003289A8, 0x0032405C: a close-up appears all black, and then takes light
                if (s.Elapsed == 0 && Card(s.Int(0)) is { } looms) looms.Begin(command == 0x0A8 ? CloseCard.Fades.Loom : CloseCard.Fades.Kindle, s.Int(1) > 0 ? s.Int(1) : 120);
                return s.Elapsed >= s.Int(1);
            case 0x0B4: // 0x00222034: the reverse, and the figure stays: another command removes it
                if (Figure(s.Int(0)) is { } dimming) (dimming.Alpha, dimming.Pace) = s.Int(1) == 0 ? (0f, 0f) : (1f, -1f / s.Int(1));
                return true;
            case 0x0B6: // 0x002F5FA8; when the scene is ready it raises the curtain by itself, white, in 10 steps (0x00205148)
                if (SceneReady?.Invoke() == false) return false;
                Scene = White = true;
                _lifts = 1 / 10f;
                return true;
            case 0x0B7: Scene = false; return true; // 0x002E22B4
            case 0x0F7: Market = (s.Int(1), s.Int(0) == 1); return true; // first the type, then the number
            case 0x0F8: Town = (null, 0); return true; // 0x0030A914
            case 0x0F9: Town = (s.Int(0), s.Int(1)); return true; // 0x002F6294
            case 0x0FA: Reply = s.Int(0); return true;
            case 0x0C1 or 0x0CA or 0x0C2 or 0x0CC: Travel = (s.Int(0), s.Int(1), s.Int(2)); return true; // 0x00212258, 0x002CDAC0, 0x002D8CF8, 0x00222838
            // On the world map: the darkness if you are about to leave (0C9), the sounds to be kept ready (0E1).
            case 0x0C9: return true; // 0x002D8D4C: you go back to walking, and we are already there
            case 0x0E1: Acquaints?.Invoke((uint)s.Int(0)); return true; // 0x00201678
            // Where you arrive: whether the screen reopens by itself, which here it is always the script that says, and whether the map can start its music.
            case 0x0E6: Unsung = s.Int(1) == 0; return true; // 0x003240F4, read at 0x0027D398
            case 0x0E9: Fly?.Invoke((s.Int(0), s.Int(1)), (s.Int(2), s.Int(3))); return true; // 0x001E2384
            case 0x0EA: return Flying?.Invoke() != true; // 0x00310D00
            case 0x0EB: Land?.Invoke(s.Int(0), s.Int(1)); return true; // 0x002D1AE8
            case 0x0EC: Token?.Invoke(s.Int(0) + 1); return true; // 0x00317ED8
            case 0x0C8: OnArrival = (s.Int(0), s.Text(1) ?? ""); return true; // 0x002EEEB4
            case 0x0D1: View = (new Vector3(s.Int(0), s.Int(1), s.Int(2)), s.Int(3)); return true; // 0x002EEF44
            case 0x0D9: // 0x003110AC: waits for the marks of the map to go away; 12 steps the first time, then 9 (measured)
                if (s.Elapsed < (_settled ? 9 : 12)) return false;
                _settled = true;
                return true;
            case 0x0DA: Pose = s.Int(0) == 0 && s.Int(1) == 0 ? null : (s.Int(0), s.Int(1)); return true; // 0x002F463C
            case 0x0DF: Charts?.Invoke(s.Int(0), s.Int(1)); return true; // 0x002E2808
            case 0x0E8: return true; // 0x002FE924: the story takes the bottom screen, minimap and buttons (0x002B8B78 is the button bar, not a sound); here it does not exist
            // The pose after a story part (0D8) is restored here by the map.
            case 0x0C5: Camps = true; return true; // 0x002EEB2C
            case 0x0D8: return true;
            // 0x002FB4C0, 0x00316FFC: a still picture in front of everything starts to weave (0x0027605C, 0x0031EC60); underneath, the script makes it dark and takes the figures away, and the battle surfaces from there.
            // 030 freezes only the map, with whatever is on it but without backdrop, bust portraits and windows; 275 everything that is visible (the mark at +0xF99: 0x0010A340 copies the screen before the scene,
            // 0x0010B1B4 after. Seen in the original: e263_06 returns all at once to the map, e226_01 stays on its statues).
            case 0x030 or 0x275:
                if (s.Elapsed == 1) { Sound?.Invoke(0x1000184); Weaves?.Invoke(command == 0x275); }
                return s.Elapsed >= 3;
            case 0x0D0 or 0x0D6 or 0x04B: Sequel?.Invoke(_ahead); _ahead = null; Defy(command, s.Int(0)); return true; // 0x00222174
            case 0x045 or 0x0CF: Sequel?.Invoke(new(s.Int(1), s.Int(2))); Defy(command, s.Int(0)); return true; // 0x00211E54
            case 0x076: if (Log.Active != 0) Log.Escorted = (s.Int(0), int.MaxValue); return true; // 0x0030A98C: arrives whole, how many HP it has is known by its record
            case 0x077: Log.Escorted = null; return true; // 0x0030A97C
            case 0x078: for (int i = 0; i < 3; i++) if (s.Int(i) != 0 && !Beside.Contains(3 + i)) Beside.Add(3 + i); return true; // 0x003112B4
            case 0x079: Beside.Clear(); return true; // 0x002563D4
            case 0x07A: if (s.Int(0) is var who && !Beside.Contains(who) && Beside.Count < 3) Beside.Add(who); return true; // 0x00245414: Merkabah (92) and Lucifer (93), before the last battle
            case 0x0C4: Ambush?.Invoke(s.Int(0)); return true; // 0x002EF274
            case 0x0E2: Place?.Invoke(s.Int(0), s.Int(1), s.Int(2)); return true; // 0x002D4DAC
            case 0x0E3: Filmed = (s.Int(0), s.Int(1)); return true; // 0x002DF524
            case 0x0E4: return Filming?.Invoke() != true; // 0x00307964
            case 0x0E5: Filmed = null; return true; // 0x002DF484
            case 0x0E7: return Examine(s); // 0x002EEEEC
            case 0x0C7: OnArrival = (s.Int(0), s.Text(1) ?? ""); return true; // 0x0031C380
            case 0x260 when Battle != null: return Talk(s, narrates: false, explains: true, shade: 0); // 0x002210B0
            default: if (Battle?.Run(command, s) is { } done) return done; Unknown.Add(command); Puzzled?.Invoke(command, s.Name, s.Index); return true;
        }
    }
}
