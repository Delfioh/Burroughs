using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// Come cade un nemico: a ogni elemento la sua morte, un modello di battle/dead_effect col disegno del demone al posto del segnaposto (0x003DE10C, 0x003DB198),
/// e davanti a tutti, sotto numeri e menu, il velo dell'azione che l'ha ucciso. Senza un modo suo svanisce, nero.
/// </summary>
public partial class Battle
{
    /// <summary>In quanti passi svanisce chi cade senza un modo suo (0x00226948).</summary>
    private const int DiesIn = 16;
    /// <summary>La botta (tipo 9) la muove il programma, non il modello: vedi <see cref="Flight"/>.</summary>
    private const int Struck = 9;

    private readonly List<ScreenFilter> _veils = new();
    private readonly VeilBoard _veil = new() { ZIndex = (int)RenderingServer.CanvasItemZMax };
    /// <summary>Il campo appena prima dei veli, per quello che ne rovescia i colori.</summary>
    private readonly BackBufferCopy _seen = new() { CopyMode = BackBufferCopy.CopyModeEnum.Viewport, ZIndex = (int)RenderingServer.CanvasItemZMax, Visible = false };
    private readonly Dictionary<string, Texture2D> _veilPictures = new();
    private double _veilClock;
    private readonly SubViewport _pit = new() { TransparentBg = true, OwnWorld3D = true, HandleInputLocally = false, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
    private readonly Camera3D _pitCamera = new();
    private readonly TextureRect _pitView = new() { ZIndex = 999, MouseFilter = Control.MouseFilterEnum.Ignore, Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha } };
    private readonly List<Falling> _falling = new();
    /// <summary>Chi è a zero ma non è ancora caduto: si vede come prima.</summary>
    private readonly HashSet<Stander> _doomed = new();
    /// <summary>Chi ha avuto una morte sua: il suo disegno non torna.</summary>
    private readonly HashSet<Stander> _shattered = new();

    private sealed class Falling
    {
        public Node3D Pivot;
        public AnimationPlayer Player;
        public StageMotion Motion;
        public Flight Flight;
        public double Since;
        public double Lasts;
    }

    private void PrepareFalls()
    {
        AddChild(_pit);
        _pit.AddChild(_pitCamera);
        _pit.Msaa3D = Viewport.Msaa.Msaa4X;
        _pitView.Texture = _pit.GetTexture();
        _pitView.Visible = false;
        _stage.AddChild(_pitView);
        // il velo è l'ultima cosa sul campo, anche dopo il bagliore: il bordo rovesciato misura 255 meno quello che c'era a video
        _glow.AddSibling(_seen);
        _seen.AddSibling(_veil);
    }

    /// <summary>
    /// Che cosa succede a chi non ha retto il colpo appena arrivato. Una schiera cade una figura alla volta, ognuna col suo ritardo e il suo modello (0x003DE10C);
    /// se regge, cadono allo stesso modo quelle che perde (0x002553EC).
    /// </summary>
    /// <param name="field">Le figure che erano in campo, e <paramref name="waits"/> quanti passi aspetta ognuna.</param>
    private void Bury(Staging staging, Skill skill, IReadOnlyList<Fighter> hit, Stander[] field, int[] waits, bool brief = false)
    {
        bool horde = field.Any(e => e.Of > 0);
        int from = brief ? Banners.BriefGone : Math.Max(0, staging.Fall(horde).Step - staging.Hit);
        var going = new List<(Stander One, int At)>();
        foreach (var f in hit)
        {
            var own = field.Select((e, i) => (One: e, At: from + waits[i])).Where(g => g.One.Who == f && !g.One.Left).ToArray();
            if (own.Length == 0) continue;
            if (f.Standing) going.AddRange(own.OrderBy(g => g.One.Leaves).Take(own[0].One.Of > 0 ? own.Length - Horde.Left(own[0].One.Of, f.Hp, f.MaxHp) : 0));
            else if (f.Hp <= 0 && _formations[_group].Lingers) _awaits.Add(f);
            else if (f.Hp <= 0 && !AwaitsDeath(f, own[0].At)) going.AddRange(own);
        }
        if (brief && going.Count > 0) Later(Banners.BriefFalls, FoeFalls);
        foreach (var wave in going.GroupBy(g => g.At))
        {
            var all = wave.Select(g => g.One).ToArray();
            foreach (var one in all) { one.Left |= one.Of > 0; _doomed.Add(one); }
            Later(wave.Key, () =>
            {
                all = all.Where(_doomed.Contains).ToArray();
                if (brief) foreach (var one in all) _doomed.Remove(one); // sparisce di colpo
                else if (all.Length > 0) Fall(all, _formations[_group].Fades ? 0 : skill?.Death ?? 0);
            });
        }
    }

