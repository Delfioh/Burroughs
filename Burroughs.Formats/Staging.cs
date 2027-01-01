using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Burroughs.Formats;

/// <summary>Un effetto che si apre a un certo passo dell'azione.</summary>
/// <param name="File">Il nome in battle/effect, senza estensione.</param>
public readonly record struct StagedEffect(string File, int Step, EffectPlace Place = EffectPlace.Actor);

/// <summary>Dove si apre un effetto (0x003DD8AC): addosso a chi agisce o a chi viene colpito, sul suo ritratto, o davanti alla telecamera.</summary>
public enum EffectPlace { Actor, ActorFeet, ActorSeat, Target, TargetFeet, TargetSeat, View, Nowhere, ViewToo, ViewAgain, Nowhere2, Camera, FirstSeat, Self }

/// <summary>Che cosa fa la telecamera (0x00344830). I comandi 12, 13 e da 21 a 25 il gioco li sa fare, ma nessuna azione li chiede; 8, 19 e 20 non fanno niente.</summary>
public enum CameraMoveKind { Closer = 9, Back = 10, Tilts = 11, Centers = 14, CentersToo = 15, Gazes = 16, Turns = 17, Sweeps = 18 }

/// <summary>Un movimento della telecamera: da che passo, per quanti, con che andatura (0 costante, 1 frena, 2 accelera, 0x00227414) e di quanto.</summary>
/// <param name="Far">Solo per <see cref="CameraMoveKind.Turns"/>: quanto è lontano il punto verso cui ci si volta.</param>
public readonly record struct CameraMove(CameraMoveKind Kind, int Step, int Lasts, int Pace, int By, int Far = 0)
{
    /// <summary>A che punto è, da 0 a 1.</summary>
    public float PartAt(float step)
    {
        float t = Lasts <= 0 ? step >= Step ? 1 : 0 : Math.Clamp((step - Step) / Lasts, 0, 1);
        return Pace switch { 1 => MathF.Sin(t * MathF.PI / 2), 2 => 1 - MathF.Cos(t * MathF.PI / 2), _ => t };
    }
}

/// <summary>I suoni di un effetto: due che partono con lui, ognuno col suo ritardo, e uno che si sente quando il colpo arriva. 0 nessuno.</summary>
public readonly record struct EffectSounds(int First, int FirstWaits, int Second, int SecondWaits, int Hit);

/// <summary>Il lampo sul riquadro di chi è colpito: da che passo dell'azione, e quale riga dei suoi colori.</summary>
public readonly record struct SeatFlash(int Step, int Hue);

/// <summary>Un velo a tutto schermo, sopra fondale e nemici (0x0034549C): quale dei <see cref="ScreenFilter"/>, e da che passo.</summary>
/// <param name="Always">Si vede comunque; gli altri solo se l'azione abbatte un nemico (0x003D4D0C).</param>
public readonly record struct StagedFilter(int Number, int Step, bool Always);

/// <summary>Quando cade chi è battuto, che di solito è dopo il colpo (0x00227F04), e come se la dividono quelli che cadono insieme.</summary>
public readonly record struct StagedFall(int Step, int Mode, int By)
{
    /// <summary>Quanti passi aspetta ognuno, dato dove sta di lato (0x0023E688). Vale per la caduta e per i numeri.</summary>
    /// <param name="across">La x dei bersagli in piedi, nell'ordine in cui sono schierati.</param>
    public int[] Waits(IReadOnlyList<float> across, bool horde, Random dice)
    {
        const float Middle = 10.3f;
        const int Spread = 40;
        int n = across.Count;
        var waits = new int[n];
        if (n < 2 || Mode is < 1 or > 5 || Mode == 5 && n >= Spread) return waits;
        if (Mode == 4)
        {
            if (!horde) for (int i = 0; i < n; i++) waits[i] = i;
            return waits;
        }
        if (Mode == 5)
        {
            // a distanze uguali, poi mescolati tutti tranne il primo e l'ultimo
            for (int i = 0; i < n; i++) waits[i] = (int)(i * (float)Spread / n);
            for (int i = 1; i < n - 2; i++) { int k = i + dice.Next(n - i - 1); (waits[i], waits[k]) = (waits[k], waits[i]); }
            return waits;
        }
        int mode = Mode;
        var order = Enumerable.Range(0, n).OrderBy(i => mode == 3 ? -across[i] : across[i]).ToArray();
        for (int k = 0; k < n; k++)
            waits[order[k]] = Mode != 1 ? k < n / 3 ? 0 : k < n / 3 * 2 ? By : By * 2
                : n == 2 ? MathF.Abs(across[order[k]]) <= Middle ? 0 : By
                : k == 0 || k == n - 1 ? By : 0;
        return waits;
    }
}

