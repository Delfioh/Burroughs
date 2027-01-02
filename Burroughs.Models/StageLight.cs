using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;
using SPICA.Formats.CtrH3D;
using SPICA.Formats.CtrH3D.Light;

namespace Burroughs.Models;

/// <summary>
/// The lights of a battle background (battle/battle_map/eNNN_MM.bcenv). The file has five in two groups: the first, "Player", is for 3D characters; the game turns
/// the second on over the whole background (0x00340790), that is: Light_Bg1, a single light on vertices, far away or a point, with its ambient, which can have
/// negative colors; Light_Bg2, a per-pixel light, almost always off; Light_EFT, the ambient, 128: exactly the half that the stages' signed addition removes. Where
/// the ambient is missing (the map, the title) the sum of those of the three "Player" lights holds, which always goes over full: read in the file, and measured on
/// the crystals of Naraku. Checked on the commands sent to the GPU: ambient 128 for every material, and the direction arrives with its sign changed.
/// </summary>
/// <param name="Sun">Towards where the light is; if the fourth number is 1, the point where it is.</param>
public sealed record StageLight(Vector4 Sun, Vector3 SunAmbient, Vector3 SunDiffuse, Vector3 FillDirection, Vector3 FillDiffuse, Vector3 Ambient)
{
    /// <summary>
    /// How much the second and the third light of the figures count (Light_Player2 and 3), 256 values. In the file they are spotlights, but materials do not look
    /// at the spot's angle: they look at the normal against the half-way between light and eye, as for the reflection. Null in battle.
    /// </summary>
    public float[]? Spot { get; init; }

    /// <summary>
    /// The three "Player" lights as they are in the file, for the figures of scenes that the game does not retouch (the title). On foot the zone's table rewrites
    /// them, and here they stay null.
    /// </summary>
    public (Vector4 At, Vector3 Diffuse, Vector3 Gloss, float Sheen)[]? Lamps { get; init; }

    /// <summary>
    /// Where the third "Player" light is missing (the desert of the dream) the game, on foot, looks for it by name all the same and finds Light_Bg2: the floor's
    /// per-pixel light becomes the one that follows the camera, with the colors of <see cref="Burroughs.Formats"/>.FieldLook.Fill, and figures are left with two.
    /// Measured on the GPU's registers.
    /// </summary>
    public bool Lent { get; init; }

    /// <summary>How much the background's second light brightens by itself, even where it does not reach: only maps have it.</summary>
    public Vector3 FillAmbient { get; init; }

    /// <summary>
    /// The ambient of the second group's materials only (LightSetIndex 1), in scenes that mix the two: in the fusion rite Mido and the demons are in the first, the
    /// room in the second. Zero, measured: in the original the lines of the room have only their emission, (16,125,248), and Light_Bg3 reaches Mido, contrary to
    /// how the file puts lights in groups. The function that assigns them here was not found (0x00340790 is the battle's, 0x0026385C the terminal's). Null if the
    /// loader does not separate them.
    /// </summary>
    public Vector3? Around { get; init; }

