using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Field;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>Che cosa si sente camminando: la musica della zona, i passi, la spada. Numeri e momenti visti passare in Pocky, le scelte lette nel codice.</summary>
public partial class Field
{
    /// <summary>
    /// I piedi si posano ai fotogrammi 2 e 11 della corsa, che ne dura 18 (0x002744AC): ogni volta i panni, il pavimento, uno a caso di
    /// quattro, e uno sbuffo di polvere. Il pavimento lo dice <see cref="FloorTable"/>; i panni sono tre coppie, secondo il busto (0x0027FF10).
    /// </summary>
    private const int Clothes = 0x1F5, Stride = 18;
    /// <summary>La voce di chi salta e di chi atterra: due per tipo, a caso (0x00271B24, 0x00271CB4).</summary>
    private const int Jumps = 0x23C, Falls = 0x23E;
    /// <summary>La lama (0x002C91B8), con uno di tre fruscii. Il grido e il fruscio dei vestiti sono di Flynn che apre il menu, il grido una volta su tre (0x001BB4CC): la spada non grida.</summary>
    private const int Shout = 0x241, BladeAt = 3;
    private int _opened;
    private void Beckon()
    {
        if (_opened++ % 3 == 0) _sounds?.Play(Shout);
        Swish(0);
    }

    /// <summary>
    /// A sound that starts from a point of the map and stays there (0x002920E4): the farther from the camera, the softer. The game plays this way all that Flynn and the map do; what he picks up,
    /// lids, doors, columns of light and the menu have no place, and come out full (0x002BF9E8, 0x002B91C4).
    /// </summary>
    private void Ring(int number, Vector3 at)
    {
        if (_sounds?.At(number) is not { } source) return;
        _cries.Add((source, at));
        AddChild(source);
        Hear(source, (at - _camera.Position) * Nearness, _camera.Basis.X);
    }

    /// <summary>The same, from Flynn: so far ahead of him and so far above his feet.</summary>
    private void Ring(int number, System.Numerics.Vector3 feet, float facing, float ahead, float up)
    {
        float turn = Mathf.DegToRad(facing);
        Ring(number, To(feet) + new Vector3(MathF.Sin(turn) * ahead, up, MathF.Cos(turn) * ahead));
    }

    /// <summary>Flynn's voice: 50 ahead and 150 up, 100 when he lands (0x00271B44, 0x00271CC8). The blade is farther out (0x002C91C4), its cry between the two (0x002C9220).</summary>
    private const float Mouth = 50, Head = 150, Crouched = 100, Edge = 150, Hilt = 130, Effort = 60, Chest = 140;

    private const int Caught = 0x184;
    /// <summary>La barriera di un Dominio che si passa (0x001BA898, 0x001BC6C0); chi raccoglie (0x00270D50), e il coperchio di un forziere o di un armadietto (0x00270DDC).</summary>
    private const int Veil = 0xBC, Takes = 0x16D, Lid = 0xA7;

    /// <summary>La spada che prende un nemico, e quella che lo caccia via (0x00253D84): un metro e dieci da terra.</summary>
    private const int Bites = 0x185, Banishes = 0x187;

    private Func<int, int> _levelOf;
    /// <summary>Estoma Sword è attiva e il gruppo vale meno di Flynn.</summary>
    private bool Slight(int group) => Story.Now.Estoma && Party.Hero is { } hero && _levelOf?.Invoke(group) < hero.Level;

    private void Hit(System.Numerics.Vector3 at, bool gone)
    {
        Story.Now.Deeds.Add(Deed.Struck); // 0x002D2B1C
        Traced.Note($"colpito, cacciato {gone}: Estoma {Story.Now.Estoma}, Flynn {Party.Hero?.Level}");
        if (gone) Godot.GD.Print("Estoma Sword: un nemico è sparito");
        Ring(gone ? Banishes : Bites, To(at) + Vector3.Up * 110);
    }

    private Sounds _sounds;
    private readonly Random _whim = new();
    private int _running, _tune, _swish;
    private readonly Dust _dust = new();
    private Smoke _smoke;
    private Dictionary<int, int> _rustles = new();
    private ZoneName _titled;
    private FloorTable _floors;
    private FloorZones _zones;

    private void Hearken(string all) => _sounds = Sounds.Of(this, Path.Combine(all, "suoni"));

    /// <summary>La zona ha la sua musica, e la mappa la tiene accesa ogni volta che nessuno script comanda (0x00266D10).</summary>
    private void Settled(string folder)
    {
        _titled = _titles.Zone(_map, _map == ZoneName.Domains ? 1 : _zone);
        (_floors, _zones) = (null, null);
        string system = Path.Combine(folder, "MapSystemTable.tbb"), floors = Path.Combine(folder, "MapYukaTable.tbb");
        if (GameFiles.Exists(system) && GameFiles.Exists(floors))
        {
            var (table, rules) = (TbcrFile.Parse(GameFiles.ReadAllBytes(floors)), TbcrFile.Parse(GameFiles.ReadAllBytes(system)));
            (_floors, _zones, _rustles) = (FloorTable.Of(rules, table, _map, _zone), FloorZones.Of(table, _map, _zone), FloorTable.Rustles(rules));
        }
        Tune();
    }