    /// <summary>
    /// Finito lo script della sua caduta, chi era rimasto in piedi e non è morto in 3D cade come tutti: un passo dopo il suono, il nero e la sfumatura, e trentaquattro passi dopo la
    /// battaglia va avanti (misurato in Pocky sugli incontri 57 e 113, anche con un altro nemico ancora vivo).
    /// </summary>
    private async System.Threading.Tasks.Task<bool> Falls(Fighter foe)
    {
        if (!_awaits.Contains(foe)) return false;
        var left = _field.Where(e => e.Who == foe && !_shattered.Contains(e)).ToArray();
        if (left.Length == 0) { _awaits.Remove(foe); return false; }
        var battle = _battle;
        await Steps(1);
        if (battle != _battle || !IsInsideTree()) return true;
        _awaits.Remove(foe);
        Fall(left, 0);
        await Steps(LastFall);
        return true;
    }
    private const int LastFall = 34;

    /// <summary>Il comando prepara il ritratto della figura e aspetta che sia pronto prima di far partire il modello (0x0034417C): misurati due passi.</summary>
    private const int Modelled = 2;

    /// <summary>Chi cade nello stesso passo fa un rumore solo: sentito in Pocky.</summary>
    private void Fall(Stander[] all, int kind)
    {
        var look = _book?.DeathOf(kind) ?? new DeathLook(0, 0, 0, 0, FoeFalls);
        if (look.Sound != 0) _sounds.Play(look.Sound);
        if (look.Lasts > 0 && look.Across + look.Up > 0) Later(Math.Max(0, look.Waits), () => Shake(look.Across, look.Up, look.Lasts));
        foreach (var some in all.GroupBy(e => e.Who)) Traced.Note($"cade {some.Key.Name} modo {kind}" + (some.First().Of > 0 ? $", {some.Count()} figure" : ""));
        if (kind < 2) { foreach (var one in all) _doomed.Remove(one); return; }
        Later(Modelled, () => { foreach (var one in all.Where(_doomed.Remove)) Shatter(one, kind); });
    }

    private void Shatter(Stander one, int kind)
    {
        string file = Path.Combine(_all, "battaglia", "morti", $"{kind:00}.glb");
        if (!File.Exists(file) || DisplayServer.GetName() == "headless" || GlbScene.Load(file, out _) is not { } model) return;
        string centres = Path.Combine(_all, "battaglia", "morti", "centri.tbb");
        _centres ??= File.Exists(centres) ? BossDeath.Centres(File.ReadAllBytes(centres)) : new();
        var frame = one.Sprite.Frame;
        var at = _centres.GetValueOrDefault(one.Sprite.Number);
        var (x, y, wide) = BossDeath.Around(at.X, at.Y, frame.Position.X, frame.Position.Y, frame.Size.X, frame.Size.Y);
        var (picture, square) = one.Sprite.Portrait(new Vector2(x, y).Floor(), (int)Math.Ceiling(wide));
        float unit = UnitOf(one);
        var pivot = new Node3D();
        pivot.AddChild(model);
        _pit.AddChild(pivot);
        // il quadrato attorno alla figura, col punto a terra dov'è il combattente: il modello è largo e alto uno, e nasce dal lato basso
        var ground = one.Sprite.Ground;
        var foot = new Vector3((square.GetCenter().X - ground.X) * unit, (ground.Y - square.End.Y) * unit, 0);
        float side = square.Size.X * unit;
        pivot.Position = one.At + foot;
        pivot.Scale = new Vector3(side, side, one.Sprite.Frame.Size.X * unit * 0.5f);
        GlbScene.StandIn(model, picture);
        var fall = new Falling { Pivot = pivot, Player = GlbScene.Player(model), Motion = GlbScene.Motion(model), Flight = kind == Struck ? new Flight(_tremor, pivot.Position, pivot.Scale) : null };
        fall.Lasts = (fall.Motion?.Frames ?? 30) / 30.0;
        if (fall.Player?.GetAnimationList() is { Length: > 0 } clips) { fall.Player.Play(clips[0]); fall.Player.SpeedScale = 0; }
        _falling.Add(fall);
        _shattered.Add(one);
        Pose(fall);
    }

    /// <summary>Attorno a che punto cade ogni disegno che non cade attorno al suo centro.</summary>
    private Dictionary<int, (int X, int Y)> _centres;

    /// <summary>Quanto è grande un pixel della figura.</summary>
    private static float UnitOf(Stander one) => one.Of > 0 ? one.Look.Scale : BattleCamera.UnitsPerPixel(one.At.Z);

