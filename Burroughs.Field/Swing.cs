using System.Collections.Generic;

namespace Burroughs.Field;

/// <summary>
/// Come si mena un'arma sulla mappa (0x002C8C90). Sono quattro: spada, lama di energia, lancia e mazza, e quale lo dice l'arma che Flynn porta
/// (MapSystemTable, tabella 0; 0x0020D9AC). Cambiano il gesto, di quanto si va avanti, quando si taglia e che cosa si sente.
/// </summary>
/// <param name="Clip">L'animazione di Flynn.</param>
/// <param name="Lunge">Di quanto il colpo spinge avanti, passo per passo (0x004045AC e seguenti, una tabella per arma).</param>
/// <param name="Again">Da quando ripremendo parte il colpo dopo.</param>
/// <param name="Sound">Il fischio dell'arma, al terzo passo.</param>
/// <param name="Voice">La prima delle tre voci, e quanti passi prima del fischio.</param>
/// <param name="Shakes">Quanto trema la terra al sesto passo; zero se non trema.</param>
public sealed record Swing(int Clip, float[] Lunge, int CutFrom, int CutTo, int Again, int Sound, int Voice, int Early, (int Steps, int By) Shakes)
{
    /// <summary>Uguale per tutte: da quando ci si può muovere, e quando il gesto è finito.</summary>
    public const int Recovers = 17, Lasts = 27;

    public static readonly IReadOnlyList<Swing> All = new Swing[]
    {
        new(4, new float[] { 0, 0, 7, 8, 9, 10, 10, 5, 2 }, 8, 11, 24, 0x1F0, 0x22C, 0, (4, 8)), // misurato in Pocky
        new(22, new float[] { 0, 0, 6, 6, 6, 8, 10, 5, 5 }, 6, 9, 21, 0x1F1, 0x22F, 0, default),
        new(23, new float[] { 0, 0, 8, 13, 14, 13, 12, 11, 10, 9, 8, 7, 5, 2 }, 9, 14, 26, 0x1F2, 0x232, 1, default),
        new(24, new float[] { 0 }, 8, 12, 26, 0x1F3, 0x235, 1, (6, 20)),
    };
}
