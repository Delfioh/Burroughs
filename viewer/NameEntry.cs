using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Il nome del protagonista e del terminale (0x0039779C): otto caselle e un cursore, la griglia di segni a 0x00405098, e sotto tre tasti, Space, Back e Next, che muovono il cursore.
/// B toglie il segno sotto il cursore e torna indietro di uno; a nome vuoto chiede se rimettere quello di prima. Y ha finito: il gioco chiede "Is ... correct?".
/// Le tavole sono in tex/entry, i testi in name/name.mbm. A schermo singolo i pezzi stanno dove li mette Pocky ("naming" in config/hud_layouts.txt).
/// Non c'è il controllo dei nomi vietati: li decide un dizionario del 3DS (0x00309F94), non del gioco. In più, nostro: si scrive anche con la tastiera vera.
/// </summary>
public partial class NameEntry : Control
{
    public const int Longest = 8;
    private const int Slides = 8, Tall = 6, Wide = 15, FirstCell = 86, FirstKey = 198, FirstKeyWord = 41, FirstKeyLit = 50, Panel = 61, Foot = 62;
    private static readonly string[] Rows =
    {
        "ABCDEabcde01234", "FGHIJfghij56789", "KLMNOklmno!@#%^", "PQRSTpqrst&*()+", "UVWXYuvwxy-=<>?", "Z    z    /,.:;",
    };
    private static readonly Color Green = new(0, 0.52f, 0), Light = new(0x72E027FF), Ink = new(0x323232FF);
    private enum Asks { Nothing, Whether, Cancel }

    private readonly GameText _text;
    private readonly SpriteSheet _sheet, _keys;
    private readonly SpriteGroup[] _groups = Array.Empty<SpriteGroup>();
    private readonly Dictionary<int, string> _said = new();
    private readonly char[] _cells = new char[Longest];
    private readonly string _before;
    private int _row, _column, _at, _choice;
    private double _open;
    private Asks _asks;
    public string Written => new string(_cells.Select(c => c == '\0' ? ' ' : c).ToArray()).TrimEnd();
    public event Action Chosen;
    /// <summary>I suoni: si muove, scrive, toglie, chiede.</summary>
    public Action<int> Heard;
    private const int Moves = 0x16C, Decides = 0x16D, Leaves = 0x16E;

    public NameEntry() { }
    public NameEntry(GameText text, string name, string interfaces)
    {
        (_text, _before, MouseFilter) = (text, name, MouseFilterEnum.Ignore);
        string own = Path.Combine(interfaces, "entry"), said = Path.Combine(interfaces, "name.mbm");
        if (Directory.Exists(own))
        {
            (_sheet, _keys) = (new SpriteSheet(own), new SpriteSheet(Path.Combine(interfaces, "buttonhelp")));
            _groups = SpriteGroup.ReadAll(GameFiles.ReadAllBytes(Path.Combine(own, "gruppi.tgd")));
        }
        if (GameFiles.Exists(said)) _said = MessageFile.Parse(GameFiles.ReadAllBytes(said));
        Fill(name);
        if (Viewer.Argument("nome") == "chiede") Ask(Asks.Whether); // per le foto
    }

    public override void _Process(double delta) { _open = Math.Min(1, _open + delta * 30 / Slides); QueueRedraw(); }

