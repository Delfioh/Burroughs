using System;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// La scheda di uno della squadra, che sul 3DS sta nello schermo di sopra (0x001A310C, foglio "status"): nome, livello, PV e PM, resistenze, statistiche.
/// Su uno schermo solo i pezzi vanno dove li mette Pocky (config/hud_layouts.txt, "status" ed "equip"): in alto a sinistra, rimpiccioliti, senza le barre
/// delle statistiche.
/// </summary>
public sealed class StatusSheet
{
    private const int SmallDigits = 0, Slash = 15, TinyDigits = 66, LevelDigits = 163, TinyPlus = 77, TinyMinus = 91;
    private static readonly int[] Words = { 80, 75, 79, 76, 77, 78 }; // normale, annulla, debole, riflette, assorbe, resiste; in rosso sono sette più in là, in verde quattordici
    private static readonly Color Better = new(0x72E027FF), Worse = new(0xDC0F14FF), Soft = new(0x676767FF);
    private const int GainBar = 69, LowBar = 70;
    /// <summary>Il numero dei PV: rosso se sono pochi (0x00289010), azzurro se il massimo è allargato per questa battaglia (0x00289044), se no com'è.</summary>
    public static Color? InkOf(Fighter f) => InkOf(f, f.Hp);
    /// <param name="hp">Quelli che si vedono: in battaglia possono essere ancora quelli di prima del colpo.</param>
    public static Color? InkOf(Fighter f, int hp) => f.Low(hp) ? Worse : f.Stretched ? new Color(0x6EF0FFFF) : null;

    private readonly SpriteSheet _status, _numbers, _portraits;
    private readonly GameText _text, _small;

    /// <summary>Quella di Flynn, st_dot_pc001 (0x001A36E4).</summary>
    private const int Dot = 2000;
    /// <summary>La figurina che Start mette al posto del ritratto, dove Start vale.</summary>
    public CardFigure Small { get; init; }

    public StatusSheet(string folder)
    {
        SpriteSheet Sheet(string name) => new(Path.Combine(folder, name));
        (_status, _numbers, _portraits) = (Sheet("status"), Sheet("NUMBERFONT"), Sheet("stbustup"));
        _text = new GameText(Path.Combine(folder, "caratteri", "rodin_14_14.bcfnt"));
        _small = new GameText(Path.Combine(folder, "caratteri", "rodin_12_12.bcfnt"));
    }

    /// <summary>Di un nemico: il suo ritratto, e se lo si conosce. PV e PM non si vedono mai, il resto è "??" finché non lo si è avuto o battuto (0x001A3110, 0x0029EC6C).</summary>
    /// <param name="Measured">In Analyze anche PV e PM si leggono, sempre pieni (visto in Pocky).</param>
    /// <param name="Veiled">Non se ne dice neanche il nome, e se ne vede solo la sagoma: chi nascerebbe da ingredienti mai avuti.</param>
    public sealed record Foe(string Portrait, bool Known, bool Veiled = false, bool Measured = false)
    {
        /// <summary>Se di lui qualcosa si può sapere: il bit 0 di +0x16, <see cref="Burroughs.Formats.EnemySheet.Listed"/>.</summary>
        public bool Listed { get; init; }
    }
    private const int Unsure = 81;

    /// <summary>Di quanto la scheda è scivolata a sinistra, in punti del 3DS (<see cref="Burroughs.Events.Departure"/>).</summary>
    public float Away { get; set; }

    /// <summary>La cornice, che resta anche su un posto vuoto.</summary>
    public void Frame(CanvasItem on, float pixel, float wide)
    {
        on.DrawSetTransform(new Vector2(-Away * wide / 400, 0) * pixel, 0, new Vector2(pixel, pixel));
        foreach (int id in new[] { 0, 1, 2, 187 }) _status.Draw(on, id, new Rect2(0, _status.Laid(id).Position.Y, wide + (Away > 0 ? 22 : 0), _status.Laid(id).Size.Y));
    }

    private static readonly string[] Turns = { "Result", "1st", "2nd", "3rd", "4th" };

    /// <summary>Nelle fusioni la fascia arancione in cima dice di chi è la scheda: chi nasce, o il primo, il secondo… di chi lo fa, in nero e in piccolo, con le frecce se si può passare agli altri (0x0029EB30, 0x001A327C).</summary>
    public void Turn(CanvasItem on, float pixel, float wide, int which, bool turns)
    {
        if (which < 0 || which >= Turns.Length) return;
        on.DrawSetTransform(Vector2.Zero, 0, new Vector2(pixel, pixel));
        var band = _status.Laid(181);
        _status.Draw(on, 181, new Rect2(0, band.Position.Y, wide, band.Size.Y));
        if (turns) { _status.Draw(on, 182, Vector2.Zero); _status.Draw(on, 183, Vector2.Zero); }
        var place = _status.Laid(186);
        _small.Draw(on, Turns[which], place.Position + new Vector2((int)(place.Size.X - _small.Width(Turns[which])) / 2, 0), Colors.Black);
    }

