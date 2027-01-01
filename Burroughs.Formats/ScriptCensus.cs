using System;
using System.Collections.Generic;
using System.Linq;

namespace Burroughs.Formats;

/// <summary>
/// Conta quali comandi del gioco (COMM) chiedono gli script. È la misura del lavoro: l'interprete è piccolo,
/// i comandi vanno rifatti uno per uno.
/// </summary>
public sealed class ScriptCensus
{
    /// <summary>Comandi registrati dal gioco: da 0 a 631 e pochi oltre.</summary>
    public const int NativeCommands = 632;

    private readonly Dictionary<int, int> _calls = new();
    private readonly List<int[]> _perScript = new();

    public int Scripts => _perScript.Count;
    public long Instructions { get; private set; }
    public int Procedures { get; private set; }
    public IReadOnlyDictionary<int, int> Calls => _calls;

    public void Add(Flw0File script)
    {
        Instructions += script.Code.Count;
        Procedures += script.Procedures.Count;
        var here = new HashSet<int>();
        foreach (var i in script.Code)
        {
            if (i.Op != Op.Comm) continue;
            _calls[i.Operand] = _calls.GetValueOrDefault(i.Operand) + 1;
            here.Add(i.Operand);
        }
        _perScript.Add(here.ToArray());
    }

    public IEnumerable<(int Command, int Calls, int Scripts)> ByUse() =>
        _calls.Select(c => (c.Key, c.Value, _perScript.Count(s => s.Contains(c.Key))))
            .OrderByDescending(c => c.Item3).ThenByDescending(c => c.Value).ThenBy(c => c.Key);

    /// <summary>
    /// In che ordine rifare i comandi per avere prima possibile script completi: ogni volta si sceglie lo script a cui
    /// manca meno. Restituisce, dopo ogni passo, quanti comandi servono e quanti script girano per intero.
    /// </summary>
    public List<(int Commands, int Scripts)> Path()
    {
        var known = new HashSet<int>();
        var left = _perScript.ToList();
        var path = new List<(int, int)>();
        while (left.Count > 0)
        {
            int[]? next = null;
            int missing = int.MaxValue;
            foreach (var s in left)
            {
                int m = s.Count(c => !known.Contains(c));
                if (m < missing) (next, missing) = (s, m);
            }
            known.UnionWith(next!);
            left.RemoveAll(s => s.All(known.Contains));
            path.Add((known.Count, _perScript.Count - left.Count));
        }
        return path;
    }
}
