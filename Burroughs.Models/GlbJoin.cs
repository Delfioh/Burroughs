using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace Burroughs.Models;

/// <summary>
/// Più GLB scritti da <see cref="GlbWriter"/> in uno solo, uno accanto all'altro. Immagini e materiali uguali si tengono una volta: i riquadri
/// della mappa del mondo sono settanta e usano le stesse venti texture. Le animazioni dello scheletro non passano: chi ne ha resta un file suo.
/// </summary>
public static class GlbJoin
{
    /// <param name="light">Le luci di tutto l'insieme, se i pezzi non ne hanno.</param>
    public static byte[] Join(string name, IReadOnlyList<byte[]> models, StageLight? light = null)
    {
        using var bin = new MemoryStream();
        var lists = new[] { "nodes", "meshes", "materials", "textures", "samplers", "images", "skins", "accessors", "bufferViews" }.ToDictionary(n => n, _ => new JsonArray());
        var pictures = new Dictionary<string, int>();
        var paints = new Dictionary<string, int>();
        var tops = new JsonArray();
        foreach (var model in models)
        {
            var (gltf, data) = Open(model);
            JsonArray Of(string list) => gltf[list] as JsonArray ?? new JsonArray();
            int At(string list) => lists[list].Count;
            void Shift(JsonNode? node, string key, int by) { if (node?[key] is { } old) node[key] = old.GetValue<int>() + by; }
            int Put(string list, JsonNode node) { lists[list].Add(node.DeepClone()); return lists[list].Count - 1; }

            var views = new Dictionary<int, int>();
            int View(int old)
            {
                if (views.TryGetValue(old, out int known)) return known;
                var view = Of("bufferViews")[old]!.DeepClone();
                int from = view["byteOffset"]?.GetValue<int>() ?? 0, size = view["byteLength"]!.GetValue<int>();
                while (bin.Length % 4 != 0) bin.WriteByte(0);
                view["byteOffset"] = (int)bin.Length;
                bin.Write(data, from, size);
                return views[old] = Put("bufferViews", view);
            }

            var images = new Dictionary<int, int>();
            int Picture(int old)
            {
                if (images.TryGetValue(old, out int known)) return known;
                var image = Of("images")[old]!.DeepClone();
                var view = Of("bufferViews")[image["bufferView"]!.GetValue<int>()]!;
                string print = Convert.ToHexString(SHA256.HashData(data.AsSpan(view["byteOffset"]?.GetValue<int>() ?? 0, view["byteLength"]!.GetValue<int>()))) + image["name"];
                if (pictures.TryGetValue(print, out int same)) return images[old] = same;
                image["bufferView"] = View(image["bufferView"]!.GetValue<int>());
                if (image["extras"]?["levels"] is JsonArray levels) image["extras"]!["levels"] = new JsonArray(levels.Select(l => (JsonNode)Picture(l!.GetValue<int>())).ToArray());
                return images[old] = pictures[print] = Put("images", image);
            }

            int accessors = At("accessors");
            foreach (var one in Of("accessors"))
            {
                var accessor = one!.DeepClone();
                if (accessor["bufferView"] is { } view) accessor["bufferView"] = View(view.GetValue<int>());
                Put("accessors", accessor);
            }
            var materials = new List<int>();
            foreach (var one in Of("materials"))
            {
                var material = one!.DeepClone();
                string? sampler = null;
                if (material["pbrMetallicRoughness"]?["baseColorTexture"] is { } based)
                {
                    var texture = Of("textures")[based["index"]!.GetValue<int>()]!;
                    sampler = Of("samplers")[texture["sampler"]!.GetValue<int>()]!.ToJsonString();
                    based["index"] = Picture(texture["source"]!.GetValue<int>());
                }
                if (material["extras"]?["images"] is JsonArray used)
                    material["extras"]!["images"] = new JsonArray(used.Select(i => (JsonNode)(i!.GetValue<int>() is >= 0 and var image ? Picture(image) : -1)).ToArray());
                string print = material.ToJsonString() + sampler;
                if (!paints.TryGetValue(print, out int same))
                {
                    if (material["pbrMetallicRoughness"]?["baseColorTexture"] is { } own)
                        own["index"] = Put("textures", new JsonObject { ["sampler"] = Put("samplers", JsonNode.Parse(sampler!)!), ["source"] = own["index"]!.GetValue<int>() });
                    paints[print] = same = Put("materials", material);
                }
                materials.Add(same);
            }
            int meshes = At("meshes"), skins = At("skins"), nodes = At("nodes");
            foreach (var one in Of("meshes"))
            {
                var mesh = one!.DeepClone();
                foreach (var primitive in mesh["primitives"]!.AsArray())
                {
                    Shift(primitive, "indices", accessors);
                    var attributes = primitive!["attributes"]!.AsObject();
                    foreach (string key in attributes.Select(a => a.Key).ToArray()) Shift(attributes, key, accessors);
                    if (primitive["material"] is { } paint) primitive["material"] = materials[paint.GetValue<int>()];
                }
                Put("meshes", mesh);
            }
            JsonArray Moved(JsonNode list) => new(list.AsArray().Select(n => (JsonNode)(n!.GetValue<int>() + nodes)).ToArray());
            foreach (var one in Of("skins"))
            {
                var skin = one!.DeepClone();
                Shift(skin, "inverseBindMatrices", accessors);
                skin["joints"] = Moved(skin["joints"]!);
                Put("skins", skin);
            }
            foreach (var one in Of("nodes"))
            {
                var node = one!.DeepClone();
                Shift(node, "mesh", meshes);
                Shift(node, "skin", skins);
                if (node["children"] is { } children) node["children"] = Moved(children);
                Put("nodes", node);
            }
            foreach (var top in Moved(gltf["scenes"]![0]!["nodes"]!)) tops.Add(top!.DeepClone());
        }

        var root = new JsonObject { ["name"] = name, ["children"] = tops };
        if (light != null) root["extras"] = new JsonObject { ["light"] = light.ToJson() };
        lists["nodes"].Add((JsonNode)root);
        var all = new JsonObject
        {
            ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "Pocky, Burroughs.Models" },
            ["scene"] = 0, ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray(lists["nodes"].Count - 1) }),
            ["extensionsUsed"] = new JsonArray("KHR_materials_unlit"),
        };
        foreach (var (key, list) in lists) if (list.Count > 0) all[key] = list;
        while (bin.Length % 4 != 0) bin.WriteByte(0);
        all["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = bin.Length });
        return GlbWriter.Pack(all, bin.ToArray());
    }

    private static (JsonObject Json, byte[] Data) Open(byte[] file)
    {
        if (file.Length < 20 || BitConverter.ToUInt32(file, 0) != 0x46546C67) throw new InvalidDataException("Non è un GLB.");
        int size = BitConverter.ToInt32(file, 12), at = 20 + size;
        var json = JsonNode.Parse(file.AsSpan(20, size))!.AsObject();
        return (json, at + 8 <= file.Length ? file[(at + 8)..(at + 8 + BitConverter.ToInt32(file, at))] : Array.Empty<byte>());
    }
}
