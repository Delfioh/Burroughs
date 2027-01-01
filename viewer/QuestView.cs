using System;
using System.Linq;
using Godot;
using Burroughs.Events;

namespace Burroughs.Viewer;

/// <summary>
/// Gli incarichi davanti alla scena: la scheda e la fascia COMPLETE, coi ritagli di tex/quest nei posti della sua tabella. Tutto è in punti del 3DS, con lo zero dove comincia il suo schermo.
/// </summary>
public sealed class QuestView
{
    private readonly SpriteSheet _sheet;
    private readonly GameText _small, _middle;
    private const int PayPlace = 27, ThingPlace = 28, Times = 13;
    public SpriteSheet Parts => _sheet;
    public SpriteSheet Icons { get; init; }
    public SpriteSheet Numbers { get; init; }
    public Func<int, Burroughs.Formats.Thing> ThingOf { get; init; }
    public Func<int, string> LotName { get; init; }

    public QuestView(SpriteSheet sheet, GameText small, GameText middle) => (_sheet, _small, _middle) = (sheet, small, middle);

    /// <summary>Un ritaglio che sul 3DS arriva al bordo dello schermo, qui arriva al bordo di quello largo.</summary>
    private void Lay(CanvasItem on, int part, float beyond, Vector2 by, Color? tint = null)
    {
        var at = _sheet.Laid(part);
        if (at.Position.X <= -20) at = at with { Position = at.Position - new Vector2(beyond, 0), Size = at.Size + new Vector2(beyond, 0) };
        if (at.End.X >= 420) at = at with { Size = at.Size + new Vector2(beyond, 0) };
        _sheet.Draw(on, part, at with { Position = at.Position + by }, tint);
    }

    private static readonly Color Gold = new(0xF49800FF);
    /// <summary>Il segno dell'incarico davanti al nome, uno per tipo (0x0029AF60): ritagli di "icon", quelli dopo per chi è già fatto.</summary>
    public void Mark(CanvasItem on, Burroughs.Formats.Quest quest, bool done, Vector2 at)
    {
        int sign = quest.Main ? 69 : (int)quest.Kind switch { 0 => 64, 2 or 3 => 67, 4 or 5 => 66, 6 when quest.Number >= 350 => 87, 8 or 9 => 87, _ => 65 };
        if (done) sign += sign == 87 ? 1 : 7;
        Icons.Draw(on, sign, at, done ? Gold : null);
    }

    /// <param name="write">Scrive una pagina coi suoi colori: dove, e di quanto scendono le righe.</param>
    public void Sheet(CanvasItem on, QuestSheet sheet, float beyond, Action<Burroughs.Formats.DialoguePage, Vector2, float> write)
    {
        var by = new Vector2(sheet.Slide * (1 + beyond / 200), 0);
        Head(on, sheet.Quest, sheet.Pay, sheet.Task, beyond, by, false);
        Body(on, sheet.Page, by, null, write, sheet.Leaves, sheet.Tab, sheet.Fold, sheet.Side);
    }

    /// <summary>In alto: il nome, le stelle, chi lo chiede, il premio, il compito.</summary>
    public void Head(CanvasItem on, Burroughs.Formats.Quest quest, Burroughs.Formats.QuestPay pay, string task, float beyond, Vector2 by, bool done)
    {
        foreach (int part in Enumerable.Range(0, 13).Concat(Enumerable.Range(19, 7)).Concat(Enumerable.Range(29, 7))) Lay(on, part, beyond, by);
        // Ogni stella è in due metà, e la difficoltà le conta (0x00197FF8).
        for (int i = 0; i < quest.Halves; i++) _sheet.Draw(on, 13 + i % 2, _sheet.Laid(13 + i % 2) with { Position = _sheet.Laid(5 + i / 2).Position + _sheet.Laid(13 + i % 2).Position + by });
        _sheet.Draw(on, done ? 16 : 15, _sheet.Laid(15) with { Position = _sheet.Laid(15).Position + by });
        Mark(on, quest, done, _sheet.Place(17).Position + by);
        _middle.Draw(on, quest.Name, new Vector2(35, 2) + by, Colors.White);
        _small.Draw(on, quest.Client, new Vector2(57, 25) + by, Colors.Black);
        Pay(on, pay, by);
        var ink = new Color(0.1f, 0.1f, 0.1f);
        foreach (var (line, i) in task.Split('\n').Select((l, i) => (l, i))) _middle.Draw(on, line, new Vector2(72, 44 + 18 * i) + by, ink);
    }

    public const int Accepted = 42, Completed = 43;
    /// <summary>In basso: di che cosa si tratta, col timbro dietro se è preso o fatto (0x00197D2C), e sotto le linguette (0x0029025C).</summary>
    /// <param name="leaves">Le linguette; niente vuol dire solo Info.</param>
    /// <param name="read">Quale è aperta.</param>
    /// <param name="slide">Quanto manca al foglio per essere al suo posto, cambiando linguetta.</param>
    /// <param name="side">La freccia premuta: -1 la sinistra, 1 la destra.</param>
    public void Body(CanvasItem on, Burroughs.Formats.DialoguePage about, Vector2 by, int? stamp, Action<Burroughs.Formats.DialoguePage, Vector2, float> write, QuestLeaf[] leaves = null, int read = 0, float slide = 0, int side = 0)
    {
        var paper = by + new Vector2(slide, 0);
        foreach (int part in new[] { 39, 40, 41 }) Lay(on, part, 0, paper);
        if (stamp is { } mark && read == 0) Lay(on, mark, 0, paper);
        write(about, new Vector2(25, 91) + paper, 17);
        leaves ??= new[] { QuestLeaf.Info };
        for (int tab = 0; tab < leaves.Length; tab++)
        {
            bool open = read == tab;
            foreach (int part in new[] { open ? 68 : 64, (open ? 69 : 65) + (int)leaves[tab] })
                _sheet.Draw(on, part, _sheet.Laid(part) with { Position = _sheet.Laid(part).Position + _sheet.Place(72 + tab).Position + by });
        }
        if (leaves.Length > 1) foreach (int part in new[] { side < 0 ? 48 : 44, side < 0 ? 49 : 45, side > 0 ? 50 : 46, side > 0 ? 51 : 47 }) Lay(on, part, 0, by);
    }

