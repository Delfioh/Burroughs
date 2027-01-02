using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Field;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// I segni sopra i punti della mappa: il punto di domanda di ciò che non si è ancora visto da vicino, "Checking", il disegno vero e il cartello di chi
/// ci sta davanti (<see cref="Beacon"/>); e il riquadro giallo di chi si mette in posa.
/// </summary>
public partial class Signs : Node3D
{
    private const string Code = @"shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;
uniform sampler2D icon : filter_linear, repeat_disable;
uniform float alpha = 1.0;
uniform vec4 part = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec3 tint = vec3(1.0);
void fragment() { vec4 c = texture(icon, part.xy + UV * part.zw); ALBEDO = c.rgb * tint; ALPHA = c.a * alpha; }";
    private static readonly Shader Paint = new() { Code = Code };

    /// <summary>In posa, il modello del riquadro e dove sta: quanto oltre il punto, e quanto in alto. Misurato sulle foto di Pocky.</summary>
    private static (string Model, float Beyond) Framed(DoorwayKind kind) => kind switch
    {
        DoorwayKind.Crawl => ("action_cave", 80), // 0x002E8D40
        DoorwayKind.CrawlToo => ("action_manhole", 0), // 0x001FA6BC
        DoorwayKind.Climb or DoorwayKind.ClimbFar => ("action_up", 0), // 0x002D4348
        DoorwayKind.Drop or DoorwayKind.DropFar => ("action_down", 150), // 0x002E9180
        DoorwayKind.Hole => ("action_down", 20), // 0x002EA6C4
        _ => (null, 0),
    };

    /// <summary>I cartelli di chi è in posa stanno su uno strato a parte: niente li copre, e i filtri del luogo non li toccano.</summary>
    public const int Layer = 19;
    /// <summary>Su questo i segni stanno anche da soli: serve a togliergli bagliore e filtro (<see cref="StageGlow.Spare"/>).</summary>
    public const int Alone = 18;

    private sealed class Sign
    {
        public Doorway Door;
        public Beacon Beacon;
        /// <summary>Il disegno, il cartello, e i due quadri bianchi di quando scoppia. Tutti di misura 1: li si stira.</summary>
        public MeshInstance3D Icon, Board, First, Second;
        public Texture2D Own, Unknown, Studied;
        public Ring Frame;
        /// <summary>Compare e sparisce in sedici passi; meno uno se è appena nato, e chi nasce già a portata è già pieno (0x00264980).</summary>
        public int Shade = -1;
    }

    private readonly List<Sign> _signs = new();
    /// <summary>Se adesso si vede qualcosa sullo strato di chi è in posa (<see cref="Layer"/>), e su quello dei segni da soli (<see cref="Alone"/>).</summary>
    public bool Raised { get; private set; }
    public bool Lone { get; private set; }

    /// <summary>
    /// Un anello giallo ai piedi di chi cammina (0x00274590). Quello largo c'è finché vicino c'è un punto di domanda, quello stretto finché lo si esamina e
    /// mentre scoppia, con la percentuale che arriva a 100 e resta lì: li accende lo stato dei segni (0x001E6678, 0x001E6304, 0x001E64D4), e ricominciano ogni volta che compaiono (0x001E8154).
    /// </summary>
    internal sealed class Ring
    {
        public Node3D Model;
        public AnimationPlayer Player;
        public StageMotion Motion;
        private int _step;
        private bool _loops;

        /// <param name="clip">Quale animazione del file: la 0 per il largo, la 1 per lo stretto.</param>
        public static Ring Of(Node3D parent, string folder, string name, int clip)
        {
            string file = Path.Combine(folder, "segni", name + ".glb");
            if (!GameFiles.Exists(file) || GlbScene.Copy(file, out _) is not { } model) return null;
            parent.AddChild(model);
            model.Visible = false;
            var ring = new Ring { Model = model, Player = GlbScene.Player(model), Motion = GlbScene.Motion(model), _loops = clip == 0 };
            if (clip > 0) ring.Motion?.Play($"{name}_{clip}");
            if (ring.Player != null)
            {
                ring.Player.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
                if ((clip > 0 ? $"{name}_{clip}" : name) is var own && ring.Player.HasAnimation(own)) ring.Player.Play(own);
            }
            return ring;
        }

