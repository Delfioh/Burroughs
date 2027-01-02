using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Burroughs.Battle;
using Burroughs.Events;
using Burroughs.Formats;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Le pagine della scheda sullo schermo di sotto (tex/status, 0x001CC914): le abilità con sotto quelle ancora da imparare (gruppi 4, 6, 9 e 10), ciò che Flynn ha indosso (12 e 13), chi è
/// finito nelle fusioni di un demone (16 e 27) e che cosa si racconta di lui (14 e 15, status/profile.mbm). I posti sono quelli dei ritagli.
/// </summary>
public sealed class StatusPages
{
    public const int Rows = 8;
    private const int ToLearn = 7, Lines = 8, SmallDigits = 0;
    private static readonly Color Dark = new(0x323232FF);

    private readonly SpriteSheet _status, _numbers, _icons, _faces;
    private readonly GameText _name, _bold, _small;
    private readonly string _unfused;
    private readonly SkillBook _book;
    private readonly Dictionary<int, int[]> _groups;
    /// <summary>Le storie di tutti i demoni, venti mega a leggerle: solo quando qualcuno apre Profile, e una volta per tutte.</summary>
    private static readonly Dictionary<string, IReadOnlyDictionary<int, DialoguePage[]>> Tales = new();
    private readonly string _told;
    private IReadOnlyDictionary<int, DialoguePage[]> _tales
    {
        get
        {
            if (!Tales.TryGetValue(_told, out var all)) Tales[_told] = all = GameFiles.Exists(_told) ? Dialogue.Parse(GameFiles.ReadAllBytes(_told)) : new Dictionary<int, DialoguePage[]>();
            return all;
        }
    }

    public StatusPages(string folder, SkillBook book)
    {
        SpriteSheet Sheet(string name) => new(Path.Combine(folder, name));
        (_status, _numbers, _icons, _book) = (Sheet("status"), Sheet("NUMBERFONT"), Sheet("icon"), book);
        (_name, _bold) = (new GameText(Path.Combine(folder, "caratteri", "rodin_14_14.bcfnt")), new GameText(Path.Combine(folder, "caratteri", "rodin_16_16.bcfnt")));
        _small = new GameText(Path.Combine(folder, "caratteri", "rodin_12_12.bcfnt"));
        _faces = Sheet("faceiconall");
        string never = Path.Combine(folder, "mai_fuso.txt");
        _unfused = GameFiles.Exists(never) ? GameFiles.ReadAllText(never) : "";
        _groups = SpriteGroup.ReadAll(GameFiles.ReadAllBytes(Path.Combine(folder, "status", "gruppi.tgd"))).ToDictionary(g => g.Id, g => g.Numbers);
        _told = Path.Combine(folder, "profile.mbm");
    }

    public (string Name, int Sign, int Cost, string Help) Look(int skill) => _book.Look(skill, Party.Roster?.SkillOf(skill));

    // I numeri sono quelli del gioco, mille per foglio.

    private int N(int number) => _status.Numbered(number);
    public Vector2 Spot(int number) => _status.Place(N(number)).Position;
    public void Part(CanvasItem on, int number, Vector2 at, Color? tint = null) { if (N(number) is >= 0 and var id) _status.Draw(on, id, new Rect2(at + _status.Laid(id).Position, _status.Laid(id).Size), tint); }
    public void Group(CanvasItem on, int id, Vector2 at, Color? tint = null) { foreach (int k in _groups.GetValueOrDefault(id) ?? Array.Empty<int>()) Part(on, k, at, tint); }
    /// <summary>La luce che corre sulla riga rossa: il ritaglio di mezzo, verde, è di quando la si tocca (0x001CA6DC).</summary>
    public void Shine(CanvasItem on, Vector2 at, float run) => _status.DrawShine(on, N(0x422), N(0x420), at, run);
    public void Sign(CanvasItem on, int sign, Vector2 at) => _icons.Draw(on, sign, at);

    /// <summary>Quattro posti, e il numero sta a destra.</summary>
    public void Digits(CanvasItem on, int value, Vector2 at, int font, Color? tint = null, int apart = 7)
    {
        for (int k = 3; k >= 0 && (k == 3 || value > 0); k--, value /= 10) _numbers.Draw(on, font + value % 10, at + new Vector2(apart * k, 0), tint);
    }

