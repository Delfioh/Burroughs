using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Events;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>I pezzi di messagewindow che stanno attorno alla finestra dei messaggi: il riquadro del denaro e la striscia "info" della città.</summary>
public sealed class WindowBits
{
    private const int Purse = 0, Total = 12, Info = 9, Backing = 11, Plus = 10, Minus = 11, Comma = 12;
    /// <summary>Dove stanno i due riquadri: i ritagli 138 e 256. Le cifre finiscono dove le mette Pocky (misurato: chi le scrive non l'ho trovato).</summary>
    private static readonly Vector2 First = new(260, 2), Second = new(260, 20);
    private static readonly Vector2 LastDigit = new(115, 2);
    /// <summary>La targhetta: il gruppo dell'oggetto, i suoi posti (0x0010AB2C) e quello dei soldi (0x00124D44).</summary>
    private const int Goods = 10, GoodsAt = 200, IconAt = 193, NameAt = 194, UnitsAt = 195, TimesAt = 199, Times = 13, PurseAt = 192;
    private const float Pitch = 7, CommaWide = 4;
    private readonly SpriteSheet _sheet, _numbers;
    private readonly Dictionary<int, int[]> _groups;

    /// <param name="folder">La cartella "interfaccia" dei dati estratti.</param>
    public WindowBits(string folder)
    {
        _numbers = new SpriteSheet(Path.Combine(folder, "NUMBERFONT"));
        _sheet = new SpriteSheet(folder = Path.Combine(folder, "messagewindow"));
        _groups = SpriteGroup.ReadAll(GameFiles.ReadAllBytes(Path.Combine(folder, "gruppi.tgd"))).ToDictionary(g => g.Id, g => g.Items.Select(i => i.Part).ToArray());
    }

    /// <param name="shift">Quanto è più in là il bordo destro, su uno schermo più largo di 400.</param>
    public void Money(CanvasItem on, int macca, int total, bool signed, Color ink, float shift, float seen = 1)
    {
        _sheet.Seen = _numbers.Seen = seen;
        Row(on, Purse, First + new Vector2(shift, 0), $"{macca}", Colors.Black);
        Row(on, Total, Second + new Vector2(shift, 0), signed && total > 0 ? $"+{total}" : $"{total}", ink);
        _sheet.Seen = _numbers.Seen = 1;
    }

    /// <summary>Solo il denaro che si ha, come sopra il menu del campo.</summary>
    public void Macca(CanvasItem on, int macca, float shift, float seen)
    {
        _sheet.Seen = _numbers.Seen = seen;
        Row(on, Purse, First + new Vector2(shift, 0), $"{macca}", Colors.Black);
        _sheet.Seen = _numbers.Seen = 1;
    }

    private void Row(CanvasItem on, int group, Vector2 from, string much, Color color)
    {
        foreach (int part in _groups[group]) _sheet.Draw(on, part, new Rect2(from + _sheet.Laid(part).Position, _sheet.Laid(part).Size));
        for (int k = 0; k < much.Length; k++)
        {
            // Ogni tre cifre c'è una virgola stretta; il segno le lascia comunque il posto (misurato).
            char c = much[^(k + 1)];
            var spot = from + LastDigit - new Vector2(Pitch * k + CommaWide * (k / 3), 0);
            if (k > 0 && k % 3 == 0 && char.IsDigit(c)) _numbers.Draw(on, Comma, spot + new Vector2(Pitch, 0), color);
            _numbers.Draw(on, c switch { '+' => Plus, '-' => Minus, _ => c - '0' }, spot, color);
        }
    }

    /// <summary>Finché Flynn non sa dei soldi (la accende e008_02) la targhetta gira ma non si disegna (0x00124C50).</summary>
    private const int Paid = 1026;
    private static readonly Color Arrives = new(0x008400FF), Even = new(0x787878FF);

    /// <summary>La targhetta di <see cref="SideTag"/>. Sul 3DS sta nello schermo basso, largo 320; a schermo singolo Pocky lo taglia sotto e non si vede: da noi, nello stesso angolo di quello alto.</summary>
    /// <param name="beyond">Quanto lo schermo è più largo di 400, da ogni lato.</param>
    public void Tag(CanvasItem on, SideTag tag, Thing thing, SpriteSheet icons, GameText text, float beyond)
    {
        if (tag.Item == null && !Story.Flags.Contains(Paid)) return;
        float wide = 400 + 2 * beyond;
        var by = new Vector2(wide - beyond - 320 + tag.Slide * wide / 320, 0);
        if (tag.Item == null)
        {
            Row(on, Purse, by + _sheet.Place(PurseAt).Position, $"{tag.Amount}", Colors.Black);
            if (tag.Total is { } total) Row(on, Total, by + _sheet.Place(PurseAt + 95).Position, total > 0 ? $"+{total}" : $"{total}", total > 0 ? Arrives : total < 0 ? Colors.Red : Even); // 192 e 287; segno e colori: 0x002BDEB8
            return;
        }
        by += _sheet.Place(GoodsAt).Position;
        foreach (int part in _groups[Goods]) _sheet.Draw(on, part, new Rect2(by + _sheet.Laid(part).Position, _sheet.Laid(part).Size));
        if (thing == null) return;
        icons?.Draw(on, LootPanel.IconOf(thing), by + _sheet.Place(IconAt).Position);
        text?.Draw(on, thing.Name, by + _sheet.Place(NameAt).Position, Colors.Black);
        _numbers.Draw(on, Times, by + _sheet.Place(TimesAt).Position, Colors.Black);
        string many = $"{tag.Amount}";
        for (int k = 0; k < many.Length; k++) _numbers.Draw(on, many[^(k + 1)] - '0', by + _sheet.Place(UnitsAt + k).Position, Colors.Black);
    }

    /// <summary>Il fondo del Sì e No sopra un elenco: bianco velato fra due righe nere, largo 320.</summary>
    /// <param name="cut">La parte dell'elenco dove si può disegnare, in orizzontale.</param>
    public void Behind(CanvasItem on, float slide, float alpha, float cut)
    {
        foreach (int part in _groups[Backing])
        {
            var to = _sheet.Laid(part);
            float from = Math.Max(0, to.Position.X + slide), end = Math.Min(cut, to.End.X + slide);
            if (end > from) _sheet.Draw(on, part, new Rect2(from, to.Position.Y, end - from, to.Size.Y), new Color(1, 1, 1, alpha));
        }
    }

    /// <summary>La striscia nera va da un bordo all'altro; il cartellino resta a sinistra.</summary>
    public void Strip(CanvasItem on, float wide)
    {
        foreach (int part in _groups[Info].OrderBy(p => _sheet.Laid(p).Size.X < 400))
            _sheet.Draw(on, part, _sheet.Laid(part) is { Size.X: > 400 } band ? new Rect2(0, band.Position.Y, wide, band.Size.Y) : _sheet.Laid(part));
    }
}
