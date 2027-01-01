using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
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
    private const int Shout = 0x241, Rustle = 0x1F5, BladeAt = 3;
    private int _opened;
    private void Beckon()
    {
        if (_opened++ % 3 == 0) _sounds?.Play(Shout);
        _sounds?.Play(Rustle);
    }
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
        if (_sounds?.At(gone ? Banishes : Bites) is not { } source) return;
        _cries.Add((source, To(at) + Godot.Vector3.Up * 110));
        AddChild(source);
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
        if (File.Exists(system) && File.Exists(floors))
        {
            var (table, rules) = (TbcrFile.Parse(File.ReadAllBytes(floors)), TbcrFile.Parse(File.ReadAllBytes(system)));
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
        if (far >= 1200 || _sounds?.At(Others + (far < 400 ? 0 : far < 800 ? 2 : 4) + (one ? 1 : 0)) is not { } source) return;
        AddChild(source);
        _cries.Add((source, To(at)));
    }

    private const int Others = 0x226, Rungs = 0x212, Grasps = 0x240, Void = 0xE7, Yelp = 0x23B;

    private void Tread()
    {
        var swing = _walker.Swing;
        if (_walker.Slash == BladeAt) _sounds?.Play(swing.Sound);
        if (_walker.Slash == BladeAt - swing.Early) _sounds?.Play(swing.Voice + _whim.Next(3));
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
        if (_floors?.StepAt(at) is > 0 and var ground) _sounds?.Play(ground + _whim.Next(4));
        Swish();
    }

    /// <summary>I panni, una volta un suono e una l'altro; <paramref name="which"/> ne vuole uno preciso.</summary>
    private void Swish(int? which = null)
    {
        _swish = which ?? _swish ^ 1;
        int body = Party.Hero?.Worn.FirstOrDefault(g => g.Kind == GearKind.Body)?.Id ?? Hero.Uniform[1];
        _sounds?.Play(Clothes + 2 * _rustles.GetValueOrDefault(body) + _swish);
    }

    /// <summary>Che cosa si sente e si vede di chi sta passando.</summary>
    private void Heed(Passage passage)
    {
        var at = passage.At;
        if (passage.Dusty) _dust.Burst(at);
        if (passage.Shock is { Steps: > 0 } shock) _tremor.Shake(shock.Steps, shock.By);
        switch (passage.Noise)
        {
            case Noise.Rustle: Swish(passage.Gesture == Gesture.Rise ? 0 : 1); break;
            case Noise.Grips: _sounds?.Play(Rungs); Swish(); _sounds?.Play(Grasps); break; // 0x002D4BA4
            case Noise.Rung: _sounds?.Play(Rungs + passage.Rung); Swish(); break;
            case Noise.Lifts: _sounds?.Play(0xC0); _things?.Kindle(To(at)); break; // 0x00272FB4
            case Noise.Pulls: _sounds?.Play(0xC1); break; // 0x00273118
            case Noise.Swept: Swish(0); _sounds?.Play(Yelp); break; // 0x002731E0
            case Noise.Plunges: _sounds?.Play(Void); break; // 0x002EAAD0
            case Noise.Foot: Tramp(at, passage.Facing, 20, 20); break;
            case Noise.Leaves or Noise.Lands:
                bool lands = passage.Noise == Noise.Lands;
                if (_floors?.LeapAt(at, lands) is > 0 and var thud) _sounds?.Play(thud);
                Swish();
                _sounds?.Play((lands ? Falls : Jumps) + _whim.Next(2));
                break;
        }
    }
}