/// <summary>Che cosa accompagna una caduta (0x003DE10C): la telecamera che trema, quanto, per quanti passi e dopo quanti, e il suono.</summary>
public readonly record struct DeathLook(float Across, float Up, int Lasts, int Waits, int Sound);

/// <summary>Come si vede un'azione: quando arriva il colpo e quali effetti si aprono, in passi da un trentesimo dall'etichetta.</summary>
public sealed record Staging(int Hit, StagedEffect[] Effects, CameraMove[] Camera, SeatFlash? Flash = null)
{
    /// <summary>La caduta di una figura sola, e quella di chi sta in una schiera.</summary>
    public StagedFall Falls { get; init; } = new(Hit, 0, 0);
    public StagedFall Crumbles { get; init; } = new(Hit, 0, 0);
    /// <summary>Con una schiera in campo vale la sua anche per gli altri (0x00228060).</summary>
    public StagedFall Fall(bool horde) => horde ? Crumbles : Falls;
    public StagedFilter[] Filters { get; init; } = Array.Empty<StagedFilter>();
    /// <summary>A che passo i nemici lasciati in penombra tornano chiari prima della fine, o null (<c>TONE</c>: 0x003DD160, 0x003DE984).</summary>
    public int? Lights { get; init; }
    /// <summary>Gli effetti che si aprono solo se l'azione abbatte qualcuno: gli schizzi di spari e botte (caselle 12–15, 0x003D4D0C).</summary>
    public StagedEffect[] Spills { get; init; } = Array.Empty<StagedEffect>();
    /// <summary>Quanti passi fra un colpo e il successivo, quando l'azione ne dà più d'uno (0x00282C0C).</summary>
    public int Every { get; init; } = 3;
    /// <summary>A che passo parte la parola (Weak!, Block!): di solito col colpo, in un quarto delle azioni prima (0x00228244).</summary>
    public int Words { get; init; } = Hit;

    /// <summary>
    /// Quanto dopo il colpo parte il numero di ognuno (0x003CD9B0). Quando i primi e gli ultimi cadono in ritardo (modo 1) aspetta il suo turno più
    /// <see cref="Every"/>, e conta uguale per tutti i colpi; se no conta il suo posto nella fila dei bersagli, più quanti colpi ha già presi.
    /// </summary>
    /// <param name="before">Quanti posti e colpi ha davanti.</param>
    public int NumberWaits(bool horde, int wait, int before) => Fall(horde).Mode == 1 ? Every + wait : Every * before;

    /// <summary>Quanto aspetta in più la caduta di chi ha <paramref name="before"/> posti e colpi davanti: solo nel modo 4 (0x003CDD00).</summary>
    public int FallWaits(bool horde, int before) => Fall(horde).Mode == 4 ? Every * before : 0;

    /// <summary>Il passo in cui paga chi lascia i suoi PV (Recarmdra, Blood Ritual): quello dell'ultima mossa di telecamera della riga, qualunque sia, o 120 se non ne ha (0x003D50D8, 0x003D531C, 0x003D5564).</summary>
    public int Pays { get; init; } = PaysLate;
    public const int PaysLate = 120;
}

