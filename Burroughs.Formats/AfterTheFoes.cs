using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// Che cosa resta com'era ai pezzi trasparenti di un fondale di battaglia. Il gioco stende prima ciò che è pieno, poi i mostri, poi ciò che
/// è trasparente. Per i mostri spegne la nebbia (registro 0xE0 della GPU) e lascia vedere il retro delle facce (0x40), e non se lo segna:
/// chi viene dopo crede che i registri siano ancora i suoi e non li riscrive, finché un pezzo diverso non rimette in pari i conti.
/// Chi venga prima dipende dalla distanza: gli elenchi sono letti nei comandi mandati alla GPU, un fondale alla volta.
/// </summary>
public static class AfterTheFoes
{
    private static readonly (string Places, string Materials)[] Fogless =
    {
        ("b001_03", "dirt01 eff03 mado01 obj01"),
        ("b001_07 b001_11", "fiber"),
        ("b001_08 b001_09 b001_10 b004_05 b005_31 b005_40", "fen01 mado01"),
        ("b002_08 b005_14", "enkei04"),
        ("b002_10", "eff01 eff02 enkei01 enkei04 sky01 sky01_f tex02"),
        ("b003_04", "glow scribbling"),
        ("b003_12", "eff01 glow mado01"),
        ("b003_20", "feeler fiber kumo"),
        ("b003_23", "eff01 eff02 glow grass mado01"),
        ("b005_01", "fire fire2 glow"),
        ("b005_04", "eff01 eff02"),
        ("b005_15", "candle floor01 glow"),
        ("b005_19", "dust01 eff02 eff04 mado01"),
        ("b005_23 b005_24 b005_25 b005_26 b005_38", "blo1 dust01 mado01"),
        ("b005_35 b005_36", "enkei01"),
        ("b005_37", "sky01 sky01_l sky02 sky03"),
        ("b005_39", "eff"),
    };

    /// <summary>I pochi a cui il gioco nasconde davvero il retro, come chiede il file. Agli altri no.</summary>
    private static readonly (string Places, string Materials)[] Backless =
    {
        ("b001_01", "room01"),
        ("b001_03", "dirt01 obj01"),
        ("b003_12", "glow mado01"),
        ("b003_23", "eff01 eff02 glow grass mado01"),
        ("b004_06", "mado01 road04 road05"),
        ("b005_02", "road04"),
        ("b005_04", "eff02"),
        ("b005_12", "mado02 mado03"),
        ("b005_19", "eff02 mado01"),
    };

    /// <summary>
    /// Chi si tiene le due luci dei mostri (registri 0x1C0, 0x1C2 e 0x143 della GPU) al posto della luce neutra che chiede: le sole parti ambiente sommano a più di uno,
    /// quindi è luce piena. Letti nei comandi mandati alla GPU. Restano fuori quelli per cui la lettura dava due valori diversi.
    /// </summary>
    private static readonly (string Places, string Materials)[] Foelit =
    {
        ("b005_05 b005_39", "eff"),
        ("b005_07", "glow"),
        ("b005_37", "sky01 sky01_l sky02 sky03"),
    };

    /// <summary>I materiali trasparenti rischiarati dalle luci dei mostri.</summary>
    public static IReadOnlyList<string> Lit(string backdrop) => Find(Foelit, backdrop);

    /// <summary>I materiali che la nebbia non tocca benché la chiedano.</summary>
    public static IReadOnlyList<string> Clear(string backdrop) => Find(Fogless, backdrop);

    /// <summary>I materiali trasparenti che si vedono da una parte sola.</summary>
    public static IReadOnlyList<string> OneSided(string backdrop) => Find(Backless, backdrop);

    private static string[] Find((string Places, string Materials)[] table, string backdrop) =>
        table.Where(t => t.Places.Split(' ').Contains(backdrop)).SelectMany(t => t.Materials.Split(' ')).ToArray();
}
