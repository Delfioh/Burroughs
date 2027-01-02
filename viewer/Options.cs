using System;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Ciò che sul 3DS non si poteva scegliere, e non è del gioco: si cambia dal titolo, vale per tutte le partite e spento lascia tutto com'era. Sta in user://opzioni.cfg.
///   -- --levetta=0        per una volta sola: la seconda levetta non fa niente
/// </summary>
public static class Options
{
    private const string Kept = "user://opzioni.cfg", Part = "telecamera";
    private static readonly int[] Speeds = { 100, 125, 150, 50, 75 };
    private static readonly ConfigFile File = Read();

    private static ConfigFile Read() { var f = new ConfigFile(); f.Load(Kept); return f; }

    private static T Of<[MustBeVariant] T>(string name, T usual) => File.GetValue(Part, name, Variant.From(usual)).As<T>();
    private static void Set<[MustBeVariant] T>(string name, T value)
    {
        File.SetValue(Part, name, Variant.From(value));
        if (File.Save(Kept) is not Error.Ok and var error) GD.PrintErr($"The options cannot be saved: {error}");
    }

    /// <summary>La seconda levetta gira la telecamera. Se no lo schema è quello del 3DS: L, R, e tutti e due insieme.</summary>
    public static bool Glides { get; private set; } = Viewer.Argument("levetta") is { } said ? said != "0" : Of("levetta", true);
    public static int Speed { get; private set; } = Math.Clamp(Of("velocita", 100), 25, 200);
    public static bool Flipped { get; private set; } = Of("inverti", false);

    private const string Looks = "aspetto";
    private static bool _fluid = Viewer.Argument("animazioni-fluide") is { } fluid ? fluid != "0" : (bool)File.GetValue(Looks, "animazioni", true);
    /// <summary>Nemici, effetti e menu si muovono anche fra un passo e l'altro. A 30 fotogrammi, o per chi gioca da solo e confronta, no.</summary>
    public static bool Fluid => _fluid && Pace.Smooth;

    /// <summary>0 no, 1 i disegni, 2 anche le texture dei modelli: quelle la scheda video le ammorbidisce già, quindi si guadagna meno e, riempiendo lo schermo, si paga di più.</summary>
    private static int _filter = Math.Clamp((int)File.GetValue(Looks, "filtro", 1), 0, 2);
    private static readonly string[] Filters = { "Off", "2D", "2D + 3D" };
    private static readonly int? Asked = int.TryParse(Viewer.Argument("ingrandisci"), out int asked) ? asked : null;
    /// <summary>I disegni ingranditi hanno i bordi ricostruiti (<see cref="Upscale"/>). Chi fotografa e confronta con Pocky vede i punti quadrati del gioco, se non lo chiede.</summary>
    public static bool Redraws => (Asked ?? (Pace.Alone ? 0 : _filter)) > 0 || HdPack.On;
    public static bool RedrawsModels => (Asked ?? (Pace.Alone ? 0 : _filter)) > 1;

    /// <summary>I punti del mondo in 3D, in percento; zero li sceglie il gioco guardando quanto ci mette (<see cref="Relief"/>).</summary>
    private static readonly int[] Sizes = { 0, 100, 75, 50 };
    private static int _size = Array.IndexOf(Sizes, (int)File.GetValue(Looks, "punti", 0)) >= 0 ? (int)File.GetValue(Looks, "punti", 0) : 0;
    public static float Size => Pace.Alone ? 1 : _size / 100f;
    /// <summary>Quanto reggeva questo posto l'ultima volta che si è giocato, se l'automatico l'ha già misurato.</summary>
    public static float? Sized(string where) => File.HasSectionKey(Measured, where) ? (float)File.GetValue(Measured, where) : null;
    internal static void Keep(string where, float size) { File.SetValue(Measured, where, size); File.Save(Kept); }
    private const string Measured = "misurati";

    private static bool _clean = (bool)File.GetValue(Looks, "contorni", false);
    /// <summary>
    /// The glow without its blurred copy. In the original that copy is what leaves colored, blurry edges around every figure (measured: 24.6% of the edge points, 0.8% without). Light and tint stay.
    ///   -- --contorni=1       for once, also for those who play by themselves
    /// </summary>
    public static bool Clean => Viewer.Argument("contorni") is { } said ? said != "0" : _clean && !Pace.Alone;

