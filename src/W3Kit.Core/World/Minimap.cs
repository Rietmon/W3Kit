using System.Globalization;
using System.Text.Json.Nodes;
using W3Kit.Formats;
using W3Kit.Game;

namespace W3Kit.World;

/// <summary>The playing field without the edge margins, in map units.</summary>
public sealed record PlayField(double X, double Y, double W, double H)
{
    public static PlayField Of(Terrain t, JsonObject? info)
    {
        int M(string k) => info?["margin." + k]?.GetValue<int>() ?? 0; int l = M("left"), b = M("bottom");
        return new(t.OffsetX + l * 128, t.OffsetY + b * 128, Math.Max(1, t.Width - l - M("right")) * 128, Math.Max(1, t.Height - b - M("top")) * 128);
    }
    /// <summary>A map point on the square minimap 256x256.</summary>
    public (int X, int Y) Pixel(double x, double y) { double m = Math.Max(W, H); return ((int)((x - X - W / 2) / m * 256 + 128), (int)(128 - (y - Y - H / 2) / m * 256)); }
}

public static class Minimap
{
    /// <summary>Player colors in slot order, as World Editor writes them to war3map.mmp (BGRA).</summary>
    public static readonly string[] Colors = ["0303FFFF", "FF4200FF", "B9E61CFF", "810054FF", "01FCFFFF", "0E8AFEFF", "00C020FF", "B05BE5FF", "979695FF", "F1BF7EFF", "466210FF", "042A4EFF"];

    /// <param name="trees">Where trees and large doodads stand.</param>
    public static byte[] Render(Terrain t, PlayField f, GameData game, Func<string, string?> file, IEnumerable<(double X, double Y)> trees)
    {
        var terr = game.Table(@"TerrainArt\Terrain.slk"); var water = game.Table(@"TerrainArt\Water.slk"); float off = new Pathing(game).WaterOffset(t.Tileset); double N(string c, double d) => double.TryParse(water.Get(t.Tileset + "Sha", c), CultureInfo.InvariantCulture, out var v) ? v : d;
        double wa = N("mmAlpha", 64) / 255, wr = N("mmRed", 0), wg = N("mmGreen", 0), wb = N("mmBlue", 192);
        var col = t.Tiles.Select(c => (file(c) ?? (terr.Get(c, "dir") is { } d ? $@"{d}\{terr.Get(c, "file")}.blp" : null)) is { } p && game.Read(p) is { } b && Blp.Average(b) is { } a ? a : (R: 90.0, G: 90.0, B: 70.0)).ToArray();
        var rgb = new byte[256 * 256 * 3]; double m = Math.Max(f.W, f.H);
        for (int py = 0; py < 256; py++) for (int px = 0; px < 256; px++)
        {
            double x = (px + .5 - 128) / 256 * m + f.X + f.W / 2, y = (128 - py - .5) / 256 * m + f.Y + f.H / 2; if (x < f.X || y < f.Y || x >= f.X + f.W || y >= f.Y + f.H) continue;
            double fx = Math.Clamp((x - t.OffsetX) / 128, 0, t.Width - 1e-6), fy = Math.Clamp((y - t.OffsetY) / 128, 0, t.Height - 1e-6); int ix = (int)fx, iy = (int)fy, cx = (int)Math.Round(fx), cy = (int)Math.Round(fy); ref var c = ref t.At(cx, cy);
            var (r, g, b) = c.Tile < col.Length ? col[c.Tile] : (90, 90, 70); double k = Math.Clamp(1 + (t.At(Math.Min(cx + 1, t.Width), Math.Min(cy + 1, t.Height)).Height - t.At(Math.Max(cx - 1, 0), Math.Max(cy - 1, 0)).Height) * -0.0012, .6, 1.4); if (t.Steep(ix, iy)) k *= .62; r *= k; g *= k; b *= k;
            if (c.HasWater && t.Depth(fx, fy, off) is > 0 and var d) { double a = Math.Clamp(wa + d / 128 * .5, 0, .85); r = r * (1 - a) + wr * a; g = g * (1 - a) + wg * a; b = b * (1 - a) + wb * a; }
            int i = (py * 256 + px) * 3; rgb[i] = (byte)Math.Clamp(r, 0, 255); rgb[i + 1] = (byte)Math.Clamp(g, 0, 255); rgb[i + 2] = (byte)Math.Clamp(b, 0, 255);
        }
        int s = Math.Max(1, (int)(96 / m * 256));
        foreach (var (x, y) in trees) { var (px, py) = f.Pixel(x, y); for (int q = 0; q < s * s; q++) { int a = px - s / 2 + q % s, b = py - s / 2 + q / s; if (a is < 0 or > 255 || b is < 0 or > 255) continue; int i = (b * 256 + a) * 3; rgb[i] = (byte)(rgb[i] * .55); rgb[i + 1] = (byte)(rgb[i + 1] * .7); rgb[i + 2] = (byte)(rgb[i + 2] * .55); } }
        return Blp.Write(rgb, 256);
    }

    /// <summary>war3map.mmp icons: gold mines, neutral buildings, start locations.</summary>
    public static List<JsonObject> Icons(JsonArray units, PlayField f, GameData game, Func<string, string> baseOf)
    {
        var r = new List<JsonObject>();
        foreach (var u in units)
        {
            var id = u!["id"]!.GetValue<string>(); var b = baseOf(id); int type = id == "sloc" ? 2 : b == "ngol" ? 0 : game.Table("UnitUI").Get(b, "nbmmIcon") == "1" ? 1 : -1; if (type < 0) continue;
            double V(string k) => u[k] is { } v ? Edit.OpArgs.ToNum(v) ?? 0 : 0; var (x, y) = f.Pixel(V("x"), V("y")); r.Add(new() { ["type"] = type, ["x"] = x, ["y"] = y, ["bgra"] = type == 2 && (int)V("owner") is >= 0 and < 12 and var o ? Colors[o] : "FFFFFFFF" });
        }
        return r;
    }
}
