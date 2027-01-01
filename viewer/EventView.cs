using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// Ciò che un evento mette davanti alla scena: immagini, sipario, e sopra a tutto la finestra dei messaggi. La finestra è disegnata coi
/// ritagli del gioco, nei posti che i segnaposto della sua tabella indicano; il resto dello schermo largo si riempie di nero o di sipario.
/// </summary>
public partial class EventView : Control
{
    private const int Balloon = 396, Plate = 4, Button = 6;
    /// <summary>La punta della finestra e dove va, per ciascuna direzione: tabella di 0x0028E140.</summary>
    private static readonly Dictionary<int, (int Tail, int Place)> Tails = new() { [3] = (397, 401), [5] = (398, 402), [4] = (399, 403), [16] = (408, 411), [18] = (409, 412), [17] = (410, 413) };
    private static readonly Color Ink = new(0x32080cff), Told = new(0x0e62c0ff);
    private readonly SpriteSheet _window, _call;
    private readonly WindowBits _bits;
    private readonly GameText _text, _speaker;
    private readonly string _events;
    private readonly Dictionary<string, Texture2D> _loaded = new();
    private readonly EventStage _stage;
    private readonly Wings _wings = new();
    private readonly Between _between = new();
    /// <summary>La scena ha fatto un passo.</summary>
    public void Stepped() => _between.Step();
    private float Seen(object who, float alpha, string what = "luce") => _between.Of(who, what, alpha, 0.5f);
    private readonly CastTable _cast;
    private readonly Texture2D _smoke;
    private static readonly CanvasItemMaterial Sum = new() { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    private readonly Dictionary<StageFigure, EnemySprite> _standing = new();
    private Node2D _actors;
    private VeilBoard _lines;
    /// <summary>Chi disegna gli incarichi, se ci sono i loro ritagli.</summary>
    public QuestView Quests { get; init; }
    /// <summary>Che cos'è un oggetto, le icone e la scritta piccola: servono alla targhetta.</summary>
    public Func<int, Thing> Things { get; init; }
    public SpriteSheet Icons { get; init; }
    /// <summary>La schermata del Guanto da toccare, se ci sono i suoi ritagli.</summary>
    public EngageView Engage { get; init; }
    public GameText Small { init => _small = value; }
    private readonly GameText _small;

    /// <summary>Il carattere del coro, quello da 14: misurato in Pocky sulle Lilim, dove il gioco lo sceglie non è stato trovato.</summary>
    public GameText Voices { get => _voices ?? _text; init => _voices = value; }
    private readonly GameText _voices;
    private Control _glare, _link, _beam, _faces, _front, _haze;
    private readonly Control[] _ends = new Control[QuestView.EndSheets];

    public EventView() { }
    /// <param name="events">La cartella degli eventi: ha i fondali, le figure e il fumo.</param>
    public EventView(EventStage stage, SpriteSheet window, WindowBits bits, SpriteSheet call, GameText text, GameText speaker, string events)
    {
        (_stage, _window, _bits, _call, _text, _speaker, _events, MouseFilter) = (stage, window, bits, call, text, speaker, events, MouseFilterEnum.Ignore);
        TextureRepeat = TextureRepeatEnum.Mirror;
        string smoke = Path.Combine(events, "fumo.png"), people = Path.Combine(events, "NpcData.tbb"), backs = Path.Combine(events, "BgData.tbb");
        if (File.Exists(smoke)) _smoke = ImageTexture.CreateFromImage(Image.LoadFromFile(smoke));
        if (File.Exists(people) && File.Exists(backs)) _cast = new CastTable(File.ReadAllBytes(people), File.ReadAllBytes(backs));
    }

    public override void _Ready()
    {
        // Dal fondo: il palco e le immagini le disegna questo nodo, poi le figure in piedi, poi tutto il resto.
        AddChild(_lines = new VeilBoard());
        AddChild(_actors = new Node2D());
        // Il bianco del risveglio si somma, come il fumo (misurato in Pocky: le parti scure restano scure).
        AddChild(_glare = new Control { Material = Sum, MouseFilter = MouseFilterEnum.Ignore });
        _glare.Draw += () => { if (_stage?.Eyes is { White: > 0 } eyes) _glare.DrawRect(GetViewportRect(), new Color(1, 1, 1, Seen(_stage, eyes.White, "occhi"))); };
        // Chi chiama sul Guanto: la figura si mescola, la cornice, la luce e la scritta si sommano (0x00285AE0).
        // Il Guanto sta davanti ai busti: nel gioco si disegnano nell'ordine in cui entrano, e lui entra sempre dopo (e126_01, e127_01, e127_02 in Pocky).
        AddChild(_faces = new Control { MouseFilter = MouseFilterEnum.Ignore });
        _faces.Draw += () => { if (_stage != null) Faces(_faces); };
        AddChild(_link = new Control { MouseFilter = MouseFilterEnum.Ignore });
        _link.Draw += () => Calls(_link, light: false);
        AddChild(_beam = new Control { Material = Sum, MouseFilter = MouseFilterEnum.Ignore });
        _beam.Draw += () => Calls(_beam, light: true);
        if (Engage != null) AddChild(Engage);
        AddChild(_front = new Control { MouseFilter = MouseFilterEnum.Ignore });
        _front.Draw += () => { if (_stage != null) Front(_front); };
        for (int i = 0; i < _ends.Length; i++)
        {
            int sheet = i;
            AddChild(_ends[i] = new Control { Material = i % 2 == 0 ? Sum : null, MouseFilter = MouseFilterEnum.Ignore });
            _ends[i].Draw += () => Complete(_ends[sheet], sheet);
        }
        Seeks();
        // Il fumo si somma a ciò che c'è, bianco compreso: gli serve un nodo suo.
        AddChild(_haze = new Control { Material = Sum, MouseFilter = MouseFilterEnum.Ignore });
        _haze.Draw += () => { if (_smoke != null && _stage?.Smoke.Smoke is > 0 and var much) _haze.DrawTextureRect(_smoke, new Rect2(Vector2.Zero, GetViewportRect().Size), false, new Color(1, 1, 1, Seen(_stage, much, "fumo"))); };
    }

    /// <summary>Qualcosa sopra chi sta in piedi: sotto o sopra i messaggi.</summary>
    public void Slip(CanvasItem one, bool above)
    {
        if (one.GetParent() != this) AddChild(one);
        if (one.GetIndex() > _front.GetIndex() == above) return;
        MoveChild(one, _front.GetIndex());
    }

    private DialoguePage _inked;
    private float _ink;
    /// <summary>
    /// Fin dove è arrivato l'inchiostro. Le lettere compaiono due per passo, come nel gioco; con Smooth Animation ognuna prende corpo in tre passi invece di spuntare di colpo. Chi preme A ha tutto subito.
    /// </summary>
    private void Soak(double delta)
    {
        if (_stage?.Message is not { } m) { _inked = null; return; }
        if (!ReferenceEquals(m.Page, _inked) || m.Shown == 0) (_inked, _ink) = (m.Page, 0);
        _ink = m.Shown - _ink > StageMessage.Letters * 4 ? m.Shown + Soaks : Math.Min(_ink + (float)delta * 30 * StageMessage.Letters, m.Shown + Soaks);
    }
    private const float Soaks = StageMessage.Letters * 3;
    private float? Ink01 => Options.Fluid ? _ink : null;

    public override void _Process(double delta) { _between.Pass(delta); Soak(delta); Stand(); Streak(); QueueRedraw(); _glare.QueueRedraw(); _link.QueueRedraw(); _beam.QueueRedraw(); _faces.QueueRedraw(); _front.QueueRedraw(); foreach (var end in _ends) end.QueueRedraw(); _haze.QueueRedraw(); _seek.QueueRedraw(); _seekGlow.QueueRedraw(); _seekWord.QueueRedraw(); }

    /// <summary>Le linee di velocità, stese davanti alla telecamera del primo piano (strato 113 del gioco: sopra le lastre, sotto le figure).</summary>
    private void Streak()
    {
        if (_stage == null) return;
        var size = GetViewportRect().Size;
        float lens = size.Y / 2 / MathF.Tan((_stage.Close is { Open: true } close ? close.Eye.Fov : Wide) / 2) / ScreenFilter.Ahead;
        _lines.Show(_stage.Streaks?.Sheets() ?? Enumerable.Empty<FilterSheet>(), p => size / 2 + new Vector2(p.X, -p.Y) * lens, Streaks);
    }
    private const float Wide = 0.8f; // senza un primo piano la telecamera è quella di prima, che qui non si sa
    private Texture2D Streaks(string name)
    {
        if (_loaded.TryGetValue(name, out var known)) return known;
        string file = Path.Combine(_events, "..", "interfaccia", "BtlFilter", name + ".png");
        return _loaded[name] = File.Exists(file) ? ImageTexture.CreateFromImage(Image.LoadFromFile(file)) : null;
    }

    /// <summary>La fascia di un incarico concluso, un foglio per volta.</summary>
    private void Complete(Control on, int sheet)
    {
        if (_stage?.Ended is not { } ended || Quests == null) return;
        var (_, zoom, left) = Screen();
        on.DrawSetTransform(new Vector2(left, 0), 0, new Vector2(zoom, zoom));
        Quests.End(on, ended, left / zoom, sheet);
    }

    private (Vector2 Size, float Zoom, float Left) Screen()
    {
        var size = GetViewportRect().Size;
        float zoom = size.Y / 240;
        return (size, zoom, (size.X - 400 * zoom) / 2);
    }

    /// <summary>Le figure in piedi davanti a un'immagine: il loro punto a terra è a 52 sotto quello scritto nel file (0x001DFED8).</summary>
    private void Stand()
    {
        if (_stage == null) return;
        var here = _stage.Shown.Where(f => f.Kind == FigureKind.Standing).ToArray();
        foreach (var gone in _standing.Keys.Except(here).ToArray()) { _standing[gone]?.QueueFree(); _standing.Remove(gone); }
        var (_, zoom, left) = Screen();
        foreach (var one in here)
        {
            if (!_standing.TryGetValue(one, out var sprite))
            {
                string file = Where.Figure(one);
                _standing[one] = sprite = File.Exists(file) ? EnemySprite.Load(file) : null;
                if (sprite != null) _actors.AddChild(sprite);
            }
            if (sprite == null) continue;
            sprite.Scale = new Vector2(zoom, zoom);
            sprite.Position = new Vector2(left + (200 + Over + _between.Of(one, "lato", one.Side, 40)) * zoom, (52 + sprite.Ground.Y) * zoom) + Trembling * zoom;
            sprite.Modulate = Lit(one.Speaks, Seen(one, one.Alpha));
        }
    }

    /// <summary>Nelle stanze della città e nei negozi la scena è spostata per far posto all'elenco (`talk scene`, `shop scene` in config/hud_layouts.txt).</summary>
    private float Over => _stage.Counter is { } desk ? 56 * (1 - (desk.Room?.Purse ?? 0)) : _stage.Wall != null ? 36 : 0;

    private static Color Lit(bool speaks, float alpha) => speaks ? new Color(1, 1, 1, alpha) : new Color(0.5f, 0.5f, 0.5f, alpha);

    public override void _Draw()
    {
        if (_stage == null) return;
        var (size, zoom, left) = Screen();
        if (_stage.Close is { Open: true } close)
        {
            DrawRect(new Rect2(Vector2.Zero, size), Colors.Black);
            foreach (var card in close.Cards) Card(card, close.Eye, size, zoom);
            // Le lastre sono quadre: su uno schermo più largo di 16:9 se ne vedrebbe la fine.
            if (Wings.Fit(size, zoom) && close.Cards.FirstOrDefault(c => c.Person == 0) is { Alpha: > 0 } behind) _wings.Draw(this, size, zoom, left, _cast?.Backdrop(behind.Backdrop) is { } n ? Picture($"sfondi/{n:000}") : null, behind.Alpha);
        }
        if (_stage.Wall is { } wall && Picture($"fondali/{_cast?.Picture(wall) ?? wall:D3}") is { } room)
        {
            DrawRect(new Rect2(0, 0, size), Colors.Black);
            Backdrop(room, Over, Colors.White);
            _wings.Draw(this, size, zoom, left, room, 1, Over);
        }
        foreach (var p in _stage.Pictures)
        {
            if (p.Alpha <= 0) continue;
            float shown = Seen(p, p.Alpha);
            DrawRect(new Rect2(0, 0, size), new Color(0, 0, 0, shown));
            if (Picture($"fondali/{_cast?.Picture(p.Number) ?? p.Number:D3}") is { } picture)
            {
                Backdrop(picture, 0, new Color(1, 1, 1, shown), Trembling);
                _wings.Draw(this, size, zoom, left, picture, shown);
            }
        }
    }

    /// <summary>
    /// Un'immagine più larga dello schermo: 56 e 8 pixel per parte, sul 3DS, servono al 3D (0x002FDFB8). Qui riempiono la finestra larga fino a 16:9; oltre ci pensano le
    /// quinte (<see cref="Wings"/>).
    /// </summary>
    private void Backdrop(Texture2D picture, float over, Color tint, Vector2 moved = default)
    {
        var (size, zoom, left) = Screen();
        DrawTextureRectRegion(picture, new Rect2(Vector2.Zero, size), new Rect2(56 - over - left / zoom - moved.X, 8 - moved.Y, size.X / zoom, 240), tint);
    }

    /// <summary>Di quanto trema adesso ciò che non è un primo piano, in pixel del 3DS.</summary>
    private Vector2 Trembling => new(_stage.Trembles.Offset.X, _stage.Trembles.Offset.Y);

    /// <summary>Una lastra del palco vista dalla telecamera (0x001DBB54).</summary>
    private void Card(CloseCard card, CloseEye eye, Vector2 size, float zoom)
    {
        var ahead = System.Numerics.Vector3.Normalize(eye.At - eye.From);
        var right = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(ahead, System.Numerics.Vector3.UnitY));
        var up = System.Numerics.Vector3.Cross(right, ahead);
        var (sin, cos) = MathF.SinCos(eye.Twist);
        (right, up) = (right * cos + up * sin, up * cos - right * sin);
        float scale = 120 * zoom / MathF.Tan(eye.Fov / 2);
        var corners = new Vector2[4];
        for (int i = 0; i < 4; i++)
        {
            var at = card.Place + new System.Numerics.Vector3(_stage.CloseTrembles.Offset, 0) + new System.Numerics.Vector3(i is 0 or 3 ? -card.Half : card.Half, i < 2 ? card.Half : -card.Half, 0) - eye.From;
            float away = System.Numerics.Vector3.Dot(at, ahead);
            if (away < 1) return;
            corners[i] = size / 2 + new Vector2(System.Numerics.Vector3.Dot(at, right), -System.Numerics.Vector3.Dot(at, up)) * scale / away;
        }
        void Face((int Pose, int Dress, int Shade) face, float alpha)
        {
            int? image = card.Person == 0 ? _cast?.Backdrop(card.Backdrop) : _cast?.Close(card.Person, face.Pose, face.Dress, face.Shade);
            if (alpha <= 0 || image is not { } number || Picture($"{(card.Person == 0 ? "sfondi" : "primi_piani")}/{number:000}") is not { } picture) return;
            var lit = Lit(card.Speaks, alpha);
            var tint = new Color(lit.R * card.Light, lit.G * card.Light, lit.B * card.Light, lit.A);
            DrawPolygon(corners, new[] { tint, tint, tint, tint }, new[] { Vector2.Zero, new Vector2(1, 0), Vector2.One, new Vector2(0, 1) }, picture);
        }
        Face((card.Pose, card.Dress, card.Shade), Seen(card, card.Alpha));
        if (card.Before is { } before) Face(before, Seen(card, card.BeforeAlpha, "prima"));
    }