/// <summary>
/// La regia delle azioni in battaglia: battle/Skill2EffectData.bin più due tabelle che stanno nel programma, il posto di ogni abilità
/// (0x00439D20, cercata per nome interno in 0x00247214) e i suoni di ogni effetto (0x00436028). La sonda le mette insieme in regia.txt.
/// </summary>
public sealed class StagingBook
{
    private const uint LoadedAt = 0x00100000, PlacesAt = 0x00439D20, SoundsAt = 0x00436028, HuesAt = 0x0043DB58, ShakesAt = 0x00439960, FallsAt = 0x00435EA0;
    private const int PlaceSize = 0x22, SoundsSize = 0x24, RowSize = 0x19C, Slots = 16, SlotSize = 0x16, FirstEffect = 4, LastEffect = 7, FirstSpill = 12, HitAt = 0x190, WordsAt = 0x192, EveryAt = 0x194;
    /// <summary>Quanti modi di cadere, contando lo 0 che è quello di sempre; quanto è lunga la riga di ognuno, e quella del suo suono.</summary>
    private const int Deaths = 15, ShakeSize = 12, FallSoundSize = 28;
    /// <summary>Cinque movimenti della telecamera: comando, passo, durata, andatura e quanto.</summary>
    private const int MovesAt = 0x160, MoveSize = 8, Moves = 5;
    /// <summary>La tabella degli attacchi semplici, tre righe per ogni modo di colpire: uno, tutti, a caso (0x00324DB0).</summary>
    private const int Strikes = 38;

    private readonly Dictionary<string, Staging> _stagings = new();
    private readonly Dictionary<string, EffectSounds> _sounds = new();
    private readonly List<byte[]> _hues = new();
    private readonly List<DeathLook> _deaths = new();

    /// <summary>Un lampo dura venti passi e tocca tre colori, uno ogni sette passi; dopo l'ultimo si spegne (0x00257890).</summary>
    public const int FlashLasts = 20;
    private const int Hues = 20, HueSize = 9, HueLasts = 7;

    public int Count => _stagings.Count;
    public int SoundCount => _sounds.Count;

    /// <param name="theirs">Il gioco tiene due regie: questa è per ciò che cade sulla squadra, cioè sui ritratti; una nostra cura quindi usa questa (0x003CF124).</param>
    public Staging? Of(string skill, bool theirs) => _stagings.GetValueOrDefault(Key(skill, theirs));

    /// <summary>L'attacco semplice: <see cref="Strike.Style"/> dice come si muove l'arma, e i bersagli quale delle tre versioni.</summary>
    public Staging? Of(Strike strike, bool theirs) =>
        Of($"#{strike.Style * 3 + (strike.Reach switch { Reach.AllFoes => 1, Reach.RandomFoes => 2, _ => 0 })}", theirs) ?? Of("#0", theirs);

    /// <summary>Il colore del lampo a un passo della sua vita. Il gioco ne somma metà a ciò che c'è sotto.</summary>
    public (int R, int G, int B) FlashAt(int hue, int step)
    {
        int row = Math.Max(0, hue - 1), from = Math.Max(0, step) / HueLasts, part = Math.Max(0, step) % HueLasts;
        if (row >= _hues.Count || step > FlashLasts) return default;
        int One(int c) { int a = _hues[row][from * 3 + c], b = from < 2 ? _hues[row][from * 3 + 3 + c] : 0; return a + (b - a) * part / HueLasts; }
        return (One(0), One(1), One(2));
    }

    /// <summary>Che cosa accompagna una caduta, da <see cref="Skill.Death"/>. I numeri che non ci sono valgono 0.</summary>
    public DeathLook DeathOf(int kind) => _deaths.Count == 0 ? new DeathLook(0, 0, 0, 0, 0x188) : _deaths[kind >= 0 && kind < _deaths.Count ? kind : 0];

    public EffectSounds SoundsOf(string effect) => _sounds.GetValueOrDefault(effect);

    private static string Key(string name, bool theirs) => name + (theirs ? "/loro" : "/noi");

