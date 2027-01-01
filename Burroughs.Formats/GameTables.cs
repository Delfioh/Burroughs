using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Una sottotabella di cui conosciamo la misura della riga, letta nel codice del gioco.</summary>
public readonly record struct KnownTable(string File, int Table, int RowSize, string What);

/// <summary>
/// Tabelle e campi noti di SMT IV (USA 1.0.0). Le posizioni vengono dal codice disassemblato, non dal dump:
/// finché <see cref="Check"/> non le conferma sui file veri vanno prese per ipotesi.
/// </summary>
public static class GameTables
{
    public static readonly IReadOnlyList<KnownTable> Known = new KnownTable[]
    {
        new("battle/NKMBaseTable.tbb", 0, 148, "demoni"),
        new("battle/NKMBaseTable.tbb", 1, 168, "demoni, gruppo 1"),
        new("battle/SkillData.tbb", 0, 104, "abilità attive"),
        new("battle/SkillData.tbb", 1, 60, "abilità passive"),
        new("unite/UniteTable.tbb", 1, 4, "fusioni, gruppo 1"),
        new("unite/UniteTable.tbb", 2, 4, "fusioni per razza"),
        new("unite/UniteTable.tbb", 4, 28, "fusioni speciali"),
        new("unite/InheritTable.tbb", 1, 4, "eredità"),
        new("item/ItemTable.tbb", 0, 88, "oggetti"),
        new("item/ItemTable.tbb", 1, 128, "consumabili"),
        new("item/ItemTable.tbb", 2, 168, "equipaggiamento"),
        new("item/ItemTable.tbb", 3, 60, "oggetti, gruppo 3"),
        new("item/ItemTable.tbb", 4, 48, "oggetti, gruppo 4"),
        new("item/ItemTable.tbb", 5, 44, "oggetti, gruppo 5"),
        new("item/GauntletAppTable.tbb", 0, 64, "app del Gauntlet"),
        new("battle/DevilDNA.tbb", 0, 116, "DNA, gruppo 0"),
        new("battle/DevilDNA.tbb", 1, 96, "DNA, gruppo 1"),
    };

    /// <summary>
    /// Quante righe hanno valori possibili nei campi noti. Una tabella letta nel posto giusto sta vicino al 100%;
    /// una letta male scende subito, perché un livello preso a caso supera 99 più volte su due.
    /// </summary>
    public static (int Good, int Used) Check(TblTable table, Func<Demon, bool> test)
    {
        int good = 0, used = 0;
        for (int i = 0; i < table.RowCount; i++)
        {
            var row = table.Row(i);
            if (row.IndexOfAnyExcept((byte)0) < 0) continue; // riga vuota
            used++;
            if (test(Demon.Read(i, row))) good++;
        }
        return (good, used);
    }

    public static (int Good, int Used) Check(TblTable table, Func<Skill, bool> test)
    {
        int good = 0, used = 0;
        for (int i = 0; i < table.RowCount; i++)
        {
            var row = table.Row(i);
            if (row.IndexOfAnyExcept((byte)0) < 0) continue;
            used++;
            if (test(Skill.Read(i + 1, row))) good++;
        }
        return (good, used);
    }

    /// <summary>Nomi (battle/NKMSortIndex.tbb, tabella 1) e disegni (tabella 3: numero del file en*) di tutti i demoni.</summary>
    public static DemonName[] Names(TbcrFile index)
    {
        TblTable names = index.Tables[1], art = index.Tables[3];
        var to = new DemonName[names.RowCount];
        for (int i = 0; i < to.Length; i++)
            to[i] = new DemonName(Text(names.Row(i)), i < art.RowCount && art.RowSize >= 2 ? U16(art.Row(i), 0) : 0);
        return to;
    }

    /// <summary>
    /// Quale disegno ha ogni demone in battaglia (NKMBaseTable 1, +0x88): battle/devil/en{numero}.bin. Lo stesso numero sta anche in
    /// NKMSortIndex, ma non per i boss. Quello a +0xA6 è una figura più piccola, che si vede in un'altra schermata (0x0018F56C).
    /// </summary>
    public static int[] Pictures(TbcrFile baseTable) =>
        Enumerable.Range(0, baseTable.Tables[1].RowCount).Select(i => (int)U16(baseTable.Tables[1].Row(i), 0x88)).ToArray();

    /// <summary>Come si muove il disegno grande di un demone, quando parla da vicino (0x002957BC).</summary>
    public static int[] Poses(TbcrFile baseTable) => Enumerable.Range(0, baseTable.Tables[1].RowCount).Select(i => (int)baseTable.Tables[1].Row(i)[0xA2]).ToArray();

    /// <summary>La figurina che Start mette nella scheda al posto del ritratto: quella a +0xA6 se c'è, se no la stessa della battaglia (0x0018FABC).</summary>
    public static Figurine[] Figurines(TbcrFile baseTable) => Enumerable.Range(0, baseTable.Tables[1].RowCount).Select(i =>
    {
        var row = baseTable.Tables[1].Row(i);
        int small = (short)U16(row, 0xA6);
        return new Figurine(small > 0 ? small : U16(row, 0x88), (row[0xA5] & 1) != 0, (row[3] & 1) != 0);
    }).ToArray();

    /// <summary>Il nome dello script che muove ogni demone (NKMBaseTable 1, +0x8A): battle/AI/{nome}.bf. Se manca, il gioco usa tmp.bf.</summary>
    public static string[] Scripts(TbcrFile baseTable) =>
        Enumerable.Range(0, baseTable.Tables[1].RowCount).Select(i => Text(baseTable.Tables[1].Row(i)[0x8A..])).ToArray();

    /// <summary>Tutte le abilità di un demone (NKMBaseTable 0): le otto di partenza e quelle che impara salendo di livello.</summary>
    public static int[] EverySkill(ReadOnlySpan<byte> r)
    {
        var all = new List<int>();
        for (int i = 0; i < 8; i++) all.Add(U16(r, 0x3C + i * 2));
        for (int i = 0; i < 8; i++) all.Add(U16(r, 0x4E + i * 4));
        return all.Where(s => s != 0).Distinct().ToArray();
    }

