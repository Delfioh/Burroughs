using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Field;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>Forzieri e cristalli di una zona, e i quadri gialli di chi raccoglie. I segni sopra li tiene <see cref="Signs"/>, con quelli dei passaggi.</summary>
public partial class Trove : Node3D
{
    private sealed class Spot
    {
        public Treasure Treasure;
        public Node3D Model;
        public AnimationPlayer Player;
        public StageMotion Motion;
        public bool Opening;
        public string Playing;
    }

    private readonly List<Spot> _spots = new();
    private readonly List<MeshInstance3D> _squares = new();

    /// <param name="dress">Dà ai modelli la luce e l'aria della zona.</param>
    public void Put(string folder, Hoard hoard, int part, Action<Node3D> dress)
    {
        _folder = folder;
        foreach (var t in hoard.In(part))
        {
            string file = Path.Combine(folder, "tesori", t.Model + ".glb");
            if (!GameFiles.Exists(file) || GlbScene.Copy(file, out _) is not { } model) continue;
            AddChild(model);
            (model.Position, model.Rotation) = (To(t.At), new Vector3(0, Mathf.DegToRad(t.Facing), 0));
            dress(model);
            var spot = new Spot { Treasure = t, Model = model, Player = GlbScene.Player(model), Motion = model.GetChildren().OfType<StageMotion>().FirstOrDefault() };
            if (spot.Player != null) spot.Player.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
            _spots.Add(spot);
            Play(spot, t.Once && hoard.Opened(t) ? 2 : 0);
        }
    }

    /// <summary>Le animazioni di ogni modello: 0 chiuso, 1 si apre, 2 aperto. I cristalli si fermano alla 1, e poi spariscono.</summary>
    private static void Play(Spot s, int number)
    {
        string clip = $"{s.Treasure.Model}_m{number:00}";
        s.Playing = clip;
        s.Motion?.Play(clip);
        if (s.Player == null || !s.Player.HasAnimation(clip)) return;
        s.Player.GetAnimation(clip).LoopMode = number == 1 ? Animation.LoopModeEnum.None : Animation.LoopModeEnum.Linear;
        s.Player.Play(clip);
        s.Player.Advance(0);
    }

    /// <summary>A ogni passo: chi viene aperto si apre.</summary>
    public void Follow(Finding finding)
    {
        foreach (var s in _spots)
            if (finding?.Treasure == s.Treasure && finding.Time >= Finding.Opens && !s.Opening) { s.Opening = true; Play(s, 1); }
        Glow(finding);
    }

    /// <summary>Il tappeto a caselle sotto i piedi (<see cref="Finding.Carpet"/>). Il passo in cui si accende è misurato in Pocky.</summary>
    private void Glow(Finding finding)
    {
        if (finding == null || finding.Quits || finding.Time < Finding.Glows)
        {
            foreach (var s in _squares) s.Visible = false;
            return;
        }
        while (_squares.Count < Finding.Layers)
        {
            if (Signs.Quad(this, _folder, finding.Still ? "lmap_scan" : "scan_tex01", Vector2.One, default, 90, Shine) is not { } square) return;
            ((ShaderMaterial)square.MaterialOverride).SetShaderParameter("many", finding.Still ? 1 : 6);
            _squares.Add(square);
        }
        var (half, low, apart, light) = Finding.Carpet(finding.Time - Finding.Glows + 1, finding.Still);
        for (int i = 0; i < _squares.Count; i++)
        {
            var s = _squares[i];
            s.Visible = light > 0;
            (s.Position, s.Rotation, s.Scale) = (To(finding.At) + new Vector3(0, low + i * apart, 0), new Vector3(-Mathf.Pi / 2, Mathf.DegToRad(finding.Facing), 0), Vector3.One * half * 2);
            ((ShaderMaterial)s.MaterialOverride).SetShaderParameter("alpha", light);
        }
    }

    private string _folder;
    private static readonly Shader Shine = new()
    {
        Code = """
        shader_type spatial;
        render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled;
        uniform sampler2D icon : filter_linear, repeat_enable;
        uniform float alpha = 1.0;
        uniform float many = 1.0;
        void fragment() { vec4 c = texture(icon, UV * many); ALBEDO = c.rgb; ALPHA = c.a * alpha; }
        """,
    };

    /// <summary>Raccolto: il forziere resta aperto, il resto sparisce.</summary>
    public void Retire()
    {
        foreach (var s in _spots.Where(s => s.Opening).ToArray())
        {
            if (s.Treasure.Once && s.Treasure.Kind != TreasureKind.Body) { s.Opening = false; Play(s, 2); continue; }
            _spots.Remove(s);
            s.Model.QueueFree();
        }
    }

    public void Advance(double seconds)
    {
        foreach (var s in _spots) s.Player?.Advance(seconds);
    }