    /// <returns>La regia, o null se nel programma non è dove sta nella versione USA 1.0.</returns>
    public static StagingBook? Read(ReadOnlySpan<byte> code, ReadOnlyMemory<byte> data)
    {
        if (code.Length < PlacesAt - LoadedAt + PlaceSize || !data.Span.StartsWith("FBIN"u8)) return null;
        var parts = Parts(data);
        var book = new StagingBook();
        for (int at = (int)(PlacesAt - LoadedAt); at + PlaceSize <= code.Length; at += PlaceSize)
        {
            var one = code.Slice(at, PlaceSize);
            string name = GameTables.Text(one[2..]);
            if (!Named(name)) break;
            book.Add(name, parts, one[0], one[1]);
        }
        if (book.Count == 0) return null;
        for (int row = 0; row < parts[Math.Min(Strikes, parts.Count - 1)].Tables.Count && parts.Count > Strikes; row++) book.Add($"#{row}", parts, Strikes, row);
        for (int at = (int)(SoundsAt - LoadedAt); at + SoundsSize <= code.Length; at += SoundsSize)
        {
            var one = code.Slice(at, SoundsSize);
            string name = GameTables.Text(one[..16]);
            if (!Named(name)) break;
            book._sounds[name] = new EffectSounds(Number(one, 0), Number(one, 1), Number(one, 2), Number(one, 3), Number(one, 4));
        }
        for (int row = 0, at = (int)(HuesAt - LoadedAt); row < Hues && at + HueSize <= code.Length; row++, at += HueSize) book._hues.Add(code.Slice(at, HueSize).ToArray());
        if (code.Length < ShakesAt - LoadedAt + Deaths * ShakeSize) return book;
        var falls = new Dictionary<int, int>();
        for (int i = 0; i < Deaths - 1; i++)
        {
            var one = code[(int)(FallsAt - LoadedAt + i * FallSoundSize)..];
            falls.TryAdd(BinaryPrimitives.ReadUInt16LittleEndian(one), BinaryPrimitives.ReadInt32LittleEndian(one[4..]) & 0xFFFFFF);
        }
        for (int i = 0; i < Deaths; i++)
        {
            var one = code[(int)(ShakesAt - LoadedAt + i * ShakeSize)..];
            book._deaths.Add(new DeathLook(BinaryPrimitives.ReadSingleLittleEndian(one), BinaryPrimitives.ReadSingleLittleEndian(one[4..]), BinaryPrimitives.ReadInt16LittleEndian(one[8..]), BinaryPrimitives.ReadInt16LittleEndian(one[10..]), falls.GetValueOrDefault(i)));
        }
        return book;
    }

    private static int Number(ReadOnlySpan<byte> row, int at) => BinaryPrimitives.ReadInt32LittleEndian(row[(16 + at * 4)..]) & 0xFFFFFF;
    private static bool Named(string name) => Regex.IsMatch(name, "^[A-Za-z][A-Za-z0-9_]*$");

