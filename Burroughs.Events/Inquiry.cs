using System;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>
/// A question or a notice of a menu, in the usual message window: in the original these are scripts too. In saving, in quests and in the
/// options the sentence waits for A before the answers; in other menus they open by themselves (measured in the original).
/// </summary>
public sealed class Inquiry
{
    private string[] _answers = Array.Empty<string>();
    private Action<int> _then = _ => { };
    private int _first, _answer;
    private bool _waits, _last, _put, _over;
    private int _lasts;

    public EventStage Stage { get; } = new();
    public bool Busy { get; private set; }
    /// <summary>Whether a button counts now: the sentence is over, or the answers are at rest in their place.</summary>
    public bool Listens => !Passing && (Stage.Choice is { } choice ? choice.Ready : Stage.Message is { Waits: true });

    /// <param name="pages">What is said; nothing if there is only a choice.</param>
    /// <param name="answers">The answers; none if it is a notice.</param>
    /// <param name="then">What to do once the window is closed, with the answer; -1 if the player left without one.</param>
    /// <param name="waits">Whether, once the sentence is over, A is needed to see the answers.</param>
    /// <param name="last">Whether B counts as the last answer.</param>
    public void Ask(DialoguePage[] pages, string[] answers, int first, Action<int> then, bool waits = false, bool last = true)
    {
        (_answers, _first, _then, _waits, _last, _put, _over, _answer, Busy) = (answers, first, then, waits, last, false, false, 0, true);
        Stage.Put(pages.Length > 0 ? new StageMessage(pages, narrates: pages[0].Speaker == "", stays: answers.Length > 0) : null, null);
    }

    /// <summary>Something is in progress, and the buttons do not count: loading, saving.</summary>
    public bool Passing { get; private set; }

    /// <summary>For that many steps it just waits, with a sentence already fully written or with nothing; then the sentence closes and it moves on.</summary>
    public void Pass(DialoguePage? page, int steps, Action then)
    {
        Ask(page == null ? Array.Empty<DialoguePage>() : new[] { page }, Array.Empty<string>(), 0, _ => then());
        if (Stage.Message is { } said) (said.Whole, said.Leaves) = (true, true);
        (_lasts, Passing) = (steps, true);
    }

    /// <summary>The sentence leaves without waiting for anyone.</summary>
    public void Hush()
    {
        Stage.Put(null, null);
        Busy = false;
    }

    public void Press() { if (!Passing) Stage.Press(); }
    public bool Move(int by) => !Passing && Stage.Move(by);
    public void Back()
    {
        if (Passing) return;
        if (Stage.Choice is not { } choice) { if (_answers.Length == 0 || Stage.Message is { Written: false }) Stage.Press(); }
        else if (_last) Stage.Back();
        else if (choice.Quit()) _answer = -1;
    }

    /// <summary>One thirtieth of a second.</summary>
    public void Step()
    {
        if (!Busy) return;
        Stage.Tick();
        if (Passing)
        {
            if (--_lasts > 0) return;
            Passing = false;
            Stage.Dismiss();
        }
        if (Stage.Message is { Gone: true }) Stage.Settle();
        if (_answers.Length > 0 && !_put && (Stage.Message is not { } said || (_waits ? said.Asked : said.Waits)))
        {
            Stage.Put(Stage.Message, new StageChoice(_answers, backs: _last, chosen: _first));
            _put = true;
        }
        if (Stage.Choice is { Shut: true } shut)
        {
            if (_answer == 0) _answer = shut.Chosen;
            _over = true;
            Stage.Dismiss();
        }
        if (Stage.Message != null || Stage.Choice != null || _answers.Length > 0 && !_over) return;
        Busy = false;
        _then(_answer);
    }
}

/// <summary>
/// The ABANDONED band (0x001964C0): it comes in from the right like the windows, the text shakes, at step 43 the quest is gone; then it waits for A and leaves to the left.
/// </summary>
public sealed class QuestDrop
{
    public const int Sound = 0x25E;
    private const int Shakes = 31, Lets = 43, Leaves = 80;
    private int _steps, _away = -1;

    public QuestDrop(Quest quest) => Quest = quest;
    public Quest Quest { get; }
    /// <summary>How far it is from its place, on the top screen, 400 wide.</summary>
    public int Slide => _away >= 0 ? -Leaves * _away : _steps == 0 ? 400 : StageChoice.Comes[Math.Min(_steps, StageChoice.Opens)];
    /// <summary>How far the text is rotated, in radians and clockwise: on the sheet it is crooked, and this way it arrives straight.</summary>
    public float Turn { get; private set; } = 0.2088f;
    /// <summary>How much it darkens the rest (measured).</summary>
    public float Shade => 0.5f * (_away >= 0 ? Math.Max(0, 1 - _away / 5f) : Math.Clamp((_steps - 1) / 8f, 0, 1));
    /// <summary>This is the step in which the quest is dropped.</summary>
    public bool Lands => _steps == Lets && _away < 0;
    public bool Listens => _steps > Lets && _away < 0;
    public bool Gone => _away > 5;

    public void Step()
    {
        if (_away >= 0) { _away++; return; }
        _steps++;
        if (_steps is >= Shakes and < 40) Turn += _steps < 34 ? -0.0696f : _steps < 37 ? 0.0348f : -0.0348f;
    }
    public void Press() { if (Listens) _away = 0; }
}
