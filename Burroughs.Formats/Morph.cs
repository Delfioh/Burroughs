using System;

namespace Burroughs.Formats;

/// <summary>Di quanto si sposta ogni nodo di una griglia stesa su un ritaglio, perché il ritaglio finisca sopra un altro. I nodi vanno per righe; il primo e l'ultimo stanno sui bordi.</summary>
public sealed record MorphGrid(int Across, int Down, float[] X, float[] Y);

/// <summary>
/// La via di mezzo fra due disegni dello stesso pezzo. Non è del gioco, che ridisegna un'ala o un braccio in un'altra posizione e lo scambia di colpo. Si cerca dov'è finito ogni punto del primo disegno nel
/// secondo: prima il movimento di tutto il pezzo (il baricentro e la direzione in cui è disteso), poi nodo per nodo, confrontando i colori attorno e tenendo i vicini d'accordo. Il primo disegno si piega verso il
/// secondo e il secondo parte piegato come il primo, così in mezzo coincidono e sfumano uno nell'altro senza figure doppie.
/// </summary>
public static class Morph
{
    private const int Most = 34;

    /// <summary>Un ritaglio già grande come si vede, coi colori moltiplicati per la trasparenza.</summary>
    internal sealed class Cut
    {
        public int W, H; public float X, Y; public float[] C;
        /// <summary>I pezzi grandi si guardano a maglie più larghe.</summary>
        public int Rough => Math.Clamp((int)Math.Sqrt(W * H / 2500.0), 1, 5);
        public double Weight, Cx, Cy, Angle, Long;

        public Cut(NkdwPart p, byte[] rgba, int width, int height)
        {
            (W, H, X, Y) = (Math.Max(1, (int)MathF.Round(p.Width)), Math.Max(1, (int)MathF.Round(p.Height)), p.X, p.Y);
            C = new float[W * H * 4];
            double xx = 0, yy = 0, xy = 0;
            for (int y = 0, at = 0; y < H; y++)
                for (int x = 0; x < W; x++, at += 4)
                {
                    int u = (int)(p.U + (x + 0.5f) * p.SourceWidth / W), v = (int)(p.V + (y + 0.5f) * p.SourceHeight / H);
                    if (u < 0 || v < 0 || u >= width || v >= height) continue;
                    int from = (v * width + u) * 4;
                    float a = rgba[from + 3] / 255f;
                    for (int k = 0; k < 3; k++) C[at + k] = rgba[from + k] / 255f * a;
                    C[at + 3] = a;
                    Weight += a; Cx += a * x; Cy += a * y; xx += a * x * x; yy += a * y * y; xy += a * x * y;
                }
            if (Weight <= 0) return;
            (Cx, Cy) = (Cx / Weight, Cy / Weight);
            (xx, yy, xy) = (xx / Weight - Cx * Cx, yy / Weight - Cy * Cy, xy / Weight - Cx * Cy);
            Angle = 0.5 * Math.Atan2(2 * xy, xx - yy);
            double mean = (xx + yy) / 2, apart = Math.Sqrt((xx - yy) * (xx - yy) / 4 + xy * xy);
            Long = (mean + apart) / Math.Max(mean - apart, 0.1); // quanto è disteso: di uno tondo la direzione non vuol dire niente
        }
    }

    /// <summary>Quanto sono diversi un punto di uno e un punto dell'altro; fuori dal ritaglio non c'è niente.</summary>
    private static float Apart(Cut a, int x, int y, Cut b, int u, int v)
    {
        bool inA = x >= 0 && y >= 0 && x < a.W && y < a.H, inB = u >= 0 && v >= 0 && u < b.W && v < b.H;
        if (!inA && !inB) return 0;
        int i = inA ? (y * a.W + x) * 4 : -1, j = inB ? (v * b.W + u) * 4 : -1;
        float sum = 0;
        for (int k = 0; k < 4; k++) sum += MathF.Abs((i < 0 ? 0 : a.C[i + k]) - (j < 0 ? 0 : b.C[j + k]));
        return sum;
    }

    /// <summary>Quanto sono diversi due ritagli messi uno sull'altro nel modo migliore, senza piegarli: 0 uguali, 1 o più niente in comune.</summary>
    internal static double Unlike(Cut a, Cut b) => a.Weight + b.Weight is var all && all <= 0 ? 2 : Align(a, b).Cost * 4 * a.Rough * a.Rough / (all * 2.2);

