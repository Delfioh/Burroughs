using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;
using SPICA.Formats.CtrH3D;
using SPICA.Formats.CtrH3D.Light;

namespace Burroughs.Models;

/// <summary>
/// Le luci di un fondale di battaglia (battle/battle_map/eNNN_MM.bcenv). Il file ne ha cinque in due gruppi: il primo,
/// "Player", è per i personaggi in 3D; il gioco accende il secondo su tutto il fondale (0x00340790), cioè:
///   Light_Bg1  una sola luce sui vertici, lontana o puntiforme, con il suo ambiente: può avere colori negativi
///   Light_Bg2  una luce per pixel, quasi sempre spenta
///   Light_EFT  l'ambiente, 128: esattamente il mezzo che la somma con segno degli stadi toglie
/// Dove l'ambiente manca (la mappa, il titolo) vale la somma di quelli delle tre luci "Player", che supera sempre il pieno: letto nel
/// file, e misurato sui cristalli di Naraku.
/// Verificato sui comandi mandati alla GPU: ambiente 128 per ogni materiale, e la direzione arriva cambiata di segno.
/// </summary>
/// <param name="Sun">Verso dove sta la luce; se il quarto numero è 1, il punto in cui sta.</param>
public sealed record StageLight(Vector4 Sun, Vector3 SunAmbient, Vector3 SunDiffuse, Vector3 FillDirection, Vector3 FillDiffuse, Vector3 Ambient)
{
    /// <summary>
    /// Quanto contano la seconda e la terza luce delle figure (Light_Player2 e 3), 256 valori. Nel file sono faretti, ma i materiali non
    /// guardano l'angolo del faretto: guardano la normale contro il mezzo fra luce e occhio, come per il riflesso. Null in battaglia.
    /// </summary>
    public float[]? Spot { get; init; }

    /// <summary>
    /// Le tre luci "Player" come stanno nel file, per le figure delle scene che il gioco non ritocca (il titolo). A piedi le riscrive la
    /// tabella della zona, e qui restano null.
    /// </summary>
    public (Vector4 At, Vector3 Diffuse, Vector3 Gloss, float Sheen)[]? Lamps { get; init; }

    /// <summary>
    /// Dove manca la terza luce "Player" (il deserto del sogno) il gioco, a piedi, la cerca lo stesso per nome e trova Light_Bg2: la
    /// luce per pixel del pavimento diventa quella che segue la telecamera, con i colori di <see cref="Burroughs.Formats"/>.FieldLook.Fill, e
    /// alle figure ne restano due. Misurato sui registri della GPU.
    /// </summary>
    public bool Lent { get; init; }

    /// <summary>Quanto la seconda luce del fondale schiarisce da sola, anche dove non arriva: ce l'hanno solo le mappe.</summary>
    public Vector3 FillAmbient { get; init; }

    /// <summary>
    /// L'ambiente dei soli materiali del secondo gruppo (LightSetIndex 1), nelle scene che mescolano i due: nel rito della fusione Mido e i demoni
    /// sono nel primo, la sala nel secondo. Zero, misurato: in Pocky le linee della sala hanno solo la loro emissione, (16,125,248), e Light_Bg3 arriva a Mido,
    /// al contrario di come il file mette le luci nei gruppi. La funzione che le assegna qui non l'ho trovata (0x00340790 è della battaglia, 0x0026385C del
    /// terminale). Null se chi carica non li separa.
    /// </summary>
    public Vector3? Around { get; init; }

    /// <param name="figures">Servono anche le tre luci "Player".</param>
    /// <param name="split">Chi carica tiene separati i due gruppi, materiale per materiale: vedi <see cref="Around"/>.</param>
    public static StageLight? Read(H3D environment, bool figures = false, bool split = false)
    {
        H3DLight? Named(string name) => environment.Lights.FirstOrDefault(l => l.Name == name && l.IsEnabled);
        var bright = Named("Light_Bg1");
        if (bright?.Content is not H3DVertexLight sun) return null;
        var all = Named("Light_EFT")?.Content as H3DAmbientLight;
        // Nel secondo gruppo del terminale e di sei mappe c'è anche un ambiente suo, che si somma: nel terminale è 0,3, lo stesso che il programma riscrive (0x0026385C).
        Vector3? around = Named("Light_Bg3")?.Content is H3DAmbientLight own ? Rgb(own.Color.ToVector4()) : null;
        var players = Enumerable.Range(1, 3).Select(i => Named($"Light_Player{i}")).Where(l => l?.Content is H3DFragmentLight).Select(l => (Light: l!, Color: (H3DFragmentLight)l!.Content)).ToArray();
        var fill = Named("Light_Bg2")?.Content as H3DFragmentLight;
        // Nessuno dei 73 file accende l'attenuazione né usa faretti. SPICA copia il tipo del CGFX (0 lontana, 1 punto) sopra
        // quello dell'H3D, che conta da 1: un punto arriva quindi con il nome di "VertexDir".
        var at = bright.Type == H3DLightType.VertexDir ? new Vector4(bright.TransformTranslation, 1) : new Vector4(-sun.Direction, 0);
        return new StageLight(at, Rgb(sun.AmbientColor), Rgb(sun.DiffuseColor),
            fill == null ? Vector3.UnitY : -fill.Direction, fill == null ? default : Rgb(fill.AmbientColor.ToVector4() + fill.DiffuseColor.ToVector4()),
            all != null ? Rgb(all.Color.ToVector4()) : players.Length == 0 ? Vector3.One : players.Aggregate(around ?? default, (sum, p) => sum + Rgb(p.Color.AmbientColor.ToVector4())))
        {
            Around = split ? Vector3.Zero : null,
            Lent = all == null && players.Length == 2 && fill != null,
            FillAmbient = fill == null ? default : Rgb(fill.AmbientColor.ToVector4()),
            Spot = Curve(Named("Light_Player2")?.Content as H3DFragmentLight),
            // La prima è lontana e conta la direzione; le altre due stanno in un punto.
            // Dove una è spenta (il terminale, il rito, l'oceano) resta nera al suo posto.
            Lamps = !figures || players.Length == 0 ? null : Enumerable.Range(1, 3).Select(i => Named($"Light_Player{i}") is { Content: H3DFragmentLight p } l
                ? (i == 1 ? new Vector4(-p.Direction, 0) : new Vector4(l.TransformTranslation, 1), Rgb(p.DiffuseColor.ToVector4()), Rgb(p.Specular0Color.ToVector4()), p.Specular1Color.R / 255f)
                : (Vector4.UnitY, default, default, 0f)).ToArray(),
        };

        // SPICA scambia i due nomi: quello della tabella è nel campo del campione, e viceversa.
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
