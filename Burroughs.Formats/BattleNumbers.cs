using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>Quanto pesa la difficoltà scelta (0x0023EBF0). Nove numeri nel gioco: qui quelli di cui si sa l'uso.</summary>
/// <param name="ToEnemies">Moltiplica i danni ai nemici.</param>
/// <param name="AllyAccuracy">Moltiplica la probabilità di colpire di chi non è nemico.</param>
/// <param name="ToAllies">Moltiplica i danni alla squadra.</param>
/// <param name="AilmentsToAllies">Moltiplica la probabilità che la squadra prenda uno stato alterato.</param>
/// <param name="AllySmirk">Moltiplica la probabilità di Smirk di protagonista e demoni.</param>
/// <param name="EnemySmirk">Lo stesso per i nemici.</param>
/// <param name="Opening">Moltiplica la probabilità che la battaglia la cominci la squadra.</param>
public sealed record Difficulty(float ToEnemies, float AllyAccuracy, float ToAllies, float AilmentsToAllies, float AllySmirk, float EnemySmirk, float Opening = 1);

/// <summary>
/// I numeri della battaglia che non stanno in nessuna tabella ma nel programma. La sonda li legge dall'eseguibile di chi
/// ha il gioco e li scrive accanto alle altre tabelle; senza, si usano delle stime.
/// </summary>
/// <param name="Power">Moltiplicatore di attacco e difesa per i potenziamenti da −3 a 3 (0x00439A94).</param>
/// <param name="Agility">Lo stesso per colpire e schivare (0x00439AB0).</param>
/// <param name="Estimated">Vero se i numeri non sono quelli del gioco.</param>
public sealed record BattleNumbers(float[] Power, float[] Agility, Difficulty[] Difficulties, bool Estimated)
{
    private const uint LoadedAt = 0x00100000, PowerAt = 0x00439A94, AgilityAt = 0x00439AB0, DifficultyAt = 0x00439AE8;
    private const int DifficultyFloats = 9;

    /// <summary>
    /// Stime nostre. Di vero c'è solo l'1,6 in cima, scritto nella documentazione pubblica del codice.
    /// </summary>
    public static readonly BattleNumbers Guess = new(
        new[] { 1 / 1.6f, 1 / 1.4f, 1 / 1.2f, 1, 1.2f, 1.4f, 1.6f }, new[] { 1 / 1.3f, 1 / 1.2f, 1 / 1.1f, 1, 1.1f, 1.2f, 1.3f },
        new[] { new Difficulty(1, 1, 1, 1, 1, 1) }, true);

    /// <returns>I numeri, o null se a quegli indirizzi c'è altro: succede con una versione del gioco diversa dalla USA 1.0.</returns>
    public static BattleNumbers? Read(ReadOnlySpan<byte> code)
    {
        if (code.Length < DifficultyAt - LoadedAt + DifficultyFloats * 4) return null;
        float[] power = Floats(code, PowerAt, 7), agility = Floats(code, AgilityAt, 7);
        if (!Ladder(power) || !Ladder(agility)) return null;
        var levels = new System.Collections.Generic.List<Difficulty>();
        for (uint at = DifficultyAt; levels.Count < 4 && at - LoadedAt + DifficultyFloats * 4 <= code.Length; at += DifficultyFloats * 4)
        {
            var f = Floats(code, at, DifficultyFloats);
            if (!f.All(x => x is >= 0.05f and <= 10)) break;
            levels.Add(new Difficulty(f[0], f[1], f[2], f[3], f[5], f[6], f[7]));
        }
        return levels.Count == 0 ? null : new BattleNumbers(power, agility, levels.ToArray(), false);
    }

    /// <summary>Cresce sempre e in mezzo, senza potenziamenti, vale 1.</summary>
    private static bool Ladder(float[] f) => f[3] == 1 && f.All(x => x is > 0 and < 10) && f.Zip(f.Skip(1)).All(p => p.First < p.Second);

    private static float[] Floats(ReadOnlySpan<byte> code, uint address, int count)
    {
        var to = new float[count];
        for (int i = 0; i < count; i++) to[i] = BinaryPrimitives.ReadSingleLittleEndian(code[((int)(address - LoadedAt) + i * 4)..]);
        return to;
    }

    public void Save(TextWriter to)
    {
        void Line(string name, params float[] values) => to.WriteLine(name + " " + string.Join(" ", values.Select(v => v.ToString("R", CultureInfo.InvariantCulture))));
        Line("potenza", Power);
        Line("agilita", Agility);
        foreach (var d in Difficulties) Line("difficolta", d.ToEnemies, d.AllyAccuracy, d.ToAllies, d.AilmentsToAllies, d.AllySmirk, d.EnemySmirk, d.Opening);
    }

    public static BattleNumbers Load(TextReader from)
    {
        float[] power = Array.Empty<float>(), agility = Array.Empty<float>();
        var levels = new System.Collections.Generic.List<Difficulty>();
        while (from.ReadLine() is { } line)
        {
            var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length < 2) continue;
            var v = words.Skip(1).Select(w => float.Parse(w, CultureInfo.InvariantCulture)).ToArray();
            if (words[0] == "potenza") power = v;
            else if (words[0] == "agilita") agility = v;
            else if (words[0] == "difficolta" && v.Length is 6 or 7) levels.Add(new Difficulty(v[0], v[1], v[2], v[3], v[4], v[5], v.Length > 6 ? v[6] : 1)); // sei: i file scritti prima
        }
        if (power.Length != 7 || agility.Length != 7 || levels.Count == 0) throw new InvalidDataException("numeri della battaglia incompleti.");
        return new BattleNumbers(power, agility, levels.ToArray(), false);
    }
}
