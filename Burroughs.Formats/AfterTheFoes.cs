using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// What stays as it was for the transparent parts of a battle background. The game draws what is solid first, then the enemies, then what is transparent. For the
/// enemies it turns fog off (GPU register 0xE0) and shows back faces (0x40), and does not record it: whatever comes next believes the registers are still its own
/// and does not write them again, until a different part sets them straight. Which part comes first depends on distance, so these lists were read from the commands
/// sent to the GPU, one background at a time.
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

    /// <summary>The few whose back faces the game really hides, as the file asks. The others are not hidden.</summary>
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
    /// The parts that keep the enemies' two lights (GPU registers 0x1C0, 0x1C2 and 0x143) instead of the neutral light that they ask for: the ambient terms alone add up to more than
    /// one, so it is full light. Read from the commands sent to the GPU. Those for which two different values were read are left out.
    /// </summary>
    private static readonly (string Places, string Materials)[] Foelit =
    {
        ("b005_05 b005_39", "eff"),
        ("b005_07", "glow"),
        ("b005_37", "sky01 sky01_l sky02 sky03"),
    };

    /// <summary>I materiali trasparenti rischiarati dalle luci dei mostri.</summary>
    public static IReadOnlyList<string> Lit(string backdrop) => Find(Foelit, backdrop);

    /// <summary>The materials that fog does not touch although they ask for it.</summary>
    public static IReadOnlyList<string> Clear(string backdrop) => Find(Fogless, backdrop);

    /// <summary>The transparent materials that are seen from one side only.</summary>
    public static IReadOnlyList<string> OneSided(string backdrop) => Find(Backless, backdrop);

    private static string[] Find((string Places, string Materials)[] table, string backdrop) =>
        table.Where(t => t.Places.Split(' ').Contains(backdrop)).SelectMany(t => t.Materials.Split(' ')).ToArray();
}
