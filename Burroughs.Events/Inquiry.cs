using System;
using System.Linq;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>
/// Una domanda o un avviso di un menu, nella finestra dei messaggi di sempre: nell'originale anche questi sono script. Nel salvare, negli incarichi e nelle
/// opzioni la frase aspetta A prima delle risposte; in altri menu si aprono da sole (misurato in Pocky).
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
    /// <summary>Se un tasto adesso conta: la frase è finita, o le risposte sono ferme al loro posto.</summary>
    public bool Listens => !Passing && (Stage.Choice is { } choice ? choice.Ready : Stage.Message is { Waits: true });

    /// <param name="pages">Che cosa si dice; niente se si sceglie e basta.</param>
    /// <param name="answers">Le risposte; nessuna se è un avviso.</param>
    /// <param name="then">Che cosa fare a finestra chiusa, con la risposta; -1 se si è andati via senza.</param>
    /// <param name="waits">Se finita la frase serve A per vedere le risposte.</param>
    /// <param name="last">Se B vale l'ultima risposta.</param>
    public void Ask(DialoguePage[] pages, string[] answers, int first, Action<int> then, bool waits = false, bool last = true)
    {
        (_answers, _first, _then, _waits, _last, _put, _over, _answer, Busy) = (answers, first, then, waits, last, false, false, 0, true);
        Stage.Put(pages.Length > 0 ? new StageMessage(pages, narrates: pages[0].Speaker == "", stays: answers.Length > 0) : null, null);
    }

    /// <summary>C'è una cosa in corso, e i tasti non valgono: si carica, si salva.</summary>
    public bool Passing { get; private set; }

    /// <summary>Per tanti passi si aspetta e basta, con una frase già tutta scritta o senza niente; poi la frase si chiude e si va avanti.</summary>
    public void Pass(DialoguePage? page, int steps, Action then)
    {
        Ask(page == null ? Array.Empty<DialoguePage>() : new[] { page }, Array.Empty<string>(), 0, _ => then());
        if (Stage.Message is { } said) (said.Whole, said.Leaves) = (true, true);
        (_lasts, Passing) = (steps, true);
    }

    /// <summary>La frase se ne va senza aspettare nessuno.</summary>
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

    /// <summary>Un trentesimo di secondo.</summary>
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
/// La fascia ABANDONED (0x001964C0): entra da destra come le finestre, la scritta si scuote, al passo 43 l'incarico non c'è più; poi aspetta A ed esce a sinistra.
/// </summary>
public sealed class QuestDrop
{
    public const int Sound = 0x25E;
    private const int Shakes = 31, Lets = 43, Leaves = 80;
    private int _steps, _away = -1;

    public QuestDrop(Quest quest) => Quest = quest;
    public Quest Quest { get; }
    /// <summary>Quanto manca al suo posto, sullo schermo di sopra, largo 400.</summary>
    public int Slide => _away >= 0 ? -Leaves * _away : _steps == 0 ? 400 : StageChoice.Comes[Math.Min(_steps, StageChoice.Opens)];
    /// <summary>Di quanto è girata la scritta, in radianti e in senso orario: sul foglio è storta, e così arriva dritta.</summary>
    public float Turn { get; private set; } = 0.2088f;
    /// <summary>Quanto scurisce il resto (misurato).</summary>
    public float Shade => 0.5f * (_away >= 0 ? Math.Max(0, 1 - _away / 5f) : Math.Clamp((_steps - 1) / 8f, 0, 1));
    /// <summary>È questo il passo in cui l'incarico si lascia.</summary>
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
