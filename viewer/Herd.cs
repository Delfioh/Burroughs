using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Field;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>I nemici che girano per la zona: le regole stanno in <see cref="Prowlers"/>, qui solo la loro sagoma animata.</summary>
public partial class Herd : Node3D
{
    private sealed class Figure
    {
        public Node3D Model;
        public AnimationPlayer Player;
        public string Name;
        public int Sheet;
        public ProwlerPose? Pose;
        public Vector3 From, To;
        public float Turned, Turning;
        public Alarm Alarm;
    }

    private readonly Dictionary<Prowler, Figure> _figures = new();
    /// <summary>
    /// Una sagoma per foglio, letta dal file quando si entra nella zona, a schermo nero, e mai mostrata: quelle in giro sono sue copie. Leggerla quando un nemico spuntava fermava il
    /// telefono per un attimo.
    /// </summary>
    private readonly Dictionary<int, (Node3D Model, string Name)> _first = new();
    /// <summary>Copie di chi se n'è andato, pronte per il prossimo.</summary>
    private readonly Dictionary<int, Stack<Figure>> _spare = new();
    private string _folder;
    private IReadOnlyList<ProwlerKind> _kinds;
    private Action<Node3D> _dress;
    private Texture2D _icon;

    /// <param name="dress">Che cosa fare a ogni sagoma appena caricata: nebbia, luci.</param>
    public void Prepare(string folder, IReadOnlyList<ProwlerKind> kinds, Action<Node3D> dress)
    {
        (_folder, _kinds, _dress) = (Path.Combine(folder, "sagome"), kinds, dress);
        string icon = Path.Combine(folder, "segni", "enemyicon.png");
        if (System.IO.File.Exists(icon)) _icon = ImageTexture.CreateFromImage(Image.LoadFromFile(icon));
    }

    /// <summary>Via tutti: la zona ricomincia.</summary>
    public void Clear()
    {
        foreach (var f in _figures.Values) Dismiss(f);
        _figures.Clear();
    }

    /// <summary>Quelli che qui possono spuntare: si preparano adesso, uno per foglio e uno di scorta.</summary>
    public void Warm(IEnumerable<Prowler> all)
    {
        var sheets = all.Select(e => _kinds[e.Kind].Model).Distinct().Where(sheet => !_first.ContainsKey(sheet)).ToArray();
        foreach (int sheet in sheets) GlbAhead.Begin(File(sheet)); // tutti insieme, ognuno sul suo filo
        foreach (int sheet in sheets) Dismiss(Make(sheet));
    }

    private string File(int sheet) => Path.Combine(_folder, $"sym{sheet:000}.glb");

    private void Dismiss(Figure f)
    {
        f.Alarm?.QueueFree();
        (f.Alarm, f.Pose, f.Model.Visible) = (null, null, false);
        f.Player.Stop();
        if (!_spare.TryGetValue(f.Sheet, out var idle)) _spare[f.Sheet] = idle = new();
        idle.Push(f);
    }

    /// <summary>Dopo ogni passo: chi c'è, dove, e che cosa fa.</summary>
    public void Follow(IEnumerable<Prowler> all)
    {
        foreach (var e in all)
        {
            if (!e.Visible)
            {
                if (_figures.Remove(e, out var gone)) Dismiss(gone);
                continue;
            }
            Vector3 at = new(e.At.X, e.At.Y, e.At.Z);
            float turn = Mathf.DegToRad(e.Facing);
            if (!_figures.TryGetValue(e, out var figure))
            {
                int sheet = _kinds[e.Kind].Model;
                _figures[e] = figure = _spare.TryGetValue(sheet, out var idle) && idle.TryPop(out var again) ? again : Make(sheet);
                (figure.To, figure.Turning) = (at, turn);
            }
            (figure.From, figure.Turned) = (figure.To, figure.Turning);
            (figure.To, figure.Turning) = (at, turn);
            figure.Model.Visible = true; // il gioco non disegna chi è oltre 40 gradi di lato, ma su uno schermo largo lì si vede ancora: ci pensa la scheda video
            if (e.Alarmed && _icon != null)
            {
                if (figure.Alarm == null) AddChild(figure.Alarm = new Alarm(_icon));
                figure.Alarm.Ring(e.Away);
            }
            if (figure.Alarm != null) figure.Alarm.Visible = e.Alarmed;
            if (figure.Pose == e.Pose) continue;
            figure.Pose = e.Pose;
            figure.Player.Play($"{figure.Name}_m{(int)e.Pose:00}", customSpeed: e.Mood == ProwlerMood.Banished || e.Shifts && e.Mood == ProwlerMood.Fading ? 2 : 1);
        }
    }

    private Figure Make(int sheet)
    {
        if (!_first.TryGetValue(sheet, out var first))
        {
            string file = $"sym{sheet:000}";
            var whole = GlbScene.Load(File(sheet), out var error) ?? throw new InvalidDataException($"{file}.glb: {error}");
            whole.Visible = false;
            AddChild(whole);
            _dress(whole);
            var plays = GlbScene.Player(whole);
            plays.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
            // Dalla 11 alla 20 sono le gemelle delle prime dieci, e le animazioni si chiamano ancora come loro.
            string name = plays.GetAnimationList()[0].Split("_m")[0];
            foreach (var pose in new[] { ProwlerPose.Standing, ProwlerPose.Walking, ProwlerPose.Running })
                plays.GetAnimation($"{name}_m{(int)pose:00}").LoopMode = Animation.LoopModeEnum.Linear;
            _first[sheet] = first = (whole, name);
        }
        // Le copie dividono materiali e animazioni con la prima; il suo script, che fa scorrere le texture, non va copiato.
        var model = GlbScene.Twin(first.Model);
        AddChild(model);
        return new Figure { Model = model, Player = GlbScene.Player(model), Name = first.Name, Sheet = sheet };
    }

    /// <param name="eye">Da dove si guarda: i bolli le si voltano.</param>
    public void Draw(float share, Vector3 eye)
    {
        foreach (var f in _figures.Values)
        {
            f.Model.Position = f.From.Lerp(f.To, share);
            f.Model.Rotation = new Vector3(0, Mathf.LerpAngle(f.Turned, f.Turning, share), 0);
            f.Alarm?.Float(f.Model.Position, eye);
        }
    }

    /// <summary>Mette a punto l'ultima sagoma arrivata.</summary>
    public void AdvanceLast(double seconds) => _figures.Values.Last().Player.Advance(seconds);

    public void Advance(double seconds)
    {
        foreach (var f in _figures.Values) f.Player.Advance(seconds);
    }
}
