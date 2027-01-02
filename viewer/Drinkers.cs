using System;
using System.IO;
using System.Linq;
using Godot;
using Burroughs.Formats;

namespace Burroughs.Viewer;

/// <summary>
/// Chi beve in un locale: sei figure in ombra, ognuna al suo posto (un osso del locale, dummy_npc1, dummy_npc2...: 0x00384304, 0x003848F8). Scegliendo con chi parlare, su quella sotto il cursore
/// pulsa un bagliore (il secondo modello, _add1); parlandoci prende luce, e finito di parlare torna in ombra (0x00384E00). A Tokyo ogni figura ne ha dentro due, un uomo e una donna, e se ne vede una
/// sola: chi c'è davvero dice quale, le altre si tirano a sorte ogni volta che si entra (0x00383650).
/// </summary>
public sealed class Drinkers
{
    private const int Seats = 6;
    /// <summary>L'animazione va dall'ombra all'ombra in sessanta passi; a metà è tutta accesa. I primi tre si vedono andare, mentre il gioco carica ciò che dirà.</summary>
    private const int Lit = 30, Loads = 3;
    private readonly FilmedScene[] _people = new FilmedScene[Seats], _glows = new FilmedScene[Seats];
    private int _spoken, _since;

    public Drinkers(Node parent, string folder, string name, FilmedScene pub)
    {
        FilmedScene Of(string file) => GameFiles.Exists(Path.Combine(folder, file + ".glb")) ? new FilmedScene(parent, folder, file) : null;
        for (int i = 0; i < Seats; i++) (_people[i], _glows[i]) = (Of($"{name}_npc{i + 1}"), Of($"{name}_npc{i + 1}_add1"));
        for (int i = 0; i < Seats; i++) GlbScene.Together(new[] { _people[i], _glows[i] }.Where(o => o != null).Select(o => o.Model)); // il bagliore dopo la figura: se no lo copre, anche dove è trasparente
        foreach (var bones in pub.Model.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>())
            for (int b = 0; b < bones.GetBoneCount(); b++)
                if (bones.GetBoneName(b).ToString().ToLowerInvariant() is ['d', 'u', 'm', 'm', 'y', '_', 'n', 'p', 'c', >= '1' and <= '6' and var digit])
                    foreach (var one in new[] { _people[digit - '1'], _glows[digit - '1'] }) if (one != null) one.Model.Position = bones.GetBoneGlobalRest(b).Origin;
    }

    /// <summary>Chi si vede a ogni posto: la prima metà dei pezzi è l'uomo, la seconda la donna.</summary>
    public void Cast(Patron[] here, Func<int, int> upTo)
    {
        for (int i = 0; i < Seats; i++)
        {
            int kind = Patron.LookAt(here, i + 1) is > 0 and var known ? known : 1 + upTo(2);
            foreach (var one in new[] { _people[i], _glows[i] })
            {
                if (one == null) continue;
                var parts = GlbScene.Meshes(one.Model).ToArray();
                bool both = one == _people[i] ? parts.Length > 2 : parts.Length > 1;
                for (int p = 0; both && p < parts.Length; p++) parts[p].Visible = p * 2 / parts.Length + 1 == kind;
            }
        }
    }

    public void Show(bool open)
    {
        for (int i = 0; i < Seats; i++)
        {
            if (_people[i] != null) _people[i].Model.Visible = open;
            if (_glows[i] != null) _glows[i].Model.Visible = false;
        }
    }

    /// <summary>Un passo: chi parla resta acceso.</summary>
    /// <param name="spoken">Con chi si sta parlando, da 1; 0 se con nessuno.</param>
    public void Step(int spoken) => (_spoken, _since) = (spoken, spoken == _spoken ? _since + 1 : 0);

    /// <param name="now">Il passo del locale: il bagliore pulsa anche quando non si vede.</param>
    /// <param name="aimed">Chi c'è sotto il cursore, da 1; 0 se nessuno.</param>
    public void Pose(double now, int aimed = 0)
    {
        for (int i = 0; i < Seats; i++)
        {
            _people[i]?.Pose(i + 1 != _spoken ? 0 : _since < Loads ? _since : Lit);
            if (_glows[i] is not { } glow) continue;
            glow.Model.Visible = i + 1 == aimed;
            glow.Pose(now % glow.Steps);
        }
    }

    public void Free() { foreach (var one in _people.Concat(_glows)) one?.Model.QueueFree(); }
}