    /// <summary>La stessa dal fabbro, che lascia vedere la stanza: il velo si posa, le due fasce arrivano dal centro (misurato).</summary>
    public void Frame(CanvasItem on, float pixel, float wide, FittingRoom room)
    {
        on.DrawSetTransform(new Vector2(room.Slide * wide / 400, 0) * pixel, 0, new Vector2(pixel, pixel));
        foreach (var (id, apart, shown) in new[] { (0, 0, room.Veil), (1, room.Apart, room.Bar), (2, -room.Apart, room.Bar) })
            if (shown > 0) _status.Draw(on, id, new Rect2(0, _status.Laid(id).Position.Y + apart, wide + 22, _status.Laid(id).Size.Y), new Color(1, 1, 1, shown));
    }

    /// <param name="pixel">Quanti pixel nostri fa uno del 3DS.</param>
    /// <param name="wide">Quanto è largo lo schermo, in pixel del 3DS.</param>
    /// <param name="next">Quanta esperienza manca al livello dopo.</param>
    /// <param name="kept">Sopra i salvataggi: largo come in prova, senza le caselle dello scarto.</param>
    /// <param name="heals">Quanti PV tornerebbero, se si sta scegliendo chi curare: la barra lo dice in verde.</param>
    /// <param name="now">Com'è adesso, se la scheda mostra come diventerebbe: i numeri che cambiano prendono colore, e accanto c'è lo scarto.</param>
    /// <param name="stands">Al posto del ritratto c'è la figura in piedi: la disegna chi chiama.</param>
    /// <param name="room">Dal fabbro: niente cornice, ritratto e nome, e i pezzi entrano uno dopo l'altro.</param>
    public void Draw(CanvasItem on, float pixel, float wide, Fighter f, string race, long next, Fighter now = null, FittingRoom room = null, bool stands = false, Foe foe = null, int heals = 0, bool kept = false, bool dark = false)
    {
        float slide = room == null ? -Away * wide / 400 : 0; // dal fabbro, quanto manca al pezzo che si sta disegnando
        void Piece(int number) => slide = room == null ? -Away * wide / 400 : room.Slide + room.Enters(number);
        void From(float x, float y, float toX, float toY, float scale) => on.DrawSetTransform(new Vector2(toX - x * scale + slide, toY - y * scale) * pixel, 0, new Vector2(pixel, pixel) * scale);
        void Part(int id, Vector2 at) => _status.Draw(on, id, new Rect2(at + _status.Laid(id).Position, _status.Laid(id).Size));
        void Digits(int value, int place, int places, Vector2 at, Color? ink, int font = SmallDigits)
        {
            for (int k = 0; k < places && (k == 0 || value > 0); k++, value /= 10) _numbers.Draw(on, font + value % 10, at + _status.Place(place + k).Position, ink);
        }
        void Doubt(int place, Color ink) => _text.Draw(on, "??", _status.Place(place + 1).Position, ink);
        Color Ink(int value, int was, Color plain) => now == null || value == was ? plain : value > was ? Better : Worse;
        bool trying = now != null || kept;
        now ??= f;

        if (room == null)
        {
            Frame(on, pixel, wide);
            Color? tint = foe is { Veiled: true } ? new Color(0, 0, 0, 0.35f) : f.Standing && !dark ? null : new Color(0.5f, 0.5f, 0.5f);
            bool small = !stands && Small?.Draw(on, f, wide, pixel, tint) == true;
            if (!stands && !small && f.Hero && Small is { Asked: true } && _status.Numbered(Dot) is >= 0 and var dot) _status.Draw(on, dot, new Vector2(wide - 400, 0), tint);
            else if (!stands && !small) _portraits.DrawWhole(on, foe?.Portrait ?? Party.PortraitOf(f), new Vector2(wide - 400, 0), tint);
            _text.Draw(on, race, _status.Place(29).Position, Colors.White);
            _text.Draw(on, foe is { Veiled: true } ? "???" : f.Name, _status.Place(30).Position, Colors.White);
        }

        Piece(0);
        From(4, 37, 4, 38, 0.59f);
        _status.Draw(on, 31, new Rect2(4, 38, 50, 17), null, new Rect2(26, 0, 50, 17));
        Digits(f.Level, 32, 2, Vector2.Zero, Ink(f.Level, now.Level, Colors.Black), LevelDigits);
        foreach (int id in foe == null ? new[] { 34, 35, 36, 45, 46, 56, 57 } : new[] { 45, 46, 56, 57 }) Part(id, Vector2.Zero);
        // Quanto manca segue il livello; a pari livello è verde se ne manca meno (0x001A4188)
        if (foe == null) Digits((int)next, 37, 8, Vector2.Zero, f.Level != now.Level ? Ink(f.Level, now.Level, Soft) : Ink((int)Party.Lacks(now), (int)next, Soft));
        foreach (var (has, most, before, place, bar, gap) in new[] { (f.Hp, f.MaxHp, now.MaxHp, 47, 67, 205), (f.Mp, f.MaxMp, now.MaxMp, 58, 71, 211) })
        {
            var ink = Ink(most, before, Colors.White);
            if (foe is { Measured: false })
            {
                _status.Draw(on, bar, _status.Laid(bar));
                Doubt(place, ink);
                _numbers.Draw(on, Slash, _status.Place(place + 4).Position, ink);
                Doubt(place + 5, ink);
                continue;
            }
            Digits(most, place, 4, Vector2.Zero, ink);
            _numbers.Draw(on, Slash, _status.Place(place + 4).Position, ink);
            bool hp = place == 47;
            Digits(has, place + 5, 4, Vector2.Zero, hp && foe == null && InkOf(f) is { } alarm ? alarm : ink);
            var full = _status.Laid(bar);
            int then = hp ? Math.Min(most, has + heals) : has;
            if (most > 0) _status.Draw(on, hp && foe == null && f.Low(then) ? LowBar : bar, new Rect2(full.Position, full.Size.X * Math.Min(1, has / (float)most), full.Size.Y));
            if (then > has) _status.Draw(on, GainBar, new Rect2(full.Position + new Vector2(full.Size.X * has / most, 0), full.Size.X * (then - has) / most, full.Size.Y));
            if (most != before) Gap(most - before, gap, 1);
        }

        From(7, 82, 117, 39, 0.555f);
        _status.Draw(on, 74, Vector2.Zero);
        for (int i = 0; i < 8; i++)
        {
            int kind = Math.Clamp(f.Resistances[i].Kind, 0, 5), was = Math.Clamp(now.Resistances[i].Kind, 0, 5);
            if (foe is { Known: false }) { _status.Draw(on, Unsure, _status.Place(96 + i).Position); continue; }
            _status.Draw(on, Words[kind] + (kind == was ? 0 : Worth(kind) < Worth(was) ? 7 : 14), _status.Place(96 + i).Position);
        }

        // In prova lo scarto sta accanto al numero, e le cinque righe occupano più posto.
        for (int i = 0; i < 5; i++)
        {
            float y = 115 + 16 * i;
            Piece(1 + i);
            From(0, y, trying ? 4 + 58 * i : 4 + 41.45f * i, 67.5f, 0.6f);
            _status.Draw(on, 104, new Rect2(0, y, 57, 15.8f), null, new Rect2(22, 0, 57, 15.8f));
            Part(105 + i, new Vector2(0, y));
            if (foe is { Known: false }) { _text.Draw(on, "??", _status.Place(121).Position + new Vector2(0, y), Colors.Black); continue; }
            Digits(f.Stats[i], 120, 3, new Vector2(0, y), Ink(f.Stats[i], now.Stats[i], Colors.Black));
            if (!trying) continue;
            From(181, y + 3, 38 + 58 * i, 69.3f, 0.6f);
            var at = _status.Place(133 + i).Position;
            if (!kept) Part(128, at);
            int gain = f.Stats[i] - now.Stats[i];
            if (gain == 0) continue;
            var tone = gain > 0 ? Better : Worse;
            Digits(Math.Abs(gain), 129, 3, at, tone);
            _numbers.Draw(on, gain > 0 ? 10 : 11, at + _status.Place(132).Position, tone);
        }

        if (!f.Hero) return;
        Piece(6);
        From(6, 200, trying ? 152 : 198, 18, 0.6f);
        Part(138, Vector2.Zero);
        Digits(f.Strike.Power, 139, 3, Vector2.Zero, Ink(f.Strike.Power, now.Strike.Power, Colors.Black));
        if (!trying) return;
        if (!kept) Part(230, Vector2.Zero);
        if (f.Strike.Power != now.Strike.Power) Gap(f.Strike.Power - now.Strike.Power, 221, -1);

        // Cifre piccole coi posti in fila: da destra per PV e PM, che contano in su, e per la potenza, che conta in giù.
        void Gap(int change, int last, int step)
        {
            var tone = change > 0 ? Better : Worse;
            int place = last;
            for (int v = Math.Abs(change); v > 0; v /= 10, place += step) _numbers.Draw(on, TinyDigits + v % 10, _status.Place(place).Position, tone);
            _numbers.Draw(on, change > 0 ? TinyPlus : TinyMinus, _status.Place(place).Position, tone);
        }
    }

    /// <summary>Dalla peggiore alla migliore, nell'ordine con cui una copre l'altra (<see cref="Fighter"/>, 0x002992D8).</summary>
    private static int Worth(int kind) => kind switch { 2 => 0, 0 => 1, 5 => 2, 1 => 3, 3 => 4, _ => 5 };
}