    private void Add(string name, List<TbcrFile> parts, int part, int row)
    {
        if (part >= parts.Count || row >= parts[part].Tables.Count) return;
        var rows = parts[part].Tables[row].Bytes.Span;
        for (int side = 0; side < 2 && (side + 1) * RowSize <= rows.Length; side++)
        {
            var one = rows.Slice(side * RowSize, RowSize);
            var effects = new List<StagedEffect>();
            SeatFlash? flash = null;
            int? lights = null;
            int hit = BinaryPrimitives.ReadInt16LittleEndian(one[HitAt..]), latest = 0;
            var filters = new List<StagedFilter>();
            var spills = new List<StagedEffect>();
            var falls = new Dictionary<string, StagedFall>();
            for (int slot = 0; slot < Slots; slot++)
            {
                var place = one.Slice(slot * SlotSize, SlotSize);
                string file = GameTables.Text(place[..16]);
                int step = BinaryPrimitives.ReadInt16LittleEndian(place[16..]);
                if (slot is >= FirstEffect and <= LastEffect) latest = Math.Max(latest, step);
                if (Regex.Match(file, @"^FILTER(\d\d)$") is { Success: true } filter) { filters.Add(new StagedFilter(int.Parse(filter.Groups[1].Value), step, slot <= LastEffect)); continue; }
                if (file is "DEAD" or "DEAD_LEGION") { falls.TryAdd(file, new StagedFall(step, BinaryPrimitives.ReadInt16LittleEndian(place[18..]), BinaryPrimitives.ReadInt16LittleEndian(place[20..]))); continue; }
                if (slot >= FirstSpill && Named(file)) spills.Add(new StagedEffect(file, step, (EffectPlace)BinaryPrimitives.ReadInt16LittleEndian(place[18..])));
                if (slot > LastEffect) continue;
                if (file == "PANEL") flash ??= new SeatFlash(BinaryPrimitives.ReadInt16LittleEndian(place[16..]), BinaryPrimitives.ReadInt16LittleEndian(place[18..]));
                if (file == "TONE" && step >= 0) lights ??= step;
                if (Named(file) && file is not ("NOT_EFT" or "PANEL" or "TONE"))
                    effects.Add(new StagedEffect(file, BinaryPrimitives.ReadInt16LittleEndian(place[16..]), (EffectPlace)BinaryPrimitives.ReadInt16LittleEndian(place[18..])));
            }
            var moves = new List<CameraMove>();
            int pays = 0;
            for (int k = 0; k < Moves; k++)
            {
                var r = one.Slice(MovesAt + k * MoveSize, MoveSize);
                if (r[0] != 0) pays = r[1];
                if (Enum.IsDefined((CameraMoveKind)r[0])) moves.Add(new CameraMove((CameraMoveKind)r[0], r[1], r[2], r[3], BinaryPrimitives.ReadInt16LittleEndian(r[4..]), BinaryPrimitives.ReadInt16LittleEndian(r[6..])));
            }
            // chi non dice quando si cade: insieme all'ultimo effetto, o al colpo (0x002277FC)
            StagedFall Fall(string kind) => falls.GetValueOrDefault(kind, falls.Values.FirstOrDefault()) is var f && f.Step == 0 ? f with { Step = latest > 0 ? latest : hit } : f;
            _stagings[Key(name, side == 1)] = new Staging(hit, effects.ToArray(), moves.ToArray(), flash)
            {
                Pays = pays > 0 ? pays : Staging.PaysLate, Falls = Fall("DEAD"), Crumbles = Fall("DEAD_LEGION"), Filters = filters.ToArray(), Spills = spills.ToArray(), Lights = lights, Every = BinaryPrimitives.ReadInt16LittleEndian(one[EveryAt..]), Words = BinaryPrimitives.ReadInt16LittleEndian(one[WordsAt..]),
            };
        }
    }

    /// <summary>FBIN: magic, u32 numero, u32 inizio, poi la misura di ogni pezzo. I pezzi, uno dietro l'altro, sono file TBCR.</summary>
    private static List<TbcrFile> Parts(ReadOnlyMemory<byte> data)
    {
        var span = data.Span;
        int count = BinaryPrimitives.ReadInt32LittleEndian(span[4..]), at = BinaryPrimitives.ReadInt32LittleEndian(span[8..]);
        var parts = new List<TbcrFile>();
        for (int i = 0; i < count; i++)
        {
            int size = BinaryPrimitives.ReadInt32LittleEndian(span[(12 + i * 4)..]);
            parts.Add(TbcrFile.Parse(data.Slice(at, size)));
            at += size;
        }
        return parts;
    }