    public override void _UnhandledInput(InputEvent e)
    {
        if (_open < 1) return;
        GetViewport().SetInputAsHandled();
        if (_asks != Asks.Nothing)
        {
            int by = e.IsActionPressed("ui_down") ? 1 : e.IsActionPressed("ui_up") ? -1 : 0;
            if (by != 0) { _choice = 1 - _choice; Heard?.Invoke(Moves); }
            else if (e.IsActionPressed("ui_accept") || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start }) Answer(_choice);
            else if (e.IsActionPressed("ui_cancel")) Answer(_asks == Asks.Whether ? 1 : 0);
        }
        else if (e is InputEventKey { Pressed: true } key)
        {
            if (key.Keycode is Key.Enter or Key.KpEnter) Finish();
            else if (key.Keycode == Key.Backspace) Delete();
            else if (key.Keycode is Key.Up or Key.Down or Key.Left or Key.Right) Move(e);
            else if (key.Unicode is > 31 and < 127 && (key.Unicode == ' ' || Rows.Any(r => r.Contains((char)key.Unicode)))) Write((char)key.Unicode);
        }
        else if (e is InputEventJoypadButton { Pressed: true } button)
        {
            if (button.ButtonIndex == JoyButton.A) Press();
            else if (button.ButtonIndex == JoyButton.B) Delete();
            else if (button.ButtonIndex is JoyButton.Y or JoyButton.Start) Finish();
            else Move(e);
        }
    }

    private void Move(InputEvent e)
    {
        int down = Fingers.Way(e, "ui_down") ? 1 : Fingers.Way(e, "ui_up") ? -1 : 0, right = Fingers.Way(e, "ui_right") ? 1 : Fingers.Way(e, "ui_left") ? -1 : 0;
        if (down == 0 && right == 0) return;
        bool below = _row == Tall;
        _row = Mathf.PosMod(_row + down, Tall + 1);
        // Dalla griglia si scende sul tasto che sta sotto, e si risale sulla prima colonna del suo blocco: 0x00397C88 e 0x00397C10.
        if (below != (_row == Tall)) _column = below ? _column * 5 + 2 : _column / 5;
        _column = Mathf.PosMod(_column + right, _row == Tall ? 3 : Wide);
        Heard?.Invoke(Moves);
    }

    private void Press()
    {
        if (_row < Tall) { if (Rows[_row][_column] is not ' ' and var sign) Write(sign); }
        else if (_column == 0) Write(' ');
        else { _at = Math.Clamp(_at + (_column == 1 ? -1 : 1), 0, Longest - 1); Heard?.Invoke(Moves); }
    }

    /// <summary>Si scrive sotto il cursore, anche sopra a ciò che c'era; le caselle saltate diventano spazi (0x003985F8).</summary>
    private void Write(char sign)
    {
        _cells[_at] = sign;
        for (int i = 0; i < _at; i++) if (_cells[i] == '\0') _cells[i] = ' ';
        _at = Math.Min(_at + 1, Longest - 1);
        Heard?.Invoke(Decides);
    }

    private void Delete()
    {
        if (_cells.All(c => c == '\0')) { if (_before.Trim() != "") Ask(Asks.Cancel); return; }
        _cells[_at] = '\0';
        _at = Math.Max(0, _at - 1);
        // I vuoti finiscono in fondo.
        var kept = _cells.Where(c => c != '\0').ToArray();
        Array.Clear(_cells);
        kept.CopyTo(_cells, 0);
        Heard?.Invoke(Leaves);
    }

    private void Finish() { if (Written.Trim() != "") Ask(Asks.Whether); }
    private void Ask(Asks what) { (_asks, _choice) = (what, 0); Heard?.Invoke(Decides); }

    private void Answer(int choice)
    {
        var asked = _asks;
        _asks = Asks.Nothing;
        Heard?.Invoke(Decides);
        if (asked == Asks.Whether && choice == 0) Chosen?.Invoke();
        else if (asked == Asks.Cancel && choice == 1) Fill(_before);
    }

    internal void Fill(string word)
    {
        Array.Clear(_cells);
        word = word[..Math.Min(word.Length, Longest)];
        word.CopyTo(0, _cells, 0, word.Length);
        _at = Math.Min(word.Length, Longest - 1);
    }

    /// <summary>Per il pilota: ha finito, senza la domanda.</summary>
    internal void End() { if (Written.Trim() != "") Chosen?.Invoke(); }

    public override void _Draw()
    {
        if (_text == null) return;
        var size = GetViewportRect().Size;
        float zoom = size.Y / 240, wide = size.X / zoom, alpha = (float)_open;
        void Put(float x, float y, float scale) => DrawSetTransform(new Vector2(x, y) * zoom, 0, Vector2.One * zoom * scale);
        void Box(float x, float y, float w, float h, Color c) => DrawRect(new Rect2(x, y, w, h), c with { A = c.A * alpha });

        // La fascia del nome, ritagliata dallo schermo di sopra.
        Put(4 - 100, 2 - 63, 1);
        Box(100, 71, 200, 40, new Color(0, 0, 0, 0.9f));
        for (int i = 0; i < 6; i++) { Box(100, 65 + i, 200, 1, Light with { A = i / 5f }); Box(100, 116 - i, 200, 1, Light with { A = i / 5f }); }
        for (int i = 0; i < Longest; i++)
        {
            float x = 124 + 19 * i;
            bool here = i == _at;
            if (here) Box(x, 81, 19, 18, Green);
            Box(x + 1, 102, 16, 1, here ? Green : Light);
            if (_cells[i] != '\0') _text.Draw(this, _cells[i].ToString(), new Vector2(x + (18 - _text.Width(_cells[i].ToString())) / 2, 82), (here ? Light : Colors.White) with { A = alpha });
        }
        if (_sheet != null) Board(Put, alpha); else Plain(Put, Box, alpha);

        // La finestra in fondo, con ciò che si chiede.
        Put(0, 0, 1);
        Box(0, 184, wide, 56, new Color(0.96f, 0.96f, 0.98f, 0.95f));
        Box(0, 187, wide, 0.5f, new Color(0.3f, 0.3f, 0.3f));
        string said = _asks switch { Asks.Whether => _said.GetValueOrDefault(1, "Is \"\" correct?").Replace("\"\"", $"\"{Written}\""), Asks.Cancel => _said.GetValueOrDefault(3, "> What will you do?"), _ => _said.GetValueOrDefault(0, "> Enter a name.") };
        _text.Draw(this, said, new Vector2(wide / 2 - 160, 194), new Color(0x323232FF) with { A = alpha });
        if (_asks != Asks.Nothing)
        {
            string[] ways = _said.GetValueOrDefault(_asks == Asks.Whether ? 2 : 5, "Yes\nNo").Split('\n');
            for (int i = 0; i < ways.Length; i++)
            {
                var at = new Vector2(wide / 2 + 10, 128 + i * 24);
                Box(at.X, at.Y, 190, 21, i == _choice ? new Color(0, 0, 0, 0.92f) : new Color(1, 1, 1, 0.85f));
                _text.Draw(this, ways[i], at + new Vector2((190 - _text.Width(ways[i])) / 2, 2), (i == _choice ? Light : Ink) with { A = alpha });
            }
            return;
        }
        // Riga 0x95 di ButtonHelpTable: Y End, B Delete, A OK.
        if (_keys == null) return;
        Put(wide - 4 - 212 * 0.75f, 236 - 239 * 0.75f, 0.75f);
        foreach (var (slot, letter, word) in new[] { (17, 14, 73), (18, 12, 117), (19, 11, 23) })
            foreach (int id in new[] { 5, letter, word }) _keys.Draw(this, id, _keys.Place(slot).Position, Colors.White with { A = alpha });
    }

    /// <summary>Chi ha fatto la sonda prima che estraesse tex/entry vede le stesse caselle, senza la grafica.</summary>
    private void Plain(Action<float, float, float> put, Action<float, float, float, float, Color> box, float alpha)
    {
        put(4, 57 - 27 * 0.625f, 0.625f);
        for (int r = 0; r <= Tall; r++)
            for (int c = 0; c < (r == Tall ? 3 : Wide); c++)
            {
                bool lit = r == _row && c == _column;
                var at = r == Tall ? new Vector2(73 + 60 * c, 194) : new Vector2(7 + 20 * c + c / 5 * 4, 46 + 20 * r);
                string sign = r == Tall ? new[] { "Space", "Back", "Next" }[c] : Rows[r][c].ToString();
                float across = r == Tall ? 54 : 18;
                box(at.X, at.Y, across, 18, lit ? Colors.Black : Colors.White);
                _text.Draw(this, sign, at + new Vector2((across - _text.Width(sign)) / 2, 1), (lit ? Light : Ink) with { A = alpha });
            }
    }

    private void Board(Action<float, float, float> put, float alpha)
    {
        put(4, 57 - 27 * 0.625f, 0.625f);
        var seen = Colors.White with { A = alpha };
        void Group(int id, Vector2 at) { foreach (var (part, x, y) in _groups[id].Items) _sheet.Draw(this, part, new Rect2(at + new Vector2(x, y) + _sheet.Laid(part).Position, _sheet.Laid(part).Size), seen); }
        foreach (int part in new[] { Panel, Foot }) _sheet.Draw(this, part, _sheet.Laid(part), seen);
        for (int pass = 0; pass < 2; pass++) // chi è scelto sta sopra ai vicini
        {
            for (int r = 0; r < Tall; r++)
                for (int c = 0; c < Wide; c++)
                {
                    bool lit = r == _row && c == _column;
                    if (lit != (pass == 1)) continue;
                    var at = _sheet.Laid(FirstCell + r * Wide + c).Position;
                    Group(lit ? 2 : 1, at);
                    if (lit) Group(3, at);
                    string sign = Rows[r][c].ToString();
                    _text.Draw(this, sign, at + new Vector2((18 - _text.Width(sign)) / 2, 1), (lit ? Light : Ink) with { A = alpha });
                }
            for (int i = 0; i < 3; i++)
            {
                bool lit = _row == Tall && i == _column;
                if (lit != (pass == 1)) continue;
                var at = _sheet.Laid(FirstKey + i).Position;
                Group(lit ? 5 : 4, at);
                if (lit) Group(6, at);
                _sheet.Draw(this, (lit ? FirstKeyLit : FirstKeyWord) + i, new Rect2(at, _sheet.Laid(FirstKeyWord).Size), seen);
            }
        }
    }
}
