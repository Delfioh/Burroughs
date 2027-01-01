using System;
using System.Collections.Generic;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Che cosa hanno addosso tutti quelli in campo: X in battaglia ("Effects"). Rifatto da 0x0033CEB8 (il pannello) e 0x0033C960 (un riquadro);
/// i posti sono i ritagli 86-106 di tex/buttleup.
/// </summary>
public partial class EffectsPanel : Node2D
{
    private const int Band = 84, BandLine = 85, Back = 86, Head = 87, Side = 88, FirstWord = 89, FirstValue = 93, FirstState = 98, FirstMine = 101, LowRow = 105, HighRow = 106;
    private const int StateBack = 9, Between = 13;
    private static readonly string[] Words = { "AT", "DF", "HT", "PR" };
    private readonly SpriteSheet _up, _icons, _faces;
    private readonly GameText _text;
    private readonly Node2D _light = new() { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } }, _front = new();
    private double _time, _left = double.NegativeInfinity;
    private Fighter[] _mine = Array.Empty<Fighter>(), _theirs = Array.Empty<Fighter>();
    private float[] _places = Array.Empty<float>();

    public Func<int, int> PictureOf = _ => 0;
    /// <summary>È una schiera: ha la sua faccina, uguale per tutte.</summary>
    public Func<Fighter, bool> Crowd = _ => false;
    /// <summary>È aperto e risponde.</summary>
    public bool Open { get; private set; }

    public EffectsPanel() { }
    public EffectsPanel(string folder)
    {
        SpriteSheet Sheet(string name) => new(System.IO.Path.Combine(folder, name));
        (_up, _icons, _faces) = (Sheet("buttleup"), Sheet("icon"), Sheet("faceiconall"));
        _text = new GameText(System.IO.Path.Combine(folder, "caratteri", "rodin_12_12.bcfnt"));
        TextureFilter = TextureFilterEnum.Nearest;
        AddChild(_light);
        AddChild(_front);
        _light.Draw += () => EachCard(_light, Glow);
        _front.Draw += () => EachCard(_front, Card);
        Visible = false;
    }

    /// <summary>Chi c'è, e per i nemici dove stanno in campo.</summary>
    public void Show(IEnumerable<Fighter> mine, IEnumerable<(Fighter Who, float X)> theirs)
    {
        var foes = theirs.Take(9).ToArray(); // 0x0033D4DC
        (_mine, _theirs) = (mine.Take(4).ToArray(), foes.Select(f => f.Who).ToArray());
        _places = EffectsMotion.Places(foes.Select(f => f.X).ToArray());
        (_time, _left, Open, Visible) = (0, double.NegativeInfinity, true, true);
    }

    public void Leave() { if (Open) (Open, _left) = (false, _time); }

    /// <summary>Quanto restano fuori le icone del turno, da 0 a 1: se ne vanno a destra mentre il pannello arriva.</summary>
    public float Aside => !Visible ? 0 : Open ? EffectsMotion.Aside(Step) : 1 - EffectsMotion.Aside(Gone);
    private int Step => (int)(_time * 30 + 0.01);
    private int Gone => (int)((_time - _left) * 30 + 0.01);

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _time += delta;
        if (!Open && Gone > EffectsMotion.Goes) { Visible = false; return; }
        QueueRedraw();
        _light.QueueRedraw();
        _front.QueueRedraw();
    }

    private float Seen => Open ? 1 : EffectsMotion.Out(Gone);

    public override void _Draw()
    {
        if (_up == null) return;
        var view = GetViewportRect().Size;
        DrawRect(new Rect2(Vector2.Zero, view), new Color(0, 0, 0, 0.5f * (Open ? EffectsMotion.Dark(Step) : Seen)));
        float zoom = view.Y / 240;
        DrawSetTransform(new Vector2(0, Rise * zoom), 0, new Vector2(zoom, zoom));
        foreach (int part in new[] { Band, BandLine })
            _up.Draw(this, part, new Rect2(0, _up.Laid(part).Position.Y, view.X / zoom, _up.Laid(part).Size.Y), new Color(1, 1, 1, Seen));
    }

    private int Rise => Open ? EffectsMotion.Rise(Step) : 0;

    private void EachCard(Node2D on, Action<Node2D, Fighter, Vector2, float, bool> draw)
    {
        if (_up == null) return;
        var view = GetViewportRect().Size;
        float zoom = view.Y / 240;
        on.DrawSetTransform(new Vector2((view.X - 400 * zoom) / 2, 0), 0, new Vector2(zoom, zoom));
        for (int i = 0; i < _mine.Length; i++) draw(on, _mine[i], _up.Laid(FirstMine + i).Position + new Vector2(0, Rise), Seen, false);
        float middle = MathF.Floor((_up.Laid(LowRow).Position.Y + _up.Laid(HighRow).Position.Y) / 2);
        for (int i = 0; i < _theirs.Length; i++) draw(on, _theirs[i], new Vector2(MathF.Floor(_places[i] + (Open ? EffectsMotion.Slide(Step) : 0)), middle), Open ? EffectsMotion.In(Step) : Seen, true);
    }

    internal static void Face(SpriteSheet faces, CanvasItem on, Fighter who, bool crowd, int picture, Vector2 at, Color tint)
    {
        if (who.Hero || crowd) picture = 0;
        faces.Draw(on, who.Hero ? 1 : crowd ? 2 : picture < 512 ? 0 : 3, new Rect2(at, 32, 16), tint, new Rect2(picture % 16 * 32, picture % 512 / 16 * 16, 32, 16));
    }

    private void Glow(Node2D on, Fighter who, Vector2 at, float seen, bool foe) => _up.Draw(on, Back, at, new Color(1, 1, 1, seen));

    private void Card(Node2D on, Fighter who, Vector2 at, float seen, bool foe)
    {
        var tint = new Color(1, 1, 1, seen);
        foreach (int part in new[] { Head, Side }) _up.Draw(on, part, at, tint);
        var states = BattleMenu.StatesOf(who).ToArray();
        // La faccina, cornice compresa: Flynn, le schiere e i due fogli dei demoni (0x002B6A98). La tinge lo stato in testa.
        int step = Open ? Step : (int)(_left * 30 + 0.01);
        var worn = states.Length == 0 ? Colors.White : BattleMenu.TintOf(states[EffectsMotion.First(step, states.Length)]);
        Face(_faces, on, who, Crowd(who), PictureOf(who.Demon), at, worn * tint);
        foreach (var (state, spot, left, lit) in EffectsMotion.States(step, states.Length))
        {
            int last = EffectsMotion.Shown - 1;
            var place = at + _up.Laid(FirstState + last - Math.Min(spot, last)).Position + new Vector2((spot > last ? Between : 0) - left, 0);
            _icons.Draw(on, StateBack, place, tint with { A = seen * lit });
            _icons.Draw(on, CampMenu.Ails[states[state]], place, tint with { A = seen * lit });
        }
        var ink = foe ? Colors.White : Colors.Black;
        for (int i = 0; i < Words.Length; i++)
        {
            _text.Draw(on, Words[i], at + _up.Laid(FirstWord + i).Position, tint);
            string value = i == 3 ? who.Tetraja ? "Yes" : "None" : who.Boosts[i] == 0 ? "--" : $"{who.Boosts[i]:+0;-0}";
            _text.Draw(on, value, at + _up.Laid(FirstValue + i).Position, ink with { A = seen });
        }
    }
}