    /// <summary>Quanto costa a lui: con gli sconti delle App, e a Flynn coi suoi gradi; in Analyze intero. Le passive dicono 0 (0x0029AAF4).</summary>
    private static int Fee(Fighter who, int skill, int full) => who != null && Party.Roster?.SkillOf(skill) is { } s ? who.CostOf(s) : full;

    /// <param name="known">Se no è un nemico che non si conosce.</param>
    /// <param name="edge">Dove finisce lo schermo di sotto: da noi accanto c'è altro, e ciò che ne esce non si disegna.</param>
    /// <param name="who">Di chi è: le abilità di Flynn dicono anche a che livello sono.</param>
    public void Line(CanvasItem on, int skill, Vector2 at, Color ink, bool known = true, float edge = float.MaxValue, bool veiled = false, Fighter who = null)
    {
        if (veiled) { Sign(on, Look(skill).Sign, at + Spot(0x40E)); _name.Draw(on, "???", at + Spot(0x40F), ink); return; }
        if (!known) { _name.Draw(on, "???", at + Spot(0x40F), ink); return; }
        var s = Look(skill);
        if (at.X + 90 < edge) { Sign(on, s.Sign, at + Spot(0x40E)); SkillBook.Grade(on, _icons, _numbers, who, skill, at + Spot(0x40E)); _name.Draw(on, s.Name, at + Spot(0x40F), ink); }
        if (at.X + 268 > edge) return;
        Group(on, 7, at);
        Digits(on, Fee(who, skill, s.Cost), at + Spot(0x413), SmallDigits, Colors.White);
    }

    /// <summary>La riga di un'abilità su cui si sta (0x0029A520).</summary>
    public void Chosen(CanvasItem on, int skill, Vector2 at, int steps, Color ink, bool veiled = false, Fighter who = null)
    {
        var s = Look(skill);
        Lit(on, at, steps);
        Sign(on, s.Sign, at + Spot(0x42A));
        if (!veiled) SkillBook.Grade(on, _icons, _numbers, who, skill, at + Spot(0x42A));
        _bold.Draw(on, veiled ? "???" : s.Name, at + Spot(0x42B), ink);
        if (veiled) return;
        Part(on, 0x423, at);
        Digits(on, Fee(who, skill, s.Cost), at + Spot(0x429), SmallDigits, Colors.White);
    }

    /// <summary>Il fondo della riga scelta: la cornice che pulsa, il nero, la riga rossa con la luce che ci corre, il riquadro del segno.</summary>
    public void Lit(CanvasItem on, Vector2 at, int steps)
    {
        Group(on, 8, at, new Color(1, 1, 1, Beats.Cursor(steps)));
        Part(on, 0x41F, at);
        Part(on, 0x420, at);
        Shine(on, at, Beats.Shine(steps));
        Part(on, 0x425, at);
    }

    /// <summary>In testa a ogni pagina, sinistra e destra: si passa a un altro (0x0029ADF0).</summary>
    public void DrawNeighbours(CanvasItem on)
    {
        foreach (int k in new[] { 0x4D2, 0x4D3, 0x4D6, 0x4D7 }) Part(on, k, Vector2.Zero);
    }

    /// <summary>Le freccette e il cursore di un elenco che scorre (0x00290C38): i numeri vengono in fila, e si accende la freccia del tasto tenuto.</summary>
    private void Slider(CanvasItem on, int first, int from, int shown, int all)
    {
        Part(on, first + 4, Vector2.Zero);
        Part(on, first + (Input.IsActionPressed("ui_up") ? 2 : 0), Vector2.Zero);
        Part(on, first + (Input.IsActionPressed("ui_down") ? 3 : 1), Vector2.Zero);
        var rod = _status.Laid(N(first + 5));
        if (all > shown)
        {
            float long_ = Math.Max(1, (int)(rod.Size.Y / all * shown)), at = from + shown >= all ? rod.Size.Y - long_ : (int)(rod.Size.Y / all * from);
            rod = new Rect2(rod.Position + new Vector2(0, at), new Vector2(rod.Size.X, long_));
        }
        _status.Draw(on, N(first + 5), rod);
    }

