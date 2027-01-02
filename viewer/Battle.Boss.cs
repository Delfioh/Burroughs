using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// Boss deaths: the hit leaves them standing, and when the script asks for it the drawing moves onto a model that cracks, waits and falls to pieces.
/// Timings and measures are held by <see cref="BossDying"/>.
/// </summary>
public partial class Battle
{
    /// <summary>The white flash of the hit that brings it down: two steps later, for two steps, out of 255 (0x003DE1F8).</summary>
    private const int BlinksAfter = 2, Blinks = 2, BlinkCovers = 0xC0;

    /// <summary>Those who have fallen but stay standing until the script makes them die.</summary>
    private readonly HashSet<Fighter> _awaits = new();
    private BossDeath[] _bosses;
    private BossDying _dying;
    private Fighter _who;
    private Node3D _coffin;
    private readonly List<Node3D> _forms = new();
    private Vector3 _rests;
    private double _dyingClock;

    /// <summary>
    /// The game has no mark for them: it is an enemy (0x003DE1E8, bit 0x10 of the fighter) and the battle script has a moment for its fall (0x0027E658).
    /// </summary>
    private bool AwaitsDeath(Fighter f, int at)
    {
        if (_tale?.Mourns(f.Demon) != true || !Told) return false;
        _awaits.Add(f);
        Later(at + BlinksAfter, () => _tale.Cues.Blink(Blinks, BlinkCovers / 255f));
        return true;
    }

    private bool BossDies(int demon, int boss)
    {
        if (_dying == null || _who?.Demon != demon)
        {
            Bare();
            string falls = Path.Combine(_all, "battaglia", "morti"), table = Path.Combine(falls, "boss.tbb");
            _bosses ??= GameFiles.Exists(table) ? BossDeath.ReadAll(GameFiles.ReadAllBytes(table)) : Array.Empty<BossDeath>();
            _who = _foes.FirstOrDefault(f => f.Demon == demon);
            var how = _bosses.FirstOrDefault(b => b.Boss == boss && b.Demon == demon);
            if (_who == null || how == null) { (_dying, _who) = (null, null); return true; } // without a row of its own it fades away like the others, once the script is over
            _dying = new BossDying(how, Lasts(how), _tremor);
            _dyingClock = 0;
            _shattered.UnionWith(_field.Where(e => e.Who == _who));
            Dress(how, falls);
            Traced.Note($"muore {_who.Name} modello {how.Model}");
        }
        return _dying.Heeded;
    }

    /// <summary>How long the three animations last, from the game files: even without graphics the script must wait the same time.</summary>
    private static int[] Lasts(BossDeath how) => how.Model is BossDeath.Big or BossDeath.Small ? new[] { 58, 45, 104 } : new[] { 100, 45, 300 };

    /// <summary>The three models, one on top of the other, with the boss's drawing on them: one is seen at a time.</summary>
    private void Dress(BossDeath how, string falls)
    {
        if (DisplayServer.GetName() == "headless" || _field.FirstOrDefault(e => e.Who == _who) is not { } one) return;
        var frame = one.Sprite.Frame;
        var (x, y, side) = how.Square(frame.Position.X, frame.Position.Y, frame.Size.X, frame.Size.Y);
        var (picture, square) = one.Sprite.Portrait(new Vector2(x, y).Floor(), (int)Math.Ceiling(side));
        float unit = BattleCamera.UnitsPerPixel(one.At.Z);
        var ground = one.Sprite.Ground;
        _coffin = new Node3D();
        _rests = one.At + new Vector3((square.GetCenter().X - ground.X) * unit, (ground.Y - square.End.Y) * unit, 0);
        _coffin.Position = _rests;
        _coffin.Scale = new Vector3(square.Size.X * unit, square.Size.X * unit, frame.Size.X * unit * 0.5f);
        _pit.AddChild(_coffin);
        for (int k = 1; k <= 3; k++)
        {
            if (GlbScene.Load(Path.Combine(falls, $"{how.Model}_{k}.glb"), out _) is not { } model) continue;
            _coffin.AddChild(model);
            GlbScene.StandIn(model, picture);
            model.Visible = false;
            _forms.Add(model);
            if (GlbScene.Player(model) is { } player && player.GetAnimationList() is { Length: > 0 } clips) { player.Play(clips[0]); player.SpeedScale = 0; }
        }
        Pose();
    }

    private void Pose()
    {
        if (_coffin == null) return;
        _coffin.Position = _rests + new Vector3(_dying.Figure.X, _dying.Figure.Y, 0);
        for (int k = 0; k < _forms.Count; k++)
        {
            _forms[k].Visible = k == (int)_dying.Now;
            if (!_forms[k].Visible) continue;
            double at = Math.Max(0, _dying.At) / 30.0;
            if (GlbScene.Motion(_forms[k]) is { } motion) motion.Pinned = at;
            if (GlbScene.Player(_forms[k]) is { } player && player.CurrentAnimation != "") player.Seek(Math.Min(at, player.CurrentAnimationLength), true);
        }
    }

    private void MoveBoss(double delta)
    {
        if (_dying == null || _dying.Over) return;
        for (_dyingClock = Math.Min(_dyingClock + delta, 0.2); _dyingClock >= 1 / 30.0 && !_dying.Over; _dyingClock -= 1 / 30.0)
        {
            var (sound, flash) = _dying.Step();
            if (sound != 0) _sounds.Play(sound);
            if (flash is { } f && Chest(_who, false) is { } chest) Start(f.File, chest + new Vector3(f.Across, f.Up, 0), OnFoes);
        }
        if (_dying.Over) Bare(); else Pose();
    }

    private void Bare()
    {
        _coffin?.QueueFree();
        _coffin = null;
        _forms.Clear();
    }

    private void ForgetBoss()
    {
        Bare();
        _awaits.Clear();
        (_dying, _who) = (null, null);
    }

    private sealed class Deathbed : IDeathbed
    {
        private readonly Battle _b;
        public Deathbed(Battle b) => _b = b;
        public bool Dies(int demon, int boss) => _b.BossDies(demon, boss);
        public void Lets() => _b._dying?.Let();
        public bool Over => _b._dying?.Over ?? true;
    }
}
