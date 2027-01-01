using System;
using System.Collections.Generic;
using System.Numerics;

namespace Burroughs.Field;

/// <summary>
/// Dove il gioco mette la luce che fa le ombre (0x003085D0): il centro del quadrato in cui ci sono, che non è Flynn se vicino a lui c'è gente, e quanto lontano da lì.
/// </summary>
public static class ShadeLight
{
    /// <param name="who">Flynn.</param>
    /// <param name="eye">Quanto la telecamera è lontana da ciò che guarda.</param>
    /// <param name="seen">Chi altro c'è, in vista.</param>
    public static (Vector3 Middle, float Away) Of(Vector3 who, float eye, IEnumerable<Vector3> seen)
    {
        var sum = who - new Vector3(0, 20, 0);
        if (eye < 200) return (sum, 200);
        int all = 1;
        foreach (var at in seen)
            if (MathF.Abs(who.Y - at.Y) <= 100 && Vector3.Distance(at, who) <= 1100) (sum, all) = (sum + at, all + 1);
        if (all < 2) return (sum, 300);
        sum /= all;
        float far = Vector3.Distance(sum, who);
        if (far > 400) (sum, far) = (who + (sum - who) / far * 400, 400);
        return (sum, far + 450);
    }
}