    /// <summary>Le abilità, e sotto il segno di quelle che verranno: il nome non si dice.</summary>
    /// <param name="chosen">Dove sta il cursore.</param>
    /// <param name="veiled">Di chi non si conosce si vedono i segni, non i nomi.</param>
    /// <param name="listed">Se di lui qualcosa si può sapere: cambia la frase di chi abilità non ne ha (0x00187C4C).</param>
    /// <param name="handed">Le abilità che non sono sue di nascita ma dei genitori: in verde.</param>
    public void DrawSkills(CanvasItem on, Fighter who, int chosen, int steps, Func<int, bool> handed, bool veiled = false, bool listed = true)
    {
        Group(on, 4, Vector2.Zero);
        Group(on, 6, Vector2.Zero);
        for (int i = 0; i < Rows; i++)
        {
            if (i < who.Skills.Length) Line(on, who.Skills[i], Spot(0x414 + i), handed(who.Skills[i]) ? new Color(0x008400FF) : Colors.Black, veiled: veiled, who: who);
            else if (i >= who.Slots && !who.Enemy) Part(on, 0x54B + i, Vector2.Zero);
        }
        if (who.Skills.Length == 0) // anche Flynn a inizio partita (visto in Pocky)
        {
            foreach (int part in new[] { 577, 578, 579 }) _status.Draw(on, part, Vector2.Zero);
            string said = listed ? "No skills." : "Skills not known yet."; // our words; the original has its own in the program, 0x00188010 and 0x0018841C
            var line = _status.Place(580);
            _small.Draw(on, said, line.Position + new Vector2((int)((line.Size.X - _small.Width(said)) / 2), 0), Colors.White);
        }
        if (chosen < who.Skills.Length) Chosen(on, who.Skills[chosen], Spot(0x42C + chosen), steps, handed(who.Skills[chosen]) ? new Color(0x72E027FF) : Colors.White, veiled, who);
        if (who.Hero || who.Enemy) return; // di un nemico niente posti chiusi né abilità da imparare (visto in Pocky, in Analyze)
        var next = who.Sheet?.Learned(who.Level, 999, who.Skills).Take(ToLearn).ToArray() ?? Array.Empty<int>();
        Group(on, 9, Vector2.Zero);
        if (next.Length == 0)
        {
            foreach (int part in new[] { 0x4E3, 0x4E4, 0x4E5 }) Part(on, part, Vector2.Zero);
            _name.Draw(on, "None", Spot(0x4E6), Dark);
            return;
        }
        for (int i = 0; i < next.Length; i++)
        {
            var at = Spot(0x43F + i);
            Group(on, 10, at);
            Sign(on, Look(next[i]).Sign, at + Spot(0x43E));
        }
    }

    // Ciò che Flynn ha indosso (0x001CC9F4)

    private static readonly GearKind[] Arms = { GearKind.Sword, GearKind.Gun, GearKind.Bullets }, Clothes = { GearKind.Head, GearKind.Body, GearKind.Legs, GearKind.Accessory };

