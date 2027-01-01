using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Le due pagine che si aprono dal titolo, senza il resto del menu: "Load Game", che è quella di Burroughs, e "Audio Settings" (0x002F4CA0 la apre, 0x001EA928 la fa andare). Qui i volumi si
/// sentono mentre si spostano; A chiede conferma, B li rimette com'erano.
/// </summary>
public partial class CampMenu
{
    // Ritagli di "config": i tre riquadri, il loro fondo, la cornice di quello scelto, il binario coi due capi, il cursore coi suoi undici posti, "Reset"
    private const int FirstTone = 31, ToneLit = 13, ToneKnob = 49, FirstNotch = 91, ToneReset = 27, ToneResetLit = 28;
    private static readonly int[] ToneAround = { 22, 23, 24, 25 }, ToneRail = Enumerable.Range(35, 14).Concat(new[] { 52, 53, 56, 57 }).ToArray();
    /// <summary>La domanda in config.mbm, e la voce di prova (0x001EAD78).</summary>
    private const int SureOfTones = 3, Sample = 10002;

    private bool _alone;
    private TitleItem[] _tones = Array.Empty<TitleItem>();
    private int _tone;
    private Volumes _were = Volumes.First;

    /// <summary>I volumi confermati: valgono anche sul prossimo salvataggio che si apre.</summary>
    public Action Tuned { get; set; } = () => { };
    /// <summary>Fa sentire una voce.</summary>
    public Action<int> Voiced { get; set; } = _ => { };
    /// <summary>La voce di una battuta detta dal menu, col suo modo: Mido alla Cattedrale, e Burroughs che chiede se si compra. E come si zittisce.</summary>
    public (Action<int, int> Say, Action Hush) Voices { set => (_inquiry.Stage.Voice, _inquiry.Stage.Hush) = value; }

    private void ReadTones(string folder)
    {
        string table = Path.Combine(folder, "..", "titolo", "TitleTable.tbb");
        if (File.Exists(table)) _tones = TitleItem.ReadTones(TbcrFile.Parse(File.ReadAllBytes(table))).ToArray();
    }

    public bool HasTones => _levelSheet != null && _tones.Length >= Volumes.Rows;

    public bool HasShelf => _slotSheet != null;

    private void OpenAlone(Page page) => (_page, _time, _alone, _veiled, Visible) = (page, 0, true, true, true);

    /// <summary>Load dal titolo: i due posti del gioco, e sotto, se ci sono, i salvataggi che fa Burroughs da sé.</summary>
    public void Reclaim()
    {
        _berths = SaveShelf.Slots.Concat(new[] { Story.Auto, Story.Kept }.Where(Story.Taken)).ToArray();
        // Coi due posti del gioco vuoti si parte dal più recente dei nostri: se no si apre su "No Data" e pare che non ci sia niente (nostro, 1/1).
        (_saving, _slot) = (false, SaveShelf.Slots.Any(Story.Taken) || Story.Saves() is not { Count: > 0 } all ? 0 : Math.Max(0, Array.IndexOf(_berths, all[0].Name)));
        LookAtSlots();
        OpenAlone(Page.Saves);
    }

    /// <summary>Dove sta un salvataggio fra i posti di adesso, contando da quello scelto; per chi gioca da solo.</summary>
    internal int Towards(string name) => Array.IndexOf(_berths, name) - _slot;

    public void Tune()
    {
        (_were, _tone) = (Sounds.Levels, 0);
        OpenAlone(Page.Sound);
    }

    private void MoveTone(int across, int down)
    {
        if (down != 0)
        {
            int to = Turn(_tone, down, Volumes.Rows);
            if (to != _tone) _heard(BattleMenu.Shifts);
            _tone = to;
        }
        else if (across != 0) SetTone(Sounds.Levels.With(_tone, Sounds.Levels.Step(_tone) + across));
    }