    /// <summary>I demoni come nemici, uno per riga.</summary>
    public static EnemySheet[] Enemies(TbcrFile baseTable) =>
        Enumerable.Range(0, baseTable.Tables[1].RowCount).Select(i => Dressed(EnemySheet.Read(i, baseTable.Tables[1].Row(i)), i < baseTable.Tables[0].RowCount ? baseTable.Tables[0].Row(i) : default)).ToArray();

    /// <summary>Razza e modo di colpire stanno solo nella prima tabella, e valgono per lo stesso demone dalle due parti.</summary>
    private static EnemySheet Dressed(EnemySheet sheet, ReadOnlySpan<byte> demon) =>
        demon.Length < 0x10 ? sheet : sheet with { Race = demon[2], Strike = sheet.Strike with { Style = demon[0x0F] } };

    /// <summary>Le abilità attive. La posizione 0 è vuota: si contano da 1.</summary>
    public static Skill?[] Skills(TbcrFile skillData)
    {
        var t = skillData.Tables[0];
        var to = new Skill?[t.RowCount + 1];
        for (int i = 0; i < t.RowCount; i++) if (t.Row(i).IndexOfAnyExcept((byte)0) >= 0) to[i + 1] = Skill.Read(i + 1, t.Row(i));
        return to;
    }

    public static string[] Races(TbcrFile index) =>
        Enumerable.Range(0, index.Tables[0].RowCount).Select(i => Text(index.Tables[0].Row(i))).ToArray();

    /// <summary>Un testo ASCII che finisce con uno zero.</summary>
    public static string TextOf(ReadOnlySpan<byte> row) => Text(row);

    /// <summary>Le tabelle sono scritte in Shift-JIS anche nella versione USA: il segno % della fuga è quello largo.</summary>
    private static readonly System.Text.Encoding ShiftJis = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(932)!;

    internal static string Text(ReadOnlySpan<byte> row)
    {
        int end = row.IndexOf((byte)0);
        return ShiftJis.GetString(end < 0 ? row : row[..end]);
    }

    internal static ushort U16(ReadOnlySpan<byte> row, int at) => BinaryPrimitives.ReadUInt16LittleEndian(row[at..]);
}

/// <param name="Art">Il disegno: battle/devil/en{Art:000}.bin.</param>
/// <param name="Always">Non ha ritratto: c'è lei anche senza Start (+0xA5, bit 0; 0x0018F7C8).</param>
/// <param name="Never">C'è sempre il ritratto (+0x03, bit 0; 0x0018FA84).</param>
public readonly record struct Figurine(int Art, bool Always, bool Never)
{
    public bool Shows(bool asked) => Art > 0 && (Always || asked && !Never);
}

/// <param name="Art">Il suo disegno in battaglia: battle/devil/en{Art:000}.bin. 0 se non ne ha.</param>
public readonly record struct DemonName(string Name, int Art);

/// <summary>
/// Chi comincia: di solito si tira a sorte, ma un incontro della storia può averlo deciso, e sulla mappa conta come ci si è toccati:
/// presi alle spalle cominciano i nemici, colpiti con la spada comincia la squadra e loro partono feriti.
/// </summary>
public enum Opening { Drawn, Party, Enemies, Ambush }

/// <summary>
/// Come si chiude una battaglia vinta (0x001FD804, 0x001B6504): col nero in dieci passi, con uno script suo (battle/Common/btlfade.bf: un suono e il fumo bianco; i signori dei Domini, Omoikane e Michizane), col
/// bianco, con niente, o col nero solo se si perde. Il bianco non lo chiede nessuno.
/// </summary>
public enum Parting { Dark, Smoke, White, Cut, DarkIfLost }

/// <summary>
/// Un gruppo di nemici (battle/EncountData.tbb, tabella 2, 28 byte): fino a sei demoni. Il suo numero è anche quello
/// delle posizioni in battle/pos_arrange/00_NNNN.earg.
/// </summary>
public sealed record Formation(int Id, int[] Demons)
{
    public static Formation Read(int id, ReadOnlySpan<byte> r)
    {
        if (r.Length < 24) throw new ArgumentException($"Riga da {r.Length} byte: troppo corta per un gruppo.");
        var demons = new List<int>();
        for (int i = 0; i < 6; i++) if (GameTables.U16(r, 12 + i * 2) is var d and not 0) demons.Add(d);
        return new Formation(id, demons.ToArray()) { Relief = r.Length >= 0x1C ? GameTables.U16(r, 0x18) : 0, Next = r.Length >= 0x1C ? GameTables.U16(r, 0x1A) : 0 };
    }

    /// <summary>Vinto questo gruppo, la probabilità su 100 che ne arrivi un altro della stessa zona (+0x18, 0x003BC8B0). Vedi <c>Reinforcements</c>.</summary>
    public int Relief { get; init; }

