using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>Burroughs: salvare, caricare e la difficoltà. I due posti sono quelli del gioco, il file dentro è nostro.</summary>
/// <remarks>Le funzioni del gioco: 0x00202950 apre la schermata, 0x001C8D28 la fa andare, 0x00214964 disegna i due posti.</remarks>
public partial class CampMenu
{
    // Comandi di Burroughs, per numero
    private const int SaveCommand = 37, LoadCommand = 38, LevelCommand = 39;
    // Ritagli e gruppi di "saveload"
    private const int FirstSlot = 81, HeroName = 47, Units = 57, Tens = 58, PlaceAt = 42, TimeAt = 35, FaceFrame = 18, FaceAt = 24, FaceShade = 22, StarDim = 48, StarLit = 52, ClearData = 23, CycleSign = 110, CycleDigits = 111;
    private const int SaveTitle = 0, LoadTitle = 1, Full = 2, Bare = 4, Around = 6, Nothing = 7;
    /// <summary>Dove va "No Data" nella fascia sopra (0x001C8D28).</summary>
    private const int NothingAt = 89;
    // Testi di saveloadUI.mbm
    private const int Overwriting = 0, YesNo = 1, Saved = 3, KeepsOn = 4, Loaded = 5, Saving = 10;
    // Le fasce "Saving" e "Loading" (gruppi), i nove quadratini che girano e i loro tre colori (0x00214964)
    private const int SavingBand = 8, LoadingBand = 9, Squares = 98, SquareCount = 9, Turns = 8, Asleep = 95, Tail = 96, Head = 97;
    /// <summary>Caricando si aspettano più di 0x1E passi anche se si è già finito (0x001C9BEC). Salvando finché scrive: in Pocky una decina, funzione senza un minimo.</summary>
    private const int LoadingLasts = 31, SavingLasts = 10;
    /// <summary>Caricato, ciò che sta dietro ai posti resta scuro fino al campo (misurato in Pocky).</summary>
    private bool _dusk;
    /// <summary>Si sta andando via verso la partita caricata: i tasti non contano più.</summary>
    private Departure _leaving;
    private SavedGame _awaits;

    private void StepLeaving()
    {
        if (_leaving == null) return;
        bool lit = _leaving.Dark <= 0, done = _leaving.Step();
        if (lit && _leaving.Dark > 0) Darkens?.Invoke();
        if (!done) return;
        var game = _awaits;
        (_leaving, _awaits) = (null, null);
        Close();
        Opener(game);
    }

    private SpriteSheet _slotSheet;
    private readonly Dictionary<int, int[]> _slotGroups = new();
    private Dictionary<int, string> _slotTexts = new();
    /// <summary>Che cosa c'è scritto in un posto vuoto e che cosa si chiede: prima per caricare, poi per salvare.</summary>
    private SlotText[] _slotLines = Array.Empty<SlotText>();
    private string[] _berths = SaveShelf.Slots;
    private Shelved[] _kept = new Shelved[SaveShelf.Slots.Length];
    /// <summary>Chi ha salvato in ogni posto, com'era allora: sopra c'è la sua scheda, vestito com'era; su un posto vuoto solo la cornice (0x001C8D28).</summary>
    private Fighter[] _penned = new Fighter[SaveShelf.Slots.Length];
    private int _burroughs, _slot;
    private bool _saving;

    private readonly Inquiry _inquiry = new();

    /// <summary>Salva nel posto dato; falso se non è riuscito.</summary>
    public Func<string, bool> Keeper { get; set; }
    /// <summary>Lascia questa partita e riapre l'altra.</summary>
    public Action<SavedGame> Opener { get; set; }
    /// <summary>Comincia il buio prima della partita caricata: nel titolo se ne va la musica.</summary>
    public Action Darkens { get; init; }
    /// <summary>Se qui si può salvare.</summary>
    public Func<bool> Storable { get; set; } = () => false;
    /// <summary>Il nome del luogo in cui si è salvato.</summary>
    public Func<SavedGame, string> Naming { get; set; } = _ => "";

