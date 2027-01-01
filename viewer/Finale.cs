using System;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Events;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>
/// Dopo l'ultima scena (comando 01D, 0x002CD85C): i titoli di coda, poi come ricominciare e in quale posto scrivere la partita (clear_save, 0x001B0FE0), e il titolo.
/// Si apre anche da sola, con res://Finale.tscn: --titoli=no salta i titoli, --passo=N va avanti di N passi, --premi=N conferma ogni N, --foto=file.
/// </summary>
public partial class Finale : Node3D
{
    private const double Tick = 1 / 30.0;
    private const int Theme = 0x1000000, Spread = 512;
    private const string Asks = "clearSaveProc", Declines = "notClearSaveProc";
    private const int Explains = 2, GoesBack = 0;

    private Credits _credits;
    private Director _director;
    private CampMenu _menu;
    private FinaleView _view;
    private Rebirth _how;
    private string _asked;
    private double _time;
    private int _steps;
    private bool _gone;

    private static string Folder => Where.Part("interfaccia");

    /// <summary>La storia è finita: di qui si passa, se la sonda ha preparato ciò che serve; se no si torna al titolo.</summary>
    public static void Open(Node from)
    {
        GD.Print("la storia è finita");
        bool ready = File.Exists(Path.Combine(Folder, "clearSave.bf")) && File.Exists(Path.Combine(Folder, "credit", "staff001.png"));
        if (!ready) { GD.PrintErr("Mancano i titoli di coda: serve la sonda con --solo interfaccia."); Story.Leave(); }
        from.SetProcess(false);
        from.GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, ready ? "res://Finale.tscn" : "res://Title.tscn");
    }

    public override void _Ready()
    {
        AddChild(new Camera3D());
        AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black } });
        try
        {
            Story.Skip();
            Party.Gather();
            var over = new CanvasLayer { Layer = 19 }; // sotto ai messaggi, che ci scrivono sopra
            AddChild(over);
            _view = new FinaleView(Folder);
            over.AddChild(_view);
            _view.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            AddChild(_director = new Director(Where.Data));
            over.AddChild(_menu = new CampMenu(Where.Data, _director.Play) { Storable = () => true, Keeper = slot => Story.Bequeath(_how, slot), Opener = _ => { } });
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            GD.PrintErr($"Non trovo il finale: {e.Message}\nPrima serve la sonda: dotnet run --project Burroughs.Probe -- <cartella di smt4-extract> --solo interfaccia");
            Leave();
            return;
        }
        _director.Stage.Leave();
        _director.Stage.Cover(false);
        if (Viewer.Argument("titoli") == "no") Ask(Asks); else Roll();
        if (int.TryParse(Viewer.Argument("passo"), out int step)) while (_steps < step && !_gone) Step();
        if (Viewer.Argument("foto") is { } photo) TakePhoto(photo);
    }

    private void Roll()
    {
        // Sulla 3DS passano prima dallo schermo basso e poi dall'altro; qui la strada è quella di uno schermo solo.
        _credits = new Credits(240 + Credits.Tables * Spread, Story.Flags.Contains(Playthrough.CreditsSeen));
        _director.Stage.Tune(Theme);
        _director.Listen();
    }

    private async void TakePhoto(string file)
    {
        SetProcess(false);
        _view.Show(_credits, Chosen);
        for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(file);
        Viewer.Close(GetTree());
    }

    private int Chosen => _asked == Asks && _director.Stage.Choice is { } choice ? choice.Chosen : -1;

    private void Ask(string procedure)
    {
        _asked = procedure;
        _view.Asking = true;
        _director.StartInFinale(Folder, procedure);
    }

    public override void _Process(double delta)
    {
        if (_gone) return;
        _time += Math.Min(delta, Tick * 5);
        while (_time >= Tick && !_gone) { _time -= Tick; Step(); }
        _view.Show(_credits, Chosen);
    }

    private void Step()
    {
        _steps++;
        if (Pilot.Now != null ? _steps % 15 == 0 : int.TryParse(Viewer.Argument("premi"), out int every) && _steps % every == 0) Drive();
        if (_credits != null)
        {
            _credits.Step();
            if (_credits.Phase == Credits.Phases.Dimming) _director.Stage.Tuned?.Invoke(0, 0, EventStage.MusicEnds);
            if (_credits.Phase != Credits.Phases.Gone) return;
            (_credits, _) = (null, Story.Flags.Add(Playthrough.CreditsSeen));
            Ask(Asks);
            return;
        }
        if (_asked == null || _director.Step()) return;
        string asked = _asked;
        int picked = _director.Stage.Picked;
        _asked = null;
        if (asked == Declines) { if (picked == GoesBack) Leave(); else Ask(Asks); return; }
        if (picked >= Explains) { Ask(Asks); return; } // lo script si ripete già da sé: per sicurezza
        _how = (Rebirth)picked;
        _view.Asking = false;
        _menu.Bequeath(kept => { if (kept) Leave(); else Ask(Declines); });
    }

    private void Leave()
    {
        _gone = true;
        GD.Print($"si ricomincia: {_how}");
        Story.Leave();
        if (Pilot.Now is { } pilot) { pilot.Finish(); return; }
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Title.tscn");
    }

    /// <summary>Il pilota conferma tutto: titoli fino in fondo, prima risposta, primo posto.</summary>
    private void Drive()
    {
        if (_menu.Opened) _menu.Accept(); else _director.Press();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (_gone) return;
        if (_menu.Handle(e)) return;
        if (_credits != null) { if (e.IsActionPressed("ui_accept")) _credits.Press(); return; }
        if (e.IsActionPressed("ui_accept")) _director.Press();
        else if (e.IsActionPressed("ui_down")) _director.Choose(1);
        else if (e.IsActionPressed("ui_up")) _director.Choose(-1);
        else if (e.IsActionPressed("ui_cancel")) _director.Cancel();
    }
}

