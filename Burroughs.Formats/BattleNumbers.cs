using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// The weight of the chosen difficulty (0x0023EBF0). The game has nine numbers: these are the ones whose use is known.
/// </summary>
/// <param name="ToEnemies">Multiplies damage to enemies.</param>
/// <param name="AllyAccuracy">Multiplies the hit chance of non-enemies.</param>
/// <param name="ToAllies">Multiplies damage to the party.</param>
/// <param name="AilmentsToAllies">Multiplies the chance that the party gets an ailment.</param>
/// <param name="AllySmirk">Multiplies the Smirk chance of protagonist and demons.</param>
/// <param name="EnemySmirk">The same for enemies.</param>
/// <param name="Opening">Multiplies the chance that the party goes first.</param>
public sealed record Difficulty(float ToEnemies, float AllyAccuracy, float ToAllies, float AilmentsToAllies, float AllySmirk, float EnemySmirk, float Opening = 1);

/// <summary>
/// Battle numbers that are in the program and in no table. The converter reads them from the user's own executable and writes them next to the other tables; without them, estimates
/// are used.
/// </summary>
/// <param name="Power">Multiplier of attack and defense for buffs from −3 to 3 (0x00439A94).</param>
/// <param name="Agility">The same for hitting and dodging (0x00439AB0).</param>
/// <param name="Estimated">True if the numbers are not the game's.</param>
public sealed record BattleNumbers(float[] Power, float[] Agility, Difficulty[] Difficulties, bool Estimated)
{
    private const uint LoadedAt = 0x00100000, PowerAt = 0x00439A94, AgilityAt = 0x00439AB0, DifficultyAt = 0x00439AE8;
    private const int DifficultyFloats = 9;

    /// <summary> Our estimates. Only the 1.6 at the top is known, from public documentation. </summary>
    public static readonly BattleNumbers Guess = new(
        new[] { 1 / 1.6f, 1 / 1.4f, 1 / 1.2f, 1, 1.2f, 1.4f, 1.6f }, new[] { 1 / 1.3f, 1 / 1.2f, 1 / 1.1f, 1, 1.1f, 1.2f, 1.3f },
        new[] { new Difficulty(1, 1, 1, 1, 1, 1) }, true);

    /// <returns>The numbers, or null if those addresses hold something else, as in a version other than USA 1.0.</returns>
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
        if (power.Length != 7 || agility.Length != 7 || levels.Count == 0) throw new InvalidDataException("incomplete battle numbers.");
        return new BattleNumbers(power, agility, levels.ToArray(), false);
    }
}