    /// <summary>I busti di chi parla: un nodo loro, perché gli effetti di battaglia stanno sopra alle facce e sotto al sipario (strati 125, 132 e 133 del gioco).</summary>
    private void Faces(Control on)
    {
        var (size, zoom, left) = Screen();
        foreach (var bust in _stage.Shown.Where(f => f.Kind == FigureKind.Bust))
        {
            // 0x0031BDD0: il lato sinistro comincia fuori dallo schermo.
            var at = new Rect2(left + ((bust.Side switch { 0 => -20, 1 => 160, _ => 72 }) + _between.Of(bust, "lato", bust.Slide, 60) + Trembling.X) * zoom, Trembling.Y * zoom, 256 * zoom, 256 * zoom);
            float shown = Seen(bust, bust.Alpha), share = Seen(bust, bust.Before.Share, "prima");
            void Face(int pose, float alpha) { if (alpha > 0 && _cast?.Bust(bust.Number, pose) is { } n && Picture($"busti/{n:000}") is { } picture) { Upscale.Take(on); on.DrawTextureRect(picture, at, false, Lit(bust.Speaks, alpha));  }}
            Face(bust.Before.Pose, shown * share);
            Face(bust.Pose, shown * (1 - share));
        }
    }

    /// <summary>Dove si tocca: la finestra di chi parla, e le risposte.</summary>
    public const int Window = 0, Answers = 1;
    internal Taps Taps { get; } = new();
    private Transform2D _to;