        /// <summary>Passa a un'altra animazione, da capo; quella di partenza è la prima del file.</summary>
        public void Turn(string clip, bool first)
        {
            (_step, _loops) = (-1, true);
            if (first) Motion?.Reset(); else Motion?.Play(clip);
            Player?.Play(clip);
        }

        public void Step(bool lit)
        {
            _step = lit && Model.Visible ? _step + 1 : 0;
            Model.Visible = lit;
            if (!lit) return;
            if (Motion is { Frames: > 0 }) Motion.Pinned = (_loops ? _step % Motion.Frames : _step) / 30.0;
            if (Player != null) Player.Seek(_loops ? _step / 30.0 % Player.CurrentAnimationLength : Math.Min(_step / 30.0, Player.CurrentAnimationLength), true);
        }
    }

    private readonly Bane _bane = new();
    private MeshInstance3D _ill;
    private (Vector3 Before, Vector3 Now) _beside;

    /// <summary>Un passo del riquadro di chi è avvelenato (<see cref="Bane"/>).</summary>
    public void Ail(bool poisoned, float angle, bool near, bool wide, Tremor tremor)
    {
        if (!poisoned) { if (_ill != null) _ill.Visible = false; return; }
        _ill ??= Quad(this, _folder, "poison", Vector2.One, default, GlbScene.Last + 2);
        if (_ill == null) return;
        _bane.Step(angle, near, wide, tremor.Offset);
        var to = new Vector3(_bane.Offset.X, _bane.Offset.Y, _bane.Offset.Z);
        _beside = (_ill.Visible ? _beside.Now : to, to);
        (_ill.Visible, _ill.Scale) = (true, Vector3.One * _bane.Half * 2);
        var paint = (ShaderMaterial)_ill.MaterialOverride;
        paint.SetShaderParameter("part", new Vector4(_bane.Picture % 2 / 2f, _bane.Picture / 2 / 2f, 0.5f, 0.5f));
        var tint = new Color(Bane.Tint(tremor.Left));
        paint.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
    }

    /// <summary>Fra un passo e l'altro: gira solo di fianco, e sulla mappa del mondo è coricato di mezzo angolo retto.</summary>
    public void Beside(Vector3 hero, Vector3 eye, float share, bool wide)
    {
        if (_ill is not { Visible: true }) return;
        _ill.Position = hero + _beside.Before.Lerp(_beside.Now, share);
        _ill.Rotation = new Vector3(wide ? -Mathf.Pi / 4 : 0, Mathf.Atan2(eye.X - _ill.Position.X, eye.Z - _ill.Position.Z), 0);
    }

    private Ring _wide, _narrow, _curtain, _slab;
    private string _drawn;

    /// <summary>Sotto i piedi di chi sta dove può saltare, arrampicarsi o calarsi si accende una piastra dorata (0x002C8964).</summary>
    private static bool Slabbed(DoorwayKind kind) => (int)kind is 0x05 or 0x19 or 0x1A or 0x1F or 0x20 or 0x21 or 0x23 or 0x24;

    private void Tread(Doorway on)
    {
        if (_slab == null) return;
        if (on != null) (_slab.Model.Position, _slab.Model.Rotation) = (new Vector3(on.At.X, on.At.Y + 10, on.At.Z), new Vector3(0, Mathf.DegToRad(on.Facing), 0));
        _slab.Step(on != null);
    }

    /// <summary>Un passo della griglia dorata davanti a un passaggio (0x002C8804): suona quando si accende, e resta accesa mentre si passa.</summary>
    /// <param name="door">Il passaggio vicino; nullo se non ce n'è.</param>
    public void Warn(Doorway door, Action<int, Vector3> play)
    {
        if (_curtain == null) return;
        if (door != null)
        {
            if (!_curtain.Model.Visible) play?.Invoke(Beacon.Unrolled, new Vector3(door.At.X, door.At.Y, door.At.Z));
            string clip = "area_next_" + Doorway.Warnings[door.Warning];
            if (clip != _drawn) _curtain.Turn(_drawn = clip, door.Warning == 0);
            (_curtain.Model.Position, _curtain.Model.Rotation) = (new Vector3(door.At.X, door.At.Y, door.At.Z), new Vector3(0, Mathf.DegToRad(door.Facing), 0));
        }
        _curtain.Step(door != null);
    }

