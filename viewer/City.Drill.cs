using System.Collections.Generic;
using System.IO;
using Godot;
using Burroughs.Battle;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>Challenge Quests are fought from the city too (0x003B96FC): one accepted from the menu begins as soon as the menu is closed; when it is over, one is back there.</summary>
public partial class City
{
    private Battle _battle;
    private readonly List<Node> _asleep = new();
    private bool Fights { get; set; }

    private void Drill(Quest quest)
    {
        Fights = true;
        _murmur?.Cut();
        Burroughs.Viewer.Trouble.Watch(DrillNow(quest));
    }

    private async System.Threading.Tasks.Task DrillNow(Quest quest)
    {
        await Viewer.Drawn(this);
        var still = Viewer.Blind ? null : ImageTexture.CreateFromImage(GetViewport().GetTexture().GetImage());
        var above = new Melt(still, Path.Combine(_folder, "..", "interfaccia", "common"));
        AddChild(above);
        foreach (var child in GetChildren())
        {
            if (child == above || child == _battle) continue;
            if (child is Node3D { Visible: true } a) { a.Visible = false; _asleep.Add(a); }
            else if (child is CanvasLayer { Visible: true } b) { b.Visible = false; _asleep.Add(b); }
        }
        var call = new Battle.Challenge(quest.Trial, "", Opening.Drawn, Return, Event: true);
        GD.Print($"battaglia: gruppo {call.Group} della storia, dalla città");
        bool made = _battle != null;
        _battle ??= new Battle();
        _battle.Begin(call);
        if (!made) AddChild(_battle);
        for (int i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Desert();
        above.Go(_battle.ReadyAt);
    }

    private void Return(Battle.Ending ending)
    {
        foreach (var node in _asleep) { if (node is Node3D a) a.Visible = true; else if (node is CanvasLayer b) b.Visible = true; }
        _asleep.Clear();
        _camera.MakeCurrent();
        Fights = false;
        Story.Fallen.Clear();
        Story.AfterBattle = null;
        Story.Quests.Passed = ending == Battle.Ending.Won;
        GD.Print($"di nuovo in città, sfida {(Story.Quests.Passed ? "riuscita" : "fallita")}");
        if (_annex != null) { Story.OnArrival = Settles; Arrive(null); return; }
        Settle();
        _director.StartOnMap(Path.Combine(_folder, "..", "luoghi"), Settles);
    }

    /// <summary>How a challenge went, on the map or in the city.</summary>
    internal const string Settles = "scr_sbq_sysbtl";
}