    private void ReadSlots(string folder)
    {
        string sheet = Path.Combine(folder, "saveload"), lines = Path.Combine(folder, "SaveLoadUITable.tbb"), texts = Path.Combine(folder, "saveloadUI.mbm");
        if (!new[] { Path.Combine(sheet, "ritagli.ttd"), Path.Combine(sheet, "gruppi.tgd"), lines, texts }.All(File.Exists)) return; // la sonda è di prima: Burroughs resta spento
        foreach (var g in SpriteGroup.ReadAll(File.ReadAllBytes(Path.Combine(sheet, "gruppi.tgd")))) _slotGroups[g.Id] = g.Items.Select(i => i.Part).ToArray();
        _slotTexts = MessageFile.Parse(File.ReadAllBytes(texts));
        _slotLines = SlotText.ReadAll(TbcrFile.Parse(File.ReadAllBytes(lines)));
        if (_slotLines.Length >= 2) _slotSheet = new SpriteSheet(sheet);
    }

    private bool HasSlots => _slotSheet != null && Keeper != null && Opener != null;

    /// <summary>Se dietro il comando c'è qualcosa, adesso.</summary>
    private bool Works(int command) => command switch
    {
        SaveCommand => HasSlots && Storable(),
        LoadCommand => HasSlots,
        LevelCommand => Story.Now.Grades.Length > 1,
        LogCommand => _logged.Length > 0,
        _ => false,
    };

    private void Burrough(int command)
    {
        if (command == AppCommand) { OpenApps(); return; }
        if (command == LogCommand) { OpenDeeds(); return; }
        if (command == LevelCommand) { OpenLevels(); return; }
        (_page, _saving, _slot) = (Page.Saves, command == SaveCommand, 0);
        LookAtSlots();
    }

    private Action<bool> _bequest;

    /// <summary>La pagina dei posti da sola, dopo un finale: alla fine dice se si è salvato (0x0030AA1C).</summary>
    public void Bequeath(Action<bool> then)
    {
        Open();
        (_page, _saving, _slot, _bequest) = (Page.Saves, true, 0, then);
        LookAtSlots();
    }

    /// <summary>Se la pagina era quella di un finale, si chiude lei e il menu con lei.</summary>
    private bool Bequeathed(bool kept)
    {
        if (_bequest is not { } then) return false;
        (_bequest, Visible) = (null, false);
        then(kept);
        return true;
    }

    private void LookAtSlots()
    {
        (_kept, _penned, _dusk) = (new Shelved[_berths.Length], new Fighter[_berths.Length], false);
        for (int i = 0; i < _kept.Length; i++)
        {
            _kept[i] = Story.Find(_berths[i]);
            _penned[i] = _kept[i]?.Game.Squad.FirstOrDefault(f => f.Hero) is { } hero ? Party.Roster.Again(hero) : null;
        }
    }

    /// <returns>Se c'era qualcosa da fare.</returns>
    private bool AcceptSlot()
    {
        string name = _berths[_slot];
        if (!_saving)
        {
            // Non si chiede conferma: fra i testi dell'originale non c'è una domanda per farlo.
            if (_kept[_slot] is not { } saved) return false;
            // Si scurisce, dice di non spegnere, poi che ha caricato, e aspetta A (0x001C9B54).
            _inquiry.Pass(new DialoguePage("", Said(KeepsOn), 0), LoadingLasts, () => Ask(Said(Loaded), Array.Empty<string>(), 0, _ => (_leaving, _awaits) = (new Departure(), saved.Game)));
            _dusk = true;
            return true;
        }
        Ask(Said(Story.Taken(name) ? Overwriting : Saving), Said(YesNo).Split('\n'), 0, answer =>
        {
            if (answer != 0) return;
            _inquiry.Pass(null, SavingLasts, () =>
            {
                bool done = Keeper(name);
                LookAtSlots();
                // Letto l'avviso si torna ai comandi di Burroughs (misurato in Pocky, funzione non trovata); se non è riuscito si resta a scegliere il posto.
                Ask(done ? Said(Saved) : "Could not save.", Array.Empty<string>(), 0, _ => { if (done && !Bequeathed(true)) Back(); });
            });
        }, waits: true);
        return true;
    }