/// <summary>Le tavole che salgono e, dopo, il fondo della domanda con la riga che spiega ogni risposta.</summary>
public partial class FinaleView : Control
{
    private readonly Texture2D[] _tables;
    private readonly Texture2D _pod;
    private readonly SpriteSheet _keys;
    private readonly GameText _text;
    private readonly string[] _helps = Array.Empty<string>();
    private Credits _credits;
    private int _chosen = -1;

    public bool Asking { get; set; }

    public FinaleView() { }
    public FinaleView(string folder)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SpriteSheet Sheet(string name) => new(Path.Combine(folder, name));
        _keys = Sheet("buttonhelp");
        // Dietro alla domanda il fondale 131, la capsula nel verde, a <-56, -8> sullo schermo alto (0x001E1318).
        if (Path.Combine(Where.Part("eventi"), "fondali", "131.png") is var pod && File.Exists(pod)) _pod = ImageTexture.CreateFromImage(Image.LoadFromFile(pod));
        // Nell'elenco i dodici ritagli hanno tutti il numero 0, uno per tavola, ed è la tavola intera.
        _tables = Enumerable.Range(1, Credits.Tables).Select(i => (Texture2D)ImageTexture.CreateFromImage(Image.LoadFromFile(Path.Combine(folder, "credit", $"staff{i:000}.png")))).ToArray();
        _text = new GameText(Path.Combine(folder, "caratteri", "rodin_14_14.bcfnt"));
        var lines = TbcrFile.Parse(File.ReadAllBytes(Path.Combine(folder, "clearSave.tbb"))).Tables[0];
        _helps = Enumerable.Range(0, lines.RowCount).Select(i => GameTables.TextOf(lines.Row(i))).ToArray();
    }

    public void Show(Credits credits, int chosen) { (_credits, _chosen) = (credits, chosen); QueueRedraw(); }

    public override void _Draw()
    {
        if (_tables == null) return;
        var view = GetViewportRect().Size;
        float pixel = view.Y / 240, zoom = 0.88f * pixel;
        if (_credits is { } credits)
        {
            DrawSetTransform(Vector2.Zero, 0, new Vector2(pixel, pixel));
            for (int i = 0; i < Credits.Tables; i++)
            {
                var size = _tables[i].GetSize();
                float y = 240 + i * size.Y - credits.Risen;
                if (y < 240 && y > -size.Y) DrawTexture(_tables[i], new Vector2(view.X / pixel / 2 - size.X / 2, y));
            }
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            if (credits.Dark > 0) DrawRect(new Rect2(Vector2.Zero, view), new Color(0, 0, 0, credits.Dark));
            return;
        }
        if (!Asking) return;
        if (_pod != null) DrawTextureRect(_pod, new Rect2(view.X / 2 - 256 * pixel, -8 * pixel, 512 * pixel, 256 * pixel), false);
        if (_helps.ElementAtOrDefault(_chosen) is not { } help) return;
        // Nel gioco la spiegazione sta sullo schermo basso, a 190: qui là c'è il messaggio, e si mette appena sopra (nostra).
        DrawSetTransform(new Vector2(view.X / 2 - 160 * zoom, 146 * pixel - 190 * zoom), 0, new Vector2(zoom, zoom));
        _keys.Draw(this, 0, new Rect2(4, 190, 312, 30));
        _text.Draw(this, help, _keys.Place(29).Position, new Color(0x323232FF));
    }
}