    private static void Pose(Falling fall)
    {
        if (fall.Motion != null) fall.Motion.Pinned = fall.Since;
        if (fall.Player != null && fall.Player.CurrentAnimation != "") fall.Player.Seek(Math.Min(fall.Since, fall.Player.CurrentAnimationLength), true);
        if (fall.Flight != null) fall.Pivot.Transform = fall.Flight.After((int)(fall.Since * 30));
    }

    private void Veil(StagedFilter filter)
    {
        if (filter.Number < ScreenFilter.Count) _veils.Add(new ScreenFilter(filter.Number, _tremor));
    }

    private void ForgetFalls()
    {
        foreach (var fall in _falling) fall.Pivot.QueueFree();
        _falling.Clear();
        _doomed.Clear();
        _shattered.Clear();
        _veils.Clear();
        _pitView.Visible = false;
        ForgetBoss();
    }

    private void MoveFalls(double delta)
    {
        for (_veilClock = Math.Min(_veilClock + delta, 0.2); _veilClock >= 1 / 30.0; _veilClock -= 1 / 30.0) foreach (var veil in _veils) veil.Step();
        _veils.RemoveAll(v => v.Over);
        foreach (var fall in _falling)
        {
            fall.Since += delta;
            if (fall.Since < fall.Lasts) Pose(fall); else fall.Pivot.QueueFree();
        }
        _falling.RemoveAll(f => f.Since >= f.Lasts);
    }

    /// <summary>Si chiama a telecamera già a posto.</summary>
    private void DrawFalls()
    {
        Vector2 Before(System.Numerics.Vector2 p) => _camera.UnprojectPosition(_camera.ToGlobal(new Vector3(p.X, p.Y, -ScreenFilter.Ahead)));
        var sheets = _veils.SelectMany(v => v.Sheets()).ToArray();
        _seen.Visible = sheets.Any(s => s.Blend == EffectBlend.Invert);
        _veil.Show(sheets, Before, VeilPicture);
        bool any = _falling.Count > 0 || _coffin != null;
        _pit.RenderTargetUpdateMode = any ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        _pitView.Visible = any;
        if (!any) return;
        var seen = GetViewport().GetVisibleRect().Size;
        var size = (Vector2I)seen;
        if (_pit.Size != size) _pit.Size = size;
        _pitView.Size = seen;
        (_pitCamera.GlobalTransform, _pitCamera.Fov, _pitCamera.Near, _pitCamera.Far, _pitCamera.KeepAspect) = (_camera.GlobalTransform, _camera.Fov, _camera.Near, _camera.Far, _camera.KeepAspect);
    }

    private Texture2D VeilPicture(string name)
    {
        if (_veilPictures.TryGetValue(name, out var known)) return known;
        string file = Path.Combine(_all, "interfaccia", "BtlFilter", name + ".png");
        return _veilPictures[name] = File.Exists(file) ? ImageTexture.CreateFromImage(Image.LoadFromFile(file)) : null;
    }

    /// <summary>
    /// Il volo di chi prende una botta: gira attorno a un punto a caso del corpo e parte in su, di lato e verso il fondo, che lo tira sempre più forte.
    /// La partenza è in 0x0034A218, ogni passo in 0x0034AFEC, i numeri in 0x0034A444.
    /// </summary>
    private sealed class Flight
    {
        private const float Reach = 0.9f, Pace = 2.9f, PaceBy = 0.4f, Aside = 50, Away = 32, Leans = 0.4f, Spins = -7, SpinsBy = -11;
        private static readonly Vector3 Pull = new(0, 0.02f, -0.8f);
        private readonly Vector3 _pivot, _turns, _size;
        private Vector3 _at, _pace, _turned;
        private int _steps;

        public Flight(Random dice, Vector3 at, Vector3 size)
        {
            float Either() => (dice.NextSingle() - 0.5f) * 2;
            (_at, _size) = (at, size);
            float around = dice.NextSingle() * Mathf.Tau, far = Either() * Reach;
            _pivot = new Vector3(Mathf.Cos(around) * far * size.X, (Mathf.Sin(around) * far + 1) * size.Y, 0) / 2;
            var way = new Basis(Vector3.Back, Mathf.DegToRad(Either() * Aside)) * new Basis(Vector3.Right, Mathf.DegToRad(dice.NextSingle() * -Away));
            _pace = way * Vector3.Up * (Pace + PaceBy * Either());
            _turns = new Vector3(Leans, 0, Spins + SpinsBy * Either());
        }

        public Transform3D After(int steps)
        {
            for (; _steps < steps; _steps++)
            {
                _pace += Pull;
                _at += _pace;
                _turned += _turns;
            }
            var turn = new Basis(Vector3.Back, Mathf.DegToRad(_turned.Z)) * new Basis(Vector3.Right, Mathf.DegToRad(_turned.X));
            return new Transform3D(turn * Basis.FromScale(_size), _at + _pivot - turn * _pivot);
        }
    }
}
