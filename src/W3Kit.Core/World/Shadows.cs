using W3Kit.Formats;

namespace W3Kit.World;

/// <summary>Terrain shadow (war3map.shd): light from the south-west, the slope was fitted to stock maps. Doodad shadows are not included.</summary>
public static class Shadows
{
    const double Slope = 0.6 * 128;
    public static byte[] Compute(Terrain t)
    {
        int w = t.Width * 4, h = t.Height * 4; var z = new float[w * h]; var r = new byte[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int tx = x / 4, ty = y / 4; double u = (x % 4 + .5) / 4, v = (y % 4 + .5) / 4;
            z[y * w + x] = t.Steep(tx, ty) ? t.At(tx + (u > .5 ? 1 : 0), ty + (v > .5 ? 1 : 0)).Height
                : (float)((t.Surface(tx, ty) * (1 - u) + t.Surface(tx + 1, ty) * u) * (1 - v) + (t.Surface(tx, ty + 1) * (1 - u) + t.Surface(tx + 1, ty + 1) * u) * v);
        }
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            for (int k = 1; k <= 12 && x >= k && y >= k; k++) if (z[(y - k) * w + x - k] > z[y * w + x] + k / 4.0 * Slope * 1.4142 + 4) { r[y * w + x] = 255; break; }
        return r;
    }
}
