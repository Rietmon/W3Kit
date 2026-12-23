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

/// <summary>Правила проверки карты без запуска игры.</summary>
public sealed class Checker(MapView map, GameData game, string pjass)
{
    readonly List<Issue> _r = [];
    void Bad(string rule, string where, string message) => _r.Add(new(rule, true, where, message));
    void Warn(string rule, string where, string message) => _r.Add(new(rule, false, where, message));

    public List<Issue> Run(bool script = true)
    {
        var t = Terrain(); Objects(); Placed(t); Texts(); if (script) Script();
        return _r.DistinctBy(i => i.Key).OrderBy(i => !i.Error).ToList();
    }

    Terrain? Terrain()
    {
        if (map.Terrain("war3map.w3e") is not { } w) { Bad("TERRAIN", "war3map.w3e", "нет файла рельефа"); return null; }
        Terrain t; try { t = Formats.Terrain.Read(w); } catch (InvalidDataException e) { Bad("TERRAIN", "war3map.w3e", e.Message); return null; }
        int cells = t.Width * t.Height * 16;
        if (map.Terrain("war3map.wpm") is { } p && p.Length != 16 + cells) Bad("TERRAIN", "war3map.wpm", $"размер {p.Length}, по рельефу нужно {16 + cells}");
        if (map.Terrain("war3map.shd") is { } s && s.Length != cells) Bad("TERRAIN", "war3map.shd", $"размер {s.Length}, по рельефу нужно {cells}");
        if (t.Tiles.Length > 16) Bad("TERRAIN", "war3map.w3e", $"типов земли {t.Tiles.Length}, больше 16 нельзя");
        var tiles = game.Table(@"TerrainArt\Terrain.slk"); foreach (var c in t.Tiles) if (!tiles.Has(c)) Warn("TILE", "war3map.w3e", $"нет типа земли {c}");
        if (map.Json("info.json") is { } i)
        {
            int V(string k) => i[k]!.GetValue<int>(); if (V("playableWidth") + V("margin.left") + V("margin.right") != t.Width || V("playableHeight") + V("margin.bottom") + V("margin.top") != t.Height) Warn("SIZE", "info.json", "размер карты в настройках не совпадает с рельефом");
            if (i["players"]!.AsArray().Count is 0 or > 12) Bad("PLAYERS", "info.json", "игроков должно быть от 1 до 12");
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
    void Objects()
    {
        foreach (var k in GameData.Kinds) if (map.Json($"objects/{k.File}.json") is { } o)
        {
            var fields = game.Fields(k).ToDictionary(f => f.Id); var ids = new HashSet<string>();
            foreach (var table in new[] { "changed", "custom" }) foreach (var x in o[table]!.AsArray())
            {
                string b = x!["base"]!.GetValue<string>(), id = table == "custom" ? x["id"]!.GetValue<string>() : b, at = $"{k.Name} {id}";
                if (table == "custom" && !ids.Add(id)) Bad("DUPLICATE_ID", at, "код объявлен дважды"); if (!Known(k.Name, b)) Bad("BASE", at, $"нет основы {b}");
                var mods = x["mods"] is JsonArray m ? m.Select(q => (K: q![0]!.GetValue<string>(), V: q[1]!)) : x["set"]!.AsObject().Select(q => (K: q.Key, V: q.Value!));
                foreach (var (key, v) in mods)
                {
                    if (key.Length < 4 || !fields.TryGetValue(key[..4], out var f)) { Warn("FIELD", at, $"поля {key} нет в 1.27b"); continue; }
                    if (v.GetValueKind() != JsonValueKind.String || v.GetValue<string>() is not { Length: > 0 } s || s is "_" or "-") continue;
                    if (Refs.TryGetValue(f.Type, out var kinds)) foreach (var c in s.Split(',').Select(c => c.Trim())) if (c.Length == 4 && !Regex.IsMatch(c, "^(HERO|TALT|TWN[1-9]|none)$") && !kinds.Any(q => Known(q, c))) Warn("REFERENCE", at, $"{f.Id} ({f.Label}): нет объекта {c}");
                    if (f.Type is "icon" or "texture" or "model" or "modelList") foreach (var p in s.Split(',')) if (!Exists(p.Trim(), f.Type.StartsWith("model"))) Warn("FILE", at, $"{f.Id} ({f.Label}): нет файла {p.Trim()}");
                }
            }
        }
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
                if (!nums.Add(n)) Warn("NUMBER", at, "номер повторяется");
                if (t is not null && (x < t.OffsetX || y < t.OffsetY || x > t.OffsetX + t.Width * 128 || y > t.OffsetY + t.Height * 128)) Bad("OUT_OF_MAP", at, "стоит вне карты");
                if (made is not null && id != "sloc" && !made.Any(c => Math.Abs(c.X - x) <= 0.11 && Math.Abs(c.Y - y) <= 0.11)) Warn("NOT_IN_SCRIPT", at, "в скрипте не создаётся, в игре его не будет");
            }
            foreach (var (id, c) in bad) Bad("UNKNOWN_TYPE", $"{f} {id}", $"нет такого типа, на карте {c}");
        }
        if (script is not null && map.Json("placed/regions.json")?["regions"] is JsonArray rs) foreach (var r in rs) { var n = r!["name"]!.GetValue<string>(); if (script.Count("gg_rct_" + Regex.Replace(n, "[^A-Za-z0-9_]", "_")) == 0) Warn("NOT_IN_SCRIPT", $"region {n}", "в скрипте не создаётся"); }
    }

    void Texts()
    {
        var s = map.Json("strings.json") ?? [];
        foreach (var f in new[] { "info.json" }.Concat(GameData.Kinds.Select(k => $"objects/{k.File}.json"))) if (map.Json(f) is { } o)
            foreach (Match m in Regex.Matches(o.ToJsonString(), @"TRIGSTR_(\d+)")) if (int.TryParse(m.Groups[1].Value, out int n) && !s.ContainsKey(n.ToString())) Warn("STRING", f, $"нет строки {m.Value}");
    }

    void Script()
    {
        if (map.Script() is not { } text) { Bad("SCRIPT", "war3map.j", "нет скрипта карты"); return; }
        var s = new JassScript(text); foreach (var f in new[] { "main", "config" }) if (s.Function(f) is null) Bad("SCRIPT", "war3map.j", $"нет функции {f}");
        if (!File.Exists(pjass)) { Warn("NO_PJASS", "war3map.j", "pjass.exe не найден, скрипт не проверен"); return; }
        foreach (var e in Pjass.Run(pjass, game, text)) { var (fn, line) = s.Where(e.Line - 1); Bad("JASS", fn is null ? $"war3map.j:{e.Line}" : $"{fn}:{line}", e.Message); }
    }
}
