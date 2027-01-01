using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Formats;
using Matrix4x4 = System.Numerics.Matrix4x4;
using Point3 = System.Numerics.Vector3;

namespace Burroughs.Viewer;

/// <summary>
/// Gli effetti di battle/effect e la telecamera che li segue. Che cosa si apre, dove e quando lo dice la regia; come si muove lo dice
/// <see cref="EffectPlay"/>, provato contro Pocky rettangolo per rettangolo.
/// </summary>
public partial class Battle
{
    /// <summary>Sui nemici gli effetti sono ingranditi 5,6 volte (0x003D9C28); sui ritratti e davanti alla telecamera no.</summary>
    private const float OnFoes = 5.6f, Closer = 2;
    private const double EffectStep = 1 / 60.0;
    /// <summary>Sui ritratti un'unità sono 32 pixel dello schermo di sotto, dal centro del ritratto (0x001AA5A0).</summary>
    private const float SeatPixels = 32;
    /// <summary>Dove stanno i quattro riquadri sullo schermo di sotto, dal suo centro (0x003DD94C).</summary>
    private static readonly Vector2[] SeatsAt = { new(-2.975f, 0.6f), new(-1, 0.6f), new(0.975f, 0.6f), new(2.95f, 0.6f) };
    /// <summary>Gli effetti senza un bersaglio stanno a dieci unità dal punto guardato, verso di noi (0x003DDA68).</summary>
    private static readonly Vector3 InView = new(0, 6.3f, 10);
    private const string Arrival = "Move_on_c", Swarming = "Move_onG_c", Defeat = "Dead_eyes";
    /// <summary>Un nemico arriva: dopo quanti passi dal vortice si comincia a vedere (uno prima in una schiera) e in quanti prende corpo (tabella 0x00439A20: 4 e 5, 3 e 4, più i due che il vortice ci mette ad aprirsi); dopo quanti la terra trema, per quanti e di quanto.</summary>
    private const int SwarmsIn = 4, ArrivesEvery = 4, Appears = 6, SwarmAppears = 5, AppearsIn = 5, LandsAfter = 6, LandsFor = 3, StruckFor = 10;
    /// <summary>La vista dell'azione si scioglie in quella ferma in 7 passi (misurato in Pocky).</summary>
    private const int SettlesIn = 7;
    private const float LandsBy = 0.16f, StruckBy = 0.5f;

    private readonly Dictionary<string, EffectFile> _effects = new();
    private readonly Dictionary<string, Texture2D> _effectPictures = new();
    private readonly List<(EffectPlay Play, int Seat)> _plays = new(); // sul ritratto di chi, -1 se sta nella scena, -2 se ci sta sopra il bagliore, -3 su tutto lo schermo di sotto
    private readonly Dictionary<object, double> _arrivals = new();
    /// <summary>Chi arriva: un nemico, o una sola figura della sua schiera.</summary>
    private static object Comer(Stander one) => one.Of > 0 ? one.Sprite : one.Who;
    private const int InScene = -1, OverGlow = -2, Below = -3;
    private EffectBoard _scene, _spills;
    private readonly EffectBoard[] _seats = { new(), new(), new(), new(), new() }; // i quattro riquadri e la finestrella di chi si porta
    private const int GuestSeat = 4;
    private double _effectClock;
    private readonly SceneTint _tint = new();
    private Point3 _tinted = SceneTint.Still;
    /// <summary>I materiali del fondale che si tengono le luci dei mostri: la tinta non li tocca.</summary>
    private IReadOnlyList<string> _litByFoes = Array.Empty<string>();
    private readonly TextureRect _last = new() { Visible = false, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = Control.MouseFilterEnum.Ignore };

    // la telecamera durante un'azione
    private CameraMove[] _moves = Array.Empty<CameraMove>();
    private Vector3 _aim;
    private CameraAim _watched;
    private float _tilt;
    private double _movedFor, _shakes, _shakesFor;
    private Vector2 _shakesBy;
    private Vector2 _shaken;
    private readonly Random _tremor = new();

