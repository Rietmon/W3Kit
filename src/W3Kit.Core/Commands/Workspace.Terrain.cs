using System.Text;
using System.Text.Json.Nodes;
using W3Kit.Check;
using W3Kit.Edit;
using W3Kit.Formats;
using W3Kit.Project;
using W3Kit.World;

namespace W3Kit.Commands;

public sealed partial class Workspace
{
    public JsonObject New(string dir, string? name, string size, string tileset, int players)
    {
        dir = Path.GetFullPath(dir); if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any()) throw new UserError("NOT_EMPTY", $"folder {dir} is not empty"); var p = size.ToLowerInvariant().Split('x'); if (p.Length != 2 || !int.TryParse(p[0], out int w) || !int.TryParse(p[1], out int h) || tileset.Length != 1) throw new UserError("BAD_VALUE", "size: width and height in tiles, for example 64x64; tileset: one letter, for example L");
        var tmp = Path.Combine(Path.GetTempPath(), "w3kit-new-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(tmp);
        try { var f = Path.Combine(tmp, Path.GetFileName(dir) + ".w3x"); File.WriteAllBytes(f, NewMap.Create(Game, name ?? Path.GetFileName(dir), w, h, char.ToUpperInvariant(tileset[0]), players)); return Import(f, dir); } finally { Directory.Delete(tmp, true); }
    }

    /// <summary>Terrain as text: north is up. With path it also answers whether a unit can walk from one point to another.</summary>
    public JsonObject Terrain(double[]? rect, int? step, double[]? path)
    {
        var st = new Staging(Project); using var src = Project.OpenSource(); var view = MapView.Of(st, ScriptPath(), src); var c = new Checker(view, MapGame, pjass); var t = c.Ground() ?? throw new UserError("NO_TERRAIN", "terrain cannot be read"); var map = c.Paths(t) ?? throw new UserError("NO_TERRAIN", "there is no pathing file or its size is wrong"); int cw = t.Width * 4; var walk = new Walk(map, cw, t.OffsetX, t.OffsetY);
        var r = new JsonObject { ["map"] = new JsonArray(t.OffsetX, t.OffsetY, t.OffsetX + t.Width * 128, t.OffsetY + t.Height * 128) }; var f = PlayField.Of(t, view.Json("info.json")); r["playable"] = new JsonArray(f.X, f.Y, f.X + f.W, f.Y + f.H); r["tiles"] = new JsonArray(t.Tiles.Select(x => (JsonNode)x).ToArray()); r["cliffs"] = new JsonArray(t.Cliffs.Select(x => (JsonNode)x).ToArray());
        if (path is not null)
        {
            int a = walk.Near(walk.Cell(path[0], path[1])), b = walk.Near(walk.Cell(path[2], path[3])); int d = a < 0 || b < 0 ? -1 : walk.From(a)[b]; r["reachable"] = d >= 0; if (d >= 0) r["steps"] = d; else r["why"] = a < 0 ? "the start is not walkable" : b < 0 ? "the end is not walkable" : "there is no way between the points"; if (rect is null) return r;
        }
        double[] q = rect ?? [f.X, f.Y, f.X + f.W, f.Y + f.H]; if (q[0] >= q[2] || q[1] >= q[3]) throw new UserError("BAD_VALUE", "rect: the order is left, bottom, right, top"); int s = step ?? Math.Max(1, (int)Math.Ceiling(Math.Max(q[2] - q[0], q[3] - q[1]) / 128 / 64)); if (s is < 1 or > 32) throw new UserError("BAD_VALUE", "step: from 1 to 32 tiles per character"); if ((q[2] - q[0]) / 128 / s > 256 || (q[3] - q[1]) / 128 / s > 256) throw new UserError("BAD_VALUE", "too detailed: increase step");
        var marks = new Dictionary<(int, int), char>(); int x0 = (int)Math.Floor((q[0] - t.OffsetX) / 128), y0 = (int)Math.Floor((q[1] - t.OffsetY) / 128), nx = (int)Math.Ceiling((q[2] - q[0]) / 128 / s), ny = (int)Math.Ceiling((q[3] - q[1]) / 128 / s);
        foreach (var u in view.Json("placed/units.json")?["units"]?.AsArray() ?? []) { double X = OpArgs.ToNum(u!["x"]!) ?? 0, Y = OpArgs.ToNum(u["y"]!) ?? 0; var k = ((int)Math.Floor(((X - t.OffsetX) / 128 - x0) / s), (int)Math.Floor(((Y - t.OffsetY) / 128 - y0) / s)); bool start = u["id"]!.GetValue<string>() == "sloc"; if (start || !marks.ContainsKey(k)) marks[k] = start ? 'S' : 'u'; }
        var rows = new JsonArray();
        for (int j = ny - 1; j >= 0; j--)
        {
            var l = new StringBuilder(); for (int i = 0; i < nx; i++)
            {
                if (marks.TryGetValue((i, j), out var m)) { l.Append(m); continue; } int tx = x0 + i * s + s / 2, ty = y0 + j * s + s / 2; if (tx < 0 || ty < 0 || tx >= t.Width || ty >= t.Height) { l.Append(' '); continue; }
                int no = 0, dry = 0, wet = 0, sky = 0; for (int k = 0; k < 16; k++) { var v = map[16 + (ty * 4 + k / 4) * cw + tx * 4 + k % 4]; if ((v & Pathing.NoWalk) != 0) no++; if ((v & Pathing.NoFly) != 0) sky++; if ((v & Pathing.Land) == 0) wet++; else dry++; } var a = t.At(tx, ty);
                l.Append(sky > 8 ? ' ' : wet > 8 ? no > 8 ? '~' : '-' : t.Steep(tx, ty) ? '#' : a.Ramp && t.At(tx + 1, ty + 1).Ramp ? '/' : no > 8 ? 'T' : a.Layer < 10 ? (char)('0' + a.Layer) : '+');
            }
            rows.Add((JsonNode)$"{l.ToString().TrimEnd()} | y={t.OffsetY + (y0 + j * s + s / 2.0) * 128:0}");
        }
        r["legend"] = "digit - cliff level (normal is 2), # cliff, / ramp, - shallow water, ~ deep water, T trees and obstacles, S start location, u unit, blank - map edge"; r["step"] = $"one character = = {s * 128} units, left edge x={t.OffsetX + x0 * 128:0}"; r["rows"] = rows; return r;
    }
}
