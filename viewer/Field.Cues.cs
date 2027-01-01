using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Field;
using Burroughs.Formats;
using Godot;
using Point = System.Numerics.Vector3;

namespace Burroughs.Viewer;

/// <summary>
/// Il giro degli inneschi: per ogni riga che lega uno script a un punto della mappa (<see cref="DoorwayRule"/>) si accende solo ciò che la fa valere, si mette Flynn davanti a quel
/// punto, e si guarda che parta proprio quello script. Non prova la scena (<see cref="SceneTour"/>) né la strada per arrivarci (<see cref="Tour"/>): prova il filo in mezzo.
///   godot --headless --path viewer Field.tscn -- --giro-inneschi=tutti     oppure i numeri delle mappe
/// </summary>
public partial class Field
{
    private Queue<DoorwayRule> _cues;
    private int _cued, _mute;

    private bool Cues(string which)
    {
        if (which == null) return false;
        var maps = which == "tutti" ? null : which.Split(',').Select(int.Parse).ToHashSet();
        var where = _allDoors.GroupBy(d => d.Id).ToDictionary(g => g.Key, g => g.First());
        foreach (var lost in _rules.Where(r => maps == null && !where.ContainsKey(r.Id))) GD.Print($"[inneschi] senza punto: {lost}");
        _cues = new(_rules.Where(r => where.TryGetValue(r.Id, out var d) && (maps == null || maps.Contains(d.Map)) && Prepared(d.Map, d.Part)).OrderBy(r => (where[r.Id].Map, where[r.Id].Part)));
        GD.Print($"[inneschi] {_cues.Count} righe");
        return true;
    }

    private void Cue()
    {
        for (int i = 0; i < 20; i++)
        {
            if (!_cues.TryDequeue(out var rule))
            {
                GD.Print($"[inneschi] FINE: {_cued} partiti, {_mute} muti");
                _cues = null;
                SetProcess(false);
                Viewer.Close(GetTree(), _mute > 0 ? 1 : 0);
                return;
            }
            var door = _allDoors.First(d => d.Id == rule.Id);
            string wrong;
            try { wrong = Untold(rule, door); }
            catch (Exception e) { wrong = $"GUASTO {e.GetType().Name} {e.Message} {(e.StackTrace ?? "").Split('\n').FirstOrDefault()}"; }
            _director.Drop();
            (_met, _passage, _leaving) = (null, null, null);
            if (wrong == null && rule.Quest == 0 && rule.Number is > 0 and <= 600 && _director.Knows(rule.Script)) wrong = Stopped(rule, door);
            if (wrong == null) _cued++;
            else { _mute++; GD.Print($"[inneschi] {wrong}: {(rule.Room > 0 ? $"stanza {rule.Room}" : rule.Script)}, {door.Kind} {door.Id:x8}, mappa {door.Map}, zona {door.Part}, a {door.At}, dopo {rule.After}, fino a {rule.Until}, incarico {rule.Quest}"); }
            _director.Drop();
            (_met, _passage, _leaving, _finding, _lesson, _sight) = (null, null, null, null, null, null);
        }
    }

    /// <returns>Che cosa non va, o niente.</returns>
    private string Untold(DoorwayRule rule, Doorway door)
    {
        _director.Here = door.Map;
        if (rule.Room == 0 && !_director.Knows(rule.Script)) return rule.Script is "0" or "" ? "senza script" : "script che non c'è";
        Story.Flags.Clear();
        if (rule.After > 0) Story.Flags.Add(rule.After);
        if (rule.Quest > 0) return Quested(rule, door);
        // Quelle prima di lei si spengono, se si può.
        foreach (var first in _rules.TakeWhile(r => r != rule).Where(r => r.Id == rule.Id && r.Quest == 0))
            if (first.Holds(Raised) && first.Until > 0 && first.Until != rule.Until) Story.Flags.Add(first.Until);
        return _rules.First(r => r.Id == rule.Id && r.Holds(Raised, Taken)) != rule ? "coperta da un'altra" : Knocked(rule, door);
    }

    private const string Refusal = "scr_sq_mq_hajiki";

    /// <summary>La stessa riga con un incarico in corso: il punto sparisce, resta com'è, o Burroughs dice di no.</summary>
    private string Stopped(DoorwayRule rule, Doorway door)
    {
        const int any = 250; // nessun punto parla di lui
        Story.Quests.Active = any;
        try
        {
            string heard = Knocked(rule, door);
            if (!rule.Halted(any)) return heard == null ? null : $"FERMA E NON DOVEVA ({heard})";
            return rule.Stance < 2 ? heard == "il punto non c'è" ? null : "C'È E NON DOVEVA" : heard?.Contains(Refusal) == true ? null : $"PARTE E NON DOVEVA ({heard})";
        }
        finally { Story.Quests.Active = 0; (_halted, _retreat) = (null, null); }
    }

    private string Quested(DoorwayRule rule, Doorway door)
    {
        Story.Quests.Begin(rule.Quest);
        try { return Knocked(rule, door); }
        finally { Story.Quests.End(rule.Quest); }
    }

    private string Knocked(DoorwayRule rule, Doorway door)
    {
        if (_map != door.Map || _zone != door.Part) Move(door.Map, door.Part); else Refresh();
        if (!_doors.All.Any(d => d.Id == door.Id)) return "il punto non c'è";
        string heard = null;
        foreach (float turn in new[] { 180f, 0, 90, 270 })
            foreach (float away in new[] { 0f, -80, 80, -160 })
            {
                float facing = Turn.Whole(door.Facing + turn);
                Settle(door.At + Turn.Forward(facing) * away, facing);
                for (int n = 0; n < (away < 0 ? 24 : 3); n++)
                {
                    _press = n % 3 == 1 ? door.Kind == DoorwayKind.Hole ? Press.Down : Press.Act : default;
                    Step(away < 0 ? new System.Numerics.Vector2(0, 1) : default, 0);
                    if (_asked is { } asks && Dreads(asks) && _rules.FirstOrDefault(r => r.Id == asks.Id && r.Holds(Raised, Taken))?.Script == rule.Script) { _asked = null; _director.Drop(); return null; }
                    if (_director is { Running: true }) { if (_director.At.StartsWith(rule.Script + ",")) return null; if (heard?.StartsWith(Refusal) != true) heard = _director.At; _director.Drop(); break; }
                    if (rule.Room > 0 && _leaving?.Kind == DoorwayKind.Room && _leaving.ToMap == rule.Room) return null;
                    if (_passage?.Door.Kind == DoorwayKind.Hole && _below == rule.Script) { _passage = null; return null; }
                    if (_due is { } due) { _due = null; if (due.Script == rule.Script) return null; heard = due.Script; break; }
                    if (_leaving != null || _passage != null) { heard = $"si passa ({_leaving?.Kind ?? door.Kind})"; (_leaving, _passage) = (null, null); break; }
                    if (_met != null) { _met = null; break; }
                }
            }
        return heard == null ? "MUTO" : $"PARTE ALTRO ({heard})";
    }
}