    private void PrepareEffects(CanvasLayer menus)
    {
        _layers[2].AddChild(_last); // sopra il bagliore, che nella foto c'è già
        PrepareFalls();
        PrepareDepth();
        foreach (string sphere in new[] { Reflects, Absorbs }) EffectOf(sphere);
        _veil.AddSibling(_spills = new EffectBoard { ZIndex = _glow.ZIndex });
        foreach (var seat in _seats) menus.AddChild(seat);
    }

    private EffectFile EffectOf(string name)
    {
        if (_effects.TryGetValue(name, out var known)) return known;
        string file = Path.Combine(_all, "battaglia", "effetti", name + ".eft");
        EffectFile read = null;
        try { if (File.Exists(file)) read = EffectFile.Parse(File.ReadAllBytes(file)); }
        catch (InvalidDataException e) { GD.PrintErr($"effetto {name}: {e.Message}"); }
        return _effects[name] = read;
    }

    private Texture2D EffectPicture(string name)
    {
        if (_effectPictures.TryGetValue(name, out var known)) return known;
        string file = Path.Combine(_all, "battaglia", "effetti", "tex", name + ".tga");
        var image = new Image();
        bool good = File.Exists(file) && image.LoadTgaFromBuffer(File.ReadAllBytes(file)) == Error.Ok;
        return _effectPictures[name] = good ? ImageTexture.CreateFromImage(image) : null;
    }

    /// <summary>Chi si apre sui riquadri, o senza un posto suo, la scena non la colora (0x003D9BD4).</summary>
    private static bool Tints(EffectPlace place) =>
        place is not (EffectPlace.ActorSeat or EffectPlace.TargetSeat or EffectPlace.Nowhere or EffectPlace.ViewToo or EffectPlace.ViewAgain or EffectPlace.FirstSeat);

    private void Start(string name, Vector3 at, float scale, int seat = InScene, bool tints = false)
    {
        if (EffectOf(name) is not { } file) return;
        if (tints) _tint.Begin(file);
        _plays.Add((new EffectPlay(file, new Point3(at.X, at.Y, at.Z), scale) { Dissolves = Options.Fluid }, seat));
        Traced.Note($"effetto {name}");
    }

    /// <summary>Tutto quello che l'azione fa vedere, contato dal passo in cui comincia.</summary>
    /// <param name="line">In che ordine: su chi rimanda o assorbe il colpo l'effetto dell'azione non si apre, si apre la sfera (<see cref="Lands"/>).</param>
    private void Show(Staging staging, int from, Fighter who, IReadOnlyList<Fighter> targets, IReadOnlyList<Queued> line)
    {
        Open(staging.Effects, from, who, line, InScene, staging.Every);
        var foes = targets.Where(t => t.Enemy).ToArray();
        foreach (var veil in staging.Filters.Where(v => v.Always)) Later(from + veil.Step, () => Veil(veil));
        if (staging.Camera.Length == 0 || foes.Length == 0 || who.Enemy || _auto != AutoMode.Off) return; // con la battaglia automatica si resta di lato (visto in Pocky)
        Later(from, () =>
        {
            // quanto si inclina dipende da quanto il bersaglio era di lato un attimo prima
            _aim = Chest(foes[0], false) ?? Vector3.Zero;
            var size = GetViewport().GetVisibleRect().Size;
            float aside = (_camera.UnprojectPosition(_aim).X - size.X / 2) * 240 / size.Y; // in pixel dello schermo del 3DS
            _tilt = Math.Min(1, Math.Abs(aside) / 150) * (_aim.X > 0 ? -1 : 1);
            var shape = _field.FirstOrDefault(e => e.Who == foes[0]);
            _watched = new CameraAim(new Point3(_aim.X, _aim.Y, _aim.Z), shape == null ? 0 : shape.At.Z > 7.5f ? 1 : shape.At.Z < -10 ? 2 : 0, shape?.Of > 0);
            (_moves, _movedFor) = (staging.Camera, 0);
        });
    }

