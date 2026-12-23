using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using W3Kit.Edit;
using W3Kit.Formats;
using W3Kit.Game;
using W3Kit.Project;
using W3Kit.Render;
using W3Kit.World;

namespace W3Kit.Commands;

/// <summary>What to draw and from where. Empty fields mean defaults.</summary>
public sealed record Shot
{
    public double[]? Rect; public double[]? At; public int? N; public string? Camera, View, Output; public double? Distance, Pitch, Yaw; public string[]? Layers; public int? Size, Diff; public int Limit = 60;
}

public sealed partial class Workspace
{
    public static readonly string[] Layers = ["units", "doodads", "regions", "grid", "labels", "pathing"];
    HashSet<string> LayersOf(Shot s, params string[] def) { foreach (var l in s.Layers ?? []) if (!Layers.Contains(l)) throw new UserError("UNKNOWN_LAYER", $"no layer {l}", Layers); return [.. s.Layers ?? def]; }

    // ---------- field values with map edits applied ----------
    readonly Dictionary<(string, string), (string From, Dictionary<string, JsonNode> Mods)> _props = [];
    string? Prop(Kind k, string id, string field, int level = 1)
    {
        if (!_props.TryGetValue((k.Name, id), out var p))
        {
            var o = Objects().FirstOrDefault(x => x.K == k && x.Id == id); var m = new Dictionary<string, JsonNode>(); foreach (var (key, v) in Mods(o.Row)) m[key.EndsWith(":u") ? key[..^2] : key] = v;
            _props[(k.Name, id)] = p = (MapGame.Has(k, id) ? id : o.Base ?? id, m);
        }
        if (MapGame.FieldOf(k, field) is not { } f) return null;
        foreach (var key in f.Repeat > 0 || f.Data > 0 ? new[] { $"{f.Id}@{level}.{f.Data}", $"{f.Id}@{level}" } : [f.Id, f.Id + "@0"]) if (p.Mods.TryGetValue(key, out var v)) return v.GetValueKind() == JsonValueKind.String ? Tr(v.GetValue<string>()) : v.ToJsonString();
        return MapGame.Value(k, p.From, f, level);
    }
    double PropNum(Kind k, string id, string field, double d, int level = 1) => double.TryParse(Prop(k, id, field, level), CultureInfo.InvariantCulture, out var v) ? v : d;
    Kind? KindOn(string list, string id) => (list == "units" ? new[] { "unit", "item" } : ["destructable", "doodad"]).Select(GameData.KindOf).FirstOrDefault(k => Known(k, id));

    /// <summary>Model path in the archive. The second value means there is no real model and a placeholder cube is shown.</summary>
    (string Path, bool Stub) Model(Kind? k, string id, int variation = 0)
    {
        if (id == "sloc") return (@"Objects\StartLocation\StartLocation.mdx", false);
        if (k is null) return (id.StartsWith("YY") || id.EndsWith("DNR") || id.StartsWith('Y') ? @"Objects\RandomObject\RandomObject.mdx" : @"Objects\InvalidObject\InvalidObject.mdx", !id.StartsWith('Y') && !id.EndsWith("DNR"));
        var f = Prop(k, id, k.Name switch { "unit" => "umdl", "item" => "ifil", "destructable" => "bfil", _ => "dfil" }) ?? ""; f = Regex.Replace(f, @"\.mdl$|\.mdx$", "", RegexOptions.IgnoreCase); if (f.Length < 2) return (@"Objects\InvalidObject\InvalidObject.mdx", true);
        int n = k.Name is "destructable" or "doodad" ? (int)PropNum(k, id, k.Name == "doodad" ? "dvar" : "bvar", 1) : 1;
        foreach (var p in n > 1 ? new[] { $"{f}{Math.Min(variation, n - 1)}.mdx", f + ".mdx", f + "0.mdx" } : [f + ".mdx", f + "0.mdx"]) if (HasModel(p)) return (p, false);
        return (@"Objects\InvalidObject\InvalidObject.mdx", true);
    }
    readonly Dictionary<string, bool> _models = new(StringComparer.OrdinalIgnoreCase);
    bool HasModel(string p) => _models.TryGetValue(p, out var h) ? h : _models[p] = MapGame.HasFile(p) || MapGame.HasFile(p[..^1] + "l");

