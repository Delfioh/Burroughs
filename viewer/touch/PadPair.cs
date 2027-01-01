namespace Touch;

/// <summary>
/// Due tasti che insieme ne fanno un terzo. Da soli contano quando si lasciano, e solo se l'altro non è mai stato giù nel frattempo: così chi li preme insieme non fa anche le cose dei due.
/// </summary>
public sealed class PadPair
{
    public enum Acts { None, First, Second, Both }

    private bool _first, _second, _joined;

    public Acts Feed(bool second, bool down)
    {
        bool was = second ? _second : _first;
        if (second) _second = down; else _first = down;
        if (was == down) return Acts.None;
        if (down)
        {
            if (!(_first && _second) || _joined) return Acts.None;
            _joined = true;
            return Acts.Both;
        }
        if (!_joined) return second ? Acts.Second : Acts.First;
        _joined = _first || _second;
        return Acts.None;
    }
}
