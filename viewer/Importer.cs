using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Sul telefono i dati estratti arrivano in uno zip (lo fa prepara_telefono.bat), perché diecimila file piccoli via cavo non finiscono più. Si copia in Download o in Documenti:
/// qui lo si trova, lo si apre nella cartella dell'app e si parte. Se poi se ne copia uno nuovo lo si propone; i salvataggi che ci sono restano.
///   -- --importa=cartella       cerca lì, anche su PC: per provarlo
/// </summary>
public partial class Importer : CanvasLayer
{
    private const string Wide = "android.permission.MANAGE_EXTERNAL_STORAGE", Mark = "importato.txt";

    private Label _text;
    private ProgressBar _bar;
    private Button _yes, _no;
    private Task _work;
    private string _found;
    private double _since;
    private volatile int _done, _all;

    /// <summary>Dove si guarda.</summary>
    private static IEnumerable<string> Places()
    {
        if (Viewer.Argument("importa") is { } given) { yield return given; yield break; }
        if (!OS.HasFeature("android")) yield break;
        foreach (var dir in new[] { OS.SystemDir.Downloads, OS.SystemDir.Documents }) { yield return OS.GetSystemDir(dir); yield return Path.Combine(OS.GetSystemDir(dir), "smt4"); }
    }

    private static string Signed(string zip) => $"{Path.GetFileName(zip)} {new FileInfo(zip).Length}";
    private static string Taken => Path.Combine(OS.GetUserDataDir(), Mark);