    /// <summary>A file for the scene: first the map, then the tileset archive, then the common archives.</summary>
    Func<string, byte[]?> Assets(char tileset) => name =>
    {
        name = name.Replace('/', '\\'); var names = new List<string> { name };
        if (name.EndsWith(".mdl", StringComparison.OrdinalIgnoreCase)) names.Insert(0, name[..^1] + "x"); else if (name.EndsWith(".mdx", StringComparison.OrdinalIgnoreCase)) names.Add(name[..^1] + "l"); if (name.EndsWith(".tga", StringComparison.OrdinalIgnoreCase)) names.Add(name[..^3] + "blp"); else if (name.EndsWith(".blp", StringComparison.OrdinalIgnoreCase)) names.Add(name[..^3] + "tga");
        foreach (var n in names) if (MapGame.Read(n, tileset) is { } b) return b; return null;
    };

    // ---------- data collection ----------
    sealed record Scenery(Terrain T, PlayField Field, byte[]? Paths, JsonArray Units, JsonArray Doodads, List<(string Name, double[] Rect)> Regions);
    static double Dbl(JsonNode? n, double d = 0) => n is null ? d : OpArgs.ToNum(n) ?? d;
    Scenery Load(Func<string, byte[]?>? at = null)
    {
        at ??= rel => File.Exists(Project.At(rel)) ? File.ReadAllBytes(Project.At(rel)) : null; JsonObject? J(string rel) => at(rel) is { } b ? BinJson.Parse(System.Text.Encoding.UTF8.GetString(b)) : null;
        Terrain t; try { t = Formats.Terrain.Read(at("terrain/war3map.w3e") ?? throw new InvalidDataException("no such file")); } catch (InvalidDataException e) { throw new UserError("NO_TERRAIN", "terrain cannot be read: " + e.Message); }
        var w = at("terrain/war3map.wpm"); if (w is not null && w.Length != 16 + t.Width * t.Height * 16) w = null;
        return new(t, PlayField.Of(t, J("info.json")), w, J("placed/units.json")?["units"]?.AsArray() ?? [], J("placed/doodads.json")?["doodads"]?.AsArray() ?? [],
            (J("placed/regions.json")?["regions"]?.AsArray() ?? []).Select(r => (r!["name"]!.GetValue<string>(), new[] { Dbl(r["left"]), Dbl(r["bottom"]), Dbl(r["right"]), Dbl(r["top"]) })).ToList());
    }
    Placed Thing(string list, JsonNode u)
    {
        var id = u["id"]!.GetValue<string>(); var k = id == "sloc" ? null : KindOn(list, id); int n = (int)Dbl(u["n"]), owner = (int)Dbl(u["owner"]);
        var mark = id == "sloc" ? Mark.Start : list == "doodads" ? k?.Name == "destructable" ? Prop(k, id, "btar")?.Contains("tree") == true ? Mark.Tree : Mark.Gate : Mark.Doodad : k?.Name == "item" ? Mark.Item : k is not null && Prop(k, id, "ubdg") == "1" ? Mark.Building : Mark.Unit;
        return new(mark, n, id, id == "sloc" ? "start" : k is null ? id : Short(Name(k, id)), Dbl(u["x"]), Dbl(u["y"]), Dbl(u["angle"]), mark == Mark.Unit && k is not null ? PropNum(k, id, "ucol", 32) : mark == Mark.Building ? 112 : 32, owner);
    }
    double[] Frame(Shot s, Scenery m)
    {
        if (s.Rect is { } r) return r[0] < r[2] && r[1] < r[3] ? r : throw new UserError("BAD_VALUE", "rect: the order is left, bottom, right, top");
        if (Focus(s, m) is { } p) { double d = s.Distance ?? 1536; return [p[0] - d, p[1] - d, p[0] + d, p[1] + d]; } return [m.Field.X, m.Field.Y, m.Field.X + m.Field.W, m.Field.Y + m.Field.H];
    }
    static double[]? Focus(Shot s, Scenery m)
    {
        if (s.N is { } n) { var u = m.Units.Concat(m.Doodads).FirstOrDefault(x => (int)Dbl(x!["n"], -1) == n) ?? throw new UserError("NOT_FOUND", $"the map has no #{n}", "find shows the numbers"); return [Dbl(u["x"]), Dbl(u["y"])]; }
        if (s.At is { } a && !m.T.Inside(a[0], a[1])) throw new UserError("OUT_OF_MAP", $"point {a[0]:0}, {a[1]:0} is beyond the map edge"); return s.At;
    }
    string Save(string? output, string name, byte[] image)
    {
        var p = output is null ? Project.At("build/render/" + name) : Path.GetFullPath(output); var ext = Path.GetExtension(name); if (!Path.GetExtension(p).Equals(ext, StringComparison.OrdinalIgnoreCase)) p += ext;
        Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllBytes(p, image); return p;
    }
    static JsonArray Nums(params double[] v) => new(v.Select(x => (JsonNode)Math.Round(x, 2)).ToArray());