    /// <summary>
    /// Un incontro della storia (battle/EventEncountData.tbb, 96 byte), come il Minotaur. Le sue posizioni sono in 01_NNNN.earg, che
    /// spesso sposta anche la telecamera.
    /// </summary>
    public bool Event { get; init; }
    /// <summary>Il fondale di un incontro della storia. Gli altri lo prendono dalla zona.</summary>
    public string? Backdrop { get; init; }
    /// <summary>Le bandiere in testa a un incontro della storia: 1 cominciano i nemici, 2 la squadra, 8 si può fuggire. Misurate.</summary>
    public Opening First { get; init; }
    public bool CanFlee { get; init; } = true;
    /// <summary>Senza caso: si colpisce sempre, niente critici, danni sempre uguali. Fra gli incontri della storia lo ha solo la battaglia guidata.</summary>
    public bool Steady { get; init; }
    /// <summary>Parlando non si recluta nessuno (bit 4, 0x0030B534, il comando 263).</summary>
    public bool Spurns { get; init; }
    /// <summary>Chi muore svanisce in nero, qualunque colpo l'abbia preso (bit 7, 0x003CF6A8 e 0x003D3C0C).</summary>
    public bool Fades { get; init; }
    /// <summary>Se cominciano loro, il primo a cui tocca non si fa sentire (bit 27, 0x0023F864).</summary>
    public bool Mute { get; init; }
    /// <summary>In fila ci si mette con l'Agilità e basta, senza il numero a caso (bit 24, 0x002552A0); il vento non porta via nessuno (0x003BD88C) e la 137 non fa scappare (0x0023D99C).</summary>
    public bool Ranked { get; init; }
    /// <summary>Quando arriva dopo un altro non si annuncia "Reinforcements have appeared!" (bit 25, 0x003BC728 e 0x001B6378).</summary>
    public bool Hushed { get; init; }
    /// <summary>La musica della battaglia. Solo gli incontri della storia ne scelgono una; gli altri hanno la 7, misurata.</summary>
    public int Music { get; init; } = 7;
    /// <summary>L'incontro che arriva appena questo è vinto, nella stessa battaglia; 0 se è finita (0x003BF2CC).</summary>
    public int Next { get; init; }
    /// <summary>Il demone che fa il suo verso quando lo script lo chiede (comando 252). Dedotto: 79 incontri su 81 con quel comando lo hanno scritto al byte 6.</summary>
    public int Herald { get; init; }
    /// <summary>Lo script che interviene durante un incontro della storia (battle/event/BtlEventNNN), se c'è.</summary>
    public string? Script { get; init; }

    /// <summary>Chi cade resta in piedi fino alla fine della battaglia (bandiera 6: si muore nel modo 22, che non fa niente; 0x003CF6B0, 0x003D3C14, 0x00240820).</summary>
    public bool Lingers { get; init; }
    /// <summary>Vinta, non dà niente e non mostra i risultati: né esperienza, né macca, né oggetti, né musica (bandiera 8; 0x001FD7E0 salta 0x001F81EC). Sono 6 incontri, tutti seguiti da una scena.</summary>
    public bool Unpaid { get; init; }
    /// <summary>La telecamera non si sposta dal lato di chi sceglie (bandiera 26; 0x00256B80, 0x003D687C): 73 incontri, quasi tutti coi boss grandi.</summary>
    public bool Centred { get; init; }
    /// <summary>Con la bandiera 24, la riga di Systematic.tbb che dice con chi si combatte (+4); 0 se nessuna.</summary>
    public int Drill { get; init; }
    /// <summary>
    /// Uno stato che qui prende più o meno di quanto dovrebbe: quale, e di quanti punti su cento. Il gestore li tiene a +0xF4 e +0xF6 (0x003BDB00); che vengano da +8 e +0xA della
    /// riga è dedotto, come <see cref="Herald"/> da +0xF2: la distanza è la stessa. Lo usa solo l'allenamento 2, dove il 5 non prende mai.
    /// </summary>
    public (int Ailment, int By) Tilt { get; init; }
    /// <summary>Come si lascia il campo dopo aver vinto (+0x0B, 0x001FD804): vedi <see cref="Parting"/>.</summary>
    public Parting Parts { get; init; }
    /// <summary>I nemici sono già in campo quando si apre, invece di arrivare uno dopo l'altro (bandiera 5; gestore +0xE0, 0x02000000: 0x0023F78C, 0x0023FD6C).</summary>
    public bool Posed { get; init; }

    public static Formation ReadEvent(int id, ReadOnlySpan<byte> r)
    {
        if (r.Length < 32) throw new ArgumentException($"Riga da {r.Length} byte: troppo corta per un incontro.");
        var demons = new List<int>();
        for (int i = 0; i < 6; i++) if (GameTables.U16(r, 20 + i * 2) is var d and not 0) demons.Add(d);
        return new Formation(id, demons.ToArray()) 
        {
            Event = true, Parts = (Parting)r[0x0B], Drill = (r[3] & 1) != 0 ? GameTables.U16(r, 4) : 0, Herald = GameTables.U16(r, 6), Tilt = (r[8], (sbyte)r[0x0A]), Music = (int)BinaryPrimitives.ReadUInt32LittleEndian(r[16..]) & 0xFFFFFF, Next = r.Length >= 0x42 ? GameTables.U16(r, 0x40) : 0, Backdrop = $"b{r[13]:000}_{r[14]:00}", CanFlee = (r[0] & 8) != 0, Steady = (r[1] & 4) != 0, Hushed = (r[3] & 2) != 0, Spurns = (r[0] & 0x10) != 0, Posed = (r[0] & 0x20) != 0, Lingers = (r[0] & 0x40) != 0, Centred = (r[3] & 4) != 0, Unpaid = (r[1] & 1) != 0, Fades = (r[0] & 0x80) != 0, Mute = (r[3] & 8) != 0, Ranked = (r[3] & 1) != 0,
            Script = r.Length >= 0x48 && System.Text.Encoding.ASCII.GetString(r.Slice(0x28, 32)).Split('\0')[0] is { Length: > 1 } script ? script : null,
            First = (r[0] & 1) != 0 ? Opening.Enemies : (r[0] & 2) != 0 ? Opening.Party : Opening.Drawn,
        };
    }

    public string PlacesFile => $"{(Event ? 1 : 0):00}_{Id:0000}.earg";
}