    private void Front(Control on)
    {
        var (size, zoom, left) = Screen();
        var all = new Rect2(0, 0, size);
        Taps.Clear();
        _to = new Transform2D(0, new Vector2(zoom, zoom), 0, new Vector2(left, 0));
        if (_stage.Veil is { } bright) on.DrawRect(all, (_stage.VeilTint is var (r, g, b) ? Color.Color8(r, g, b) : bright ? Colors.White : Colors.Black) with { A = Seen(_stage, _stage.VeilAlpha, "velo") });
        if (_stage.Eyes is { } eyes) Lids(on, eyes.Lid, size, zoom, left);
        if (_stage.Smoke.White > 0) on.DrawRect(all, new Color(1, 1, 1, Seen(_stage, _stage.Smoke.White, "nebbia")));
        if (Seen(_stage, _stage.Curtain, "sipario") is > 0 and var drawn) on.DrawRect(all, (_stage.White ? Colors.White : Colors.Black) with { A = drawn });
        on.DrawSetTransform(new Vector2(left, 0), 0, new Vector2(zoom, zoom));
        // Al banco, con l'elenco aperto, la finestra è rimpicciolita nell'angolo (`shop speech` in config/hud_layouts.txt).
        const float shrunk = 0.66f;
        bool beside = _stage.Counter is { Listing: true };
        if (beside) on.DrawSetTransform(size - new Vector2(400, 240) * zoom * shrunk, 0, new Vector2(zoom, zoom) * shrunk);
        if (_stage is { Message: not null, Choice: null } && !Hides && !beside) Taps.Put(_to, new Rect2(-left / zoom, 160, 400 + 2 * left / zoom, 80), Window);
        if (_stage.Message is { } m && !Hides) Talk(on, m, left / zoom);
        if (beside) on.DrawSetTransform(new Vector2(left, 0), 0, new Vector2(zoom, zoom));
        if (_stage.Choice is { } choice && !beside && !Hides) Choose(on, choice, left / zoom); // sull'elenco il Sì e il No li disegna lui
        if (_stage.Sheet is { } sheet) Quests?.Sheet(on, sheet, left / zoom, (page, at, pitch) => Write(on, _speaker, page, page.Text.Length, at, pitch, sheet.Leaves[sheet.Tab] == QuestLeaf.Brief ? CampMenu.Brown : Ink));
        if (_stage.Tag is { } tag) _bits.Tag(on, tag, Things?.Invoke(tag.Item ?? 0), Icons, _small, left / zoom);
        if (_stage.Engage is { } glove) { if (Engage == null) Glove(on, glove, left / zoom); if (glove.White > 0) on.DrawRect(new Rect2(-left / zoom, 0, 400 + left / zoom * 2, 240), new Color(1, 1, 1, glove.White)); }
    }

