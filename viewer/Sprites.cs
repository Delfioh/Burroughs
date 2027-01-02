using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>Una famiglia di ritagli dell'interfaccia, da disegnare dentro il _Draw di qualcuno.</summary>
public sealed class SpriteSheet
{
    private static readonly Dictionary<string, SpriteTable> Known = new();

    private readonly string _folder;
    private readonly SpriteTable _table;
    private readonly Dictionary<string, Texture2D> _textures = new();
    private readonly Func<string, string> _named;
    public SpriteTable Table => _table;

    /// <param name="named">Il nome del file di una texture, se non è il suo.</param>
    public SpriteSheet(string folder, Func<string, string> named = null)
    {
        (_folder, _named) = (folder, named ?? (name => name));
        string file = Path.GetFullPath(Path.Combine(folder, "ritagli.ttd"));
        if (!Known.TryGetValue(file, out _table)) Known[file] = _table = SpriteTable.Parse(GameFiles.ReadAllBytes(file));
    }

    /// <summary>
    /// Se c'è, di ciò che si disegna si vede solo questo: il resto si salta. La disposizione a schermo singolo disegna lo stesso foglio in undici riquadri ritagliati, e senza questo a ogni fotogramma lo si
    /// disegnava tutto undici volte (720 disegni, il grosso della fatica del processore del telefono; 31/12).
    /// </summary>
    public static Rect2? Frame;
    internal static bool Hidden(Rect2 to) => Frame is { } seen && !seen.Intersects(to);

    public SpritePart this[int id] => _table.Parts[id];
    /// <summary>Quanto si vede tutto ciò che si disegna da qui in poi: chi lo abbassa lo rimette a 1.</summary>
    public float Seen { private get; set; } = 1;
    /// <summary>I ritagli con il numero del gioco: a mille per texture (0x0024C3F8). -1 se non c'è.</summary>
    public int Numbered(int number) => _table.Numbered(number);
    public int Find(string texture)
    {
        if (_places == null)
        {
            _places = new();
            for (int i = 0; i < _table.Textures.Count; i++) _places.TryAdd(_table.Textures[i], i);
        }
        return _places.GetValueOrDefault(texture, -1);
    }
    private Dictionary<string, int> _places;
    private readonly Dictionary<int, int> _busts = new();

    /// <summary>Dove il ritaglio vuole stare, rispetto al punto in cui lo si disegna. Per i segnaposto è tutto ciò che serve.</summary>
    public Rect2 Place(int id)
    {
        var p = _table.Parts[id];
        return new Rect2(p.OffsetX, p.OffsetY, p.Plain ? p.Paint?.Width ?? 0 : p.Width, p.Plain ? p.Paint?.Height ?? 0 : p.Height);
    }

    /// <summary>Come Place, ma con la misura a cui il gioco lo dipinge: bordi e cornici sono ritagli di pochi pixel, stirati.</summary>
    public Rect2 Laid(int id) => _table.Parts[id] is { Paint: { } paint } p ? new Rect2(p.OffsetX, p.OffsetY, paint.Width, paint.Height) : Place(id);

    public void Draw(CanvasItem on, int id, Vector2 at, Color? tint = null) => Draw(on, id, new Rect2(at + Place(id).Position, Place(id).Size), tint);

    /// <summary>La luce che corre sotto una riga: il ritaglio spostato di <paramref name="run"/>, e solo la parte che sta dentro la riga.</summary>
    public void DrawShine(CanvasItem on, int id, int line, Vector2 at, float run)
    {
        var (light, row) = (Place(id), Laid(line));
        float x = light.Position.X + run, from = Math.Max(x, row.Position.X), to = Math.Min(x + light.Size.X, row.End.X);
        if (to > from) Draw(on, id, new Rect2(at + new Vector2(from, light.Position.Y), to - from, light.Size.Y), null, new Rect2(from - x, 0, to - from, light.Size.Y));
    }