/// <summary>
/// Dove si combatte (battle/EncountData.tbb, tabella 0, 160 byte): una zona di una mappa, il suo fondale e i gruppi che vi
/// si incontrano, ognuno con il suo peso (tabella 1). Più righe possono parlare della stessa zona, a seconda della storia: vale la
/// prima con la bandiera <paramref name="After"/> già alzata e la <paramref name="Until"/> ancora no (0x002BA9D8; 0 non chiede niente).
/// </summary>
/// <param name="Map">Il numero in map/mNNN. Naraku è 10; la 11 è un avanzo, la sua mappa non c'è.</param>
/// <param name="Backdrop">battle/battle_map/bAAA_BB.bam.</param>
public sealed record EncounterArea(int Map, int Part, (int A, int B) Backdrop, (int Group, int Weight)[] Groups, int After = 0, int Until = 0)
{
    public string BackdropName => $"b{Backdrop.A:000}_{Backdrop.B:00}";

    /// <summary>La riga che vale adesso, secondo le bandiere della storia (0x002BA9D8).</summary>
    public static EncounterArea? Choose(IEnumerable<EncounterArea> all, int map, int part, Func<int, bool> raised) =>
        all.FirstOrDefault(a => a.Map == map && a.Part == part && (a.After == 0 || raised(a.After)) && (a.Until == 0 || !raised(a.Until)));

    public static EncounterArea[] ReadAll(TbcrFile encounters)
    {
        TblTable areas = encounters.Tables[0], lists = encounters.Tables[1];
        var all = new List<EncounterArea>();
        for (int i = 0; i < areas.RowCount; i++)
        {
            var r = areas.Row(i);
            int list = GameTables.U16(r, 14);
            if (r[0] == 0 || list >= lists.RowCount) continue;
            var groups = new List<(int, int)>();
            for (int at = 0; at + 4 <= lists.RowSize; at += 4)
                if (GameTables.U16(lists.Row(list), at + 2) is var weight and not 0) groups.Add((GameTables.U16(lists.Row(list), at), weight));
            all.Add(new EncounterArea(r[0], r[1], (r[2], r[3]), groups.ToArray(), GameTables.U16(r, 10), GameTables.U16(r, 12)));
        }
        return all.ToArray();
    }
}

/// <summary>Come un demone prende un elemento: i 6 bit alti dicono che cosa succede, i 10 bassi la percentuale.</summary>
public readonly record struct Resistance(int Kind, int Percent)
{
    /// <summary>
    /// Le caselle: gli otto elementi, poi gli stati (11 veleno, 12 panico, 13 sonno, 14 blocco, 15 malattia, 16 lo stato 10) e
    /// 17 per i colpi senza elemento. Misurate con una percentuale diversa in ogni casella.
    /// </summary>
    public const int Count = 18;
    public static readonly string[] Names = { "normale", "annulla", "debole", "riflette", "assorbe", "resiste" };
    public static Resistance Decode(ushort raw) => new(raw >> 10, raw & 0x3FF);
    public bool Plausible => Kind < Names.Length;
    public override string ToString() => $"{(Plausible ? Names[Kind] : $"?{Kind}")} {Percent}";
}

/// <summary>Riga di NKMBaseTable 0 (148 byte).</summary>
public sealed record Demon(int Id, int Race, int Level, int Hp, int Mp, int HpPerLevel, int MpPerLevel,
    int[] Stats, int[] Skills, Resistance[] Resistances)
{
    public const int MinRow = 0x90;
    /// <summary>Quante volte su cento Death's Door lo lascia a un punto, se è malato (+0x33, 0x00228F44).</summary>
    public int Doomed { get; init; }

    public static Demon Read(int id, ReadOnlySpan<byte> r)
    {
        if (r.Length < MinRow) throw new ArgumentException($"Riga da {r.Length} byte: troppo corta per un demone.");
        var stats = new int[5];
        for (int i = 0; i < 5; i++) stats[i] = GameTables.U16(r, 0x1A + i * 2);
        var skills = new int[8];
        for (int i = 0; i < 8; i++) skills[i] = GameTables.U16(r, 0x3C + i * 2);
        var resist = new Resistance[Resistance.Count];
        for (int i = 0; i < resist.Length; i++) resist[i] = Resistance.Decode(GameTables.U16(r, 0x6C + i * 2));
        int bits = GameTables.U16(r, 0x08);
        byte[] row = r[..MinRow].ToArray();
        return new Demon(id, r[0x02], r[0x03], GameTables.U16(r, 0x14), GameTables.U16(r, 0x16), r[0x18], r[0x19], stats, skills, resist)
        {
            Lessons = Enumerable.Range(0, 8).Select(i => (Level: (int)BinaryPrimitives.ReadUInt16LittleEndian(row[(0x4C + i * 4)..]), Skill: (int)BinaryPrimitives.ReadUInt16LittleEndian(row[(0x4E + i * 4)..]))).ToArray(),
            Creed = r[0x05], Evolves = GameTables.U16(r, 0x2A), EvolvesAt = r[0x29], Mutates = r[0x2C] & 127, Build = GameTables.U16(r, 0x2E) >> 9 & 15, Gives = GameTables.U16(r, 0x2C) >> 7 & 127, Gift = (GameTables.U16(r, 0x2C) | GameTables.U16(r, 0x2E) << 16) >> 14 & 127,
            Leanings = r.Slice(0x24, 5).ToArray().Select(b => (int)b).ToArray(),
            Doomed = r[0x33], Voice = r[0x32], Strike = new Strike(r[0x0A], bits >> 5 & 7, bits >> 8 & 7, r[0x0B], GameTables.U16(r, 0x10), GameTables.U16(r, 0x12)) { Ailment = r[0x0C], AilmentChance = r[0x0D], Reach = Skill.ReachOf(bits >> 1 & 15), Style = r[0x0F] },
        };
    }

    /// <summary>Che specie di voce ha quando insegna a Flynn, 0, 1 o 2 (+0x32, 0x002F68E0).</summary>
    public int Voice { get; init; }

    /// <summary>Salendo di livello, quanto è facile che un punto vada a ogni statistica (0x003C2538).</summary>
    public int[] Leanings { get; init; } = { 1, 1, 1, 1, 1 };

    /// <summary>Da che parte sta (+5, 0x001CD644): 1 neutrale, 4 la Legge, 5 il Caos.</summary>
    public int Creed { get; init; }

    /// <summary>In chi si trasforma (+0x2A) e da che livello (+0x29); 0 se non si trasforma.</summary>
    public int Evolves { get; init; }
    public int EvolvesAt { get; init; }
    /// <summary>Le probabilità, a ogni livello, che un'abilità muti e che porti un dono, e quale fila di doni (+0x2C).</summary>
    public int Mutates { get; init; }
    public int Gives { get; init; }
    public int Gift { get; init; }
    /// <summary>La taglia: 0 come una persona, 1 piccolo, 2 grande (+0x2C, bit 25-28). Dice da che altezza guarda la telecamera quando tocca a lui (0x003D6870).</summary>
    public int Build { get; init; }

    /// <summary>Le abilità che impara e a che livello, otto caselle (+0x4C). Quelle vuote hanno abilità 0.</summary>
    public (int Level, int Skill)[] Lessons { get; init; } = Array.Empty<(int, int)>();

    /// <summary>
    /// Che cosa impara salendo da un livello a un altro (0x003C2254). Un'abilità futura che sa già lascia il suo livello alla successiva,
    /// che quindi arriva prima. Misurato in Pocky.
    /// </summary>
    public IEnumerable<int> Learned(int from, int to, IReadOnlyCollection<int> known)
    {
        int slot = 0;
        foreach (var (level, skill) in Lessons)
        {
            if (skill != 0 && level > from && known.Contains(skill)) continue;
            int at = Lessons[slot++].Level;
            if (skill != 0 && level > from && at > from && at <= to) yield return skill;
        }
    }

    /// <summary>Se a quel livello non gli resta più niente da imparare (0x003C2254): è allora che insegna a Flynn.</summary>
    /// <param name="known">Che cosa sapeva prima di salire.</param>
    public bool Finished(int from, int to, IReadOnlyCollection<int> known)
    {
        int slot = 0;
        foreach (var (level, skill) in Lessons)
        {
            if (skill != 0 && level > from && known.Contains(skill)) continue;
            int at = Lessons[slot++].Level;
            if (skill != 0 && level > from && at > to) return false;
        }
        return true;
    }

    /// <summary>L'attacco normale quando il demone sta con il giocatore (0x002475E4).</summary>
    public Strike Strike { get; init; } = Strike.Plain;

    public bool Plausible => Level is >= 1 and <= 99 && Stats.All(s => s <= 999) && Resistances.All(x => x.Plausible);
}