    /// <summary>Tenuto R, la finestra e le risposte non si vedono (0x001158D4); il cursore si sposta lo stesso, A non risponde (misurato in Pocky col Minotaur).</summary>
    public bool Hides { get; set; }
    /// <summary>L'A che aspetta la disegna la striscia dei tasti, accanto alla sua scritta: tutte e due insieme si coprono.</summary>
    public bool Hinted { get; set; }
    /// <summary>Si va avanti da soli: quanto è accesa l'etichetta "Auto"; null se si aspetta il tasto.</summary>
    public float? Auto { get; set; }
    private const int AutoLabel = 278;

    private void Talk(Control on, StageMessage m, float beyond)
    {
        var fade = new Color(1, 1, 1, m.Alpha);
        if (m.Explains) { Explain(on, m, beyond); return; }
        if (m.Choir != null) { Sing(on, m); return; }
        if (m.Narrates) Strip(on, m.Alpha, beyond, m.Growth);
        else
        {
            var grown = new Vector2(379, 85) * m.Growth;
            _window.Draw(on, Balloon, new Rect2(new Vector2(199.5f, 219.5f) - grown / 2, grown), fade);
            if (m.TailGrowth > 0 && m.Tail is { } way && Tails.TryGetValue(way, out var tail))
            {
                // La punta cresce dalla base, che è attaccata alla finestra.
                var place = _window.Place(tail.Place).Position + new Vector2(Over, 0);
                float big = 32 * m.TailGrowth;
                _window.Draw(on, tail.Tail, new Rect2(place + new Vector2((32 - big) / 2, 32 - big), big, big), Colors.White);
            }
            if (m.Alpha < 1 || m.Page.Speaker != "") _window.Draw(on, Plate, new Rect2(48 + m.PlateShift, 165, 138, 19), fade);
        }
        if (m.Alpha < 1) return;
        if (!m.Narrates && m.Shown > 0) _speaker.Draw(on, m.Page.Speaker, new Vector2(48 + (138 - _speaker.Width(m.Page.Speaker)) / 2, 168), Colors.White);
        Write(on, _text, m.Page, m.Shown, new Vector2(40, 190), 16, m.Narrates ? Told : Ink, Ink01);
        if (m.Written && !m.Asked && !m.Leaves && _stage.Choice == null && !(m.Stays && _stage.Counter != null))
        {
            // Sopra l'etichetta il gioco ne somma una copia a metà, la 279 (0x00116CE8): qui è la stessa, schiarita.
            if (Auto is { } lit) _window.Draw(on, AutoLabel, Vector2.Zero, new Color(1 + lit / 2, 1 + lit / 2, 1 + lit / 2));
            else if (!Hinted) _window.Draw(on, Button, Vector2.Zero);
        }
    }

