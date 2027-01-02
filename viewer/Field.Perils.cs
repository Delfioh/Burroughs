using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Field;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>I pavimenti che fanno male: chi ci cammina si scotta, o finisce in un laccio. Le regole stanno in <see cref="Ordeal"/> e <see cref="Scorch"/>.</summary>
public partial class Field
{
    /// <summary>Il pavimento che brucia (0x00272AC0), la voce di Flynn, una di due (0x00272B24), e quella di quando il laccio scatta (0x002727F0).</summary>
    private const int Scalds = 0x186, Ouch = 0x238, Snared = 0x23A;
    /// <summary>Di quanto trema la terra, e per quanti passi (0x00272A98).</summary>
    private const int ScaldShakes = 10, ScaldBy = 20;

    /// <summary>La scossa del veleno (0x00256524): quindici passi, più forte sulla mappa del mondo, dove si guarda da lontano.</summary>
    private const int AcheShakes = 15, AcheBy = 80, AcheByAfar = 480;

    private readonly int _ails = int.TryParse(Viewer.Argument("stati"), out int given) ? given : 0; // per le foto
    private readonly GameRandom _harms = new(Viewer.Luck);
    private Ordeal _ordeal;
    private Node3D _snare;
    private int _jaws = -1;

    /// <summary>Dopo ogni passo a piedi: dove si è finiti fa male? Il laccio viene dopo e vince (0x001FB114).</summary>
    private void Beware(float moved)
    {
        if (_zones == null) return;
        bool burns = _zones.Burns(_walker.Body);
        if (_floors != null) _floors.Burns = burns;
        bool scalds = Story.Now.Scorch.Step(burns, moved, Scorch.Slow(_map, _zone));
        if (_zones.Spring(_walker.Body, Story.Hoarded.Sprung) > 0)
        {
            _ordeal = new Ordeal(Harm.Snare);
            Story.Now.Deeds.Add(Deed.Traps);
        }
        else if (scalds) _ordeal = new Ordeal(Harm.Burn);
    }

    private Ambushes _ambushes;

    /// <summary>Dopo ogni passo a piedi: qualcuno aspettava qui (0x001FB140).</summary>
    private void Startle(System.Numerics.Vector3 before)
    {
        if (_ambushes == null || _prowlers == null || Asleep) return;
        foreach (var a in _ambushes.Step(_walker.Body, before, _walker.Facing))
        {
            if (a.Once != 0) Story.Flags.Add(a.Once);
            _prowlers.Spring(a, _eye.Angle);
            GD.Print($"agguato {a.Kind} in {_map}/{_zone}, Flynn a {_walker.Shown}");
        }
    }

    /// <summary>Uno è saltato giù: prima la polvere (0x002DF8D4), poi trema la terra (0x0020CBF0).</summary>
    private void Lands(System.Numerics.Vector3 at, bool down)
    {
        if (!down) _dust.Burst(at);
        else _tremor.Shake(15, 30);
    }

    /// <summary>Il veleno, camminando.</summary>
    private void Throb(float moved)
    {
        if (_map == Quiet || moved <= 0 || Party.Hero == null || !Story.Now.Ache(moved, Wide)) return;
        Ring(Scalds, To(_walker.Shown));
        _tremor.Shake(AcheShakes, Wide ? AcheByAfar : AcheBy);
        GD.Print($"veleno: {string.Join(", ", Party.Afield.Select(f => $"{f.Name} {f.Hp}/{f.MaxHp}"))}");
    }

    private void Suffer(System.Numerics.Vector2 stick, bool mashed)
    {
        _ordeal.Step(stick, mashed);
        if (_ordeal.Rustles) Swish();
        if (_ordeal.Strikes && _ordeal.Kind == Harm.Snare)
        {
            Ring(Snared, _walker.Shown, _walker.Facing, Mouth, Head);
            Clamp();
            GD.Print($"laccio in {_map}/{_zone}, Flynn a {_walker.Shown}");
        }
        else if (_ordeal.Strikes)
        {
            Ring(Scalds, To(_walker.Shown));
            Ring(Ouch + _whim.Next(2), _walker.Shown, _walker.Facing, Mouth, Head);
            _tremor.Shake(ScaldShakes, ScaldBy);
            int lost = Party.Hero == null ? 0 : Story.Now.Scald(Scorch.Percent(_map, _zone), Scorch.Poisons(_map, _zone), _harms);
            GD.Print($"scottato a {_walker.Shown}: {lost} PV in tutto, {string.Join(", ", Party.Afield.Select(f => $"{f.Name} {f.Hp}/{f.MaxHp}{(f.Has((int)Ailment.Poison) ? " avvelenato" : "")}"))}");
        }
        if (_ordeal.Loosens) Bite(2);
        _figure.Take(_ordeal.Pose.Clip, _ordeal.Pose.Blend);
        if (_ordeal.Over) _ordeal = null;
    }

    /// <summary>Il laccio attorno a Flynn: `u006`, invisibile finché non scatta (0x0019DCE0). Si chiude in 40 passi, poi tiene, e quando molla sparisce dopo 30 (0x0019DC34).</summary>
    private void Clamp()
    {
        Unclamp();
        string file = Path.Combine(_folder, "oggetti", "u006.glb");
        if (!GameFiles.Exists(file) || GlbScene.Copy(file, out _) is not { } model) return;
        AddChild(_snare = model);
        (model.Position, model.Rotation) = (To(_walker.Shown), new Vector3(0, Mathf.DegToRad(_walker.Facing), 0));
        Air(model, _dressed, System.Array.Empty<string>());
        GlbScene.Shine(_place, model);
        Bite(0);
    }

    private void Bite(int clip)
    {
        _jaws = clip < 0 || _snare == null ? -1 : 0;
        if (_jaws < 0 || GlbScene.Player(_snare) is not { } player) return;
        string name = $"u006_m{clip:00}";
        if (!player.HasAnimation(name)) return;
        player.GetAnimation(name).LoopMode = clip == 1 ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
        player.Play(name);
        _bites = clip;
    }

    private int _bites;
    private const int Clenches = 40, Fades = 30;

    private void Gnaw()
    {
        if (_snare == null || _jaws < 0) return;
        _jaws++;
        if (_bites == 0 && _jaws >= Clenches) Bite(1);
        else if (_bites == 2 && _jaws > Fades) Unclamp();
    }

    private void Unclamp()
    {
        if (_snare != null && IsInstanceValid(_snare)) { RemoveChild(_snare); _snare.QueueFree(); }
        (_snare, _jaws) = (null, -1);
    }

    /// <summary>Si combatte, o si va altrove: niente resta a metà.</summary>
    private void Unharmed() { _ordeal = null; Unclamp(); }
}
