using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using W3Kit.Edit;
using W3Kit.Formats;
using W3Kit.Game;

namespace W3Kit.Check;

public sealed record Issue(string Rule, bool Error, string Where, string Message)
{
    public string Key => $"{Rule}|{Where}|{Message}";
    public JsonObject Json() => new() { ["rule"] = Rule, ["severity"] = Error ? "error" : "warning", ["where"] = Where, ["message"] = Message };
}

/// <summary>Map check rules that do not need the game.</summary>
public sealed class Checker(MapView map, GameData game, string pjass)
{
    readonly List<Issue> _r = [];
    void Bad(string rule, string where, string message) => _r.Add(new(rule, true, where, message));
    void Warn(string rule, string where, string message) => _r.Add(new(rule, false, where, message));

    /// <param name="deep">Parse imported models too: during an edit the edit itself checks them.</param>
    public List<Issue> Run(bool script = true, bool deep = false)
    {
        var t = Terrain(); Objects(); Placed(t); Reach(t); Media(deep); Texts(); if (script) Script();
        return _r.DistinctBy(i => i.Key).OrderBy(i => !i.Error).ToList();
    }

    public Terrain? Ground() { try { return map.Terrain("war3map.w3e") is { } w ? Formats.Terrain.Read(w) : null; } catch (InvalidDataException) { return null; } }
    string? Prop(string id, string field)
    {
        foreach (var kind in new[] { "destructable", "doodad" })
        {
            var k = GameData.KindOf(kind); var c = map.Json($"objects/{k.File}.json")?["custom"]!.AsArray().FirstOrDefault(x => x!["id"]!.GetValue<string>() == id); var b = c?["base"]!.GetValue<string>() ?? id; if (!game.Has(k, b)) continue;
            if (c is not null && game.Fields(k).FirstOrDefault(f => f.Name.Equals(field, StringComparison.OrdinalIgnoreCase)) is { } f && ((c["set"] as JsonObject)?.FirstOrDefault(s => s.Key[..4] == f.Id).Value ?? (c["mods"] as JsonArray)?.FirstOrDefault(m => m![0]!.GetValue<string>()[..4] == f.Id)?[1]) is { } v) return v.ToString(); return game.Table(k.Tables[0]).Get(b, field);
        }
        return null;
    }
    /// <summary>Pathing together with trees and gates: the file does not have them, the game adds them itself.</summary>
    public byte[]? Paths(Terrain t)
    {
        if (map.Terrain("war3map.wpm") is not { } p || p.Length != 16 + t.Width * t.Height * 16) return null; p = (byte[])p.Clone(); var paths = new World.Pathing(game); var tex = new Dictionary<string, (string?, double)>();
        foreach (var u in map.Json("placed/doodads.json")?["doodads"]?.AsArray() ?? [])
        {
            var id = u!["id"]!.GetValue<string>(); double V(string k, double d = 0) => u[k] is { } v ? OpArgs.ToNum(v) ?? d : d;
            if (!tex.TryGetValue(id, out var x)) tex[id] = x = (Prop(id, "pathTex"), double.TryParse(Prop(id, "fixedRot"), System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : -1); if (x.Item1 is { Length: > 4 } && ((int)V("flags", 2) & 2) != 0) paths.Stamp(p, t, new(x.Item1, V("x"), V("y"), x.Item2 >= 0 ? x.Item2 : V("angle")));
        }
        return p;
    }
    /// <summary>Units do not stand in walls, start locations are connected on foot.</summary>
    void Reach(Terrain? t)
    {
        if (t is null || map.Json("placed/units.json")?["units"] is not JsonArray units || Paths(t) is not { } p) return; var w = new World.Walk(p, t.Width * 4, t.OffsetX, t.OffsetY); var starts = new List<(int Owner, int Cell)>(); var bal = game.Table("UnitBalance"); var data = game.Table("UnitData");
        var custom = map.Json("objects/units.json")?["custom"]!.AsArray().GroupBy(c => c!["id"]!.GetValue<string>()).ToDictionary(g => g.Key, g => g.First()!["base"]!.GetValue<string>()) ?? [];
        foreach (var u in units)
        {
            var id = u!["id"]!.GetValue<string>(); int c = w.Cell(OpArgs.ToNum(u["x"]!) ?? 0, OpArgs.ToNum(u["y"]!) ?? 0); if (c < 0) continue; if (id == "sloc") { if (w.Near(c) is >= 0 and var n) starts.Add(((int)(OpArgs.ToNum(u["owner"]!) ?? 0), n)); else Warn("BLOCKED", $"start location of player {u["owner"]}", "stands where walking is impossible"); continue; }
            var b = custom.GetValueOrDefault(id, id); if (w.Free(c) || !game.Has(GameData.KindOf("unit"), b) || bal.Get(b, "isbldg") == "1" || data.Get(b, "movetp") is not ("foot" or "horse")) continue; Warn("BLOCKED", $"units #{u["n"]} {id}", "stands where walking is impossible: water, cliff or doodad");
        }
        if (starts.Count > 1) { var d = w.From(starts[0].Cell); foreach (var (o, c) in starts.Skip(1)) if (d[c] < 0) Warn("REACH", $"start location of player {o}", $"not reachable on foot from the start location of player {starts[0].Owner}"); }
    }

    Terrain? Terrain()
    {
        if (map.Terrain("war3map.w3e") is not { } w) { Bad("TERRAIN", "war3map.w3e", "no terrain file"); return null; }
        Terrain t; try { t = Formats.Terrain.Read(w); } catch (InvalidDataException e) { Bad("TERRAIN", "war3map.w3e", e.Message); return null; }
        int cells = t.Width * t.Height * 16;
        if (map.Terrain("war3map.wpm") is { } p && p.Length != 16 + cells) Bad("TERRAIN", "war3map.wpm", $"size {p.Length}, the terrain needs {16 + cells}");
        if (map.Terrain("war3map.shd") is { } s && s.Length != cells) Bad("TERRAIN", "war3map.shd", $"size {s.Length}, the terrain needs {cells}");
        if (t.Tiles.Length > 16) Bad("TERRAIN", "war3map.w3e", $"ground types {t.Tiles.Length}, more than 16 is not allowed");
        if (t.HasForeignTiles && t.CustomTileset == 0) Bad("TILESET", "war3map.w3e", "ground of another tileset without the custom tileset flag, World Editor always sets it. Paint any foreign ground again with terrain.tile, it sets the flag");
        var tiles = game.Table(@"TerrainArt\Terrain.slk"); foreach (var c in t.Tiles) if (!tiles.Has(c)) Warn("TILE", "war3map.w3e", $"no ground type {c}");
        if (map.Json("info.json") is { } i)
        {
            int V(string k) => i[k]!.GetValue<int>(); if (V("playableWidth") + V("margin.left") + V("margin.right") != t.Width || V("playableHeight") + V("margin.bottom") + V("margin.top") != t.Height) Warn("SIZE", "info.json", "map size in the settings does not match the terrain");
            if (i["players"]!.AsArray().Count is 0 or > 12) Bad("PLAYERS", "info.json", "the map must have from 1 to 12 players");
            if (i["players"]!.AsArray().Count == 1) Warn("SOLO", "info.json", "the map has a single slot: the game will ask for an opponent and will not start. Add a computer player in another force, new --players 1 creates it for you");
        }
        return t;
    }

    readonly Dictionary<string, HashSet<string>> _custom = [];
    bool Known(string kind, string id)
    {
        if (!_custom.TryGetValue(kind, out var s)) _custom[kind] = s = map.Json($"objects/{GameData.KindOf(kind).File}.json")?["custom"]!.AsArray().Select(x => x!["id"]!.GetValue<string>()).ToHashSet() ?? [];
        return s.Contains(id) || game.Has(GameData.KindOf(kind), id);
    }
    static readonly Dictionary<string, string[]> Refs = new()
    {
        ["abilityList"] = ["ability"], ["heroAbilityList"] = ["ability"], ["abilCode"] = ["ability"], ["unitList"] = ["unit"], ["unitCode"] = ["unit"], ["itemList"] = ["item"],
        ["upgradeList"] = ["upgrade"], ["upgradeCode"] = ["upgrade"], ["techList"] = ["unit", "upgrade"], ["buffList"] = ["buff"], ["effectList"] = ["buff"],
    };
    /// <summary>The longest text of an object field in UTF-8 bytes: a Cyrillic letter takes two.</summary>
    public const int MaxText = 1023;
    void Objects()
    {
        var own = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var k in GameData.Kinds) if (map.Json($"objects/{k.File}.json") is { } o)
        {
            var fields = game.Fields(k).ToDictionary(f => f.Id); var ids = new HashSet<string>();
            foreach (var table in new[] { "changed", "custom" }) foreach (var x in o[table]!.AsArray())
            {
                string b = x!["base"]!.GetValue<string>(), id = table == "custom" ? x["id"]!.GetValue<string>() : b, at = $"{k.Name} {id}";
                if (table == "custom" && !ids.Add(id)) Bad("DUPLICATE_ID", at, "id is declared twice"); if (table == "custom" && GameData.SharesTexts(k)) { if ((game.Twin(id) ?? (own.TryGetValue(id, out var o2) && o2 != id ? o2 : null)) is { } twin) Bad("ID_CASE", at, $"the id differs from {twin} only in letter case: the game mixes up their data and can crash while loading"); own.TryAdd(id, id); }
                if (!Known(k.Name, b)) Bad("BASE", at, $"no base {b}");
                var mods = x["mods"] is JsonArray m ? m.Select(q => (K: q![0]!.GetValue<string>(), V: q[1]!)) : x["set"]!.AsObject().Select(q => (K: q.Key, V: q.Value!));
                foreach (var (key, v) in mods)
                {
                    if (v.GetValueKind() == JsonValueKind.String && Encoding.UTF8.GetByteCount(v.GetValue<string>()) is > MaxText and var size) Bad("TEXT_TOO_LONG", at, $"{key}: {size} bytes, the game takes at most {MaxText} and drops this and all later objects of the file");
                    if (key.Length < 4 || !fields.TryGetValue(key[..4], out var f)) { Warn("FIELD", at, $"field {key} does not exist in 1.27b"); continue; }
                    if (v.GetValueKind() != JsonValueKind.String || v.GetValue<string>() is not { Length: > 0 } s || s is "_" or "-") continue;
                    if (Refs.TryGetValue(f.Type, out var kinds)) foreach (var c in s.Split(',').Select(c => c.Trim())) if (c.Length == 4 && !Regex.IsMatch(c, "^(HERO|TALT|TWN[1-9]|none)$") && !kinds.Any(q => Known(q, c))) Warn("REFERENCE", at, $"{f.Id} ({f.Label}): no object {c}");
                    if (f.Type is "icon" or "texture" or "model" or "modelList") foreach (var p in s.Split(',')) if (!Exists(p.Trim(), f.Type.StartsWith("model"))) Warn("FILE", at, $"{f.Id} ({f.Label}): no file {p.Trim()}");
                }
            }
        }
    }
    /// <summary>Import, sounds and cameras: files are in place, the script creates them, models have their textures.</summary>
    void Media(bool deep)
    {
        var script = map.Script() is { } text ? new JassScript(text) : null;
        foreach (var i in map.Json("imports.json")?["imports"]?.AsArray() ?? [])
        {
            var p = i!["path"]!.GetValue<string>(); var full = map.HasFile(p) ? p : @"war3mapImported\" + p; if (!map.HasFile(full)) { Warn("IMPORT", p, "listed in the import table, but the map has no such file"); continue; }
            if (!deep || !full.EndsWith(".mdx", StringComparison.OrdinalIgnoreCase) || map.Read(full) is not { } d) continue;
            try { foreach (var m in ModelProblems(Mdx.Read(d), q => Exists(q, q.EndsWith("mdl", StringComparison.OrdinalIgnoreCase) || q.EndsWith("mdx", StringComparison.OrdinalIgnoreCase)))) Warn("MODEL", full, m); } catch (InvalidDataException e) { Warn("MODEL", full, e.Message); }
        }
        foreach (var s in map.Json("placed/sounds.json")?["sounds"]?.AsArray() ?? [])
        {
            string n = s!["name"]!.GetValue<string>(), p = s["path"]!.GetValue<string>(); if (p.Length > 0 && !map.HasFile(p) && !game.HasFile(p)) Warn("FILE", "sound " + n, $"no file {p}");
            if (script is not null && script.Count(n) == 0) Warn("NOT_IN_SCRIPT", "sound " + n, "is not created by the script");
        }
        foreach (var c in map.Json("placed/cameras.json")?["cameras"]?.AsArray() ?? []) { var n = c!["name"]!.GetValue<string>(); if (script is not null && script.Count("gg_cam_" + Regex.Replace(n, "[^A-Za-z0-9_]", "_")) == 0) Warn("NOT_IN_SCRIPT", $"camera {n}", "is not created by the script"); }
    }
    public static IEnumerable<string> ModelProblems(Mdx m, Func<string, bool> exists)
    {
        if (m.Version != 800) yield return $"version {m.Version}, the 1.27b game only opens 800";
        foreach (var t in m.Textures.Concat(m.Attached).Distinct(StringComparer.OrdinalIgnoreCase)) if (!exists(t)) yield return $"no file {t}, which the model refers to";
    }
    readonly Dictionary<string, bool> _files = [];
    bool Exists(string p, bool model)
    {
        if (p.Length < 5 || p.StartsWith('.') || p.StartsWith("TRIGSTR_")) return true; if (_files.TryGetValue(p, out var r)) return r;
        int dot = p.LastIndexOf('.'); var s = dot > p.LastIndexOf('\\') && p.Length - dot == 4 ? p[..dot] : p;
        return _files[p] = (model ? new[] { s + ".mdx", s + "0.mdx", s + ".mdl" } : [p, s + ".blp", s + ".tga"]).Any(n => map.HasFile(n) || game.HasFile(n));
    }