/// <summary>Un attacco normale: con che cosa colpisce, quante volte, quanto forte.</summary>
/// <param name="Percent">Una percentuale su tutto ciò che fa, abilità comprese: 130 vuol dire un terzo in più.</param>
public sealed record Strike(int Element, int MinHits, int MaxHits, int Accuracy, int Percent, int Power)
{
    /// <summary>Non pesa su nessuno. Prima di <see cref="Plain"/>, che lo usa nascendo.</summary>
    public static readonly int[] Even = new int[3];
    public static readonly Strike Plain = new(0, 1, 1, 100, 100, 0);
    /// <summary>Lo stato alterato che dà, con la sua probabilità; 0 nessuno.</summary>
    public int Ailment { get; init; }
    /// <summary>A chi arriva: quasi sempre uno solo, ma ci sono armi e nemici che spazzano tutti o sparano a caso.</summary>
    public Reach Reach { get; init; } = Reach.OneFoe;
    public int AilmentChance { get; init; }
    /// <summary>Probabilità di critico, prima della Fortuna.</summary>
    public int Critical { get; init; }
    /// <summary>
    /// Conta la Destrezza invece della Forza. Per i demoni lo dice l'elemento; per il protagonista l'arma che impugna, quindi una
    /// pistola con proiettili di fuoco resta una pistola (0x003BDCD8).
    /// </summary>
    public bool Gun { get; init; } = Element == 1;
    /// <summary>Come si muove: 0-3 le armi da taglio, 4-6 i demoni, 7-10 le pistole, 11 e 12 le altre. Sceglie la regia, vedi <see cref="StagingBook"/>.</summary>
    public int Style { get; init; }
    /// <summary>Quanto pesa su chi è della Legge, neutrale e del Caos, su cento; 0 lascia com'è. L'hanno due spade: Sophia's Sword e Longinus.</summary>
    public int[] Tilts { get; init; } = Even;
    public bool Plausible => Element < 8 && MinHits >= 1 && MinHits <= MaxHits && Accuracy is > 0 and <= 200 && Percent is > 0 and <= 1000 && Power < 2000;
}