    private static bool OnTarget(EffectPlace place) => place is EffectPlace.Target or EffectPlace.TargetFeet or EffectPlace.TargetSeat;

    /// <param name="every">Quanti passi fra un bersaglio e il successivo: gli effetti su di loro si aprono uno alla volta (0x003D45B4, misurato in Pocky).</param>
    private void Open(StagedEffect[] effects, int from, Fighter who, IReadOnlyList<Queued> line, int layer, int every)
    {
        foreach (var effect in effects)
        {
            if (OnTarget(effect.Place))
            {
                for (int i = 0; i < line.Count; i++)
                    if (line[i] is { Spared: false, On: var f }) Later(Math.Max(0, from + effect.Step + i * every), () => StartOn(effect.File, f, effect.Place is EffectPlace.TargetFeet, Tints(effect.Place)));
                continue;
            }
            Later(Math.Max(0, from + effect.Step), () =>
            {
                if (effect.Place is not (EffectPlace.Actor or EffectPlace.ActorFeet or EffectPlace.ActorSeat))
                {
                    if (effect.Place is EffectPlace.Nowhere) Start(effect.File, Vector3.Zero, 1, Below);
                    else if (effect.Place is EffectPlace.ViewToo or EffectPlace.ViewAgain) Start(effect.File, InView + Drift, 1, Below); // lo stesso punto, ma sullo schermo di sotto
                    else if (effect.Place is EffectPlace.FirstSeat) Start(effect.File, Vector3.Zero, 1, 0);
                    else if (effect.Place is EffectPlace.View) Start(effect.File, InView + Drift, OnFoes, layer, true);
                    else Start(effect.File, Vector3.Zero, effect.Place is EffectPlace.Camera ? 1 : OnFoes, layer, Tints(effect.Place));
                    return;
                }
                StartOn(effect.File, who, effect.Place is EffectPlace.ActorFeet, Tints(effect.Place));
            });
        }
    }

    /// <summary>La sfera di chi riflette e quella di chi assorbe (voce 9 della coda, 0x00345738; nomi a 0x004006B0). Hanno il loro suono, 0x1CD e 0x1CE, nella tabella degli effetti.</summary>
    private const string Reflects = "ef_e_ref", Absorbs = "ef_e_abs";
    private void Bounce(ActionResult result, int[] after)
    {
        foreach (var one in result.Hits.Select((h, i) => (h.Target, h.Outcome, After: after[i])).Where(h => h.Outcome is Outcome.Reflected or Outcome.Absorbed).GroupBy(h => (h.Target, h.Outcome)))
            Soon(one.Min(h => h.After), () =>
            {
                string sphere = one.Key.Outcome == Outcome.Reflected ? Reflects : Absorbs;
                StartOn(sphere, one.Key.Target, false);
                _sounds.Play(_book?.SoundsOf(sphere).First ?? 0);
            });
    }

    /// <summary>Subito, o fra qualche passo.</summary>
    private void Soon(int steps, Action what) { if (steps > 0) Later(steps, what); else what(); }

    private void StartOn(string name, Fighter f, bool feet, bool tints = false, bool near = false)
    {
        int seat = Array.IndexOf(_party, f);
        if (f.Enemy) { if (Chest(f, feet) is { } at) Start(name, at, tints || near ? OnFoes * Nearness(f) : OnFoes, InScene, tints); }
        else if (f == _guest) Start(name, Vector3.Zero, 1, GuestSeat, tints);
        else if (seat is >= 0 and < 4) Start(name, Vector3.Zero, 1, seat, tints);
        else if (seat < 0 && Party.Squad.Contains(f)) Start(name, Vector3.Zero, 1, Below, tints); // chi è in riserva non ha un riquadro: in mezzo (visto in Pocky con Samarecarm)
    }

    /// <summary>Su una schiera, e su chi sta nella fila davanti, l'effetto è grande quanto è lontano il bersaglio (0x002249C0): a schermo resta uguale.</summary>
    private float Nearness(Fighter f)
    {
        if (!_field.Any(e => e.Who == f && (e.Of > 0 || e.At.Z > 7.5f)) || Chest(f, true) is not { } feet) return 1;
        return Nearness(feet);
    }
    private float Nearness(Vector3 at) => _camera.GlobalPosition.DistanceTo(at) / _camera.GlobalPosition.Length();