    private string Said(int text) => _slotTexts.GetValueOrDefault(text, "");

    /// <summary>Una domanda, o un avviso se non ci sono risposte. B vale l'ultima; dove l'ultima non è un no, non risponde niente.</summary>
    private readonly Reading _reading = new();
    /// <summary>La frase che si sta leggendo, se non ci sono già le risposte.</summary>
    private StageMessage Heeded => !_lectures && _inquiry is { Busy: true, Passing: false } && _inquiry.Stage is { Message: { Asked: false } said, Choice: null } ? said : null;

    /// <summary>Come negli eventi: anche qui si scorre, si va avanti da soli e si nasconde la finestra (la finestra è la stessa, 0x0010EDD4).</summary>
    private void StepInquiry()
    {
        var said = Heeded;
        switch (_reading.Step(_window, said, opens: said is { Stays: true }, asks: !_lectures && _inquiry.Stage.Choice != null))
        {
            case Reading.Turn.Pressed: Accept(); break;
            case Reading.Turn.Quiet: _inquiry.Press(); break;
            case Reading.Turn.Opens: _inquiry.Press(); _heard(Director.Questions); break;
        }
        _inquiry.Step();
    }

    private void Ask(string question, string[] answers, int first, Action<int> then, bool waits = false) =>
        Ask(question == "" ? Array.Empty<DialoguePage>() : new[] { new DialoguePage("", question, 0) }, answers, first, answer => { if (answer >= 0) then(answer); }, waits, last: question != "");

    private void Ask(DialoguePage[] pages, string[] answers, int first, Action<int> then, bool waits = false, bool last = true)
    {
        if (pages.Length == 0 && answers.Length == 0) { then(0); return; }
        _inquiry.Ask(pages, answers, first, then, waits, last);
    }

    private string SlotHelp => _inquiry.Busy || _leaving != null ? "" : _slotLines[_saving ? 1 : 0].Prompt;

    // Disegno

    private void DrawSlots()
    {
        foreach (int k in _slotGroups[_saving ? SaveTitle : LoadTitle]) _slotSheet.Draw(this, k, Vector2.Zero);
        // Due alla volta: di più ce ne sono solo nel titolo, e gli altri due sono nostri.
        int seen = SaveShelf.Slots.Length, first = _slot / seen * seen;
        for (int i = first; i < Math.Min(first + seen, _berths.Length); i++)
        {
            Tappable(Touchable.Slot, i, _slotSheet.Place(FirstSlot + i - first));
            DrawSlot(i, _slotSheet.Place(FirstSlot + i - first).Position);
        }
        var chosen = _slotSheet.Place(FirstSlot + _slot - first).Position;
        foreach (int k in _slotGroups[Around]) _slotSheet.Draw(this, k, chosen, new Color(1, 1, 1, Fluent.Of(Beats.Cursor, Clock)));
    }

    /// <summary>La fascia di chi salva o carica: ogni quattro passi due coppie di quadratini, una di fronte all'altra, vanno avanti di uno (0x0021576C).</summary>
    private void DrawBand()
    {
        foreach (int k in _slotGroups[_saving ? SavingBand : LoadingBand]) _slotSheet.Draw(this, k, Vector2.Zero);
        for (int i = 0; i < SquareCount; i++) _slotSheet.Draw(this, Asleep, _slotSheet.Place(Squares + i).Position);
        int at = Now / 4;
        foreach (var (by, ink) in new[] { (0, Head), (1, Tail), (4, Head), (5, Tail) }) _slotSheet.Draw(this, ink, _slotSheet.Place(Squares + (at + by) % Turns).Position);
    }

