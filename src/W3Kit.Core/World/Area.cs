namespace W3Kit.World;

/// <summary>Brush area in map coordinates. The depth of a point is its distance inside from the edge, negative outside.</summary>
public sealed class Area(Func<double, double, double> depth, double half, double[] box)
{
    /// <summary>Distance from the edge to the middle: over it the brush reaches full strength.</summary>
    public double Half => half;
    public double[] Box => box;
    public double Depth(double x, double y) => depth(x, y);

    public static Area All(double[] map) => new((_, _) => double.PositiveInfinity, double.PositiveInfinity, map);
    public static Area Circle(double x, double y, double r) => new((a, b) => r - Math.Sqrt((a - x) * (a - x) + (b - y) * (b - y)), r, [x - r, y - r, x + r, y + r]);
    public static Area Rect(double l, double b, double r, double t) => new((x, y) => Math.Min(Math.Min(x - l, r - x), Math.Min(y - b, t - y)), Math.Min(r - l, t - b) / 2, [l, b, r, t]);
    /// <summary>A strip along a polyline: road, river, wall.</summary>
    public static Area Path(double[][] p, double width) => new((x, y) =>
    {
        double best = double.MaxValue;
        for (int i = 0; i + 1 < p.Length; i++)
        {
            double dx = p[i + 1][0] - p[i][0], dy = p[i + 1][1] - p[i][1], l = dx * dx + dy * dy, k = l == 0 ? 0 : Math.Clamp(((x - p[i][0]) * dx + (y - p[i][1]) * dy) / l, 0, 1);
            double ex = x - p[i][0] - dx * k, ey = y - p[i][1] - dy * k; best = Math.Min(best, ex * ex + ey * ey);
        }
        return width / 2 - Math.Sqrt(best);
    }, width / 2, [p.Min(q => q[0]) - width / 2, p.Min(q => q[1]) - width / 2, p.Max(q => q[0]) + width / 2, p.Max(q => q[1]) + width / 2]);
}

/// <summary>Repeatable randomness: the same point and seed give the same number from 0 to 1.</summary>
public static class Noise
{
    public static double At(int x, int y, int seed)
    {
        uint h = unchecked((uint)(x * 374761393 + y * 668265263 + seed * 1274126177)); h = unchecked((h ^ h >> 13) * 1274126177); h = unchecked((h ^ h >> 15) * 2246822519); return (h ^ h >> 16) / 4294967296.0;
    }
    /// <summary>Smooth noise from -1 to 1, three octaves.</summary>
    public static double Smooth(double x, double y, int seed)
    {
        double s = 0, a = 1, n = 0;
        for (int o = 0; o < 3; o++, x *= 2, y *= 2, a /= 2)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y); double u = x - ix, v = y - iy; u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v); double P(int i, int j) => At(ix + i, iy + j, seed + o * 101);
            s += a * ((P(0, 0) * (1 - u) + P(1, 0) * u) * (1 - v) + (P(0, 1) * (1 - u) + P(1, 1) * u) * v); n += a;
        }
        return s / n * 2 - 1;
    }
}