    /// <summary>Il petto di un nemico, dove si aprono gli effetti: due unità davanti alla figura. Di una schiera, il suo centro (0x0023CE64); i piedi, quelli del capofila.</summary>
    private Vector3? Chest(Fighter f, bool feet)
    {
        if (_field.FirstOrDefault(e => e.Who == f) is not { Sprite: var sprite } one) return null;
        if (!feet && one.Of > 0 && MiddleOf(f.Demon) is { } middle) return middle;
        float up = (feet ? sprite.Feet : sprite.Chest) * UnitOf(one);
        return new Vector3(one.At.X, one.At.Y + up, one.At.Z + Closer);
    }

    /// <summary>Il posto dal cui lato si guarda: di chi sceglie, di chi agisce e, finita l'azione, di chi tocca dopo. -1 da davanti, quando tocca ai nemici.</summary>
    private int _beside = -1;

    /// <summary>La telecamera passa dal lato di un altro, e ciò che si vedeva si scioglie sopra.</summary>
    private void Beside(int seat)
    {
        if (_formations[_group].Centred) seat = -1;
        if (seat != _beside || _moves.Length > 0) Dissolve();
        _beside = seat;
    }

    /// <summary>L'azione è finita: la telecamera è già dal lato di chi tocca dopo, anche se si è vinto.</summary>
    private void Settle(Fighter who)
    {
        Beside(who.Enemy || who.Guest || _icons.Total <= 0 ? -1 : Array.IndexOf(_party, _again ? who : _rounds.After(who)));
        Settle();
    }

    /// <summary>
    /// Se dopo l'azione può parlare uno script, la telecamera aspetta che abbia deciso: quando lui vuole la scena di fronte la dissolvenza è una sola, verso il fronte
    /// (visto in Pocky; 0x00345FB0 aspetta i numeri, poi 0x003C7988). Se in tre passi non l'ha chiesta va dal lato di chi tocca dopo, come sempre.
    /// </summary>
    private Action _owed;
    private bool Owes(Fighter who)
    {
        if (!Told || !_tale.Has(Burroughs.Events.BattleMoment.AfterAction, who.Enemy ? who.Demon : -1)) { Settle(who); return false; }
        var (battle, owed) = (_battle, (Action)(() => Settle(who)));
        _owed = owed;
        Later(3, () =>
        {
            if (_owed != owed) return;
            _owed = null;
            if (battle == _battle) owed();
        });
        return true;
    }

    private void Dissolve()
    {
        if (Photograph() is { } last)
        {
            _last.Texture = ImageTexture.CreateFromImage(last);
            _last.Size = GetViewport().GetVisibleRect().Size;
            _last.Modulate = Colors.White;
            _last.Visible = true;
        }
    }

    private void Settle()
    {
        _moves = Array.Empty<CameraMove>();
        _veils.Clear(); // resta nella foto che si scioglie
        _tint.Leave();
        if (_dying is { Over: true }) _dying = null; // la telecamera era rimasta dove l'aveva lasciata lui
    }

    /// <summary>Il campo com'è adesso, col suo bagliore ma senza menu e scritte: si ridisegna una volta di nascosto.</summary>
    private Image Photograph()
    {
        if (DisplayServer.GetName() == "headless") return null;
        _layers[0].Visible = false;
        RenderingServer.ForceDraw(false);
        var seen = GetViewport().GetTexture().GetImage();
        _layers[0].Visible = true;
        RenderingServer.ForceDraw(false); // altrimenti per un fotogramma resta a video la foto
        return seen;
    }

    private void Shake(float by, int steps) => Shake(by, by, steps);
    private void Shake(float across, float up, int steps) => (_shakesBy, _shakesFor, _shakes) = (new Vector2(across, up), steps, 0);