    /// <param name="kinds">I pezzi che si possono avere adesso: pistola e proiettili arrivano più tardi.</param>
    public void DrawKit(CanvasItem on, Fighter who, GearKind[] kinds, int chosen, int steps, Func<GearKind, int> sign)
    {
        Group(on, 12, Vector2.Zero);
        Part(on, 0x52B, Vector2.Zero);
        Part(on, 0x52C, Vector2.Zero);
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < kinds.Length; i++)
            {
                if (i == chosen != (pass == 1)) continue;
                int row = Array.IndexOf(Arms, kinds[i]) is >= 0 and var arm ? arm : 3 + Array.IndexOf(Clothes, kinds[i]);
                var worn = who.Worn.FirstOrDefault(g => g.Kind == kinds[i]);
                var at = Spot((i == chosen ? 0x477 : 0x466) + row);
                if (i != chosen) Group(on, 13, at);
                else
                {
                    foreach (int k in new[] { 0x46D, 0x46E, 0x46F }) Part(on, k, at, new Color(1, 1, 1, Beats.Cursor(steps)));
                    Part(on, 0x470, at);
                    Part(on, 0x471, at);
                    _status.DrawShine(on, N(0x473), N(0x471), at, Beats.Shine(steps));
                    Part(on, 0x474, at);
                }
                Sign(on, sign(kinds[i]), at + Spot(i == chosen ? 0x475 : 0x464));
                if (worn != null) (i == chosen ? _bold : _name).Draw(on, worn.Name, at + Spot(i == chosen ? 0x476 : 0x465), i == chosen ? Colors.White : Colors.Black);
            }
    }

    // Chi è finito nelle sue fusioni (0x001EE7CC, 0x001CCFEC)

    public const int Across = 4, Down = 9;
    private const int TinyDigits = 66;

    /// <summary>Ciò che sta fermo: la testata, la barra e, se non è nato da una fusione, la frase.</summary>
    public void DrawPast(CanvasItem on, Fighter who, int top)
    {
        Group(on, 16, Vector2.Zero);
        Slider(on, 0x400, top, Down, (who.Lineage.Count + Across - 1) / Across);
        if (who.Lineage.Count > 0) return;
        Group(on, 27, Vector2.Zero);
        var box = _status.Laid(N(0x544));
        _small.Draw(on, _unfused, box.Position + new Vector2((int)(box.Size.X - _small.Width(_unfused)) / 2, 0), Colors.White);
    }

    /// <summary>Le caselle, su tre fogli: il primo e l'ultimo si sommano a ciò che coprono (0x002C5FA4 con 6 e 1).</summary>
    /// <param name="chosen">Su quale si sta.</param>
    /// <param name="top">La prima fila in vista.</param>
    public void DrawPast(CanvasItem on, Fighter who, int layer, int chosen, int top, int steps)
    {
        var past = Story.Now.Ancestors(who);
        if (layer == 2 && past.Length > 0) Part(on, 0x4A7, Spot(0x4AE + chosen - top * Across), new Color(1, 1, 1, Beats.Cursor(steps)));
        if (layer == 2) return;
        for (int i = 0; i < Across * Down && top * Across + i < past.Length; i++)
        {
            var at = Spot(0x4AE + i);
            bool lit = top * Across + i == chosen;
            if (layer == 0) { if (!lit) Part(on, 0x4A2, at); continue; }
            if (lit) Part(on, 0x4A3, at);
            int picture = Party.PictureOf(past[top * Across + i].Key);
            _faces.Draw(on, picture < 512 ? 0 : 3, new Rect2(at + Spot(0x4A4), 32, 16), null, new Rect2(picture % 16 * 32, picture % 512 / 16 * 16, 32, 16));
            Part(on, 0x4A6, at);
            string times = past[top * Across + i].Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            for (int k = 0; k < times.Length; k++) _numbers.Draw(on, TinyDigits + times[k] - '0', at + Spot(0x4AD) + new Vector2(4 * (6 - times.Length + k), 0));
        }
    }

    private string[] Tale(Fighter who) => who.Hero ? Array.Empty<string>() : _tales.GetValueOrDefault(who.Demon)?.SelectMany(p => p.Text.Split('\n')).ToArray() ?? Array.Empty<string>();
    public bool Tells(Fighter who) => Tale(who) is { Length: > 0 } tale && !tale[0].StartsWith("Dummy", StringComparison.Ordinal);
    /// <summary>Di quante righe si può scendere.</summary>
    public int Under(Fighter who) => Math.Max(0, Tale(who).Length - Lines);

    public void DrawTale(CanvasItem on, Fighter who, int from, bool veiled = false)
    {
        Group(on, 15, Vector2.Zero);
        Group(on, 14, Vector2.Zero);
        if ((who.Sheet ?? Party.Roster?.Follower(who.Demon).Sheet)?.Creed switch { 1 => 0x483, 5 => 0x484, 4 => 0x485, _ => 0 } is not 0 and var side) Part(on, side, Vector2.Zero);
        if (veiled || !Tells(who)) { Part(on, 0x545, Vector2.Zero); return; }
        var tale = Tale(who);
        for (int i = 0; i < Lines && from + i < tale.Length; i++) _name.Draw(on, tale[from + i], Spot(0x48D + i), Colors.Black);
        Slider(on, 0x486, from, Lines, tale.Length);
    }
}