    /// <returns>Le griglie dei due ritagli, ognuna verso l'altro; niente se non si somigliano abbastanza.</returns>
    internal static (MorphGrid There, MorphGrid Back)? Between(Cut a, Cut b)
    {
        if (a.Weight < 12 || b.Weight < 12) return null;
        var (there, back) = (Flow(a, b), Flow(b, a));
        return Left(a, b, there) < Differs && Left(b, a, back) < Differs ? (there, back) : null;
    }

    /// <summary>Oltre, dopo la piega i due disegni sono ancora diversi per più di così: sono due cose diverse, e piegarle una nell'altra si vedrebbe.</summary>
    private const double Differs = 0.45;

    /// <summary>Quanto resta di diverso fra il primo piegato e il secondo, da 0 a 1.</summary>
    private static double Left(Cut a, Cut b, MorphGrid way)
    {
        double sum = 0, all = 0;
        for (int y = 0; y < a.H; y++)
            for (int x = 0; x < a.W; x++)
            {
                float gx = x * (way.Across - 1f) / a.W, gy = y * (way.Down - 1f) / a.H;
                int i = (int)gx, j = (int)gy, n = j * way.Across + i;
                (gx, gy) = (gx - i, gy - j);
                float Of(float[] f) => (f[n] * (1 - gx) + f[n + 1] * gx) * (1 - gy) + (f[n + way.Across] * (1 - gx) + f[n + way.Across + 1] * gx) * gy;
                int at = (y * a.W + x) * 4;
                for (int k = 0; k < 4; k++) all += a.C[at + k];
                sum += Apart(a, x, y, b, (int)MathF.Round(x + Of(way.X) + a.X - b.X), (int)MathF.Round(y + Of(way.Y) + a.Y - b.Y));
            }
        return all > 0 ? sum / all : 1;
    }

    private static MorphGrid Flow(Cut a, Cut b)
    {
        int rough = a.Rough, Cell = 6 * rough; // i pezzi grandi si guardano a maglie più larghe, se no ci vorrebbero secondi
        int nx = Math.Clamp((a.W + Cell / 2) / Cell, 1, Most) + 1, ny = Math.Clamp((a.H + Cell / 2) / Cell, 1, Most) + 1;
        float sx = a.W / (float)(nx - 1), sy = a.H / (float)(ny - 1);
        var (fx, fy, weight) = (new float[nx * ny], new float[nx * ny], new float[nx * ny]);

        var (_, turn, bestX, bestY) = Align(a, b);
        var (cos, sin) = (Math.Cos(turn), Math.Sin(turn));
        for (int j = 0, n = 0; j < ny; j++)
            for (int i = 0; i < nx; i++, n++)
            {
                double x = i * sx - a.Cx, y = j * sy - a.Cy;
                (fx[n], fy[n]) = ((float)(cos * x - sin * y - x) + bestX, (float)(sin * x + cos * y - y) + bestY);
                for (int v = -Cell; v <= Cell; v += 2)
                    for (int u = -Cell; u <= Cell; u += 2)
                        if ((int)(i * sx) + u is var px && (int)(j * sy) + v is var py && px >= 0 && py >= 0 && px < a.W && py < a.H) weight[n] += a.C[(py * a.W + px) * 4 + 3];
            }

        // Poi ogni nodo per conto suo, prima a passi grandi e poi piccoli, senza staccarsi dai vicini.
        foreach (var (step, near, every) in new[] { (4, 9, 2), (2, 7, 1), (1, 6, 1), (1, 5, 1) })
        {
            var (reach, skip) = (near * rough, every * rough);
            for (int j = 0, n = 0; j < ny; j++)
                for (int i = 0; i < nx; i++, n++)
                {
                    if (weight[n] <= 0) continue;
                    var (mx, my) = Around(fx, fy, weight, nx, ny, i, j);
                    float best = float.MaxValue, atX = fx[n], atY = fy[n], homeX = fx[n], homeY = fy[n];
                    void Try(float x, float y)
                    {
                        float cost = Window(a, b, (int)(i * sx), (int)(j * sy), (int)MathF.Round(x), (int)MathF.Round(y), reach, skip, best) + 0.35f * (MathF.Abs(x - mx) + MathF.Abs(y - my)) * (reach * 2 / skip);
                        if (cost < best) (best, atX, atY) = (cost, x, y);
                    }
                    Try(homeX, homeY); Try(mx, my);
                    for (int v = -1; v <= 1; v++) for (int u = -1; u <= 1; u++) if ((u | v) != 0) Try(homeX + u * step, homeY + v * step);
                    (fx[n], fy[n]) = (atX, atY);
                }
            for (int again = 0; again < 2; again++) Soften(fx, fy, weight, nx, ny);
        }
        // da qui in poi contano gli spostamenti sullo schermo
        for (int n = 0; n < fx.Length; n++) (fx[n], fy[n]) = (fx[n] + b.X - a.X, fy[n] + b.Y - a.Y);
        return new MorphGrid(nx, ny, fx, fy);
    }