    // ---------- scheme ----------
    public JsonObject RenderMap(Shot s)
    {
        var m = Load(); var on = LayersOf(s, "units", "doodads", "regions", "grid", "labels"); var rect = Frame(s, m); int size = s.Size ?? 1000; if (size is < 200 or > 3000) throw new UserError("BAD_VALUE", "size: from 200 to 3000"); var plan = new Plan(rect, size);
        var units = m.Units.Select(u => Thing("units", u!)).ToList(); var things = new List<Placed>(); if (on.Contains("doodads")) things.AddRange(m.Doodads.Select(u => Thing("doodads", u!))); if (on.Contains("units")) things.AddRange(units);
        bool[]? ground = null; List<Change>? changes = null; var diff = new JsonObject();
        if (s.Diff is { } rev)
        {
            using var h = new History(Project); if (rev < 0 || rev > h.Head) throw new UserError("BAD_VALUE", $"diff: edit number from 0 to {h.Head}"); var old = Load(h.At(rev)); changes = [];
            if (old.T.Columns == m.T.Columns && old.T.Rows == m.T.Rows) { ground = new bool[m.T.Corners.Length]; for (int i = 0; i < ground.Length; i++) { ref var a = ref old.T.Corners[i]; ref var b = ref m.T.Corners[i]; ground[i] = a.Ground != b.Ground || a.Layer != b.Layer || a.Tile != b.Tile || a.Flags != b.Flags || a.HasWater && a.Water != b.Water; } }
            foreach (var (list, now, was) in new[] { ("units", m.Units, old.Units), ("doodads", m.Doodads, old.Doodads) })
            {
                var o = was.GroupBy(u => (int)Dbl(u!["n"])).ToDictionary(g => g.Key, g => g.First()!); var seen = new HashSet<int>();
                foreach (var u in now) { int n = (int)Dbl(u!["n"]); seen.Add(n); if (!o.TryGetValue(n, out var p) || p["id"]!.ToString() != u["id"]!.ToString()) changes.Add(new(Thing(list, u), "added", null)); else if (Math.Abs(Dbl(p["x"]) - Dbl(u["x"])) + Math.Abs(Dbl(p["y"]) - Dbl(u["y"])) > 1) changes.Add(new(Thing(list, u), "moved", (Dbl(p["x"]), Dbl(p["y"])))); }
                foreach (var (n, u) in o) if (!seen.Contains(n)) changes.Add(new(Thing(list, u), "removed", null));
            }
            diff["since"] = rev; diff["groundPoints"] = ground?.Count(x => x) ?? 0; foreach (var g in changes.GroupBy(c => c.Kind)) diff[g.Key] = g.Count();
        }
        var img = plan.Draw(m.T, m.Field, MapGame, on.Contains("pathing") ? m.Paths : null, things, on.Contains("regions") ? m.Regions : [], on.Contains("grid"), on.Contains("labels"), ground, changes);
        var r = new JsonObject { ["path"] = Save(s.Output, "map.png", img), ["size"] = Nums(plan.Width, plan.Height), ["rect"] = Nums(rect), ["unitsPerPixel"] = Math.Round(plan.UnitsPerPixel, 3), ["toMap"] = string.Create(CultureInfo.InvariantCulture, $"x = {rect[0]:0.##} + (px - {plan.Origin.X}) * {plan.UnitsPerPixel:0.###}, y = {rect[3]:0.##} - (py - {plan.Origin.Y}) * {plan.UnitsPerPixel:0.###}") };
        if (plan.Grid > 0) r["grid"] = plan.Grid; if (diff.Count > 0) r["diff"] = diff; if (plan.HiddenLabels > 0) r["labelsHidden"] = $"{plan.HiddenLabels}, did not fit: take a smaller rect";
        var inside = units.Where(u => u.X >= rect[0] && u.X <= rect[2] && u.Y >= rect[1] && u.Y <= rect[3]).ToList(); r["inFrame"] = inside.Count;
        r["objects"] = new JsonArray(inside.Take(s.Limit).Select(u => { var p = plan.At(u.X, u.Y); return (JsonNode)new JsonObject { ["n"] = u.N, ["id"] = u.Id, ["name"] = u.Name, ["x"] = Math.Round(u.X), ["y"] = Math.Round(u.Y), ["px"] = Nums(Math.Round(p.X), Math.Round(p.Y)) }; }).ToArray()); return r;
    }