    /// <summary>Un'Orda che parla in coro (0x00116954): una riga per fumetto, centrata, e intera solo quando il fumetto è comparso.</summary>
    private void Sing(Control on, StageMessage m)
    {
        string[] lines = m.Page.Text.Split('\n');
        foreach (var voice in m.Choir)
        {
            float heard = m.Heard(voice);
            if (heard <= 0 || voice.Line >= lines.Length) continue;
            var (x, y) = Choir.Places[voice.Place];
            // Comparendo cresce dal centro; andandosene sfuma e basta.
            var size = new Vector2(Choir.Width, Choir.Height) * m.Grown(voice);
            var middle = new Vector2(x + Choir.Width / 2f, y + Choir.Height / 2f);
            int shiver = Math.Max(0, m.Steps - voice.Late - Choir.Comes + 1) / Choir.Beats % Choir.Shivers;
            _window.Draw(on, Choir.Balloon + shiver, new Rect2(middle - size / 2, size), new Color(1, 1, 1, heard));
            if (!m.Leaving && m.Steps >= voice.Late + Choir.Comes) Voices.Draw(on, lines[voice.Line], new Vector2(middle.X - Voices.Width(lines[voice.Line]) / 2, y + Choir.TextTop), Ink);
        }
    }

    /// <summary>
    /// Il testo di una pagina, coi suoi cambi di colore (0x002B09B8). Lo stile di un colore è uno di tre: la lettera sola; la lettera col bordo, cioè quattro copie a un pixel;
    /// bordo e sotto un'ombra nera di due copie, con la lettera alzata di un pixel. Bordo e ombra pesano 0,8 e 0,4 (205 e 102 su 256, gli stessi conti del gioco).
    /// </summary>
    internal static void Write(CanvasItem on, GameText font, DialoguePage page, int shown, Vector2 at, float pitch, Color ink, float? soaked = null)
    {
        var (pen, color) = (at, 0);
        for (int i = 0; i < shown; i++)
        {
            foreach (var tint in page.Tints ?? Array.Empty<(int At, int Color)>()) if (tint.At == i) color = tint.Color;
            char c = page.Text[i];
            if (c == '\n') { pen = new Vector2(at.X, pen.Y + pitch); continue; }
            string one = c.ToString();
            var place = pen;
            float body = soaked is { } far ? Math.Clamp((far - i) / Soaks, 0, 1) : 1;
            Color Lit(Color full) => body < 1 ? full with { A = full.A * body } : full;
            if (color == Shadowed)
            {
                place.Y -= 1;
                foreach (float x in new[] { 1f, 2f }) font.Draw(on, one, place + new Vector2(x, 2), Lit(new Color(0, 0, 0, 102 / 255f)));
            }
            if (color is Bordered or Shadowed)
                foreach (var side in Around) font.Draw(on, one, place + side, Lit((color == Bordered ? Colors.Black : Rim) with { A = 204 / 255f }));
            font.Draw(on, one, place, Lit(Inks.GetValueOrDefault(color, ink)));
            pen.X += font.Width(one);
        }
    }