    /// <summary>Il movimento di tutto il pezzo: fermo, spostato, spostato e girato. Le misure sono nei punti di ognuno dei due.</summary>
    private static (double Cost, double Turn, float X, float Y) Align(Cut a, Cut b)
    {
        float dx = (float)(b.Cx - a.Cx), dy = (float)(b.Cy - a.Cy);
        var best = (Cost: Whole(a, b, a.X - b.X, a.Y - b.Y, 0, 0, 0), Turn: 0.0, X: a.X - b.X, Y: a.Y - b.Y);
        if (Whole(a, b, dx, dy, 0, 0, 0) is var moved && moved < best.Cost) best = (moved, 0, dx, dy);
        if (a.Long < 1.6 || b.Long < 1.6) return best;
        double by = b.Angle - a.Angle;
        by -= Math.Round(by / Math.PI) * Math.PI; // la direzione non ha un verso
        if (Math.Abs(by) < 1.3 && Whole(a, b, dx, dy, by, a.Cx, a.Cy) is var turned && turned < best.Cost * 0.97) best = (turned, by, dx, dy);
        return best;
    }

    private static double Whole(Cut a, Cut b, float dx, float dy, double turn, double cx, double cy)
    {
        var (cos, sin) = (Math.Cos(turn), Math.Sin(turn));
        double sum = 0;
        int every = 2 * a.Rough;
        for (int y = 0; y < a.H; y += every)
            for (int x = 0; x < a.W; x += every)
            {
                double u = x - cx, v = y - cy;
                sum += Apart(a, x, y, b, (int)Math.Round(cos * u - sin * v + cx + dx), (int)Math.Round(sin * u + cos * v + cy + dy));
            }
        return sum;
    }

    private static float Window(Cut a, Cut b, int x, int y, int dx, int dy, int reach, int skip, float enough)
    {
        float sum = 0;
        for (int v = -reach; v <= reach; v += skip)
        {
            for (int u = -reach; u <= reach; u += skip) sum += Apart(a, x + u, y + v, b, x + u + dx, y + v + dy);
            if (sum >= enough) return sum;
        }
        return sum;
    }

    private static (float, float) Around(float[] fx, float[] fy, float[] weight, int nx, int ny, int i, int j)
    {
        float x = 0, y = 0, all = 0;
        for (int v = -1; v <= 1; v++)
            for (int u = -1; u <= 1; u++)
            {
                if ((u | v) == 0 || i + u < 0 || j + v < 0 || i + u >= nx || j + v >= ny) continue;
                int n = (j + v) * nx + i + u;
                float w = weight[n] + 0.01f;
                (x, y, all) = (x + fx[n] * w, y + fy[n] * w, all + w);
            }
        return all > 0 ? (x / all, y / all) : (fx[j * nx + i], fy[j * nx + i]);
    }

    private static void Soften(float[] fx, float[] fy, float[] weight, int nx, int ny)
    {
        var (wasX, wasY) = ((float[])fx.Clone(), (float[])fy.Clone());
        for (int j = 0, n = 0; j < ny; j++)
            for (int i = 0; i < nx; i++, n++)
            {
                var (x, y) = Around(wasX, wasY, weight, nx, ny, i, j);
                float own = weight[n] > 0 ? 0.5f : 0;
                (fx[n], fy[n]) = (wasX[n] * own + x * (1 - own), wasY[n] * own + y * (1 - own));
            }
    }
}
