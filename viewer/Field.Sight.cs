using System.IO;
using Godot;
using Burroughs.Field;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// La prima volta sulla mappa di Tokyo (stato 0x39 di 0x001D3D40, pedina 8 di 0x002650F0): Flynn sta fermo in mezzo a Ueno, il Guanto apre un cartello sopra di lui
/// mentre cerca (`scr_lmap1st`), poi compare il nome del posto e si comincia a camminare.
/// </summary>
public partial class Field
{
    private const int TokyoSeen = 1321, SightHears = 240, SightRests = 90, SightEnds = SightRests + 30;
    private static readonly System.Numerics.Vector3 SightAt = new(-565, 0, -4709);
    private const float SightSize = 50;
    private static readonly (int At, int Sound)[] SightSounds = { (2, 0x1000179), (45, 0x1000202), (156, 0x1000201), (240, 0x10001FE) };

    private sealed class Sight
    {
        public FilmedScene Board { get; init; }
        public int Age { get; set; }
        /// <summary>I passi da quando il cartello ha finito.</summary>
        public int Rest { get; set; } = -1;
    }

    private Sight _sight;

    /// <summary>Se è la prima volta comincia la scena, e il resto dell'arrivo aspetta.</summary>
    private bool Behold()
    {
        string signs = Path.Combine(_folder, "segni");
        if (_map != WorldRegion.Tokyo || _zone != 1 || Raised(TokyoSeen) || _director == null || !GameFiles.Exists(Path.Combine(signs, "lmap_fast.glb"))) return false;
        Settle(SightAt, _walker.Facing);
        _sight = new Sight { Board = new FilmedScene(this, signs, "lmap_fast") };
        GlbScene.Shine(_place, _sight.Board.Model);
        (_sight.Board.Model.Position, _sight.Board.Model.Scale, _sight.Board.Model.Visible) = (To(_walker.Shown), Vector3.One * SightSize, true);
        _director.Stage.Leave(); // da qui in poi il sipario si alza da sé
        _director.StartOnMap(_folder, "scr_lmap1st");
        GD.Print("prima volta sulla mappa di Tokyo");
        return true;
    }

    private void Unfold()
    {
        var sight = _sight;
        if (_director.Running) _director.Step();
        Drift();
        if (sight.Rest < 0)
        {
            foreach (var (at, sound) in SightSounds) if (at == sight.Age) _sounds?.Play(sound);
            sight.Board.Pose(sight.Age);
            if (++sight.Age > SightHears && sight.Age >= sight.Board.Steps && !_director.Running) sight.Rest = 0;
            return;
        }
        if (++sight.Rest == SightRests) Greet(20); // 0x00265300
        if (sight.Rest == SightRests + 1) sight.Board.Model.QueueFree();
        if (sight.Rest < SightEnds) return;
        _sight = null;
        _director.Stage.Leave();
        Story.Flags.Add(TokyoSeen);
        Summon();
        Remember();
    }

    /// <summary>Il sogno del prologo: il gioco non ne dice mai il nome.</summary>
    private const int Vision = 36;

    /// <summary>
    /// Il nome del posto in cui si arriva (0x00277DCC). Tace nel sogno del prologo, nei luoghi mai esaminati, e nel primo Dominio finché uno script non l'ha fatto conoscere
    /// (è la voce 41 fra i luoghi esaminati; i salvataggi di prima del 31/12 sera ci scrivevano 24).
    /// </summary>
    private void Greet(int after = 0, bool there = false)
    {
        if (_map == Vision || Unknown || _maze?.Number == 1 && Story.Underway && !Story.Now.Surveyed.Contains(FirstDomain) && !Story.Now.Surveyed.Contains(ZoneName.Domains)) return;
        _title?.Announce(NameHere, after, there: there);
    }
}