/// <summary>
/// Riga di NKMBaseTable 1 (168 byte): il demone quando è un nemico (0x0023ED24, 0x002475E4). Ha PV, statistiche e resistenze
/// sue, diverse da quelle che avrebbe nella squadra.
/// </summary>
/// <param name="Stats">Forza, Destrezza, Magia, Agilità, Fortuna.</param>
/// <param name="Icons">Quante icone Press Turn porta alla sua squadra: quasi tutti una, certi boss di più.</param>
public sealed record EnemySheet(int Id, int Level, int Hp, int Mp, int[] Stats, Strike Strike, int Icons, Resistance[] Resistances)
{
    /// <summary>La razza, dalla prima tabella: vedi <see cref="Demon"/>.</summary>
    public int Race { get; init; }
    /// <summary>Quante volte su cento Death's Door lo lascia a un punto, se è malato (+0x6B, 0x00228F44).</summary>
    public int Doomed { get; init; }
    public static EnemySheet Read(int id, ReadOnlySpan<byte> r)
    {
        if (r.Length < 0x48) throw new ArgumentException($"Riga da {r.Length} byte: troppo corta per un nemico.");
        var stats = new int[5];
        for (int i = 0; i < 5; i++) stats[i] = GameTables.U16(r, 0x0C + i * 2);
        var resist = new Resistance[Resistance.Count];
        for (int i = 0; i < resist.Length; i++) resist[i] = Resistance.Decode(GameTables.U16(r, 0x24 + i * 2));
        var strike = new Strike(r[0x19], r[0x18] & 7, r[0x18] >> 3 & 7, r[0x1A], GameTables.U16(r, 0x1E), GameTables.U16(r, 0x20)) { Ailment = r[0x1B], AilmentChance = r[0x1C], Reach = Skill.ReachOf(r[0x17] >> 4) };
        var skills = new List<int>();
        for (int at = 0x48; at < 0x58 && at + 2 <= r.Length; at += 2) if (GameTables.U16(r, at) is var one and not 0) skills.Add(one);
        return new EnemySheet(id, r[0x02], GameTables.U16(r, 0x04), GameTables.U16(r, 0x08), stats, strike, GameTables.U16(r, 0x22), resist) { Skills = skills.ToArray(), Experience = r.Length < 0x70 ? 0 : BinaryPrimitives.ReadInt32LittleEndian(r[0x6C..]),
            Macca = r.Length < 0x7C ? 0 : BinaryPrimitives.ReadInt32LittleEndian(r[0x78..]), Drops = Dropped(r), Chief = (r[0x03] & 1) != 0,
            Doomed = r.Length > 0x6B ? r[0x6B] : 0, Listed = (r[0x16] & 1) != 0, Kin = r.Length < 0x82 ? Array.Empty<int>() : new int[] { GameTables.U16(r, 0x7C), GameTables.U16(r, 0x7E), GameTables.U16(r, 0x80) }.TakeWhile(k => k != 0).ToArray() };
    }

    private static (int Item, int Percent)[] Dropped(ReadOnlySpan<byte> r)
    {
        var all = new List<(int, int)>();
        for (int at = 0x58; at < 0x6A && at + 4 <= r.Length; at += 6) if (GameTables.U16(r, at) is var item and not 0) all.Add((item, GameTables.U16(r, at + 2)));
        return all.ToArray();
    }

    /// <summary>Quanto vale batterlo: ognuno della squadra ne prende circa un quarto.</summary>
    public int Experience { get; init; }
    /// <summary>I soldi che lascia. Nelle tabelle vere nessun nemico ne ha: si vendono gli oggetti.</summary>
    public int Macca { get; init; }
    /// <summary>È sempre lui a dare la sagoma al suo gruppo, qualunque livello abbiano gli altri.</summary>
    public bool Chief { get; init; }
    /// <summary>Se le sue affinità si possono conoscere (+0x16, bit 0). I boss restano un punto interrogativo.</summary>
    public bool Listed { get; init; }
    /// <summary>Altre forme dello stesso demone: conoscerne una basta (+0x7C, 0x0029EC6C).</summary>
    public int[] Kin { get; init; } = Array.Empty<int>();
    /// <summary>Fino a tre oggetti, ognuno con la sua probabilità.</summary>
    public (int Item, int Percent)[] Drops { get; init; } = Array.Empty<(int, int)>();

    /// <summary>Le abilità di quando è un nemico, passive comprese (0x002E1EA8): non sono sempre quelle che avrebbe con noi.</summary>
    public int[] Skills { get; init; } = Array.Empty<int>();

    public bool Plausible => Level is >= 1 and <= 99 && Hp > 0 && Stats.All(s => s <= 999) && Icons is >= 1 and <= 8 && Strike.Plausible && Resistances.All(x => x.Plausible);
}

/// <summary>Ciò che resta addosso finché non serve: gli scudi, e le cariche che moltiplicano il prossimo colpo.</summary>
[Flags]
public enum Ward { None = 0, Tetrakarn = 1, Makarakarn = 2, Tetraja = 4, Charge = 8, Concentrate = 16 }

/// <summary>Chi può colpire un'abilità, visto da chi la usa.</summary>
/// <remarks>RandomFoes: ogni colpo sceglie a caso un avversario (0x003CF914, 0x003D47A0).</remarks>
public enum Reach { OneFoe, AllFoes, OneAlly, AllAllies, Everyone, RandomFoes }

/// <summary>Che cosa migliora in un'abilità di Flynn salendo di livello: potenza, cura, probabilità dello stato, PM in meno.</summary>
public enum Upgrade { None, Power, Heal, Ailment, Mp }

