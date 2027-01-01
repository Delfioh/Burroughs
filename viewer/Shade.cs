using System.Collections.Generic;
using System.Linq;
using Godot;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// L'ombra di Flynn e dei passanti, fatta come sul 3DS: una fotografia dall'alto, dalla parte della luce, della loro sagoma. I numeri sono quelli della matrice e dei registri mandati
/// alla GPU; lo shader che la legge è <see cref="Burroughs.Models.StageShader"/>.
/// </summary>
public partial class Shade : SubViewport
{
    private const int Layer = 20;

    private readonly Camera3D _light = new() { Projection = Camera3D.ProjectionType.Orthogonal, Size = FieldLook.ShadeSize, Near = 1, Far = 10000, CullMask = 1u << Layer - 1 };
    private readonly ShaderMaterial _outline = new()
    {
        Shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, cull_disabled;
                void fragment() { ALBEDO = vec3(1.0); }
                """,
        },
    };
    /// <summary>Un pezzo che non fa ombra, in un modello dove altri la fanno: gli aloni di una figura luminosa.</summary>
    private static readonly ShaderMaterial Nothing = new() { Shader = new Shader { Code = "shader_type spatial;\nrender_mode unshaded;\nvoid fragment() { discard; }" } };
    private readonly Dictionary<ulong, ShaderMaterial[]> _dark = new();
    private Vector3 _to;

    public Shade()
    {
        Size = new Vector2I(256, 256);
        RenderTargetUpdateMode = UpdateMode.Always;
        AddChild(_light);
    }

    /// <summary>La telecamera del gioco non deve vedere le copie che fanno ombra.</summary>
    public static void Hide(Camera3D from) => from.CullMask &= ~(1u << Layer - 1);

    public void From(FieldLook look) => _to = new Vector3(look.ToShade.X, look.ToShade.Y, look.ToShade.Z);

    private static int? Label(ShaderMaterial m) => m.HasMeta("shadow") ? m.GetMeta("shadow").AsInt32() : null;

    /// <summary>
    /// Un modello entra nel gioco delle ombre: ogni suo materiale la fa, la riceve o niente, secondo il numero che porta (<see cref="Burroughs.Models.StageShader.Shadowed"/>).
    /// </summary>
    public void Join(Node3D model)
    {
        var dark = new List<ShaderMaterial>();
        foreach (var mesh in GlbScene.Meshes(model).ToArray())
        {
            int count = mesh.Mesh.GetSurfaceCount();
            var skins = Enumerable.Range(0, count).Select(s => mesh.GetSurfaceOverrideMaterial(s) as ShaderMaterial).ToArray();
            dark.AddRange(skins.Where(m => m != null && m.Shader.Code.Contains("shaded(place)")));
            bool[] casts = skins.Select(m => m != null && Label(m) is > 0).ToArray();
            if (!casts.Contains(true)) continue;
            var copy = new MeshInstance3D { Mesh = mesh.Mesh, Skin = mesh.Skin, Skeleton = mesh.Skeleton, Layers = 1u << Layer - 1 };
            if (!casts.Contains(false)) copy.MaterialOverride = _outline;
            else for (int s = 0; s < count; s++) copy.SetSurfaceOverrideMaterial(s, casts[s] ? _outline : Nothing);
            mesh.AddSibling(copy);
        }
        foreach (var m in dark)
        {
            m.SetShaderParameter("shade", Label(m) == 2 ? 0.4f : 0.5f); // 0x00464B54 e 0x00464B50
            m.SetShaderParameter("shade_map", GetTexture());
            m.SetShaderParameter("shade_size", FieldLook.ShadeSize);
        }
        _dark[model.GetInstanceId()] = dark.ToArray();
    }

    /// <summary>Un modello se ne va: Flynn che si cambia.</summary>
    public void Leave(Node3D model) => _dark.Remove(model.GetInstanceId());

    /// <summary>La luce si sposta: attorno a chi, e quanto lontana (<see cref="Burroughs.Field.ShadeLight"/>).</summary>
    public void Follow(System.Numerics.Vector3 middle, float away)
    {
        var who = new Vector3(middle.X, middle.Y, middle.Z);
        _light.LookAtFromPosition(who + _to * away, who);
        foreach (var m in _dark.Values.SelectMany(all => all))
        {
            m.SetShaderParameter("shade_center", who);
            m.SetShaderParameter("shade_right", _light.GlobalBasis.X);
            m.SetShaderParameter("shade_up", _light.GlobalBasis.Y);
        }
    }
}