    /// <summary>I nemici arrivano uno dopo l'altro, dentro una macchia verde.</summary>
    private void Arrive(int from)
    {
        _arrivals.Clear();
        if (EffectOf(Arrival) == null) return;
        int k = 0;
        foreach (var foe in _battle.Side(true)) if (!_field.Any(e => e.Who == foe && e.Of > 0)) Arrive(foe, from + k++ * ArrivesEvery);
        // Di una schiera ogni figura arriva per conto suo, una a passo, da quella più vicina al mezzo; un effetto più svelto, e la terra non trema (0x0023FD38, 0x00439A20, 0x0019D6CC; misurato in Pocky).
        var swarm = _field.Where(e => e.Of > 0).ToArray();
        var order = Horde.Coming(swarm.Select(e => e.Look).ToArray());
        for (int i = 0; i < order.Length; i++)
        {
            var one = swarm[order[i]];
            _arrivals[Comer(one)] = -(from + i + SwarmAppears) * (double)AppearsIn / SwarmsIn;
            Later(from + i, () => { if (_field.Contains(one)) Start(Swarming, new Vector3(one.At.X, one.At.Y + one.Sprite.Chest * UnitOf(one), one.At.Z + Closer), OnFoes * Nearness(one.At), InScene, false); });
        }
    }

    private void Arrive(Fighter foe, int at)
    {
        if (EffectOf(Arrival) == null) return;
        _arrivals[foe] = -(at + Appears);
        Later(at, () => StartOn(Arrival, foe, false, near: true)); // lo stesso lavoro delle schiere (0x00240660), su cui la grandezza è confrontata con Pocky
        Later(at + LandsAfter, () => Shake(LandsBy, LandsFor));
    }

    /// <summary>Quanto si vede un nemico che sta arrivando.</summary>
    private float Arrived(Stander one) => _arrivals.TryGetValue(Comer(one), out double since) ? (float)Mathf.Clamp(since / AppearsIn, 0, 1) : 1;

    private void ForgetEffects()
    {
        _plays.Clear();
        _arrivals.Clear();
        ForgetFalls();
        Settle();
        _tint.Forget();
        _shakesFor = 0;
        _last.Visible = false;
    }

    private void MoveEffects(double delta)
    {
        foreach (var f in _arrivals.Keys.ToArray()) _arrivals[f] += delta * 30 * (f is EnemySprite ? (double)AppearsIn / SwarmsIn : 1);
        for (_effectClock += delta; _effectClock >= EffectStep; _effectClock -= EffectStep)
        {
            foreach (var (play, _) in _plays) play.Step();
            _tint.Step();
        }
        MoveBoss(delta);
        var light = _dying is { Over: false } ? _dying.Light : _tint.Color;
        if (_backdrop != null && light != _tinted)
        {
            _tinted = light;
            GlbScene.Set(_backdrop, "ambient", new Vector3(_tinted.X, _tinted.Y, _tinted.Z), _litByFoes, true);
        }
        _plays.RemoveAll(p => p.Play.Over);
        MoveFalls(delta);
        double was = _shakes;
        _shakes += delta * 30;
        if (_shakes >= _shakesFor) _shaken = Vector2.Zero;
        else if ((int)was != (int)_shakes || was == 0)
        {
            float most = Math.Min(1, ((float)_shakesFor - (int)_shakes) / 4);
            float One() => most * (0.5f + 0.5f * _tremor.NextSingle()) * (_tremor.Next(2) == 0 ? -1 : 1);
            _shaken = new Vector2(One(), One()) * _shakesBy;
        }
        if (_last.Visible) _last.Visible = (_last.Modulate = _last.Modulate with { A = _last.Modulate.A - (float)delta * 30 / SettlesIn }).A > 0;
        if (_moves.Length > 0) _movedFor += delta * 30;
        Look();
    }