    /// <summary>Vicino c'è qualcosa di mai visto: l'anello largo è acceso, e i nemici ci badano meno (0x00209108).</summary>
    public bool Curious { get; private set; }
    private string _folder;
    /// <summary>I segni già esaminati: sta nella partita.</summary>
    private ISet<int> _known;

    private static readonly Dictionary<string, Texture2D> Pictures = new();

    private static Texture2D Picture(string folder, string name)
    {
        string file = Path.Combine(folder, "segni", name + ".png");
        if (!Pictures.TryGetValue(file, out var picture))
            Pictures[file] = picture = GameFiles.Exists(file) ? HdPack.Load(file) : null;
        return picture;
    }

    /// <summary>Un disegno della cartella "segni" in piedi nella mappa, senza luci né nebbia. Null se manca.</summary>
    internal static MeshInstance3D Quad(Node3D parent, string folder, string name, Vector2 size, Vector3 at, int priority, Shader shader = null)
    {
        if (Picture(folder, name) is not { } picture) return null;
        var paint = new ShaderMaterial { Shader = shader ?? Paint, RenderPriority = priority };
        paint.SetShaderParameter("icon", picture);
        var quad = new MeshInstance3D { Mesh = new QuadMesh { Size = size }, MaterialOverride = paint, Position = at };
        parent.AddChild(quad);
        return quad;
    }

    /// <param name="lights">Dà le luci del luogo: la griglia dei passaggi non ha luce sua, gli altri segni sì.</param>
    public void Put(string folder, ISet<int> known, Action<Node3D> lights)
    {
        (_folder, _known) = (folder, known);
        (_wide, _narrow) = (Ring.Of(this, folder, "pl_ring_out", 0), Ring.Of(this, folder, "pl_ring_in", 1));
        (_curtain, _drawn) = (Ring.Of(this, folder, "area_next", 0), null);
        _slab = Ring.Of(this, folder, "ar_hit", 0);
        foreach (var lit in new[] { _curtain, _slab }) if (lit != null) lights(lit.Model);
    }

    /// <summary>I punti che ci sono adesso: chi non c'è più se ne va, chi c'era resta com'è.</summary>
    public void Show(IEnumerable<(Doorway Door, BeaconLook Look)> doors)
    {
        var now = doors.ToArray();
        foreach (var gone in _signs.Where(s => now.All(d => d.Door != s.Door)).ToArray())
        {
            foreach (var part in new Node[] { gone.Icon, gone.Board, gone.First, gone.Second, gone.Frame?.Model }) part?.QueueFree();
            _signs.Remove(gone);
        }
        foreach (var (door, look) in now)
        {
            if (_signs.Any(s => s.Door == door) || Picture(_folder, look.Icon) is not { } own) continue;
            var at = new System.Numerics.Vector3(door.At.X, door.At.Y, door.At.Z);
            var sign = new Sign
            {
                Door = door, Beacon = new Beacon(look, at, door.Row < 0 || _known.Contains(door.Row)), Own = own,
                Unknown = Picture(_folder, "scan_hatena"), Studied = Picture(_folder, "scanning"),
                Icon = Quad(this, _folder, look.Icon, Vector2.One, default, GlbScene.Last + 3),
                Board = look.Board == null ? null : Quad(this, _folder, look.Board, Vector2.One, default, GlbScene.Last + 2),
                First = Quad(this, _folder, "scan_tex01", Vector2.One, default, GlbScene.Last + 1), Second = Quad(this, _folder, "scan_tex01", Vector2.One, default, GlbScene.Last + 1),
            };
            foreach (var part in new[] { sign.Icon, sign.Board, sign.First, sign.Second }) if (part != null) part.Visible = false;
            var (model, by) = Framed(door.Kind);
            if (model != null && (sign.Frame = Ring.Of(this, _folder, model, 0)) is { } frame)
                (frame.Model.Position, frame.Model.Rotation) = (Beyond(door, door.Facing, by, 0), new Vector3(0, Mathf.DegToRad(door.Facing), 0));
            _signs.Add(sign);
        }
    }

    private static Vector3 Beyond(Doorway door, float faces, float by, float up)
    {
        var ahead = Burroughs.Field.Turn.Forward(faces);
        return new(door.At.X - ahead.X * by, door.At.Y + up, door.At.Z - ahead.Z * by);
    }