    /// <summary>Ai capi non suona niente; le voci si provano con una voce, il resto col suono di una scelta.</summary>
    private void SetTone(Volumes to)
    {
        bool moved = to.Step(_tone) != Sounds.Levels.Step(_tone);
        Sounds.Tune(to);
        if (!moved) return;
        if (_tone == 2) Voiced(Sample); else _heard(BattleMenu.Decides);
    }

    /// <summary>X suona sempre, anche se la riga era già a posto.</summary>
    private void ResetTone()
    {
        if (_inquiry.Busy) return;
        if (_tone == 2 || Sounds.Levels.Step(_tone) == Volumes.First.Step(_tone)) _heard(BattleMenu.Decides);
        SetTone(Sounds.Levels.Reset(_tone));
    }

    private void AcceptTones() =>
        Ask(new[] { new DialoguePage("", _levelLines.GetValueOrDefault(SureOfTones, "").TrimEnd('\n'), 0) }, _levelLines.GetValueOrDefault(SureAnswers, "").Split('\n', StringSplitOptions.RemoveEmptyEntries), 0,
            answer => { if (answer != 0) return; Tuned(); Visible = false; }, waits: true);

    private void LeaveTones()
    {
        Sounds.Tune(_were);
        Visible = false;
    }

    private string ToneHelp => _tones[_tone].Help;

    // Posti e misure sono quelli di Pocky a schermo singolo (config/hud_layouts.txt, "sound").
    private void SettleTones(Node2D on)
    {
        var view = GetViewportRect().Size;
        float pixel = view.Y / 240, zoom = 0.98f * pixel;
        on.DrawSetTransform(new Vector2(view.X / 2 - (28 + 132) * zoom, 22 * pixel - 18 * zoom), 0, new Vector2(zoom, zoom));
    }

    private bool Lit(int tone) => tone == _tone && !_inquiry.Busy;

    private void DrawToneGrounds()
    {
        SettleTones(_levelGlow);
        for (int i = 0; i < Volumes.Rows; i++) _levelSheet.Draw(_levelGlow, Lit(i) ? ToneLit : LevelGround, _levelSheet.Place(FirstTone + i).Position);
    }

    private void DrawTones()
    {
        SettleTones(_levelFront);
        for (int i = 0; i < Volumes.Rows; i++)
        {
            var at = _levelSheet.Place(FirstTone + i).Position;
            foreach (int k in LevelFrame.Concat(ToneRail)) _levelSheet.Draw(_levelFront, k, at);
            if (Lit(i)) foreach (int k in ToneAround) _levelSheet.Draw(_levelFront, k, at, new Color(1, 1, 1, Fluent.Of(Beats.Cursor, Clock)));
            _levelSheet.Draw(_levelFront, Lit(i) ? ToneResetLit : ToneReset, at);
            _levelSheet.Draw(_levelFront, ToneKnob, at + _levelSheet.Place(FirstNotch + Sounds.Levels.Step(i)).Position);
            _small.Draw(_levelFront, _tones[i].Name, at + _levelSheet.Place(LevelHead).Position, Lit(i) ? new Color(0x72E027FF) : DeedName);
        }
    }

    private void DrawToneFoot(Vector2 view, float pixel)
    {
        float small = 0.8f * pixel;
        // I fondi si sommano a ciò che hanno sotto: nel gioco è il grigio dello schermo di sotto.
        SettleTones(this);
        for (int i = 0; i < Volumes.Rows; i++) { var box = _levelSheet.Place(FirstTone + i); _back.Draw(this, 0, box, null, box); }
        DrawSetTransform(new Vector2(view.X / 2 - 160 * small, 190 * pixel - 188 * small), 0, new Vector2(small, small));
        DrawHelp();
        DrawSetTransform(new Vector2(view.X - 2 * pixel - 320 * small, 221 * pixel - 221 * small), 0, new Vector2(small, small));
        _back.Draw(this, 0, new Rect2(0, 221, 320, 19), null, new Rect2(0, 221, 320, 19));
        DrawKeys();
    }
}