    /// <summary>Come sopra, ma stirato in un rettangolo preciso.</summary>
    public void Draw(CanvasItem on, int id, Rect2 to, Color? tint = null, Rect2? cut = null, Color? paint = null)
    {
        var p = _table.Parts[id];
        if (to.Size.X <= 0 || to.Size.Y <= 0 || Hidden(to)) return;
        Upscale.Take(on);
        // Quasi tutti hanno una tinta sola: un rettangolo costa molto meno di un poligono, che vuole la sua memoria a ogni fotogramma, e i vicini con la stessa immagine vanno insieme.
        if (p.Paint?.Corners is not { } shades || shades[0] == shades[1] && shades[1] == shades[2] && shades[2] == shades[3])
        {
            var tone = p.Paint?.Corners is { } same ? same[0] : Tone.White;
            float whole = (p.Paint?.Alpha ?? 1) * Seen;
            var one = (paint is { } mine ? mine with { A = mine.A * whole } : new Color(tone.R, tone.G, tone.B, tone.A * whole)) * (tint ?? Colors.White);
            if (p.Plain) { on.DrawRect(to, one); return; }
            if (TextureOf(p.Texture) is not { } plain) return;
            var part = cut ?? new Rect2(0, 0, p.Width, p.Height);
            var source = new Rect2(p.X + part.Position.X, p.Y + part.Position.Y, part.Size.X, part.Size.Y);
            // alla rovescia: il motore gira il disegno di un rettangolo di misura negativa
            on.DrawTextureRectRegion(plain, new Rect2(to.Position, p.FlipX ? -to.Size.X : to.Size.X, p.FlipY ? -to.Size.Y : to.Size.Y), source, one, clipUV: false);
            return;
        }
        var points = new[] { to.Position, to.Position + new Vector2(to.Size.X, 0), to.End, to.Position + new Vector2(0, to.Size.Y) };
        var tones = p.Paint?.Corners ?? new[] { Tone.White, Tone.White, Tone.White, Tone.White };
        float alpha = p.Paint?.Alpha ?? 1;
        Color Of(int i) => paint is { } own ? own with { A = own.A * alpha * Seen } * (tint ?? Colors.White) : new Color(tones[i].R, tones[i].G, tones[i].B, tones[i].A * alpha * Seen) * (tint ?? Colors.White);
        var colors = new[] { Of(0), Of(3), Of(2), Of(1) };
        if (p.Plain) { on.DrawPolygon(points, colors); return; }
        if (TextureOf(p.Texture) is not { } texture) return;
        var from = cut ?? new Rect2(0, 0, p.Width, p.Height);
        float x0 = p.X + from.Position.X, y0 = p.Y + from.Position.Y, x1 = x0 + from.Size.X, y1 = y0 + from.Size.Y;
        if (p.FlipX) (x0, x1) = (x1, x0);
        if (p.FlipY) (y0, y1) = (y1, y0);
        var size = texture.GetSize();
        on.DrawPolygon(points, colors, new[] { new Vector2(x0, y0) / size, new Vector2(x1, y0) / size, new Vector2(x1, y1) / size, new Vector2(x0, y1) / size }, texture);
    }

    /// <summary>Un ritratto di stbustup: ognuno ha un ritaglio fatto apposta per la battaglia, 91 per 145, con 8 e 9 pixel di margine.</summary>
    public void DrawPortrait(CanvasItem on, string name, Rect2 window, Color? tint = null, Vector2? from = null)
    {
        if (Hidden(window) || Find(name) is not (>= 0 and var texture)) return;
        if (!_busts.TryGetValue(texture, out int bust))
        {
            bust = -1;
            for (int id = 0; bust < 0 && id < _table.Parts.Count; id++) if (_table.Parts[id] is { Width: 91 } p && p.Texture == texture) bust = id;
            _busts[texture] = bust;
        }
        if (bust >= 0) Draw(on, bust, window, tint, new Rect2(from ?? new Vector2(8, 9), window.Size));
    }