    // ---------- scene ----------
    public static readonly string[] Views = ["game", "over", "top"];
    static string Pack<T>(T[] a) where T : struct => Convert.ToBase64String(System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan()));

    public JsonObject RenderScene(Shot s)
    {
        var m = Load(); var t = m.T; var on = LayersOf(s, "units", "doodads", "labels"); var view = s.View ?? (s.At is null && s.N is null && s.Camera is null ? "over" : "game"); if (!Views.Contains(view)) throw new UserError("BAD_VALUE", $"unknown kind {view}", Views);
        int w = s.Size ?? 1280; if (w is < 320 or > 2560) throw new UserError("BAD_VALUE", "size: width from 320 to 2560"); int h = view == "top" ? (int)Math.Clamp(w * (Frame(s, m) is var q ? (q[3] - q[1]) / (q[2] - q[0]) : 1), w / 4.0, w * 1.5) : w * 9 / 16; if (view == "top" && s.Size is null) { double k = Math.Min(1, 1000.0 / h); w = (int)(w * k); h = (int)(h * k); }
        var relief = new Relief(t, MapGame); float off = new Pathing(MapGame).WaterOffset(t.Tileset); int cols = t.Columns; var z = new float[t.Corners.Length]; var ground = new float[z.Length]; var water = new float[z.Length];
        for (int i = 0; i < z.Length; i++) { ref var c = ref t.Corners[i]; z[i] = t.Surface(i % cols, i / cols); ground[i] = (c.Ground - 0x2000) / 4f; water[i] = (c.Water - 0x2000) / 4f + off; }
        var scene = new JsonObject
        {
            ["size"] = new JsonArray(w, h), ["x"] = t.OffsetX, ["y"] = t.OffsetY, ["width"] = t.Width, ["height"] = t.Height, ["playable"] = Nums(m.Field.X, m.Field.Y, m.Field.X + m.Field.W, m.Field.Y + m.Field.H), ["surface"] = Pack(z), ["ground"] = Pack(ground),
            ["textures"] = new JsonArray(relief.Textures.Select(x => (JsonNode)x).ToArray()), ["cliffTextures"] = new JsonArray(relief.CliffTextures.Select(x => (JsonNode)x).ToArray()), ["layers"] = Pack(relief.Layers.SelectMany(l => new[] { l.Tile, l.Texture, l.Cell, l.Base ? 1 : 0 }).ToArray()),
            ["cliffs"] = new JsonArray(relief.Pieces.Select(p => (JsonNode)new JsonArray(p.Model, p.Type, p.X, p.Y, p.Z)).ToArray()), ["labels"] = on.Contains("labels"), ["camera"] = Camera(s, m, view),
        };
        if (File.Exists(Project.At("terrain/war3map.shd"))) scene["shadow"] = Convert.ToBase64String(File.ReadAllBytes(Project.At("terrain/war3map.shd")).Select(b => b > 0 ? (byte)255 : (byte)0).ToArray());
        var wet = Enumerable.Range(0, t.Width * t.Height).Where(i => { int x = i % t.Width, y = i / t.Width; return t.At(x, y).HasWater || t.At(x + 1, y).HasWater || t.At(x, y + 1).HasWater || t.At(x + 1, y + 1).HasWater; }).ToArray();
        if (wet.Length > 0)
        {
            var row = MapGame.Table(@"TerrainArt\Water.slk"); var key = t.Tileset + "Sha"; JsonArray C(string p) => new("RGBA".Select(c => (JsonNode)(double.TryParse(row.Get(key, $"{p}_{c}"), CultureInfo.InvariantCulture, out var v) ? v : 128)).ToArray());
            scene["water"] = new JsonObject { ["levels"] = Pack(water), ["tiles"] = new JsonArray(wet.Select(i => (JsonNode)i).ToArray()), ["texture"] = (row.Get(key, "texFile") ?? @"ReplaceableTextures\Water\Water") + "00.blp", ["shallow"] = new JsonArray(C("Smin"), C("Smax")), ["deep"] = new JsonArray(C("Dmin"), C("Dmax")) };
        }
        if (on.Contains("pathing") && m.Paths is not null) scene["pathing"] = Convert.ToBase64String(m.Paths.AsSpan(16)); if (on.Contains("grid")) scene["grid"] = view == "game" ? 256 : Math.Max(512, (int)Math.Pow(2, Math.Ceiling(Math.Log2(Math.Max(m.Field.W, m.Field.H) / 14))));
        if (on.Contains("regions")) scene["regions"] = new JsonArray(m.Regions.Select(r => (JsonNode)new JsonObject { ["name"] = r.Name, ["rect"] = Nums(r.Rect) }).ToArray());
        var list = new JsonArray(); var stubs = new SortedSet<string>(); if (on.Contains("units")) foreach (var u in m.Units) list.Add(Actor("units", u!, t, stubs)); if (on.Contains("doodads")) foreach (var u in m.Doodads) list.Add(Actor("doodads", u!, t, stubs)); scene["objects"] = list;
        var (img, info, missing) = Browser.Shoot(scene, Assets(t.Tileset));
        var res = new JsonObject { ["path"] = Save(s.Output, "scene.jpg", img), ["size"] = Nums(w, h), ["view"] = s.Camera is { } cn ? $"camera {cn}" : view, ["ground"] = info["corners"]!.DeepClone(), ["groundNote"] = "map points at the corners and center of the frame, null is sky", ["ramps"] = relief.Ramps, ["inFrame"] = info["inFrame"]!.DeepClone() };
        if (info["labelsHidden"]!.GetValue<int>() is > 0 and var hid) res["labelsHidden"] = hid; Problems(res, stubs, relief.Missing, missing, info); var o = info["objects"]!.AsArray(); res["objects"] = new JsonArray(o.Take(s.Limit).Select(x => x!.DeepClone()).ToArray()); return res;
    }
    static void Problems(JsonObject r, IEnumerable<string> stubs, IEnumerable<string> cliffs, string[] missing, JsonObject info)
    {
        // Draft names that the game asks for and does not have itself are of no interest to the agent.
        var a = stubs.Concat(cliffs.Select(c => "no cliff model " + c)).Concat(missing.Where(n => !n.Contains("ReplaceableTextures\\Team", StringComparison.OrdinalIgnoreCase) && !n.StartsWith("Splats", StringComparison.OrdinalIgnoreCase) && !n.StartsWith("UI\\", StringComparison.OrdinalIgnoreCase) && !n.Contains("undefined") && n.Trim('\\').Length > 0).Select(n => "no file " + n)).ToArray();
        if (a.Length > 0) r["missing"] = new JsonArray(a.Take(20).Select(x => (JsonNode)x).ToArray()); if (info["note"] is { } n2) r["note"] = n2.DeepClone();
    }

    JsonNode Actor(string list, JsonNode u, Terrain t, ISet<string> stubs)
    {
        var id = u["id"]!.GetValue<string>(); double x = Dbl(u["x"]), y = Dbl(u["y"]); var k = id == "sloc" ? null : KindOn(list, id); int va = (int)Dbl(u["variation"]); var (model, stub) = Model(k, id, va); if (stub) stubs.Add($"{id}: {(k is null ? "no such object" : "no model " + (Prop(k, id, k.Name switch { "unit" => "umdl", "item" => "ifil", "destructable" => "bfil", _ => "dfil" }) ?? "(empty field)"))}");
        double z = list == "units" && t.Inside(x, y) ? t.HeightAt(x, y) : Dbl(u["z"]), s = k?.Name switch { "unit" => PropNum(k, id, "usca", 1), "item" => PropNum(k, id, "isca", 1), _ => 1 }; if (k?.Name == "unit") z += PropNum(k, id, "umvh", 0);
        var o = new JsonObject { ["m"] = model, ["x"] = x, ["y"] = y, ["z"] = z, ["a"] = Dbl(u["angle"]), ["s"] = Nums(Dbl(u["sx"], 1) * s, Dbl(u["sy"], 1) * s, Dbl(u["sz"], 1) * s), ["n"] = (int)Dbl(u["n"]), ["id"] = id }; Look(o, k, id, va); if (stub) o["stub"] = true;
        if (list == "units") { int owner = (int)Dbl(u["color"], -1) is >= 0 and var c ? c : (int)Dbl(u["owner"]); o["team"] = Math.Clamp(owner, 0, 12); o["label"] = true; o["name"] = id == "sloc" ? $"start {(int)Dbl(u["owner"]) + 1}" : k is null ? id : Short(Name(k, id)); if (k?.Name == "item") o["color"] = "#ffd24a"; }
        return o;
    }
    /// <summary>Tinting and the replaceable texture.</summary>
    void Look(JsonObject o, Kind? k, string id, int variation)
    {
        if (k is null) return; string[] f = k.Name switch { "unit" => ["uclr", "uclg", "uclb"], "item" => ["iclr", "iclg", "iclb"], "destructable" => ["bvcr", "bvcg", "bvcb"], _ => ["dvr1", "dvg1", "dvb1"] }; var c = f.Select(x => PropNum(k, id, x, 255, k.Name == "doodad" ? variation + 1 : 1) / 255).ToArray(); if (c.Any(v => v < .999)) o["c"] = Nums(c);
        if (k.Name == "destructable" && Prop(k, id, "btxf") is { Length: > 2 } tex && PropNum(k, id, "btxi", 0) is > 0 and var n) { o["tex"] = Regex.Replace(tex, @"\.(blp|tga)$", "", RegexOptions.IgnoreCase) + ".blp"; o["texId"] = (int)n; }
    }

    JsonObject Camera(Shot s, Scenery m, string view)
    {
        const double Fov = 49.8; if (s.Camera is { } name)
        {
            var c = (Project.Json("placed/cameras.json")?["cameras"]?.AsArray() ?? []).FirstOrDefault(x => x!["name"]!.GetValue<string>() == name) ?? throw new UserError("NOT_FOUND", $"the map has no camera {name}", (Project.Json("placed/cameras.json")?["cameras"]?.AsArray() ?? []).Take(10).Select(x => x!["name"]!.GetValue<string>()).ToArray());
            double x = Dbl(c["x"]), y = Dbl(c["y"]); return new() { ["to"] = Nums(x, y, (m.T.Inside(x, y) ? m.T.HeightAt(x, y) : 0) + Dbl(c["zOffset"])), ["distance"] = Math.Max(50, Dbl(c["distance"], 1650)), ["pitch"] = 360 - Dbl(c["attack"], 304), ["yaw"] = Dbl(c["rotation"], 90), ["fov"] = Math.Clamp(Dbl(c["fov"], 70) * Fov / 70, 5, 120) };
        }
        if (view == "game")
        {
            var p = Focus(s, m) ?? (m.Units.FirstOrDefault(u => u!["id"]!.GetValue<string>() == "sloc") is { } sl ? [Dbl(sl["x"]), Dbl(sl["y"])] : [m.Field.X + m.Field.W / 2, m.Field.Y + m.Field.H / 2]);
            return new() { ["to"] = Nums(p), ["distance"] = Range("distance", s.Distance ?? 1650, 100, 20000), ["pitch"] = Range("pitch", s.Pitch ?? 56, 1, 89), ["yaw"] = s.Yaw ?? 90, ["fov"] = Fov };
        }
        var r = Frame(s, m); double w = r[2] - r[0], h = r[3] - r[1]; if (view == "top") return new() { ["to"] = Nums(r[0] + w / 2, r[1] + h / 2), ["span"] = Nums(w, h) };
        bool side = Math.Abs(Math.Cos((s.Yaw ?? 90) * Math.PI / 180)) > .7; if (side) (w, h) = (h, w); return new() { ["to"] = Nums((r[0] + r[2]) / 2 - Math.Cos((s.Yaw ?? 90) * Math.PI / 180) * h * .07, (r[1] + r[3]) / 2 - Math.Sin((s.Yaw ?? 90) * Math.PI / 180) * h * .07), ["distance"] = Math.Max(h * 1.08, w * .78), ["pitch"] = Range("pitch", s.Pitch ?? 52, 5, 89), ["yaw"] = s.Yaw ?? 90, ["fov"] = Fov };
    }
    static double Range(string n, double v, double a, double b) => v >= a && v <= b ? v : throw new UserError("BAD_VALUE", $"{n}: from {a} to {b}");

    // ---------- card ----------
    public JsonObject RenderObject(string id, string? output)
    {
        var k = GameData.Kinds.FirstOrDefault(x => Known(x, id)) ?? throw new UserError("NOT_FOUND", $"no object {id}", "find or data find search by name"); string P(string f, int l = 1) => Prop(k, id, f, l) ?? ""; double N(string f, int l = 1) => PropNum(k, id, f, 0, l); static string Z(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        var stats = new List<(string, string)>(); var texts = new List<(string Title, string Text)>(); var icons = new List<(string Icon, string Name, string Id)>(); var notes = new List<string>(); string icon = ""; void S(string n, string v) { if (v is not ("" or "0" or "-" or "_")) stats.Add((n, v)); } int levels = 1; Kind ab = GameData.KindOf("ability");
        void Icons(string ids) { foreach (var a in ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) if (a is not "_") icons.Add(Known(ab, a) ? (Prop(ab, a, "aart") ?? "", Short(Name(ab, a)), a) : ("", "no such ability", a)); }
        switch (k.Name)
        {
            case "unit":
                bool hero = char.IsUpper(id[0]) && P("uhab").Length > 2; icon = P("uico"); S("Hit points", Z(N("uhpm"))); S("Mana", Z(N("umpm"))); S("Armor", Z(N("udef"))); if (N("ua1d") > 0) S("Damage", $"{Z(N("ua1b") + N("ua1d"))}-{Z(N("ua1b") + N("ua1d") * N("ua1s"))}"); S("Range", Z(N("ua1r"))); S("Speed", Z(N("umvs")));
                S("Gold", Z(N("ugol"))); S("Lumber", Z(N("ulum"))); S("Food", Z(N("ufoo"))); if (hero) { S("Strength", $"{Z(N("ustr"))} +{Z(N("ustp"))}"); S("Agility", $"{Z(N("uagi"))} +{Z(N("uagp"))}"); S("Intelligence", $"{Z(N("uint"))} +{Z(N("uinp"))}"); if (P("upro") is { Length: > 0 } pn) texts.Add(("", "Names: " + pn)); }
                texts.Add((P("utip"), P("utub"))); if (hero) Icons(P("uhab")); Icons(P("uabi")); break;
            case "item": icon = P("iico"); S("Gold", Z(N("igol"))); S("Lumber", Z(N("ilum"))); S("Charges", Z(N("iuse"))); S("Level", Z(N("ilev"))); texts.Add((P("utip"), P("utub"))); if (P("ides") is { Length: > 0 } d && d != P("utub")) texts.Add(("", d)); Icons(P("iabi")); break;
            case "ability":
                levels = (int)Math.Max(1, PropNum(k, id, "alev", 1)); icon = P("aart"); string All(string f) => string.Join(" / ", Enumerable.Range(1, Math.Min(levels, 6)).Select(l => Z(N(f, l))).Distinct()); S("Levels", levels.ToString()); S("Mana", All("amcs")); S("Cooldown", All("acdn")); S("Range", All("aran")); S("Area", All("aare")); S("Duration", All("adur"));
                if (P("aher") == "1") texts.Add((P("aret").Replace("%d", "1"), P("arut"))); for (int l = 1; l <= Math.Min(levels, 4); l++) if (l == 1 || P("aub1", l) != P("aub1", l - 1) || P("atp1", l) != P("atp1", l - 1)) texts.Add((P("atp1", l), P("aub1", l))); break;
            case "upgrade": icon = P("gar1"); levels = (int)Math.Max(1, PropNum(k, id, "glvl", 1)); S("Levels", levels.ToString()); for (int l = 1; l <= Math.Min(levels, 4); l++) texts.Add((P("gtp1", l), P("gub1", l))); break;
            case "buff": icon = P("fart"); texts.Add((P("ftip"), P("fube"))); break;
            case "destructable": S("Hit points", Z(N("bhps"))); S("Variations", Z(N("bvar"))); break; default: S("Variations", Z(N("dvar"))); break;
        }
        string Fill(string text) => Ref().Replace(text, r => Lookup(r.Groups[1].Value, r.Groups[2].Value, r.Groups[3].Value is { Length: > 0 } l ? int.Parse(l) : 1) is { } v ? r.Groups[4].Success && double.TryParse(v, CultureInfo.InvariantCulture, out var n) ? Z(n * 100) : double.TryParse(v, CultureInfo.InvariantCulture, out var n2) ? Z(n2) : v : Bad(r.Value)); string Bad(string v) { notes.Add($"a tooltip reference did not resolve: {v}"); return v; }
        // Icon paths in the data may have .tga or no extension.
        static string Blp(string p) => p.Length < 3 ? "" : Path.HasExtension(p) ? p : p + ".blp";
        var card = new JsonObject { ["title"] = Short(Name(k, id)), ["subtitle"] = $"{id}  {k.Name}{(Objects().FirstOrDefault(o => o.K == k && o.Id == id) is { Base: { } b } own && own.Id == id && b != id ? $", base {b}" : "")}", ["icon"] = Blp(icon) };
        card["stats"] = new JsonArray(stats.Select(x => (JsonNode)new JsonArray(x.Item1, x.Item2)).ToArray()); card["texts"] = new JsonArray(texts.Where(x => x.Title.Length + x.Text.Length > 0).Select(x => (JsonNode)new JsonObject { ["title"] = Fill(x.Title), ["text"] = Fill(x.Text) }).ToArray()); card["icons"] = new JsonArray(icons.Take(16).Select(x => (JsonNode)new JsonObject { ["icon"] = Blp(x.Icon), ["name"] = x.Name, ["id"] = x.Id }).ToArray());
        var list = new JsonArray(); var stubs = new List<string>();
        if (k.Name is "unit" or "item" or "destructable" or "doodad") { var (model, stub) = Model(k, id); if (stub) stubs.Add($"{id}: no model {P(k.Name switch { "unit" => "umdl", "item" => "ifil", "destructable" => "bfil", _ => "dfil" })}"); double sc = k.Name == "unit" ? PropNum(k, id, "usca", 1) : 1; var o = new JsonObject { ["m"] = model, ["x"] = 0, ["y"] = 0, ["z"] = 0, ["a"] = k.Name == "unit" ? 300 : 270, ["s"] = Nums(sc, sc, sc), ["team"] = 0 }; Look(o, k, id, 0); list.Add((JsonNode)o); }
        var (img, info, missing) = Browser.Shoot(new() { ["card"] = card, ["objects"] = list }, Assets((Project.Json("info.json")?["tileset"]?.ToString() ?? "L")[0]));
        var res = new JsonObject { ["path"] = Save(output, $"object-{string.Concat(id.Select(c => char.IsAsciiLetterOrDigit(c) ? char.IsUpper(c) ? c + "_" : c.ToString() : $"x{(int)c:x2}"))}.png", img), ["size"] = info["size"]!.DeepClone(), ["id"] = id, ["name"] = Short(Name(k, id)) };
        if (icon.Length < 3 && k.Name is not ("destructable" or "doodad")) notes.Add("no icon is set"); Problems(res, stubs, [], missing, info); if (notes.Count > 0) res["notes"] = new JsonArray(notes.Distinct().Select(x => (JsonNode)x).ToArray()); return res;
    }
    /// <summary>Value behind a tooltip reference: <A000,DataA1>, <hfoo,realHP>, <A000,Cool2>.</summary>
    string? Lookup(string id, string col, int level)
    {
        foreach (var k in GameData.Kinds) if (Known(k, id))
        {
            var row = Objects().FirstOrDefault(o => o.K == k && o.Id == id); var from = MapGame.Has(k, id) ? id : row.Base; var code = k.Name == "ability" ? MapGame.Table("AbilityData").Get(from ?? id, "code") ?? from : from; int data = col.Length == 5 && col.StartsWith("Data") ? char.ToUpper(col[4]) - 'A' + 1 : 0;
            var f = MapGame.Fields(k).FirstOrDefault(x => data > 0 ? x.Data == data && x.Specific.Split(',').Any(q => q == code || q == from || q == id) : x.Data == 0 && x.Name.Equals(col, StringComparison.OrdinalIgnoreCase)); if (f is not null && Prop(k, id, f.Id, level) is { } v) return v;
            foreach (var t in k.Tables) foreach (var c in new[] { col + level, col }) if (MapGame.Table(t).Get(from ?? id, c) is { } w) return w;
        }
        return null;
    }
    [GeneratedRegex(@"<(\w{4}),([A-Za-z]+)(\d*)(,%)?>")] private static partial Regex Ref();
}