    /// <summary>The pack of large pictures chosen last time; empty for none.</summary>
    public static string Pack { get; private set; } = (string)File.GetValue(Looks, "pacchetto", "");

    /// <summary>The next pack, and after the last one none.</summary>
    private static void NextPack()
    {
        int next = Array.IndexOf(HdPack.Found, Pack) + 1;
        File.SetValue(Looks, "pacchetto", Pack = next < HdPack.Found.Length ? HdPack.Found[next] : "");
        File.Save(Kept);
        HdPack.Use(Pack);
    }

    public static string[] Lines => new[]
    {
        Pace.Name, _fluid ? "Smooth Animation: On" : "Smooth Animation: Off", $"Upscaling Filter: {Filters[_filter]}", $"HD Textures: {(HdPack.Found.Length == 0 ? "No Pack Found" : HdPack.Told)}", _clean ? "Clean Edges: On" : "Clean Edges: Off", _size == 0 ? "3D Resolution: Auto" : $"3D Resolution: {_size}%", Glides ? "Camera: Right Stick" : "Camera: Classic (L / R)", $"Camera Speed: {Speed}%", Flipped ? "Camera Tilt: Inverted" : "Camera Tilt: Normal", "Back",
    };
    public static string Version => (string)ProjectSettings.GetSetting("application/config/version");
    /// <summary>Cosa è acceso davvero, per chi legge i fotogrammi sul telefono.</summary>
    public static string Told => $"{Version}, {Pace.Name}, smooth animation {(Fluid ? "on" : "off")}, filter {(RedrawsModels ? Filters[2] : Redraws ? Filters[1] : Filters[0])}, 3D al {Relief.Now * 100:0}%{(Size > 0 ? "" : " (auto)")}{(HdPack.On ? ", HD textures" : "")}{(Clean ? ", clean edges" : "")}";

    /// <summary>Velocità e verso contano solo se la levetta c'è.</summary>
    public static bool Works(int i) => i switch { 1 => Pace.Smooth, 3 => HdPack.Found.Length > 0, 7 or 8 => Glides, _ => true };

    /// <returns>Falso se si torna al titolo.</returns>
    public static bool Turn(int i)
    {
        switch (i)
        {
            case 0: Pace.Turn(); break;
            case 1: File.SetValue(Looks, "animazioni", _fluid = !_fluid); File.Save(Kept); break;
            case 2: File.SetValue(Looks, "filtro", _filter = (_filter + 1) % Filters.Length); File.Save(Kept); break;
            case 3: NextPack(); break;
            case 4: File.SetValue(Looks, "contorni", _clean = !_clean); File.Save(Kept); break;
            case 5: File.SetValue(Looks, "punti", _size = Sizes[(Array.IndexOf(Sizes, _size) + 1) % Sizes.Length]); File.Save(Kept); break;
            case 6: Set("levetta", Glides = !Glides); break;
            case 7: Set("velocita", Speed = Speeds[(Array.IndexOf(Speeds, Speed) + 1) % Speeds.Length]); break;
            case 8: Set("inverti", Flipped = !Flipped); break;
            default: return false;
        }
        return true;
    }

    /// <summary>"--sguardo=0.5,-1": la seconda levetta tenuta così, per i video di prova.</summary>
    private static readonly System.Numerics.Vector2? Leant = Viewer.Argument("sguardo")?.Split(',') is { Length: 2 } way
        ? new(float.Parse(way[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(way[1], System.Globalization.CultureInfo.InvariantCulture)) : null;

    private const float Dead = 0.15f;

    /// <summary>La seconda levetta del joypad, o quella a schermo: a destra e in su, già con velocità e verso scelti. Il centro morto si toglie, e vicino al centro va più piano.</summary>
    public static System.Numerics.Vector2 Glide()
    {
        if (!Glides) return default;
        if (Leant is { } asked) return asked;
        var way = new System.Numerics.Vector2(Input.GetJoyAxis(0, JoyAxis.RightX), -Input.GetJoyAxis(0, JoyAxis.RightY));
        float far = way.Length();
        if (far <= Dead) return default;
        float push = Math.Min(1, (far - Dead) / (1 - Dead));
        way *= push * MathF.Sqrt(push) / far * (Speed / 100f);
        return Flipped ? way with { Y = -way.Y } : way;
    }
}