    /// <summary>I colori che i testi chiedono, per numero: gli altri della tabella (0x0043E1B8, sedici) non li usa nessuno. Lo 0 è quello di chi scrive.</summary>
    private static readonly Dictionary<int, Color> Inks = new() { [1] = Colors.White, [2] = new(0x98ffffff), [3] = new(0x035ab9ff), [4] = new(0x603828ff), [5] = new(0xc62d28ff) };
    /// <summary>I due soli colori con uno stile (0x0043E1F8): l'1 ha il bordo nero, il 5 bordo e ombra.</summary>
    private const int Bordered = 1, Shadowed = 5;
    private static readonly Color Rim = new(0x320202ff);
    private static readonly Vector2[] Around = { new(-1, 0), new(1, 0), new(0, -1), new(0, 1) };

    /// <summary>Le istruzioni: i gruppi 7 (l'alone) e 6 (il riquadro) di tex/messagewindow, sulla scena scurita (misurato: ne resta il 47%; in battaglia ci pensa BattleTale).</summary>
    private void Explain(Control on, StageMessage m, float beyond)
    {
        on.DrawRect(new Rect2(-beyond, 0, 400 + beyond * 2, 240), new Color(0, 0, 0, m.Shade * m.Alpha));
        var fade = new Color(1, 1, 1, m.Alpha);
        for (int part = 42; part <= 60; part++) _window.Draw(on, part, _window.Laid(part), fade);
        if (m.Alpha < 1) return;
        Write(on, _speaker, m.Page, m.Shown, new Vector2(46, 77), 25, Ink, Ink01);
        if (m.Written) _window.Draw(on, Button, new Vector2(-28, -68));
    }

    /// <summary>
    /// Chi parla attraverso il Guanto (0x00285948): la figura in una finestra di 256 per 128, la cornice, una luce che scende e la scritta
    /// LIVE. Aprendosi cresce intorno al suo centro.
    /// </summary>
    private void Calls(Control on, bool light)
    {
        var (_, zoom, left) = Screen();
        foreach (var one in _stage?.Shown.Where(f => f.Kind == FigureKind.Call) ?? Array.Empty<StageFigure>()) Call(on, one, left, zoom, light);
    }