    void Placed(Terrain? t)
    {
        var script = map.Script() is { } s ? new JassScript(s) : null;
        foreach (var (f, kinds) in new[] { ("units", new[] { "unit", "item" }), ("doodads", ["destructable", "doodad"]) })
        {
            if (map.Json($"placed/{f}.json")?[f] is not JsonArray a) continue; var bad = new Dictionary<string, int>(); var nums = new HashSet<int>();
            var made = f == "units" && script is not null ? script.Creations() : null;
            foreach (var u in a)
            {
                string id = u!["id"]!.GetValue<string>(); int n = u["n"]!.GetValue<int>(); double x = OpArgs.ToNum(u["x"]!) ?? 0, y = OpArgs.ToNum(u["y"]!) ?? 0; var at = $"{f} #{n} {id}";
                bool random = id is "sloc" or "uDNR" or "bDNR" or "iDNR" || id.StartsWith("YY") || id.StartsWith("YI"); if (!random && !kinds.Any(k => Known(k, id))) bad[id] = bad.GetValueOrDefault(id) + 1;
                if (!nums.Add(n)) Warn("NUMBER", at, "duplicate number");
                if (t is not null && (x < t.OffsetX || y < t.OffsetY || x > t.OffsetX + t.Width * 128 || y > t.OffsetY + t.Height * 128)) Bad("OUT_OF_MAP", at, "stands outside the map");
                if (made is not null && id != "sloc" && !made.Any(c => Math.Abs(c.X - x) <= 0.11 && Math.Abs(c.Y - y) <= 0.11)) Warn("NOT_IN_SCRIPT", at, "is not created by the script, it will not appear in game");
            }
            foreach (var (id, c) in bad) Bad("UNKNOWN_TYPE", $"{f} {id}", $"no such type, count on the map {c}");
        }
        if (script is not null && map.Json("placed/regions.json")?["regions"] is JsonArray rs) foreach (var r in rs) { var n = r!["name"]!.GetValue<string>(); if (script.Count("gg_rct_" + Regex.Replace(n, "[^A-Za-z0-9_]", "_")) == 0) Warn("NOT_IN_SCRIPT", $"region {n}", "is not created by the script"); }
    }

    void Texts()
    {
        var s = map.Json("strings.json") ?? [];
        foreach (var f in new[] { "info.json" }.Concat(GameData.Kinds.Select(k => $"objects/{k.File}.json"))) if (map.Json(f) is { } o)
            foreach (Match m in Regex.Matches(o.ToJsonString(), @"TRIGSTR_(\d+)")) if (int.TryParse(m.Groups[1].Value, out int n) && !s.ContainsKey(n.ToString())) Warn("STRING", f, $"no string {m.Value}");
    }

    void Script()
    {
        if (map.Script() is not { } text) { Bad("SCRIPT", "war3map.j", "the map has no script"); return; }
        var s = new JassScript(text); foreach (var f in new[] { "main", "config" }) if (s.Function(f) is null) Bad("SCRIPT", "war3map.j", $"no function {f}");
        if (!File.Exists(pjass)) { Warn("NO_PJASS", "war3map.j", "pjass.exe not found, the script was not checked"); return; }
        foreach (var e in Pjass.Run(pjass, game, text)) { var (fn, line) = s.Where(e.Line - 1); Bad("JASS", fn is null ? $"war3map.j:{e.Line}" : $"{fn}:{line}", e.Message); }
    }
}