    private void Tune()
    {
        bool hunt = _director?.Stage.Quests.GetValueOrDefault(Story.Quests.Active)?.Kind == QuestKind.Hunt;
        _tune = (int)((_titled?.Plays(Raised, _zone, Story.Quests.Active, hunt, Unknown) ?? 0) & 0xFFFFFF);
        if (_director != null) (_director.Home, _director.Rehome) = (_tune, Tune);
    }

    /// <summary>Si è arrivati in silenzio: la musica del posto aspetta il primo evento (0x0027D360).</summary>
    internal static bool Hushed;
    private bool _silenced;

    private void Hum()
    {
        if (Hushed) { if (!_silenced) _sounds?.Music(0, falls: Burroughs.Events.EventStage.MusicEnds); _silenced = true; return; }
        Tune();
        if (_tune != 0) _sounds?.Resume(_tune);
    }

    /// <summary>I passi degli altri (0x00274FF0): due rumori, uno per piede, e altri due coppie per chi è più lontano.</summary>
    private void Footfall(System.Numerics.Vector3 at, bool one)
    {
        float far = (at - _walker.Shown).Length();
        if (far < 1200) Ring(Others + (far < 400 ? 0 : far < 800 ? 2 : 4) + (one ? 1 : 0), To(at));
    }

    private const int Others = 0x226, Rungs = 0x212, Grasps = 0x240, Void = 0xE7, Yelp = 0x23B;

    private void Tread()
    {
        var swing = _walker.Swing;
        if (_walker.Slash == BladeAt) Ring(swing.Sound, _walker.Shown, _walker.Facing, Edge, Hilt);
        if (_walker.Slash == BladeAt - swing.Early) Ring(swing.Voice + _whim.Next(3), _walker.Shown, _walker.Facing, Effort, Head);
        if (_walker.Slash == BladeAt + 3 && swing.Shakes.Steps > 0) _tremor.Shake(swing.Shakes.Steps, swing.Shakes.By); // 0x002C9538
        if (!_walker.Moving || _walker.Slash >= 0) { _running = 0; return; }
        int foot = ++_running % Stride;
        if (foot is not (1 or 1 + Stride / 2)) return;
        Tramp(_walker.Shown, _walker.Facing, foot == 1 ? -20 : 20, 40);
    }

    /// <summary>Un piede a terra: polvere, pavimento, panni (0x002744E4).</summary>
    private void Tramp(System.Numerics.Vector3 at, float facing, float aside, float ahead)
    {
        _dust.Foot(at, facing, aside, ahead);
        if (_floors?.StepAt(at) is > 0 and var ground) Ring(ground + _whim.Next(4), To(at) + new Vector3(_whim.Next(-20, 21), 0, _whim.Next(-20, 21))); // 0x0025BEB8
        Swish(null, at);
    }

    /// <summary>I panni, una volta un suono e una l'altro; <paramref name="which"/> ne vuole uno preciso.</summary>
    private void Swish(int? which = null, System.Numerics.Vector3? feet = null)
    {
        _swish = which ?? _swish ^ 1;
        int body = Party.Hero?.Worn.FirstOrDefault(g => g.Kind == GearKind.Body)?.Id ?? Hero.Uniform[1];
        Ring(Clothes + 2 * _rustles.GetValueOrDefault(body) + _swish, To(feet ?? _passage?.At ?? _walker.Shown) + new Vector3(_whim.Next(-15, 16), Chest + _whim.Next(-10, 11), _whim.Next(-15, 16)));
    }

    /// <summary>Che cosa si sente e si vede di chi sta passando.</summary>
    private void Heed(Passage passage)
    {
        var at = passage.At;
        if (passage.Dusty) _dust.Burst(at);
        if (passage.Shock is { Steps: > 0 } shock) _tremor.Shake(shock.Steps, shock.By);
        switch (passage.Noise)
        {
            case Burroughs.Field.Noise.Rustle: Swish(passage.Gesture == Gesture.Rise ? 0 : 1); break;
            case Burroughs.Field.Noise.Grips: Ring(Rungs, To(at)); Swish(); Ring(Grasps, at, passage.Facing, Mouth, Head); break; // 0x002D4BA4
            case Burroughs.Field.Noise.Rung: Ring(Rungs + passage.Rung, To(at)); Swish(); break;
            case Burroughs.Field.Noise.Lifts: _sounds?.Play(0xC0); _things?.Kindle(To(at)); break; // 0x00272FB4
            case Burroughs.Field.Noise.Pulls: _sounds?.Play(0xC1); break; // 0x00273118
            case Burroughs.Field.Noise.Swept: Swish(0); Ring(Yelp, at, passage.Facing, Mouth, Head); break; // 0x002731E0
            case Burroughs.Field.Noise.Plunges: _sounds?.Play(Void); break; // 0x002EAAD0
            case Burroughs.Field.Noise.Foot: Tramp(at, passage.Facing, 20, 20); break;
            case Burroughs.Field.Noise.Leaves or Burroughs.Field.Noise.Lands:
                bool lands = passage.Noise == Burroughs.Field.Noise.Lands;
                if (_floors?.LeapAt(at, lands) is > 0 and var thud) Ring(thud, To(at));
                Swish();
                Ring((lands ? Falls : Jumps) + _whim.Next(2), at, passage.Facing, Mouth, lands ? Crouched : Head);
                break;
        }
    }
}