    /// <summary>Il ritratto intero, dove lo mette la scheda.</summary>
    /// <summary>L'anello degli scudi, un quarto disegnato quattro volte, e lo spicchio di luce che gli gira dentro attorno al suo punto 42,42.</summary>
    public void DrawShield(CanvasItem on, Vector2 at, Color ring, float light, float turn)
    {
        if (light <= 0 || TextureOf(Find("en")) is not { } quarter || TextureOf(Find("ball")) is not { } ball) return;
        foreach (var way in new[] { new Vector2(1, -1), new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1) })
            on.DrawPolygon(new[] { new Vector2(0, 0), new Vector2(64, 0), new Vector2(64, 64), new Vector2(0, 64) }.Select(p => at + p * way).ToArray(), new[] { ring with { A = light } },
                new Vector2[] { new(0, 1), new(1, 1), new(1, 0), new(0, 0) }, quarter);
        on.DrawPolygon(new Vector2[] { new(-42, -42), new(22, -42), new(22, 22), new(-42, 22) }.Select(p => at + p.Rotated(turn)).ToArray(), new[] { new Color(1, 1, 1, light) },
            new Vector2[] { new(0, 0), new(1, 0), new(1, 1), new(0, 1) }, ball);
    }

    /// <remarks>Le ali di una cinquantina non stanno nel ritaglio più grande: sono pezzi a parte, e quali lo dice il gruppo (il demone lo nomina a +0xA4 di NKMBaseTable 1, 0x001EE480).</remarks>
    public void DrawWhole(CanvasItem on, string name, Vector2 at, Color? tint = null)
    {
        int texture = Find(name);
        if (_whole == null)
        {
            string file = Path.Combine(_folder, "gruppi.tgd");
            _whole = GameFiles.Exists(file) ? SpriteGroup.ReadAll(GameFiles.ReadAllBytes(file)).Where(g => g.Numbers.Length > 0).GroupBy(g => g.Numbers[0] / 1000).ToDictionary(g => g.Key, g => g.First().Numbers) : new();
        }
        if (texture >= 0 && _whole.TryGetValue(texture, out var pieces))
        {
            foreach (int piece in pieces) if (Numbered(piece) is >= 0 and var id) Draw(on, id, at, tint);
            return;
        }
        for (int id = 0; texture >= 0 && id < _table.Parts.Count; id++)
            if (_table.Parts[id].Texture == texture && _table.Parts[id].Width > 91) { Draw(on, id, at, tint); return; }
    }

    /// <summary>Un foglio intero, attorno al suo centro.</summary>
    public void DrawSheet(CanvasItem on, int texture, Color tint)
    {
        if (TextureOf(texture) is { } whole) on.DrawTexture(whole, -whole.GetSize() / 2, tint);
    }

    private Dictionary<int, int[]> _whole;

    private Texture2D TextureOf(int index)
    {
        string name = _table.Textures[index];
        if (_textures.TryGetValue(name, out var known)) return known;
        return _textures[name] = Shared(Path.GetFullPath(Path.Combine(_folder, _named(name) + ".png")));
    }

    /// <summary>Le immagini lette per ultime, di tutti i fogli: menu, battaglia e città chiedono le stesse, e ognuno le rileggeva.</summary>
    private static readonly Dictionary<string, (Texture2D Texture, int Used, long Weight)> Shelf = new();
    private const int Most = 400;
    /// <summary>With a high-resolution pack what counts is the room that they take.</summary>
    private static readonly long Room = (OS.HasFeature("mobile") ? 192L : 768L) << 20;
    private static long _weight;
    internal static void Forget() { Shelf.Clear(); _weight = 0; }
    private static int _uses;
    private static Texture2D Shared(string file)
    {
        if (Shelf.TryGetValue(file, out var one)) { Shelf[file] = one with { Used = ++_uses }; return one.Texture; }
        if (!GameFiles.Exists(file)) return null;
        var texture = HdPack.Load(file, out long weight);
        Shelf[file] = (texture, ++_uses, weight);
        _weight += weight;
        if (Shelf.Count > Most || _weight > Room)
            foreach (var old in Shelf.OrderBy(s => s.Value.Used).Take(Shelf.Count / 4).ToArray()) { Shelf.Remove(old.Key); _weight -= old.Value.Weight; }
        return texture;
    }
}

