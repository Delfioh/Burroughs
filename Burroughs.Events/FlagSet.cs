using System.Collections;
using System.Collections.Generic;

namespace Burroughs.Events;

/// <summary>
/// The story flags, with a number that grows at every real change. Whoever draws a map watches that and not how many there are: one raised
/// and one lowered in the same step leave the count unchanged.
/// </summary>
public sealed class FlagSet : ISet<int>, IReadOnlyCollection<int>
{
    private readonly HashSet<int> _raised = new();

    public FlagSet() { }
    public FlagSet(IEnumerable<int> raised) => _raised.UnionWith(raised);

    public int Version { get; private set; }
    public int Count => _raised.Count;
    public bool IsReadOnly => false;

    private bool Changed(bool changed) { if (changed) Version++; return changed; }

    public bool Add(int flag) => Changed(_raised.Add(flag));
    void ICollection<int>.Add(int flag) => Add(flag);
    public bool Remove(int flag) => Changed(_raised.Remove(flag));
    public bool Contains(int flag) => _raised.Contains(flag);
    public void Clear() { Changed(_raised.Count > 0); _raised.Clear(); }

    /// <summary>All those of another time, and no others.</summary>
    public void Restore(IEnumerable<int> flags)
    {
        var wanted = new HashSet<int>(flags);
        if (_raised.SetEquals(wanted)) return;
        _raised.Clear();
        _raised.UnionWith(wanted);
        Version++;
    }

    public void UnionWith(IEnumerable<int> other) { int was = Count; _raised.UnionWith(other); Changed(Count != was); }
    public void ExceptWith(IEnumerable<int> other) { int was = Count; _raised.ExceptWith(other); Changed(Count != was); }
    public void IntersectWith(IEnumerable<int> other) { int was = Count; _raised.IntersectWith(other); Changed(Count != was); }
    public void SymmetricExceptWith(IEnumerable<int> other) { _raised.SymmetricExceptWith(other); Version++; }

    public bool IsProperSubsetOf(IEnumerable<int> other) => _raised.IsProperSubsetOf(other);
    public bool IsProperSupersetOf(IEnumerable<int> other) => _raised.IsProperSupersetOf(other);
    public bool IsSubsetOf(IEnumerable<int> other) => _raised.IsSubsetOf(other);
    public bool IsSupersetOf(IEnumerable<int> other) => _raised.IsSupersetOf(other);
    public bool Overlaps(IEnumerable<int> other) => _raised.Overlaps(other);
    public bool SetEquals(IEnumerable<int> other) => _raised.SetEquals(other);
    public void CopyTo(int[] array, int index) => _raised.CopyTo(array, index);
    public IEnumerator<int> GetEnumerator() => _raised.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