    /// <param name="figures">The three "Player" lights are needed too.</param> <param name="split">The loader keeps the two groups separate, material by material:
    /// see <see cref="Around"/>.</param>
    public static StageLight? Read(H3D environment, bool figures = false, bool split = false)
    {
        H3DLight? Named(string name) => environment.Lights.FirstOrDefault(l => l.Name == name && l.IsEnabled);
        var bright = Named("Light_Bg1");
        if (bright?.Content is not H3DVertexLight sun) return null;
        var all = Named("Light_EFT")?.Content as H3DAmbientLight;
        // In the second group of the terminal and of six maps there is also an ambient of its own, which is added: in the terminal it is 0.3, the same that the
        // program rewrites (0x0026385C).
        Vector3? around = Named("Light_Bg3")?.Content is H3DAmbientLight own ? Rgb(own.Color.ToVector4()) : null;
        var players = Enumerable.Range(1, 3).Select(i => Named($"Light_Player{i}")).Where(l => l?.Content is H3DFragmentLight).Select(l => (Light: l!, Color: (H3DFragmentLight)l!.Content)).ToArray();
        var fill = Named("Light_Bg2")?.Content as H3DFragmentLight;
        // None of the 73 files turns on attenuation or uses spotlights. SPICA copies the CGFX's kind (0 far away, 1 point) over that of the H3D, which counts from
        // 1: so a point arrives with the name "VertexDir".
        var at = bright.Type == H3DLightType.VertexDir ? new Vector4(bright.TransformTranslation, 1) : new Vector4(-sun.Direction, 0);
        return new StageLight(at, Rgb(sun.AmbientColor), Rgb(sun.DiffuseColor),
            fill == null ? Vector3.UnitY : -fill.Direction, fill == null ? default : Rgb(fill.AmbientColor.ToVector4() + fill.DiffuseColor.ToVector4()),
            all != null ? Rgb(all.Color.ToVector4()) : players.Length == 0 ? Vector3.One : players.Aggregate(around ?? default, (sum, p) => sum + Rgb(p.Color.AmbientColor.ToVector4())))
        {
            Around = split ? Vector3.Zero : null,
            Lent = all == null && players.Length == 2 && fill != null,
            FillAmbient = fill == null ? default : Rgb(fill.AmbientColor.ToVector4()),
            Spot = Curve(Named("Light_Player2")?.Content as H3DFragmentLight),
            // The first is far away and its direction counts; the other two are at a point. Where one is off (the terminal, the rite, the ocean) it stays black in
            // its place.
            Lamps = !figures || players.Length == 0 ? null : Enumerable.Range(1, 3).Select(i => Named($"Light_Player{i}") is { Content: H3DFragmentLight p } l
                ? (i == 1 ? new Vector4(-p.Direction, 0) : new Vector4(l.TransformTranslation, 1), Rgb(p.DiffuseColor.ToVector4()), Rgb(p.Specular0Color.ToVector4()), p.Specular1Color.R / 255f)
                : (Vector4.UnitY, default, default, 0f)).ToArray(),
        };

        // SPICA swaps the two names: that of the table is in the sampler's field, and vice versa.
        float[]? Curve(H3DFragmentLight? lamp) => string.IsNullOrEmpty(lamp?.AngleLUTTableName) ? null : environment.LUTs.SelectMany(l => l.Samplers)
            .FirstOrDefault(s => s.Name == lamp.AngleLUTTableName || s.Name == lamp.AngleLUTSamplerName)?.Table;
    }

    private static Vector3 Rgb(Vector4 v) => new(v.X, v.Y, v.Z);

    public JsonObject ToJson()
    {
        static JsonArray Row(Vector3 v) => new(v.X, v.Y, v.Z);
        var to = new JsonObject
        {
            ["sun"] = new JsonArray(Sun.X, Sun.Y, Sun.Z, Sun.W), ["sun_ambient"] = Row(SunAmbient), ["sun_diffuse"] = Row(SunDiffuse),
            ["fill_direction"] = Row(FillDirection), ["fill_diffuse"] = Row(FillDiffuse), ["ambient"] = Row(Ambient),
        };
        if (Lent) (to["lent"], to["fill_ambient"]) = (true, Row(FillAmbient));
        if (Spot != null) to["lamp_spot"] = new JsonArray(Spot.Select(v => (JsonNode)MathF.Round(v, 4)!).ToArray());
        if (Lamps != null)
        {
            to["lamp_at"] = new JsonArray(Lamps.Select(l => (JsonNode)new JsonArray(l.At.X, l.At.Y, l.At.Z, l.At.W)).ToArray());
            to["lamp_diffuse"] = new JsonArray(Lamps.Select(l => (JsonNode)Row(l.Diffuse)).ToArray());
            to["lamp_gloss"] = new JsonArray(Lamps.Select(l => (JsonNode)Row(l.Gloss)).ToArray());
            to["lamp_sheen"] = new JsonArray(Lamps.Select(l => (JsonNode)l.Sheen!).ToArray());
        }
        return to;
    }
}