/// <summary>Riga di SkillData 0 (104 byte).</summary>
/// <param name="Id">Da 1: la prima riga è l'abilità 1. Demoni e script usano questo numero.</param>
/// <param name="Name">Il nome interno, quello dei programmatori: agi, bufu, dia…</param>
/// <param name="Element">0 fisico, 1 pistola, 2 fuoco, 3 ghiaccio, 4 elettricità, 5 forza, 6 luce, 7 buio; oltre, stati e simili.</param>
public sealed record Skill(int Id, string Name, int MpCost, int Kind, Reach Reach, int Element, int Power, int Accuracy, int Ailment, int AilmentChance)
{
    public static Skill Read(int id, ReadOnlySpan<byte> r)
    {
        if (r.Length < 0x31) throw new ArgumentException($"Riga da {r.Length} byte: troppo corta per un'abilità.");
        int bits = GameTables.U16(r, 0x28) | GameTables.U16(r, 0x2A) << 16;
        var reach = ReachOf(bits >> 5 & 15);
        var skill = new Skill(id, GameTables.Text(r[..32]), r[0x22], r[0x23], reach, bits >> 12 & 31, GameTables.U16(r, 0x2C), r[0x2E], r[0x2F], r[0x30])
        {
            Letter = GameTables.U16(r, 0x24), MinHits = Math.Max(1, bits >> 17 & 15), MaxHits = Math.Max(1, bits >> 21 & 15), Critical = (int)((uint)bits >> 25), Sign = bits & 31, Aim = bits >> 5 & 15,
        };
        if (r.Length < 0x50) return skill;
        return skill with
        {
            Boosts = new int[] { (sbyte)r[0x32], (sbyte)r[0x33], (sbyte)r[0x34] },
            Whispers = (r[0x3B] & 0x80) == 0, Steps = r.Length < 0x68 ? Array.Empty<(Upgrade, int)>() : r.Slice(0x58, 16).ToArray().Chunk(2).TakeWhile(p => p[0] != 0).Select(p => ((Upgrade)p[0], (int)p[1])).ToArray(),
            Heal = GameTables.U16(r, 0x36) & 0xFFF, HealPercent = r[0x43], FixedDamage = GameTables.U16(r, 0x4C), HpPercent = r[0x49] != 0 ? 50 : r[0x47],
            Grants = r[0x23] >= 4 ? (Ward)(r[0x3B] & 31) : 0, Cures = r[0x23] == 3 ? Cure.Mask(r[0x38] & 0x7F) : 0, Whim = (bits >> 9 & 3) >= 2, Afield = r[0x23] == 3 && (bits >> 9 & 1) != 0, LeavesOne = (r[0x3A] & 0x80) != 0, SureAilment = r[0x48] != 0, Banishes = r[0x4A] != 0, Dooms = r[0x44],
            CountsGuards = r[0x4E] != 0, DrainHp = r[0x3E], DrainMp = r[0x3F], HalvesMp = (r[0x39] & 0x80) != 0, Robs = r[0x3A] & 0x7F, Tilts = new int[] { r[0x40], r[0x41], r[0x42] },
            Death = r.Length > 0x57 && r[0x57] is > 1 and < 0x16 ? r[0x57] : 0, Inverts = (r[0x35] & 1) != 0, Usable = (bits >> 9 & 3) >= 2,
            Swells = (r[0x35] & 2) != 0, Stretches = r[0x4F], Walls = r[0x46], Chatter = r[0x45], Opaque = (r[0x35] & 0xF4) != 0 || (GameTables.U16(r, 0x38) & 0x0180) != 0,
            Peaks = (r[0x39] & 0x40) != 0, Escapes = (r[0x37] & 0x10) != 0, Recalls = (r[0x35] & 8) != 0, Gambles = (r[0x35] & 0x10) != 0, Exhausts = (r[0x39] & 4) != 0, Dies = (r[0x39] & 2) != 0, Icons = r.Length > 0x56 ? r[0x56] : 0, Beams = r[0x2F] == 4,
        };
    }

    /// <summary>Come 0x003D0E18: 4 e 7 stanno con "un compagno", 6 colpisce avversari a caso, 8 con "tutti i compagni".</summary>
    internal static Reach ReachOf(int code) =>
        code switch { 0 => Reach.OneFoe, 1 => Reach.AllFoes, 6 => Reach.RandomFoes, 3 or 8 => Reach.AllAllies, 5 => Reach.Everyone, _ => Reach.OneAlly };

    /// <summary>Il posto in ordine alfabetico, passive comprese (+0x24).</summary>
    public int Letter { get; init; }

    /// <summary>Lanciata nel panico non fa niente (0x00228448): i tipi 7, 9 e 11, le mire 7 e 8, e chi dà lo Smirk.</summary>
    public bool Vain => Kind is 7 or 9 or 11 || Aim is 7 or 8 || Ailment == 4;
    /// <summary>Si sceglie uno qualunque della squadra, riserva compresa: Recarm, Samarecarm, Sabbatma e Invitation (0x0028D5C4, 0x003D0E18).</summary>
    public bool Beyond => Aim == 7;
    /// <summary>Fa entrare un demone dalla riserva: Sabbatma (124), e Invitation (125), che lo rialza se è caduto.</summary>
    public bool Summons => Kind == 7 && Beyond;
    /// <summary>Se un demone può insegnarla a Flynn (+0x38, bit 31 spento).</summary>
    public bool Whispers { get; init; }
    /// <summary>Che cosa guadagna Flynn a ogni livello dell'abilità oltre al primo (+0x58).</summary>
    public (Upgrade Kind, int By)[] Steps { get; init; } = Array.Empty<(Upgrade, int)>();
    /// <summary>Il livello più alto a cui Flynn la porta (0x0013861C).</summary>
    public int Highest => Whispers ? Steps.Length + 1 : 0;
    /// <summary>Quanto aggiunge in tutto a quel livello (0x0028412C).</summary>
    public int Bonus(int rank, Upgrade kind) => Whispers ? Steps.Take(Math.Max(0, rank - 1)).Where(s => s.Kind == kind).Sum(s => s.By) : 0;