    /// <summary>Uno zip con dentro una cartella `uscita`, che non sia quello già preso; il più recente.</summary>
    private static string Find()
    {
        string had = File.Exists(Taken) ? File.ReadAllText(Taken) : "";
        foreach (string place in Places())
            try
            {
                if (!Directory.Exists(place)) continue;
                foreach (string zip in Directory.EnumerateFiles(place, "*.zip").Where(z => Signed(z) != had).OrderByDescending(File.GetLastWriteTimeUtc))
                    if (Holds(zip)) return zip;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // senza il permesso non si vede niente
        return null;
    }

    private static bool Holds(string zip)
    {
        try { using var all = ZipFile.OpenRead(zip); return all.Entries.Any(e => Inside(e.FullName)?.StartsWith("titolo/") == true); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return false; } // non è uno zip, o lo stanno ancora copiando
    }

    /// <summary>Che cos'è dentro `uscita`; null se sta fuori.</summary>
    private static string Inside(string name)
    {
        name = name.Replace('\\', '/');
        int at = name.StartsWith("uscita/") ? 0 : name.IndexOf("/uscita/") + 1;
        return at == 0 && !name.StartsWith("uscita/") ? null : name[(at + "uscita/".Length)..];
    }

    /// <summary>Se prima del titolo c'è da passare di qui: mancano i dati, o ce ne sono di nuovi.</summary>
    public static bool Needed => (OS.HasFeature("android") || Viewer.Argument("importa") != null) && (Where.Missing || !_refused && Find() != null);
    private static bool _refused;

    public override void _Ready()
    {
        Layer = 110;
        var ground = new ColorRect { Color = new Color(0.05f, 0.05f, 0.06f) };
        AddChild(ground);
        ground.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var frame = new MarginContainer();
        AddChild(frame);
        frame.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        foreach (string side in new[] { "left", "right", "top", "bottom" }) frame.AddThemeConstantOverride($"margin_{side}", 72);
        var column = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        column.AddThemeConstantOverride("separation", 28);
        frame.AddChild(column);
        var name = new Label { Text = "BURROUGHS" };
        name.AddThemeFontSizeOverride("font_size", 54);
        name.AddThemeColorOverride("font_color", new Color(0x8ED626FF));
        column.AddChild(name);
        column.AddChild(_text = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart });
        _text.AddThemeFontSizeOverride("font_size", 28);
        column.AddChild(_bar = new ProgressBar { Visible = false, CustomMinimumSize = new Vector2(0, 36) });
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 24);
        column.AddChild(row);
        Button Press(Action does)
        {
            var one = new Button { CustomMinimumSize = new Vector2(260, 84), Visible = false };
            one.AddThemeFontSizeOverride("font_size", 28);
            one.Pressed += does;
            row.AddChild(one);
            return one;
        }
        _yes = Press(Accept);
        _no = Press(Refuse);
        Look();
        if (Viewer.Argument("importa") != null && Viewer.Argument("foto") == null && _found != null) Accept(); // provandolo non c'è nessuno a premere
    }

    private static bool Allowed => !OS.HasFeature("android") || OS.GetGrantedPermissions().Contains(Wide);

    private void Look()
    {
        _since = 0;
        _found = Find();
        (_yes.Visible, _no.Visible) = (_found != null || !Allowed, _found != null && !Where.Missing);
        if (_found != null)
        {
            (_yes.Text, _no.Text) = ("Import", "Not now");
            _text.Text = (Where.Missing ? "Game data found:" : "There is a zip with new data:") + $"\n{_found}\n\nIt will be copied into the app's storage. It takes a few minutes: leave the screen on."
                + (Where.Missing ? "" : "\nYour saves stay.");
        }
        else if (!Allowed)
        {
            _yes.Text = "Give permission";
            _text.Text = "The game data is not included, and cannot be: it has to come from your own copy.\n\nTo find the zip you copied, the app needs permission to see files. The Android page opens: turn the switch on and come back here.";
        }
        else _text.Text = "The game data is not included, and cannot be: it has to come from your own copy.\n\nPrepare it on the PC with prepare_phone.bat, then copy burroughs-dati.zip to the phone's Download folder. It is found as soon as it arrives.";
    }

    private void Accept()
    {
        if (_work != null) return;
        if (_found == null) { OS.RequestPermission(Wide); return; }
        (_yes.Visible, _no.Visible, _bar.Visible) = (false, false, true);
        string zip = _found, home = OS.GetUserDataDir();
        _work = Task.Run(() => Unpack(zip, home));
    }

    private void Refuse() { _refused = true; Leave(); }

    private void Leave()
    {
        Where.Forget();
        Story.Forget();
        GetTree().ReloadCurrentScene();
    }

    private void Unpack(string zip, string home)
    {
        string fresh = Path.Combine(home, "uscita.nuova"), data = Path.Combine(home, "uscita"), old = Path.Combine(home, "uscita.vecchia");
        foreach (string left in new[] { fresh, old }) if (Directory.Exists(left)) Directory.Delete(left, true);
        using (var all = ZipFile.OpenRead(zip))
        {
            _all = all.Entries.Count;
            string root = Path.GetFullPath(fresh) + Path.DirectorySeparatorChar;
            foreach (var entry in all.Entries)
            {
                _done++;
                string name = entry.FullName.Replace('\\', '/');
                if (name.EndsWith('/')) continue;
                string to = Inside(name) is { } inner ? Path.GetFullPath(Path.Combine(fresh, inner)) : Path.GetFileName(name) == "hud_layouts.txt" ? Path.Combine(home, "hud_layouts.txt") : null;
                if (to == null || Inside(name) != null && !to.StartsWith(root)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                entry.ExtractToFile(to, true);
            }
        }
        string saves = Path.Combine(data, "salvataggi"), kept = Path.Combine(fresh, "salvataggi");
        if (Directory.Exists(saves)) { if (Directory.Exists(kept)) Directory.Delete(kept, true); Directory.Move(saves, kept); } // chi giocava qui tiene i suoi
        if (Directory.Exists(data)) Directory.Move(data, old);
        Directory.Move(fresh, data);
        File.WriteAllText(Path.Combine(home, Mark), Signed(zip));
        if (Directory.Exists(old)) Directory.Delete(old, true);
    }

    public override void _Process(double delta)
    {
        if (_work == null)
        {
            if (_found == null && (_since += delta) > 2) Look();
            return;
        }
        if (_all > 0) { _bar.Value = 100.0 * _done / _all; _text.Text = $"Copying the data: {_done} files of {_all}."; }
        if (!_work.IsCompleted) return;
        var ended = _work;
        _work = null;
        if (ended.Exception?.GetBaseException() is { } wrong)
        {
            GD.PrintErr($"import: {wrong}");
            (_bar.Visible, _yes.Visible, _yes.Text) = (false, true, "Try again");
            _text.Text = $"It did not work: {wrong.Message}\n\nYou need free space for about twice the size of the zip. If the zip is damaged, copy it again.";
            return;
        }
        GD.Print($"imported {_all} files from {_found}");
        Leave();
    }
}