    private void Call(Control on, StageFigure one, float left, float zoom, bool light)
    {
        if (one.Alpha <= 0) return;
        var middle = new Vector2(200, 97);
        on.DrawSetTransform(new Vector2(left, 0) + middle * (1 - one.Scale) * zoom, 0, new Vector2(zoom, zoom) * one.Scale);
        var fade = new Color(1, 1, 1, one.Alpha);
        if (!light)
        {
            if (Picture($"collegati/{one.Number:000}") is { } picture) on.DrawTextureRect(picture, new Rect2(72, 33, 256, 128), false, new Color(1, 1, 1, one.Alpha * 0.9f));
            return;
        }
        for (int part = 1; part <= 8; part++) _call.Draw(on, part, new Rect2(_call.Laid(part).Position + middle, _call.Laid(part).Size), fade);
        // La luce resta dentro la cornice: sopra e sotto si taglia.
        foreach (int part in new[] { 9, 10 })
        {
            var band = _call.Place(part);
            var at = new Rect2(band.Position + middle + new Vector2(0, one.Sweep), band.Size).Intersection(new Rect2(67, 28, 266, 138));
            if (at.HasArea()) _call.Draw(on, part, at, fade);
        }
        if (one.Live > 0) _call.Draw(on, 11, middle, fade with { A = one.Alpha * one.Live });
    }

    /// <summary>Si parla in mezzo a una battaglia: le risposte lasciano il posto alla squadra.</summary>
    public bool Fights { get; init; }

    private static readonly Color Lively = new(0x5fe61eff);

    /// <summary>
    /// Le voci tra cui scegliere, a sinistra sopra la finestra, dove le mette Pocky a schermo singolo (`talk` in config/hud_layouts.txt):
    /// la fascia dello schermo basso rimpicciolita a 0,85.
    /// </summary>
    private void Choose(Control on, StageChoice choice, float beyond)
    {
        bool aside = Fights; // in battaglia a destra, a tre quarti, per lasciare vedere la squadra (`parley`)
        float small = aside ? 0.75f : 0.85f, high = 27 * small; const float middle = 103.5f;
        // Larga quanto le parole, poi sfuma: chi è nella stanza si deve vedere.
        float wide = 54 + choice.Options.Max(o => _speaker.Width(o)) + 6, by = choice.Slide * (400 + 2 * beyond) / 320; // da un bordo all'altro
        float top = 240 - 84 - 124 * small + (middle - 42) * small - choice.Options.Count * high / 2;
        if (aside) { Aside(on, choice, beyond, top, high); return; }
        for (int i = 0; i < choice.Options.Count; i++)
        {
            bool mine = i == choice.Chosen;
            var row = new Rect2(by - beyond, top + i * high, wide + beyond, high - 1);
            if (choice.Lettered) Taps.Put(_to, row, Answers, i);
            var tint = mine ? new Color(0, 0, 0, choice.Alpha) : new Color(0.93f, 0.92f, 0.94f, 0.88f * choice.Alpha);
            on.DrawRect(row, tint);
            var clear = tint with { A = 0 };
            on.DrawPolygon(new[] { new Vector2(row.End.X, row.Position.Y), new Vector2(row.End.X + 30, row.Position.Y), row.End + new Vector2(30, 0), row.End }, new[] { tint, clear, clear, tint });
            if (!choice.Lettered) continue;
            if (mine) on.DrawPolygon(new[] { new Vector2(38, row.Position.Y + 7), new Vector2(45, row.GetCenter().Y), new Vector2(38, row.End.Y - 7) }, new[] { Lively, Lively, Lively });
            _speaker.Draw(on, choice.Options[i], new Vector2(54, row.Position.Y + 4), mine ? Lively : new Color(0.1f, 0.1f, 0.1f));
        }
    }