/// <summary>Il carattere del gioco.</summary>
public sealed class GameText
{
    // Un megabyte o due l'uno, e li chiede ogni riquadro: si leggono una volta sola.
    private static readonly Dictionary<string, (CtrFont Font, Texture2D[] Sheets)> Known = new();

    /// <summary>Whoever is on screen keeps the letters that it has.</summary>
    internal static void Forget() => Known.Clear();

    private readonly CtrFont _font;
    private readonly Texture2D[] _sheets;

    private readonly int _lift;

    /// <param name="lift">Di quanto si alza la riga. Il gioco ha due volte lo stesso carattere da 12: il numero 2, e il numero 1 (gmaru_9_9, uguale al byte) due pixel più su, per i nomi (0x00102B34, 0x002C46E0).</param>
    public GameText(string file, int lift = 0)
    {
        _lift = lift;
        if (!Known.TryGetValue(file = Path.GetFullPath(file), out var one))
        {
            var font = CtrFont.Parse(GameFiles.ReadAllBytes(file));
            Known[file] = one = (font, new Texture2D[font.Sheets.Count]);
        }
        (_font, _sheets) = one;
    }

    /// <summary>Come <see cref="SpriteSheet.Seen"/>.</summary>
    public float Seen { private get; set; } = 1;
    public int LineHeight => _font.LineHeight;
    public float Width(string text) => text.Sum(c => _font.Glyphs.TryGetValue(Code(c), out var g) ? g.Advance : 0);

    /// <summary>I caratteri del gioco sono numerati in Shift-JIS: fino alla tilde è come Unicode, oltre no.</summary>
    private static int Code(char c) => c switch { '±' => 0x817D, '〜' => 0x8160, '…' => 0x8163, '\uFF1F' => 0x8148, _ => c };

    /// <param name="apart">Quanto di più fra una lettera e l'altra: chi disegna gli elenchi con 0x002BE77C chiede un pixel.</param>
    public void Draw(CanvasItem on, string text, Vector2 at, Color color, Color? outline = null, float apart = 0)
    {
        if (outline is { } dark)
            foreach (var by in new[] { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1) }) Draw(on, text, at + by, dark, null, apart);
        at.Y -= _lift;
        if (Seen < 1) color.A *= Seen;
        if (Upscale.Take(on)) color = Upscale.Letters(color);
        var pen = at;
        foreach (char c in text)
        {
            if (c == '\n') { pen = new Vector2(at.X, pen.Y + LineHeight); continue; }
            if (!_font.Glyphs.TryGetValue(Code(c), out var g)) continue;
            if (!SpriteSheet.Hidden(new Rect2(pen.X + g.Left, pen.Y, Math.Max(1, (int)g.Width), _font.GlyphHeight))) on.DrawTextureRectRegion(Sheet(g.Sheet), new Rect2(pen.X + g.Left, pen.Y, g.Width, _font.GlyphHeight), new Rect2(g.X, g.Y, g.Width, _font.GlyphHeight), color);
            pen.X += g.Advance + apart;
        }
    }

    private Texture2D Sheet(int index)
    {
        if (_sheets[index] is { } known) return known;
        var alpha = _font.Sheets[index];
        if (HdPack.Letters(alpha, _font.SheetWidth, _font.SheetHeight) is { } large) return _sheets[index] = large;
        var pixels = new byte[alpha.Length * 2];
        for (int i = 0; i < alpha.Length; i++) (pixels[i * 2], pixels[i * 2 + 1]) = (255, alpha[i]);
        return _sheets[index] = ImageTexture.CreateFromImage(Image.CreateFromData(_font.SheetWidth, _font.SheetHeight, false, Image.Format.La8, pixels));
    }
}
