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
/// The two pages that open from the title, without the rest of the menu: "Load Game", which is the Burroughs one, and "Audio Settings" (0x002F4CA0 opens it, 0x001EA928 runs it). Here the volumes are
/// heard while they are moved; A asks for confirmation, B puts them back as they were.
/// </summary>
public partial class CampMenu
{
    // Clips of "config": the three panels, their background, the frame of the chosen one, the rail with its two ends, the slider with its eleven positions, "Reset"
    private const int FirstTone = 31, ToneLit = 13, ToneKnob = 49, FirstNotch = 91, ToneReset = 27, ToneResetLit = 28;
    private static readonly int[] ToneAround = { 22, 23, 24, 25 }, ToneRail = Enumerable.Range(35, 14).Concat(new[] { 52, 53, 56, 57 }).ToArray();
    /// <summary>The question in config.mbm, and the test voice (0x001EAD78).</summary>
    private const int SureOfTones = 3, Sample = 10002;

    private bool _alone;
    private TitleItem[] _tones = Array.Empty<TitleItem>();
    private int _tone;
    private Volumes _were = Volumes.First;

    /// <summary>The confirmed volumes: they also apply to the next save that is opened.</summary>
    public Action Tuned { get; set; } = () => { };
    /// <summary>Plays a voice.</summary>
    public Action<int> Voiced { get; set; } = _ => { };
    /// <summary>The voice of a line said by the menu, with its mode: Mido at the Cathedral, and Burroughs asking whether to buy. And how to silence it.</summary>
    public (Action<int, int> Say, Action Hush) Voices { set => (_inquiry.Stage.Voice, _inquiry.Stage.Hush) = value; }

    private void ReadTones(string folder)
    {
        string table = Path.Combine(folder, "..", "titolo", "TitleTable.tbb");
        if (GameFiles.Exists(table)) _tones = TitleItem.ReadTones(TbcrFile.Parse(GameFiles.ReadAllBytes(table))).ToArray();
    }

    public bool HasTones => _levelSheet != null && _tones.Length >= Volumes.Rows;

    public bool HasShelf => _slotSheet != null;

    private void OpenAlone(Page page) => (_page, _time, _alone, _veiled, Visible) = (page, 0, true, true, true);

    /// <summary>Load from the title: the two slots of the game, and below, if any, the saves that Burroughs makes by itself.</summary>
    public void Reclaim()
    {
        _berths = SaveShelf.Slots.Concat(new[] { Story.Auto, Story.Kept }.Where(Story.Taken)).ToArray();
        // With the two slots of the game empty it starts from the most recent of ours: otherwise it opens on "No Data" and it looks as if there is nothing (ours, not in the original).
        (_saving, _slot) = (false, SaveShelf.Slots.Any(Story.Taken) || Story.Saves() is not { Count: > 0 } all ? 0 : Math.Max(0, Array.IndexOf(_berths, all[0].Name)));
        LookAtSlots();
        OpenAlone(Page.Saves);
    }

    /// <summary>Where a save is among the current slots, counting from the chosen one; for the automatic player.</summary>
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

    /// <summary>At the ends nothing sounds; voices are tried with a voice, the rest with the sound of a choice.</summary>
    private void SetTone(Volumes to)
    {
        bool moved = to.Step(_tone) != Sounds.Levels.Step(_tone);
        Sounds.Tune(to);
        if (!moved) return;
        if (_tone == 2) Voiced(Sample); else _heard(BattleMenu.Decides);
    }

    /// <summary>X always sounds, even if the row was already right.</summary>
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

    // The places and sizes are those of the original on a single screen (config/hud_layouts.txt, "sound").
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
        // The backgrounds are added to what is under them: in the game it is the gray of the lower screen.
        SettleTones(this);
        for (int i = 0; i < Volumes.Rows; i++) { var box = _levelSheet.Place(FirstTone + i); _back.Draw(this, 0, box, null, box); }
        DrawSetTransform(new Vector2(view.X / 2 - 160 * small, 190 * pixel - 188 * small), 0, new Vector2(small, small));
        DrawHelp();
        DrawSetTransform(new Vector2(view.X - 2 * pixel - 320 * small, 221 * pixel - 221 * small), 0, new Vector2(small, small));
        _back.Draw(this, 0, new Rect2(0, 221, 320, 19), null, new Rect2(0, 221, 320, 19));
        DrawKeys();
    }
}
