using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Field;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>Vapore, nebbia, mosche e falene posati sulle mappe: vedi <see cref="Plume"/>. Un quadrato rivolto a chi guarda per ogni particella.</summary>
public partial class Field
{
    private readonly List<(Plume Plume, ImmediateMesh Mesh)> _plumes = new();

    /// <summary>
    /// Il gioco posa questi effetti dopo filtro e bagliore: in Pocky hanno il colore scritto nel file (misurato, mappa 6 zona 5: 204, 187, 156 contro 210, 190, 160). Da noi filtro e
    /// bagliore vengono per ultimi: si parte dal colore che, passato di lì, dà quello. Il nero sotto un filtro che aggiunge luce non si può avere: le mosche restano un po' più chiare.
    /// </summary>
    internal const string Puff = @"shader_type spatial;
render_mode unshaded, BLEND, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
uniform sampler2D picture : filter_linear, repeat_disable;
uniform sampler2D veil : filter_linear, repeat_disable;
uniform int veil_blend = -1;
uniform float veil_shown;
uniform vec4 glow;
void fragment() {
  vec4 own = COLOR * texture(picture, UV);
  vec3 more = vec3(0.0), keeps = vec3(1.0);
  if (veil_blend >= 0) {
    vec3 v = textureLod(veil, SCREEN_UV * vec2(400.0, 240.0) / vec2(512.0, 256.0), 0.0).rgb * veil_shown;
    if (veil_blend == 0) keeps = vec3(1.0 - veil_shown);
    more = veil_blend == 2 ? -v : v;
  }
  vec3 c = LIGHT_ONLY ? own.rgb : clamp((own.rgb + vec3(3.5, 1.5, 3.5) / 255.0 - more) / max(keeps + glow.rgb * glow.a, 0.01), 0.0, 1.0);
  ALBEDO = OUTPUT_IS_SRGB ? c : mix(pow((c + 0.055) / 1.055, vec3(2.4)), c / 12.92, lessThan(c, vec3(0.04045)));
  ALPHA = own.a;
}";

    private ShaderMaterial Puffs(Texture2D picture, bool glows)
    {
        // Chi si somma ha solo da essere moltiplicato meno, ma il filtro aggiunto l'ha già il fondo.
        var made = new ShaderMaterial { Shader = new Shader { Code = Puff.Replace("BLEND", glows ? "blend_add" : "blend_mix").Replace("LIGHT_ONLY", glows ? "true" : "false") } };
        made.SetShaderParameter("picture", picture);
        _glow.Lend(made);
        return made;
    }

    private void Smoulder(string folder)
    {
        _plumes.Clear();
        string table = Path.Combine(folder, "MapObjTable.tbb"), effects = Path.Combine(folder, "effetti");
        if (_maze != null || Wide || !GameFiles.Exists(table)) return;
        var here = PlumeSpot.ReadAll(TbcrFile.Parse(GameFiles.ReadAllBytes(table))).Where(s => s.Map == _map && s.Part == _zone).Take(PlumeSpot.Most).ToArray();
        if (here.Length == 0) return;
        if (!Directory.Exists(effects)) { GD.Print("the effects placed on the map are missing: run the probe again, --solo luoghi"); return; }
        var dice = new System.Random((int)Viewer.Luck);
        foreach (var spot in here)
        {
            string file = Path.Combine(effects, spot.Name + ".epl");
            if (!GameFiles.Exists(file) || PlumeSheet.Read(GameFiles.ReadAllBytes(file)) is not { } sheet) continue;
            var picture = Image.LoadFromFile(GameFiles.At(Path.Combine(effects, $"be_{sheet.Picture + 1:0000}.png")));
            var mesh = new ImmediateMesh();
            _things.AddChild(new MeshInstance3D
            {
                Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = 1000,
                MaterialOverride = Puffs(ImageTexture.CreateFromImage(picture), sheet.Glows),
            });
            _plumes.Add((new Plume(sheet, spot.At, dice.NextSingle), mesh));
        }
    }

    private void Smoke() { foreach (var (plume, _) in _plumes) plume.Step(); }

    /// <summary>I quadrati si voltano con la telecamera, che si muove più spesso delle particelle.</summary>
    private void Billow()
    {
        if (_plumes.Count == 0 || Viewer.Blind) return;
        foreach (var (plume, mesh) in _plumes)
        {
            mesh.ClearSurfaces();
            if (plume.Seen.Count == 0) continue;
            mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
            foreach (var m in plume.Seen) Billow(mesh, _camera, m);
            mesh.SurfaceEnd();
        }
    }

    /// <summary>Un quadrato rivolto a chi guarda.</summary>
    internal static void Billow(ImmediateMesh mesh, Camera3D camera, in Mote m)
    {
        var basis = camera.GlobalBasis;
        var (across, along) = (basis.X.Rotated(basis.Z, -m.Angle) * m.Size / 2, basis.Y.Rotated(basis.Z, -m.Angle) * m.Size / 2); // girano in senso orario (ridisegnate in Pocky)
        var at = To(m.At);
        mesh.SurfaceSetColor(Color.Color8(m.R, m.G, m.B, m.A));
        void Corner(int x, int y) { mesh.SurfaceSetUV(new Vector2((x + 1) / 2f, (1 - y) / 2f)); mesh.SurfaceAddVertex(at + across * x + along * y); }
        Corner(-1, -1); Corner(1, -1); Corner(1, 1);
        Corner(-1, -1); Corner(1, 1); Corner(-1, 1);
    }
}
