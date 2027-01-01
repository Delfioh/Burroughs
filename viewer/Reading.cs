using Burroughs.Events;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// I tasti sotto i messaggi, che nel gioco stanno scritti sullo schermo basso (0x001147C0, 0x0010EDD4, 0x0010EFB4): L fa andare avanti da solo, X o giù tenuti
/// scorrono, R tenuto nasconde la finestra per guardare la scena. L'automatico è uno solo e resta acceso da un dialogo all'altro (0x0049381C, +0xC): vale negli
/// eventi, in battaglia e nei menu, perché la finestra è la stessa.
/// </summary>
internal sealed class Reading
{
    /// <summary>Passi d'attesa a testo finito: tanti senza voce, pochi dopo che una voce ha smesso (0x00115AE8).</summary>
    private const int Unvoiced = 105, Voiced = 8;
    /// <summary>L'etichetta si spegne in 40 passi e si riaccende in 20 (0x00115A74).</summary>
    private const int Dims = 40, Blinks = 60;

    /// <summary>Se si va avanti da soli. --auto=1: già acceso, per le foto.</summary>
    public static bool Automatic { get; private set; } = Viewer.Argument("auto") != null;

    private DialoguePage _page;
    private bool _spoke;
    private int _waited, _blink;

    /// <summary>Si sta scorrendo: le voci tacciono (0x002BFE60).</summary>
    public bool Runs { get; private set; }

    /// <summary>Che cosa fare in questo passo: niente, andare avanti come con A, o andare avanti da soli, zitti (0x0010EEBC); Opens se così si aprono le risposte.</summary>
    public enum Turn { None, Pressed, Quiet, Opens }

    /// <summary>L accende e spegne l'automatico, B lo spegne.</summary>
    /// <param name="onward">Se qui B va avanti come A: allora l'automatico non lo spegne, perché si guarda prima chi va avanti (0x0010EE40, 0x0010EF64).</param>
    /// <returns>Il suono, o niente se il tasto non era per lui.</returns>
    public static int? Hear(InputEvent e, bool onward = false)
    {
        if (Fingers.Leafs(e) < 0) return Flip();
        return Automatic && !onward && e.IsActionPressed("ui_cancel") ? Flip() : null;
    }
    /// <returns>Il suono di chi accende o spegne.</returns>
    public static int Flip() => (Automatic = !Automatic) ? BattleMenu.Decides : BattleMenu.Leaves;

    private static bool Held(Key key, JoyButton button) => Input.IsPhysicalKeyPressed(key) || Input.IsJoyButtonPressed(0, button);

    /// <summary>Prima di ogni passo.</summary>
    /// <param name="m">Il messaggio da leggere, se non c'è altro davanti.</param>
    /// <param name="speaks">Se una voce sta parlando.</param>
    /// <param name="opens">Se finito questo si aprono le risposte: non aspettano nemmeno la voce (0x001150A0).</param>
    /// <param name="asks">Se ci sono le risposte: allora vale solo R, che nasconde la finestra e loro.</param>
    public Turn Step(EventView view, StageMessage m, bool speaks = false, bool opens = false, bool asks = false)
    {
        Runs = false;
        if (view == null) return Turn.None;
        view.Hides = false;
        _blink = Automatic ? _blink % Blinks + 1 : 0;
        view.Auto = !Automatic ? null : _blink <= Dims ? 1 - _blink / (float)Dims : (_blink - Dims) / (float)(Blinks - Dims);
        if (m == null) { (_page, _waited, _spoke) = (null, 0, false); view.Hides = asks && Held(Key.E, JoyButton.RightShoulder); return Turn.None; }
        if (_page != m.Page) (_page, _waited, _spoke) = (m.Page, 0, false);
        if (Held(Key.E, JoyButton.RightShoulder)) { view.Hides = true; (_waited, _spoke) = (0, false); return Turn.None; } // nascosta non si va avanti
        Runs = Held(Key.X, JoyButton.X) || Held(Key.Down, JoyButton.DpadDown);
        if (Runs || !m.Written && Held(Key.Y, JoyButton.Y)) return Turn.Pressed;
        _spoke |= speaks;
        if (Automatic && m.Waits && opens) return Turn.Opens;
        if (!Automatic || m.Explains || !m.Waits || speaks) return Turn.None;
        return _waited++ < (_spoke ? Voiced : Unvoiced) ? Turn.None : Turn.Quiet;
    }
}
