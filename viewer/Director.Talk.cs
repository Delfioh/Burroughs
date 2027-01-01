using Godot;

namespace Burroughs.Viewer;

/// <summary>Negli eventi i messaggi si leggono così (vedi Reading).</summary>
public partial class Director
{
    private readonly Reading _reading = new();
    /// <summary>Se anche B va avanti: solo al terminale (+0xA34).</summary>
    internal bool Onward { get; set; }

    /// <summary>Un messaggio da leggere, e nient'altro davanti.</summary>
    internal bool Tells => Stage is { Message: { Asked: false }, Choice: null, Engage: null, Sheet: null, Ended: null }
        && _tale is not { Running: true } && _result is not { Open: true };

    public override void _Input(InputEvent e)
    {
        if (Stage?.Sheet != null && _result is not { Open: true } && Fingers.Leafs(e) is not 0 and var by) { if (Stage.Leaf(by)) Play(BattleMenu.Tabs); GetViewport().SetInputAsHandled(); return; }
        if (Tells && Stage.Message is not { Explains: true } && Reading.Hear(e, Onward) is { } sound) Play(sound);
    }

    /// <summary>Il dito: su una risposta la sceglie, sulla finestra vale come A (nostro: nel gioco lì si toccano solo i tasti in fondo).</summary>
    public override void _UnhandledInput(InputEvent e)
    {
        if (!Running || Naming || _view == null || _result is { Open: true }) return;
        if (Touched(e, Choose, Press)) GetViewport().SetInputAsHandled();
    }

    /// <summary>Un dito sulla finestra o su una risposta; che cosa vogliano dire lo decide chi la tiene aperta, script, banco o taverna.</summary>
    internal bool Touched(InputEvent e, System.Action<int> move, System.Action press) => _view?.Taps.Hear(e, GetViewport().GetVisibleRect().Size.Y / 240,
        (kind, which) => { if (kind == EventView.Answers && Stage.Choice is { } choice && which != choice.Chosen) move(which - choice.Chosen); }, (_, _) => press()) == true;

    /// <summary>Finito questo messaggio si aprono le risposte: il gioco lo dice con un suono suo (0x001150D4).</summary>
    internal const int Questions = 0x183;
    private bool Opening => Stage.Message is { Stays: true } && Stage.Counter == null;

    /// <summary>Prima di ogni passo.</summary>
    private void Talk()
    {
        switch (_reading.Step(_view, Tells ? Stage.Message : null, Speaking, Opening, Stage.Choice != null))
        {
            case Reading.Turn.Pressed: Press(); break;
            case Reading.Turn.Opens: Stage.Press(); Play(Questions); break;
            case Reading.Turn.Quiet: Stage.Press(); break;
        }
    }
}