    /// <summary>Le stesse voci sul lato destro, dove la fascia è larga 240: le parole stanno dove le mette il ritaglio, e verso sinistra sfuma.</summary>
    private void Aside(Control on, StageChoice choice, float beyond, float top, float high)
    {
        const float words = 207, arrow = 195;
        float right = 400 + beyond, by = choice.Slide * (400 + 2 * beyond) / 320 + beyond;
        for (int i = 0; i < choice.Options.Count; i++)
        {
            bool mine = i == choice.Chosen;
            float from = arrow - 6 + by;
            var row = new Rect2(from, top + i * high, right - from, high - 1);
            if (choice.Lettered) Taps.Put(_to, row, Answers, i);
            var tint = mine ? new Color(0, 0, 0, choice.Alpha) : new Color(0.93f, 0.92f, 0.94f, 0.88f * choice.Alpha);
            on.DrawRect(row, tint);
            var clear = tint with { A = 0 };
            on.DrawPolygon(new[] { row.Position - new Vector2(30, 0), row.Position, new Vector2(row.Position.X, row.End.Y), new Vector2(row.Position.X - 30, row.End.Y) }, new[] { clear, tint, tint, clear });
            if (!choice.Lettered) continue;
            if (mine) on.DrawPolygon(new[] { new Vector2(arrow + by, row.Position.Y + 5), new Vector2(arrow + by + 6, row.GetCenter().Y), new Vector2(arrow + by, row.End.Y - 5) }, new[] { Lively, Lively, Lively });
            _speaker.Draw(on, choice.Options[i], new Vector2(words + by, row.Position.Y + 2), mine ? Lively : new Color(0.1f, 0.1f, 0.1f));
        }
    }

    /// <summary>Il Guanto da toccare senza i suoi ritagli (la sonda è di prima): una fascia nostra.</summary>
    private void Glove(Control on, StageEngage glove, float beyond)
    {
        string word = !glove.Working ? "Engage" : glove.Finished ? "Engaged" : "Engaging...";
        var orange = new Color(0xff9a00ff);
        on.DrawRect(new Rect2(-beyond, 84, 400 + beyond * 2, 40), Colors.Black);
        foreach (float y in new[] { 84f, 121f }) on.DrawRect(new Rect2(-beyond, y, 400 + beyond * 2, 3), glove.Touched ? orange : Lively);
        _text.Draw(on, word, new Vector2(200 - _text.Width(word) / 2, 96), glove.Finished ? new Color(0xf6f58cff) : glove.Touched ? orange : Lively);
    }

    /// <summary>La fascia del narratore, larga quanto lo schermo. Misurata in Pocky riga per riga, non letta: aprendosi cresce di otto righe a passo intorno alla 212.</summary>
    private static void Strip(Control on, float alpha, float beyond, float growth)
    {
        float from = -beyond, wide = 400 + beyond * 2;
        // Mentre la fascia compare il filo in cima non c'è ancora.
        if (growth >= 1)
        {
            on.DrawRect(new Rect2(from, 180, wide, 3), new Color(1, 1, 1, alpha));
            on.DrawRect(new Rect2(from, 183, wide, 1), new Color(0.45f, 0.45f, 0.45f, alpha));
        }
        Color top = new(1, 0.995f, 0.985f, 0.93f * alpha), low = new(1, 0.99f, 0.97f, 0.83f * alpha);
        float head = growth >= 1 ? 184 : 212 - 32 * growth, foot = Math.Min(240, 212 + 32 * growth);
        on.DrawPolygon(new Vector2[] { new(from, head), new(from + wide, head), new(from + wide, foot), new(from, foot) }, new[] { top, top, low, low });
    }

    /// <summary>Le palpebre: la stessa immagine sotto e, capovolta, sopra (tex/event.ttd, ritagli 57 e 58).</summary>
    private void Lids(Control on, int lid, Vector2 size, float zoom, float left)
    {
        if (Picture("evento/006") is not { } eye) return;
        const float wide = 420, high = 210, edge = 52;
        float low = 78 - lid, top = lid - 47;
        on.DrawTextureRectRegion(eye, new Rect2(left - 10 * zoom, low * zoom, wide * zoom, high * zoom), new Rect2(0, 0, 256, 128));
        float x0 = left - 10 * zoom, x1 = x0 + wide * zoom, y0 = top * zoom, y1 = y0 + high * zoom;
        on.DrawPolygon(new Vector2[] { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) }, new[] { Colors.White }, new Vector2[] { new(0, 1), new(1, 1), new(1, 0), new(0, 0) }, eye);
        // Lo schermo largo continua oltre l'immagine: lì le palpebre proseguono dritte.
        float beside = left - 10 * zoom;
        if (beside <= 0) return;
        foreach (float x in new[] { 0, size.X - beside })
        {
            on.DrawRect(new Rect2(x, (low + edge) * zoom, beside, size.Y), Colors.Black);
            on.DrawRect(new Rect2(x, -size.Y, beside, size.Y + (top + high - edge) * zoom), Colors.Black);
        }
    }

    private Texture2D Picture(string name)
    {
        if (_loaded.TryGetValue(name, out var known)) return known;
        string file = Path.Combine(_events, name + ".png");
        return _loaded[name] = File.Exists(file) ? ImageTexture.CreateFromImage(Image.LoadFromFile(file)) : null;
    }
}