    public void Save(TextWriter to)
    {
        foreach (var (name, s) in _stagings)
        {
            var words = s.Effects.Select(e => $"{e.File}@{e.Step}@{(int)e.Place}").Concat(s.Camera.Select(c => $"~{(int)c.Kind}@{c.Step}@{c.Lasts}@{c.Pace}@{c.By}@{c.Far}")).ToList();
            if (s.Flash is { } f) words.Add($"!{f.Step}@{f.Hue}");
            words.AddRange(s.Filters.Select(v => $"%{v.Number}@{v.Step}@{(v.Always ? 1 : 0)}"));
            words.AddRange(s.Spills.Select(e => $"*{e.File}@{e.Step}@{(int)e.Place}"));
            foreach (var fall in new[] { s.Falls, s.Crumbles }) words.Add($"+{fall.Step}@{fall.Mode}@{fall.By}");
            if (s.Lights is { } lit) words.Add($"^{lit}");
            words.Add($"={s.Every}");
            words.Add($"?{s.Words}");
            words.Add($"${s.Pays}");
            to.WriteLine($"azione {name} {s.Hit} {string.Join(" ", words)}");
        }
        foreach (var (name, s) in _sounds) to.WriteLine($"suoni {name} {s.First:X} {s.FirstWaits} {s.Second:X} {s.SecondWaits} {s.Hit:X}");
        foreach (var row in _hues) to.WriteLine($"lampo {string.Join(" ", row)}");
        foreach (var d in _deaths) to.WriteLine(string.Create(CultureInfo.InvariantCulture, $"caduta {d.Across} {d.Up} {d.Lasts} {d.Waits} {d.Sound:X}"));
    }

    public static StagingBook Load(TextReader from)
    {
        var book = new StagingBook();
        while (from.ReadLine() is { } line)
        {
            var w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (w.Length >= 3 && w[0] == "azione")
            {
                var parts = w.Skip(3).Where(e => !char.IsLetter(e[0])).ToLookup(e => e[0], e => e[1..].Split('@'));
                var falls = parts['+'].Select(e => new StagedFall(int.Parse(e[0]), int.Parse(e[1]), int.Parse(e[2]))).ToArray();
                var one = new Staging(int.Parse(w[2]), w.Skip(3).Where(e => char.IsLetter(e[0])).Select(e => e.Split('@')).Select(e => new StagedEffect(e[0], int.Parse(e[1]), e.Length > 2 ? (EffectPlace)int.Parse(e[2]) : EffectPlace.Target)).ToArray(),
                    parts['~'].Select(e => e.Select(int.Parse).ToArray()).Select(e => new CameraMove((CameraMoveKind)e[0], e[1], e[2], e[3], e[4], e.Length > 5 ? e[5] : 0)).ToArray(),
                    parts['!'].Select(e => (SeatFlash?)new SeatFlash(int.Parse(e[0]), int.Parse(e[1]))).FirstOrDefault())
                { Filters = parts['%'].Select(e => new StagedFilter(int.Parse(e[0]), int.Parse(e[1]), e[2] == "1")).ToArray(), Spills = parts['*'].Select(e => new StagedEffect(e[0], int.Parse(e[1]), (EffectPlace)int.Parse(e[2]))).ToArray() };
                if (falls.Length == 2) one = one with { Falls = falls[0], Crumbles = falls[1] };
                if (parts['='].FirstOrDefault() is { } every) one = one with { Every = int.Parse(every[0]) };
                if (parts['?'].FirstOrDefault() is { } says) one = one with { Words = int.Parse(says[0]) };
                if (parts['$'].FirstOrDefault() is { } pays) one = one with { Pays = int.Parse(pays[0]) };
                if (parts['^'].FirstOrDefault() is { } lights) one = one with { Lights = int.Parse(lights[0]) };
                book._stagings[w[1]] = one;
            }
            else if (w.Length == 1 + HueSize && w[0] == "lampo") book._hues.Add(w.Skip(1).Select(byte.Parse).ToArray());
            else if (w.Length == 6 && w[0] == "caduta") book._deaths.Add(new DeathLook(float.Parse(w[1], CultureInfo.InvariantCulture), float.Parse(w[2], CultureInfo.InvariantCulture), int.Parse(w[3]), int.Parse(w[4]), Hex(w[5])));
            else if (w.Length == 7 && w[0] == "suoni")
                book._sounds[w[1]] = new EffectSounds(Hex(w[2]), int.Parse(w[3]), Hex(w[4]), int.Parse(w[5]), Hex(w[6]));
        }
        return book;
    }

    private static int Hex(string s) => int.Parse(s, NumberStyles.HexNumber);
}
