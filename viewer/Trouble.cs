using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Un guasto si deve vedere. Un errore dentro un compito che nessuno aspetta fermerebbe la battaglia in silenzio: qui finisce nel registro e a schermo.
///   -- --guasto=battaglia     ne provoca uno apposta aprendo una battaglia
/// </summary>
public static class Trouble
{
    private static Label _said;
    private static readonly HashSet<int> Met = new();

    /// <summary>Lascia correre un compito, ma lo tiene d'occhio.</summary>
    public static async void Watch(Task running)
    {
        try { await running; }
        catch (Exception e) { Tell(e); }
    }

    public static void Tell(Exception e)
    {
        GD.PrintErr($"GUASTO: {e}");
        string where = (e.StackTrace ?? "").Split('\n')[0].Trim();
        Show($"Guasto: {e.Message}\n{where}");
    }

    /// <summary>Una cosa da dire a chi guarda, non un errore del programma.</summary>
    public static void Say(string text) { GD.PrintErr(text); Show(text); }

    private static void Show(string text)
    {
        if (Engine.GetMainLoop() is not SceneTree tree) return;
        if (!GodotObject.IsInstanceValid(_said))
        {
            var above = new CanvasLayer { Layer = 120 };
            _said = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, Position = new Vector2(12, 12), Size = new Vector2(tree.Root.GetVisibleRect().Size.X - 24, 0) };
            _said.AddThemeColorOverride("font_color", Colors.White);
            _said.AddThemeFontSizeOverride("font_size", 24);
            _said.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(0.6f, 0, 0, 0.85f), ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 6, ContentMarginBottom = 6 });
            above.AddChild(_said);
            tree.Root.CallDeferred(Node.MethodName.AddChild, above); // può succedere mentre una scena nasce
        }
        _said.Text = text;
    }

    /// <summary>Un comando che non conosciamo: il primo incontro con ognuno resta scritto, perché lì la storia può aver saltato un pezzo.</summary>
    public static void Puzzle(int command, string file, string procedure, int index)
    {
        if (Met.Add(command)) GD.PrintErr($"comando sconosciuto {command:X3}: {file} {procedure}, istruzione {index}");
    }

    public static void Provoke(string where) { if (Viewer.Argument("guasto") == where) throw new InvalidOperationException($"guasto di prova ({where})"); }
}