    private static Vector3 To(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
}

/// <summary>
/// Il pannello di che cosa si è trovato (0x002CA048): gruppo 26 ("Relics Found") o 30 ("Treasure Found") di mapnavi, che entra da destra di 40 pixel a passo; poi una riga ogni tredici passi, col segno di ciò che non si era mai avuto,
/// venti passi acceso e dieci spento. Fino a otto cose, quattro per colonna.
/// </summary>
public partial class LootPanel : Control
{
    private const int Slides = 10, Stride = 40, Screen = 400, Relics = 26, Treasures = 30;
    // I ritagli col numero del gioco: dove stanno icona, nome e cifre dentro una riga, le otto righe, i loro segni, e il riquadro scuro del numero.
    private const int Sign = 4352, Name = 4353, Ones = 4354, Tens = 4355, Times = 4356, Row = 4357, Fresh = 4365, Dark = 4350, New = 4281, Cross = 13, Most = 8;
    private static readonly Color Ink = Color.Color8(0x32, 0x32, 0x32);
    private readonly GameText _text, _title;
    private readonly SpriteSheet _icons, _panel, _digits;
    private readonly IReadOnlyDictionary<int, SpriteGroup> _groups;
    private readonly IReadOnlyDictionary<int, Thing> _things;
    private Finding _finding;
    private bool[] _new = Array.Empty<bool>();

    public LootPanel() { }
    public LootPanel(string shared, IReadOnlyDictionary<int, Thing> things)
    {
        (_things, MouseFilter) = (things, MouseFilterEnum.Ignore);
        (_text, _title) = (new GameText(Path.Combine(shared, "caratteri", "rodin_12_12.bcfnt")), new GameText(Path.Combine(shared, "caratteri", "rodin_14_14.bcfnt")));
        SpriteSheet Sheet(string name) => new(Path.Combine(shared, name));
        (_icons, _panel, _digits) = (Sheet("icon"), Sheet("mapnavi"), Sheet("NUMBERFONT"));
        _groups = SpriteGroup.ReadAll(GameFiles.ReadAllBytes(Path.Combine(shared, "mapnavi", "gruppi.tgd"))).ToDictionary(g => g.Id);
    }

    /// <param name="fresh">Che cosa, fra ciò che si è trovato, non si era mai avuto; vuoto se non cambia.</param>
    public void Show(Finding finding, bool[] fresh = null)
    {
        _finding = finding;
        if (fresh != null) _new = fresh;
        QueueRedraw();
    }

    /// <summary>L'icona di una cosa (0x002BE548): quella della famiglia; per un oggetto da usare quella dell'elemento, e così per uno da tenere, se ne dice uno (0x002AE54C).</summary>
    internal static int IconOf(Thing t)
    {
        static int Sign(int element) => element switch { 13 => 51, 14 => 77, 15 => 64, _ => 37 + element };
        return t.Family switch { 0 => t.Element > 0 ? Sign(t.Element) : 60, 1 => Sign(t.Element), 2 => 52, 3 => 53, 8 => 54, 4 => 55, 5 => 56, 6 => 57, 7 => 58, 9 or 10 => 59, _ => 0 };
    }

    public override void _Draw()
    {
        if (_finding is not { Closed: false } f || f.Time < Finding.Opens || _panel == null) return;
        float zoom = GetViewportRect().Size.Y / 240, wide = GetViewportRect().Size.X / zoom;
        int age = f.Time - Finding.Opens;
        if (f.Name != null)
        {
            // Dove si è cercato: la barra dei nomi, che arriva dall'altra parte.
            DrawSetTransform(Vector2.Zero, 0, new Vector2(zoom, zoom));
            TitleStrip.Draw(this, _title, f.Name, Math.Min(0, (age - Slides) * Stride), 1, 1);
        }
        DrawSetTransform(new Vector2((wide - Screen) / 2 + Math.Max(0, (Slides - age) * Stride), 0) * zoom, 0, new Vector2(zoom, zoom));
        foreach (int number in _groups[f.Treasure.IsChest || f.Treasure.Kind == TreasureKind.Locker ? Treasures : Relics].Numbers)
        {
            int part = _panel.Numbered(number);
            var laid = _panel.Laid(part);
            if (laid.Size.X >= Screen && wide > laid.Size.X) laid = new Rect2((Screen - wide) / 2, laid.Position.Y, wide, laid.Size.Y); // le fasce arrivano ai bordi anche su uno schermo più largo
            _panel.Draw(this, part, laid);
        }
        for (int i = 0; i < Math.Min(f.Listed, Most); i++)
        {
            if (!_things.TryGetValue(f.Items[i].Item, out var thing)) continue;
            Vector2 Laid(int number) => _panel.Laid(_panel.Numbered(number)).Position;
            var at = Laid(Row + i);
            _icons.Draw(this, IconOf(thing), new Rect2(at + Laid(Sign), 12, 12));
            if (i < _new.Length && _new[i] && age % 30 < 20)
                for (int k = 0; k < 3; k++) _panel.Draw(this, _panel.Numbered(New + k), new Rect2(Laid(Fresh + i) + Laid(New + k), _panel.Laid(_panel.Numbered(New + k)).Size));
            _text.Draw(this, thing.Name, at + Laid(Name), Ink, null, 1);
            _panel.Draw(this, _panel.Numbered(Dark), new Rect2(at + Laid(Dark), _panel.Laid(_panel.Numbered(Dark)).Size));
            foreach (var (digit, place) in new[] { (Cross, Times), (f.Items[i].Many / 10 % 10, Tens), (f.Items[i].Many % 10, Ones) }) _digits.Draw(this, digit, at + Laid(place));
        }
    }
}