    /// <summary>I finali visti, una stella l'uno, e a che giro si è: prima di ricominciare c'è scritto "Clear Data" (0x00214964).</summary>
    private void DrawPast(SavedGame game, Vector2 at, Color faint)
    {
        var seen = Playthrough.Endings.Select(game.Flags.Contains).ToArray();
        if (!seen.Contains(true)) return;
        for (int i = 0; i < seen.Length; i++) _slotSheet.Draw(this, (seen[i] ? StarLit : StarDim) + i, at, faint);
        if (game.Cycle == 0) { _slotSheet.Draw(this, ClearData, at, faint); return; }
        _slotSheet.Draw(this, CycleSign, at, faint);
        for (int left = game.Cycle + 1, i = 0; left > 0 && i < 4; left /= 10, i++) _numbers.Draw(this, _numbers.Numbered(3000 + left % 10), at + _slotSheet.Place(CycleDigits + i).Position, faint);
    }

    /// <summary>Sopra un posto vuoto: la cornice, e in mezzo una fascia che dice che non c'è niente.</summary>
    private void DrawNothing(Vector2 view, float pixel)
    {
        // Nel gioco è in mezzo allo schermo di sopra; qui a sinistra ci sono i posti, e sta in mezzo a ciò che resta.
        DrawSetTransform(new Vector2((view.X + 204 * pixel) / 2 - 200 * pixel, 0), 0, new Vector2(pixel, pixel));
        foreach (int k in _slotGroups[Nothing]) _slotSheet.Draw(this, k, Vector2.Zero);
        var spot = _slotSheet.Place(NothingAt);
        string said = EmptyWord(_slot);
        _text.Draw(this, said, spot.Position + new Vector2((spot.Size.X - _text.Width(said)) / 2, 0), Colors.White);
    }

    private string EmptyWord(int which) => Story.Taken(_berths[which]) ? "Unreadable" : _slotLines[_saving ? 1 : 0].Empty;

    private void DrawSlot(int which, Vector2 at)
    {
        var saved = _kept[which];
        bool lit = which == _slot;
        var faint = new Color(1, 1, 1, lit ? 1 : 0.5f); // quello non scelto si vede a metà (0x001C9748)
        Rect2 Spot(int part) => new(at + _slotSheet.Place(part).Position, _slotSheet.Place(part).Size);
        // Ogni gruppo ha accanto quello della riga scelta: cambia solo il fondo.
        foreach (int k in _slotGroups[(saved == null ? Bare : Full) + (lit ? 1 : 0)]) _slotSheet.Draw(this, k, at, faint);
        if (saved == null)
        {
            _text.Draw(this, EmptyWord(which), Spot(HeroName).Position, new Color(0x787878FF) * faint);
            return;
        }
        var game = saved.Game;
        int level = game.Squad.FirstOrDefault(f => f.Hero)?.Level ?? 1;
        _text.Draw(this, game.Hero + _berths[which] switch { Story.Auto => "  (Autosave)", Story.Kept => "  (Quick Save)", _ => "" }, Spot(HeroName).Position, faint);
        _numbers.Draw(this, level % 10, Spot(Units).Position, faint);
        _numbers.Draw(this, level / 10 % 10, Spot(Tens).Position, faint);
        // Luogo e tempo finiscono a destra del loro posto.
        Ends(Naming(game), Spot(PlaceAt), Orange);
        Ends($"{game.Seconds / 3600}:{game.Seconds / 60 % 60:00}:{game.Seconds % 60:00}", Spot(TimeAt), new Color(0x787878FF));
        for (int i = 0; i < 4; i++) _slotSheet.Draw(this, FaceFrame + i, at, faint);
        DrawPast(game, at, faint);
        var beside = (game.Posts ?? Array.Empty<int>()).Select(p => p >= 0 && p < game.Squad.Length ? game.Squad[p] : null).ToArray();
        for (int i = 0; i < 4; i++)
        {
            var who = i == 0 ? game.Squad.FirstOrDefault(f => f.Hero) : beside.ElementAtOrDefault(i - 1);
            if (who == null) continue;
            var face = Spot(FaceAt + i).Position;
            _slotSheet.Draw(this, FaceShade, face, faint);
            DrawFace(who.Hero, who.Demon, true, face, faint);
        }

        void Ends(string text, Rect2 spot, Color ink) => _small.Draw(this, text, spot.Position + new Vector2(spot.Size.X - _small.Width(text), 0), ink * faint);
    }
}