    private void DrawEffects()
    {
        DrawFalls();
        _under.Visible = _scene.Reads;
        var t = _camera.GlobalTransform;
        var camera = new Matrix4x4(t.Basis.X.X, t.Basis.X.Y, t.Basis.X.Z, 0, t.Basis.Y.X, t.Basis.Y.Y, t.Basis.Y.Z, 0, t.Basis.Z.X, t.Basis.Z.Y, t.Basis.Z.Z, 0, t.Origin.X, t.Origin.Y, t.Origin.Z, 1);
        Vector2? Seen(Point3 p)
        {
            var at = new Vector3(p.X, p.Y, p.Z);
            return -_camera.ToLocal(at).Z > _camera.Near ? _camera.UnprojectPosition(at) : null;
        }
        _scene.Show(_plays.Where(p => p.Seat == InScene).SelectMany(p => p.Play.Quads(camera)), Seen, EffectPicture, true, Behind());
        _spills.Show(_plays.Where(p => p.Seat == OverGlow).SelectMany(p => p.Play.Quads(camera)), Seen, EffectPicture);
        for (int i = 0; i < _seats.Length; i++)
        {
            var place = i == GuestSeat ? _menu?.CompanyAt : _menu?.SeatOf(i);
            if (place is { } seat) _seats[i].Within(seat.Shown);
            Vector2? On(Point3 p) => place.Value.Space * (place.Value.Centre + new Vector2(p.X, -p.Y) * SeatPixels);
            _seats[i].Show(_plays.Where(p => p.Seat == i && place != null).SelectMany(p => p.Play.Quads()), On, EffectPicture);
            if (i == GuestSeat) continue;
            // ciò che copre tutto lo schermo di sotto: di ogni riquadro si vede il suo pezzo
            bool first = place != null && Enumerable.Range(0, i).All(k => _menu.SeatOf(k)?.Shown != place.Value.Shown);
            _seats[i].Show(_plays.Where(p => p.Seat == Below && first).SelectMany(p => p.Play.Quads()), p => On(new Point3(p.X - SeatsAt[_menu.Slot(i)].X, p.Y - SeatsAt[_menu.Slot(i)].Y, 0)), EffectPicture, false);
        }
    }

    /// <summary>Di quanto l'incontro tiene spostata la telecamera, adesso.</summary>
    private Vector3 Drift => _opening.Lerp(_shift, (float)Math.Min(1, _since / _slides));

    /// <summary>Mette la telecamera dove deve stare adesso.</summary>
    private void Look()
    {
        var view = BattleCamera.Presets[_view];
        var at = new Vector3(view.Position.X, view.Position.Y, view.Position.Z);
        var to = new Vector3(view.Direction.X, view.Direction.Y, view.Direction.Z);
        float roll = 0;
        if (_view == 0 && _moves.Length > 0)
        {
            var now = view.During(_moves, (float)_movedFor, _watched, _tilt, new Point3(Drift.X, Drift.Y, Drift.Z));
            (at, to, roll) = (new Vector3(now.At.X, now.At.Y, now.At.Z) - Drift, new Vector3(now.To.X, now.To.Y, now.To.Z), now.Roll);
        }
        if (_view == 0 && _beside >= 0)
        {
            var gaze = _moves.Length > 0 ? to : to * BattleCamera.Gaze;
            var side = BattleCamera.Beside(_menu?.Slot(_beside) ?? _beside, _party.ElementAtOrDefault(_beside)?.Sheet?.Build ?? 0, new Point3(at.X, at.Y, at.Z), new Point3(gaze.X, gaze.Y, gaze.Z), BattleCamera.Leaves(_moves, (float)_movedFor));
            (at, to) = (new Vector3(side.At.X, side.At.Y, side.At.Z), new Vector3(side.To.X, side.To.Y, side.To.Z));
        }
        at += Drift + new Vector3(_shaken.X, _shaken.Y, 0);
        if (_dying != null) at += new Vector3(_dying.View.X, _dying.View.Y, _dying.Back);
        at.Z += Retreat.Back;
        _camera.Fov = view.Fov + Retreat.Wider;
        _camera.LookAtFromPosition(at, at + to, Vector3.Up.Rotated(Vector3.Back, roll));
    }
}