    /// <summary>La fascia ABANDONED: ritagli dall'87 al 90, il nome nei posti 84 e 85.</summary>
    public void Drop(CanvasItem on, QuestDrop drop, float pixel, float beyond)
    {
        on.DrawSetTransform(Vector2.Zero, 0, new Vector2(pixel, pixel));
        on.DrawRect(new Rect2(0, 0, 400 + 2 * beyond, 240), new Color(0, 0, 0, drop.Shade));
        var by = new Vector2(beyond + drop.Slide * (1 + beyond / 200), 0);
        foreach (int part in new[] { 89, 87, 88 }) Lay(on, part, beyond, by);
        Mark(on, drop.Quest, false, _sheet.Place(84).Position + by);
        _middle.Draw(on, drop.Quest.Name, _sheet.Place(85).Position + new Vector2(0, -1) + by, Colors.White);
        var word = _sheet.Laid(90);
        on.DrawSetTransform((word.GetCenter() + by) * pixel, drop.Turn, new Vector2(pixel, pixel));
        _sheet.Draw(on, 90, new Rect2(-word.Size / 2, word.Size));
    }

    /// <summary>Il premio (0x00198140): il denaro, il nome del sorteggio, oppure l'icona dell'oggetto, il suo nome e quanti sono.</summary>
    private void Pay(CanvasItem on, Burroughs.Formats.QuestPay pay, Vector2 by)
    {
        Vector2 At(int place) => _sheet.Place(place).Position + new Vector2(1, 0) + by;
        if (pay.Kind != Burroughs.Formats.PayKind.Item)
        {
            _small.Draw(on, pay.Kind switch { Burroughs.Formats.PayKind.Money => $"{pay.Macca} Macca", Burroughs.Formats.PayKind.Lot => LotName(pay.What), _ => "---" }, At(PayPlace), Colors.White);
            return;
        }
        if (ThingOf(pay.What) is not { } thing) return;
        Icons.Draw(on, LootPanel.IconOf(thing), _sheet.Place(PayPlace).Position + by);
        _small.Draw(on, thing.Name, At(ThingPlace), Colors.White);
        var pen = _sheet.Place(ThingPlace).Position + by + new Vector2(_small.Width(thing.Name) + 3, 0);
        Numbers.Draw(on, Times, pen);
        _small.Draw(on, $"{pay.Many}", pen + new Vector2(8, 0), Colors.White);
    }

    /// <summary>I fogli della fascia COMPLETE, dal fondo: le righe, la fascia, gli aloni, le scritte e il lampo. Quelli pari si sommano a ciò che coprono (0x002C5FA4 con 6 e 1).</summary>
    public const int EndSheets = 5;
    /// <summary>Un foglio della fascia (0x00186948).</summary>
    public void End(CanvasItem on, QuestEnd end, float beyond, int sheet)
    {
        if (!end.Shown) return;
        float run = 1 + beyond / 200, slide = end.Slide * run;
        // I ritagli larghi vanno da un bordo all'altro, e qui i bordi sono più in là.
        void Wide(int part, float y, float high = 1, float alpha = 1, bool stays = false)
        {
            var at = _sheet.Laid(part);
            _sheet.Draw(on, part, new Rect2(at.Position.X - beyond + (stays ? 0 : slide), y, at.Size.X + 2 * beyond, at.Size.Y * high), new Color(1, 1, 1, alpha));
        }
        float Y(int part) => _sheet.Laid(part).Position.Y;
        var (high, upper, lower) = end.Strip;
        switch (sheet)
        {
            case 0:
                foreach (int at in end.Rows) Wide(75, at, 1, end.RowLight, stays: true); // la fascia se ne va, loro no
                break;
            case 1:
                Wide(78, Y(78) + upper, high / (float)QuestEnd.Tall);
                Wide(76, Y(76) + upper);
                Wide(77, Y(77) + lower);
                break;
            case 2 when end.Written:
                Wide(79, Y(79) + end.Halo, 1, end.Light);
                Wide(80, Y(80) - end.Halo, 1, end.Light);
                break;
            case 3 when end.Written:
                var place = _sheet.Laid(83);
                if (end.Depth is { } depth)
                {
                    _sheet.Draw(on, 82, place with { Position = place.Position + new Vector2(depth, depth) });
                    _sheet.Draw(on, 83, place with { Position = place.Position - new Vector2(depth, depth) });
                }
                else _sheet.Draw(on, 93, new Rect2(place.GetCenter() + new Vector2(slide, 0) - place.Size * end.Size / 2, place.Size * end.Size), new Color(1, 1, 1, end.Light));
                var by = new Vector2(slide + end.Name * run, 0);
                Lay(on, 81, 0, by);
                Mark(on, end.Quest, false, _sheet.Place(84).Position + by);
                _middle.Draw(on, end.Quest.Name, _sheet.Place(85).Position + by, Colors.Black);
                break;
            case 4 when end.Glare is { } glare:
                foreach (int part in new[] { 94, 95 }) Wide(part, 120 + Y(part) * glare.Tall, glare.Tall, glare.Light);
                break;
        }
    }
}