    /// <summary>
    /// Come cade chi ne muore (+0x57, 0x003D3B70), che è anche il numero del suo modello in battle/dead_effect: 2 fuoco, 3 ghiaccio, 4 elettricità, 5 vento,
    /// 6 onnipotente, 7 luce, 8 buio, 9 botta, 10 e 11 fendenti, 12 spari, 13 e 14 altre. Zero: svanisce nero.
    /// </summary>
    public int Death { get; init; }
    /// <summary>Il segno che ha davanti nei menu (0x002AE54C).</summary>
    public int Sign { get; init; }
    /// <summary>A chi va, col numero del gioco: 4 è "se stesso", che <see cref="Reach"/> non distingue.</summary>
    public int Aim { get; init; } = 2;
    public int MinHits { get; init; } = 1;
    public int MaxHits { get; init; } = 1;
    /// <summary>Probabilità di critico, prima della Fortuna.</summary>
    public int Critical { get; init; }
    /// <summary>Quanto sposta attacco, difesa e agilità.</summary>
    /// <summary>Gradini in più o in meno, oppure un codice: vedi <see cref="Shifted"/>.</summary>
    public int[] Boosts { get; init; } = { 0, 0, 0 };
    public bool Shifts => Boosts.Any(b => b != 0);
    /// <summary>Scambia vantaggi e svantaggi (+0x35, bit 0).</summary>
    public bool Inverts { get; init; }
    /// <summary>La magia di chi la riceve cresce per tre turni (+0x35, bit 1, 0x003BFF78). È solo la 117.</summary>
    public bool Swells { get; init; }
    /// <summary>I PV massimi per questa battaglia, in percentuale (+0x4F, 0x003C0154); 0 se non li tocca.</summary>
    public int Stretches { get; init; }
    /// <summary>Alza un muro che riflette tutto tranne un elemento: quello, più uno (+0x46, 0x003C0118). Lo fanno solo i boss, 272-275.</summary>
    public int Walls { get; init; }
    /// <summary>Porta al massimo attacco, difesa e agilità di chi la usa, oltre a ciò che fa al bersaglio (+0x38, bit 0x4000, 0x003D5350). È solo la 318.</summary>
    public bool Peaks { get; init; }
    /// <summary>Si scappa, senza tirare e senza spendere icone (+0x36, bit 0x1000, 0x003D42D8). È la 137.</summary>
    public bool Escapes { get; init; }
    /// <summary>Al posto dei demoni in campo entrano i tre di livello più alto (+0x35, bit 3, 0x003D0F48). È la 127.</summary>
    public bool Recalls { get; init; }
    /// <summary>Da qui in poi un colpo mancato o annullato costa un'icona in più, a chiunque (+0x35, bit 4, 0x003C013C). È la 126.</summary>
    public bool Gambles { get; init; }
    /// <summary>Chi la usa resta a un punto (+0x38, bit 0x400, 0x003D5410). È la 123, Blood Ritual.</summary>
    public bool Exhausts { get; init; }
    /// <summary>Chi la usa muore (+0x38, bit 0x200, 0x003D54AC). È la 95, Recarmdra.</summary>
    public bool Dies { get; init; }
    /// <summary>Quante icone in più, che lampeggiano (+0x56, 0x003D4374 e 0x0026C2F4). La 321 ne dà tre.</summary>
    public int Icons { get; init; }
    /// <summary>Dà lo Smirk (+0x2F a 4). Non serve a chi ha uno stato (0x0023D9F4): è la 139.</summary>
    public bool Beams { get; init; }
    /// <summary>L'Orda discute (1) o litiga (2) invece di agire (+0x45, 0x003D454C). Solo la 144 e la 145.</summary>
    public int Chatter { get; init; }
    /// <summary>Si può scegliere in battaglia (+0x28, 0x0028D5C4).</summary>
    public bool Usable { get; init; }
    /// <summary>Ha un effetto che qui non è rifatto (0x0023D5E4): se serva o no, non si sa dire.</summary>
    public bool Opaque { get; init; }

    /// <summary>Dove va un potenziamento, da -3 a 3 (0x003BF7D0): -5 toglie i vantaggi, -6 gli svantaggi, -7 tutti e due, -9 porta al minimo.</summary>
    public static int Shifted(int now, int by) => by switch { -5 => Math.Min(now, 0), -6 => Math.Max(now, 0), -7 => 0, -9 => -3, _ => Math.Clamp(now + by, -3, 3) };
    /// <summary>PV curati; 4000 vuol dire tutti.</summary>
    public int Heal { get; init; }
    public int HealPercent { get; init; }
    /// <summary>Le protezioni e le cariche che dà a chi la riceve (+0x38, bit da 24 a 28).</summary>
    public Ward Grants { get; init; }
    /// <summary>Gli stati che toglie, un bit per ognuno (+0x38). Solo le cure.</summary>
    public int Cures { get; init; }
    /// <summary>Danno fisso, qualunque siano le statistiche.</summary>
    public int FixedDamage { get; init; }
    /// <summary>Il danno fisso vale una volta per ogni elemento che il bersaglio annulla, riflette o assorbe (+0x4E). Un'abilità sola, la 317.</summary>
    public bool CountsGuards { get; init; }
    /// <summary>Danno come percentuale dei PV che restano al bersaglio.</summary>
    public int HpPercent { get; init; }
    /// <summary>Quanti dei PV e dei PM tolti tornano a chi ha colpito, su cento (+0x3E, +0x3F). Se prosciuga solo i PM non toglie PV.</summary>
    public int DrainHp { get; init; }
    public int DrainMp { get; init; }
    public bool Drains => DrainHp != 0 || DrainMp != 0;
    /// <summary>Toglie metà dei PM che restano, e nessun PV (+0x38, bit 0x8000).</summary>
    public bool HalvesMp { get; init; }
    /// <summary>Porta via macca invece di fare danno: quanta ne lascia, su cento (+0x38, 0x7F0000). 0 se non ruba.</summary>
    public int Robs { get; init; }
    /// <summary>Quanto pesa su chi è della Legge, neutrale e del Caos, su cento (+0x40); 0 lascia com'è.</summary>
    public int[] Tilts { get; init; } = { 0, 0, 0 };
    /// <summary>Lascia il bersaglio a 1 PV.</summary>
    public bool LeavesOne { get; init; }
    /// <summary>Lo stato che ci vuole perché lasci il bersaglio a un punto; senza ne toglie uno solo (+0x44, 0x003BE40C). È la 77, Death's Door: la malattia.</summary>
    public int Dooms { get; init; }
    /// <summary>Rimanda in riserva il demone colpito, senza fargli niente (+0x4A, 0x003D4214). È la 266, di Lucifer.</summary>
    public bool Banishes { get; init; }
    /// <summary>Si usa anche dal menu, fuori dalla battaglia (0x00298AE4: una cura, con 1 o 3 nei bit 9 e 10).</summary>
    public bool Afield { get; init; }
    /// <summary>Chi è nel panico può lanciarla a caso (0x003CF4E4).</summary>
    public bool Whim { get; init; }
    /// <summary>Lo stato alterato riesce sempre, senza tiri (+0x48).</summary>
    public bool SureAilment { get; init; }

    /// <summary>La precisione supera 100 (le magie hanno 120 e 200); 254 e 255 sono probabilità speciali.</summary>
    public bool Plausible => Kind <= 15 && Accuracy <= 200 && AilmentChance is <= 100 or >= 254;
}