    /// <summary>C'è un muro fra due punti? Lo sa chi tiene la zona.</summary>
    public Func<Vector3, Vector3, bool> Walled = (_, _) => false;

    /// <summary>In un passaggio, e per altri due passi, i segni che si scoprono non suonano (0x001E5DC8).</summary>
    private int _rest;

    /// <summary>Un passo.</summary>
    /// <param name="passage">Il passaggio in corso, se c'è.</param>
    /// <param name="touched">Il punto a portata di chi cammina.</param>
    /// <param name="busy">Si sta raccogliendo qualcosa: come in un passaggio, i segni si spengono.</param>
    /// <param name="play">Plays a sound from a point.</param>
    public void Follow(Vector3 walker, Vector3 eye, Vector3 look, Passage passage, Doorway touched, Action<int, Vector3> play, bool busy = false)
    {
        var here = new System.Numerics.Vector3(walker.X, walker.Y, walker.Z);
        float turned = Mathf.Atan2(eye.X - look.X, eye.Z - look.Z);
        Tread(passage == null && !busy && touched is { } on && Slabbed(on.Kind) ? on : null);
        _rest = passage != null || busy ? 2 : Math.Max(0, _rest - 1);
        (Raised, Lone) = (false, false);
        // Dello stesso gruppo si vede solo il più vicino.
        var near = _signs.Where(s => s.Door.Group > 0).GroupBy(s => s.Door.Group).ToDictionary(g => g.Key, g => g.MinBy(s => (s.Beacon.Point - here).LengthSquared()));
        foreach (var s in _signs)
        {
            var (beacon, kind) = (s.Beacon, s.Beacon.Look);
            bool mine = passage?.Door == s.Door, posed = mine && passage.Posed && s.Frame != null;
            if (_known.Contains(s.Door.Row)) beacon.Reveal();
            int sound = beacon.Step(here, kind.Pose == 0 ? touched == s.Door || mine : posed, passage?.Lively ?? !busy);
            if (sound != 0 && (_rest == 0 || mine))
                // the sign that opens sounds over the point, 120 above the feet of who looks at it (0x002E8AF8); the other two from where it floats (0x001E64B0, 0x001E67D4)
                play(sound, new Vector3(beacon.Point.X, sound == Beacon.Unrolled ? walker.Y + 120 : beacon.Point.Y + kind.Up, beacon.Point.Z));
            if (beacon.Learned && s.Door.Row >= 0) _known.Add(s.Door.Row);
            // Un tombino non ha un verso suo: riquadro e cartello guardano chi c'è davanti, e il cartello sta dall'altra parte del buco (0x001E72B4).
            bool round = mine && s.Door.Kind is (DoorwayKind.CrawlToo or DoorwayKind.Hole);
            float faces = round ? passage.Away + 180 : s.Door.Facing;
            if (round && s.Frame != null) (s.Frame.Model.Rotation, s.Frame.Model.Position) = (new Vector3(0, Mathf.DegToRad(faces), 0), Beyond(s.Door, faces, Framed(s.Door.Kind).Beyond, s.Door.Kind == DoorwayKind.Hole ? 10 : 0));
            s.Frame?.Step(posed);

            var at = Beyond(s.Door, faces, kind.Beyond + kind.Opened.Beyond * (kind.Wide ? 0 : beacon.Leaning), kind.Up + beacon.Lift);
            // Il gioco li disegna solo entro 40 gradi da dove si guarda, quattro più del suo schermo; su uno più largo vale lo stesso margine.
            float aside = GetViewport().GetCamera3D() is { } lens ? Math.Max(40, Mathf.RadToDeg(MathF.Atan(MathF.Tan(Mathf.DegToRad(lens.Fov) / 2) * GetViewport().GetVisibleRect().Size.Aspect())) + 4) : 40;
            var ahead = new Vector2(look.X - eye.X, look.Z - eye.Z);
            bool ahead40 = Mathf.Abs(ahead.AngleTo(new Vector2(at.X - eye.X, at.Z - eye.Z))) < Mathf.DegToRad(aside);
            s.Shade = s.Shade < 0 ? beacon.Near(here) ? 16 : 0 : beacon.Near(here) ? Math.Min(16, s.Shade + 1) : Math.Max(0, s.Shade - 1);
            // Il velo dipende dalla distanza; il resto accende e spegne di colpo (0x001E5FC8). Chi è col cartello aperto sparisce appena si parte (0x001E8544).
            bool seen = ahead40 && (beacon.Now is not (Beacon.Phase.Unrolling or Beacon.Phase.Open) || (passage?.Offered ?? !busy)) && s.Door.Group switch
            {
                0 => true,
                > 0 => near[s.Door.Group] == s,
                _ => !Walled(walker + Vector3.Up * 50, Beyond(s.Door, s.Door.Facing, kind.Beyond, kind.Up + 50)), // 0x001E604C: si guarda sopra il segno, non sopra il punto
            };
            var basis = new Basis(Vector3.Up, kind.Fixed || round ? Mathf.DegToRad(faces) : turned);
            float leaned = kind.Wide ? 0 : kind.Opened.Aside * beacon.Unroll;
            seen = seen && (at + basis * new Vector3(leaned, 0, 0)).DistanceTo(eye) >= kind.Closest;
            float alpha = seen ? s.Shade / 16f : 0;
            uint layer = posed ? 1u << Layer - 1 : 1 | 1u << Alone - 1;
            void Place(MeshInstance3D quad, Texture2D picture, Vector2 size, float aside, float low, Vector4 part, float strength = 1)
            {
                if (quad == null) return;
                quad.Visible = alpha > 0 && size.X > 0.5f && size.Y > 0.5f && picture != null;
                if (!quad.Visible) return;
                if (posed) Raised = true; else Lone = true;
                quad.Transform = new Transform3D(basis * Basis.FromScale(new Vector3(size.X, size.Y, 1)), at + basis * new Vector3(aside, low, 0));
                quad.Layers = layer;
                var paint = (ShaderMaterial)quad.MaterialOverride;
                paint.SetShaderParameter("icon", picture);
                paint.SetShaderParameter("alpha", alpha * strength);
                paint.SetShaderParameter("part", part);
            }

            var whole = new Vector4(0, 0, 1, 1);
            var burst = beacon.Burst;
            bool bursting = beacon.Now == Beacon.Phase.Opening;
            var full = kind.Wide ? new Vector2(240, 120) : kind.Icon == "facility_elevator" ? new Vector2(50, 50) : new Vector2(48, 48);
            switch (beacon.Now)
            {
                case Beacon.Phase.Question: Place(s.Icon, s.Unknown, new(50, 50), 0, 0, whole); break;
                case Beacon.Phase.Checking: Place(s.Icon, s.Studied, new(160, 40), 0, 0, new(0, beacon.Strip / 4f, 1, 0.25f)); break;
                case Beacon.Phase.Opening: Place(s.Icon, s.Own, full + 2 * burst.Icon * Vector2.One, 0, 0, whole); break;
                default: Place(s.Icon, s.Own, beacon.Now is Beacon.Phase.Unknown or Beacon.Phase.Distant ? default : full, leaned, 0, whole); break;
            }
            Place(s.First, Picture(_folder, "scan_tex01"), bursting ? 2 * burst.First * Vector2.One : default, 0, 0, whole, 0.5f);
            Place(s.Second, Picture(_folder, "scan_tex01"), bursting ? 2 * burst.Second * Vector2.One : default, 0, 0, whole, 0.5f);
            // Il cartello si srotola da sinistra, sei unità più in basso del disegno (0x0025A434).
            float wide = 192 * beacon.Unroll;
            Place(s.Board, s.Board == null ? null : Picture(_folder, kind.Board), new(wide, 48), leaned - 35 + wide / 2, -6, new(0, 0, beacon.Unroll, 1));
        }
        Circle(passage == null && !busy);
    }

    private void Circle(bool free)
    {
        Curious = free && _signs.Any(s => s.Beacon.Now == Beacon.Phase.Question);
        _wide?.Step(Curious);
        _narrow?.Step(free && _signs.Any(s => s.Beacon.Now is Beacon.Phase.Checking or Beacon.Phase.Opening));
    }

    /// <summary>Gli anelli stanno con la figura, anche fra un passo e l'altro.</summary>
    public void Carry(Vector3 at, Vector3 turned)
    {
        foreach (var ring in new[] { _wide, _narrow }) if (ring != null) (ring.Model.Position, ring.Model.Rotation) = (at, turned);
    }
}
