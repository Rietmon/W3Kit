using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using W3Kit.Formats;
using W3Kit.Game;
using W3Kit.Project;

namespace W3Kit.Commands;

/// <summary>Все действия инструмента. Ничего не печатает: возвращает JSON, оболочки CLI и MCP только показывают его.</summary>
public sealed partial class Workspace(string gameDir, string projectDir, string pjass = "", GameData? shared = null) : IDisposable
{
    readonly bool _own = shared is null; GameData? _game = shared, _mapGame; MapProject? _project;
    public void Dispose() { if (_own) _game?.Dispose(); _mapGame?.Dispose(); }

    GameData Game => _game ??= new(NeedGame());
    string NeedGame() => gameDir != "" ? gameDir : throw new UserError("NO_GAME", "не указана папка игры", "--game <папка>", "переменная W3KIT_GAME", "файл w3kit.local.json: {\"game\": \"...\"}");
    MapProject Project => _project ??= MapProject.Open(projectDir);
    /// <summary>Данные игры глазами карты: её таблицы поверх клиентских, набор баланса по её настройкам.</summary>
    GameData MapGame
    {
        get
        {
            if (_mapGame is not null) return _mapGame;
            var files = Project.Meta["files"]!.AsArray().Where(f => f!["kind"]!.GetValue<string>() == "raw").ToDictionary(f => f!["archive"]!.GetValue<string>(), f => f!["path"]!.GetValue<string>(), StringComparer.OrdinalIgnoreCase);
            var info = Project.Json("info.json"); bool roc = (info?["version"]?.GetValue<int>() ?? 25) < 25; int set = info?["gameDataSet"]?.GetValue<int>() ?? 0, flags = info?["flags"]?.GetValue<int>() ?? 0;
            return _mapGame = new(NeedGame(), n => files.TryGetValue(n, out var p) && File.Exists(Project.At(p)) ? File.ReadAllBytes(Project.At(p)) : null, GameData.SetOf(roc, set == 2 || set is not 1 && (flags & 4) != 0));
        }
    }

    // ---------- карта ----------
    public JsonObject Import(string map, string dir)
    {
        _project = MapProject.Import(map, dir, Game.Triggers(), GameData.TableNames);
        var r = Summary(); r["project"] = _project.Root; return r;
    }

    public JsonObject Status()
    {
        var r = Summary(); var ch = Project.Changes(Project.OpenSource());
        r["changed"] = new JsonArray(ch.Select(c => (JsonNode)((c.Value is null ? "удалён " : "изменён ") + c.Key)).ToArray());
        return r;
    }
    JsonObject Summary()
    {
        var m = Project.Meta; var info = Project.Json("info.json"); var r = new JsonObject { ["map"] = m["name"]!.DeepClone() };
        if (info is not null)
        {
            r["title"] = Tr(info["name"]!.GetValue<string>()); r["author"] = Tr(info["author"]!.GetValue<string>());
            r["size"] = $"{info["playableWidth"]}x{info["playableHeight"]}"; r["tileset"] = info["tileset"]!.DeepClone();
            r["players"] = info["players"]!.AsArray().Count; r["w3i"] = info["version"]!.DeepClone();
        }
        var c = new JsonObject();
        foreach (var k in GameData.Kinds) if (Project.Json($"objects/{k.File}.json") is { } o) c[k.File] = $"своих {o["custom"]!.AsArray().Count}, изменённых {o["changed"]!.AsArray().Count}";
        foreach (var (f, a) in Placed) if (Project.Json($"placed/{f}.json") is { } o) c["placed." + f] = o[a]!.AsArray().Count;
        if (Project.Json(MapFiles.Tree) is { } t) c["triggers"] = t["triggers"]!.AsArray().Count;
        c["functions"] = Functions().Count; if (Project.Json(MapFiles.Strings) is { } s) c["strings"] = s.Count;
        r["counts"] = c;
        var notes = new JsonArray();
        foreach (var f in m["files"]!.AsArray()) if (f!["note"] is { } n) notes.Add((JsonNode)$"{f["archive"]}: {n}");
        foreach (var f in m["unreadable"]!.AsArray()) notes.Add((JsonNode)$"{f!["archive"]}: не читается ({f["why"]}), в сборке останется как был");
        if (m["unnamed"]!.GetValue<int>() is > 0 and var u) notes.Add((JsonNode)$"файлов без известного имени: {u}, в сборке останутся как были");
        if (m["triggers"]!.GetValue<string>() == "none") notes.Add((JsonNode)"дерева триггеров нет, логика правится в script/");
        r["notes"] = notes; return r;
    }

    public JsonObject Build(string? output, bool force = false)
    {
        var bad = NewIssues().Where(i => i.Error).ToList();
        if (bad.Count > 0 && !force) throw new UserError("CHECK_FAILED", "карта не собрана, правки внесли ошибки:\n" + List(bad), "w3kit check", "build --force");
        var (p, size, ch) = Project.Build(output);
        if (size > 8 << 20) bad.Add(new("MAP_SIZE", false, "build", "карта больше 8 МБ: в сетевой игре 1.27b её не примет"));
        return new() { ["issues"] = new JsonArray(bad.Select(i => (JsonNode)i.Json()).ToArray()), ["ok"] = true, ["path"] = p, ["bytes"] = size, ["changed"] = new JsonArray(ch.Select(c => (JsonNode)c).ToArray()), ["identical"] = ch.Length == 0 };
    }

    // ---------- поиск по карте ----------
    static readonly (string File, string List)[] Placed = [("units", "units"), ("doodads", "doodads"), ("regions", "regions"), ("cameras", "cameras"), ("sounds", "sounds")];
    public static readonly string[] Sections = ["objects", "units", "doodads", "regions", "cameras", "sounds", "triggers", "functions", "strings", "files"];

    public JsonObject Find(string? text, string[] sections, float[]? near, int limit, int offset)
    {
        foreach (var s in sections) if (!Sections.Contains(s)) throw new UserError("UNKNOWN_SECTION", $"нет раздела {s}", Sections);
        if (near is not null && sections.Length == 0) sections = ["units", "doodads", "regions"];
        var hits = new List<JsonObject>(); bool In(string s) => sections.Length == 0 || sections.Contains(s);
        bool Has(params string?[] v) => string.IsNullOrEmpty(text) || v.Any(x => x?.Contains(text, StringComparison.OrdinalIgnoreCase) == true);
        bool Near(float x, float y) => near is null || (x - near[0]) * (x - near[0]) + (y - near[1]) * (y - near[1]) <= near[2] * near[2];
        if (In("objects") && near is null) foreach (var (k, id, b, _) in Objects()) { var n = Name(k, id); if (Has(id, n, b)) hits.Add(new() { ["in"] = k.Name, ["id"] = id, ["name"] = n, ["base"] = b }); }
        foreach (var f in new[] { "units", "doodads" })
        {
            if (!In(f) || Project.Json($"placed/{f}.json") is not { } o) continue; var kinds = f == "units" ? new[] { "unit", "item" } : ["destructable", "doodad"]; var names = new Dictionary<string, string>();
            foreach (var u in o[f]!.AsArray())
            {
                var id = u!["id"]!.GetValue<string>(); float x = F(u, "x"), y = F(u, "y"); if (!Near(x, y)) continue;
                if (!names.TryGetValue(id, out var n)) names[id] = n = id == "sloc" ? "стартовая точка" : kinds.Select(GameData.KindOf).Where(k => Known(k, id)).Select(k => Name(k, id)).FirstOrDefault() ?? "?";
                if (!Has(id, n)) continue;
                var h = new JsonObject { ["in"] = f, ["n"] = u["n"]!.DeepClone(), ["id"] = id, ["name"] = n, ["x"] = x, ["y"] = y }; if (u["owner"] is { } ow) h["owner"] = ow.DeepClone(); hits.Add(h);
            }
        }
        if (In("regions") && Project.Json("placed/regions.json") is { } rg) foreach (var r in rg["regions"]!.AsArray())
        {
            float l = F(r!, "left"), b = F(r!, "bottom"), rr = F(r!, "right"), t = F(r!, "top"); if (near is not null && !Near(Math.Clamp(near[0], l, Math.Max(l, rr)), Math.Clamp(near[1], b, Math.Max(b, t)))) continue;
            if (Has(r!["name"]!.GetValue<string>())) hits.Add(new() { ["in"] = "regions", ["name"] = r["name"]!.DeepClone(), ["rect"] = new JsonArray(l, b, rr, t) });
        }
        foreach (var f in new[] { "cameras", "sounds" }) if (near is null && In(f) && Project.Json($"placed/{f}.json") is { } o) foreach (var c in o[f]!.AsArray()) if (Has(c!["name"]!.GetValue<string>(), c["path"]?.GetValue<string>()))
        { var h = new JsonObject { ["in"] = f, ["name"] = c["name"]!.DeepClone() }; if (c["path"] is { } p) h["path"] = p.DeepClone(); hits.Add(h); }
        if (near is null)
        {
            if (In("triggers") && Project.Json(MapFiles.Tree) is { } tr) foreach (var t in tr["triggers"]!.AsArray()) if (Has(t!["name"]!.GetValue<string>(), t["description"]?.GetValue<string>())) hits.Add(new() { ["in"] = "triggers", ["name"] = t["name"]!.DeepClone(), ["custom"] = t["customText"] is not null });
            if (In("functions")) foreach (var f in Functions()) if (Has(f.Name)) hits.Add(new() { ["in"] = "functions", ["name"] = f.Name, ["at"] = $"{ScriptPath()}:{f.Line}", ["lines"] = f.Lines });
            if (In("strings") && Project.Json(MapFiles.Strings) is { } st) foreach (var (k, v) in st) if (Has(v!.GetValue<string>())) hits.Add(new() { ["in"] = "strings", ["id"] = k, ["text"] = Short(v.GetValue<string>()) });
            if (In("files")) foreach (var f in Project.Meta["files"]!.AsArray()) if (Has(f!["archive"]!.GetValue<string>())) hits.Add(new() { ["in"] = "files", ["archive"] = f["archive"]!.DeepClone(), ["path"] = f["path"]!.DeepClone() });
        }
        return Page(hits, limit, offset, "in");
    }
    static float F(JsonNode n, string k) => n[k] is { } v ? BinJson.ToFloat(v, k) : 0;
    static string Short(string s) { s = s.Replace("\n", "|n"); return s.Length > 120 ? s[..120] + "..." : s; }
    static JsonObject Page(List<JsonObject> hits, int limit, int offset, string by)
    {
        var r = new JsonObject { ["total"] = hits.Count }; var c = new JsonObject(); foreach (var g in hits.GroupBy(h => h[by]!.ToString())) c[g.Key] = g.Count(); r["counts"] = c;
        r["items"] = new JsonArray(hits.Skip(offset).Take(limit).Select(h => (JsonNode)h).ToArray()); if (offset + limit < hits.Count) r["next"] = offset + limit; return r;
    }

    // ---------- объекты ----------
    List<(Kind K, string Id, string Base, JsonObject? Row)>? _objects;
    List<(Kind K, string Id, string Base, JsonObject? Row)> Objects()
    {
        if (_objects is not null) return _objects; var r = new List<(Kind, string, string, JsonObject?)>();
        foreach (var k in GameData.Kinds)
        {
            var seen = new HashSet<string>();
            if (Project.Json($"objects/{k.File}.json") is { } o)
                foreach (var t in new[] { "custom", "changed" }) foreach (var x in o[t]!.AsArray()) { var b = x!["base"]!.GetValue<string>(); var id = t == "custom" ? x["id"]!.GetValue<string>() : b; if (seen.Add(id)) r.Add((k, id, b, x.AsObject())); }
            // Оптимизированная карта держит свои объекты прямо в таблицах.
            if (!ReferenceEquals(MapGame.Table(k.Tables[0]), null)) foreach (var id in MapGame.Ids(k)) if (!Game.Has(k, id) && seen.Add(id)) r.Add((k, id, MapGame.Table(k.Tables[0]).Get(id, "code") ?? "", null));
        }
        return _objects = r;
    }
    bool Known(Kind k, string id) => MapGame.Has(k, id) || Objects().Any(o => o.K == k && o.Id == id);
    string Tr(string s) => s.StartsWith("TRIGSTR_") && int.TryParse(s[8..], out int n) && (_strings ??= Project.Json(MapFiles.Strings) ?? [])[n.ToString()] is { } v ? v.GetValue<string>() : s;
    JsonObject? _strings;

    static IEnumerable<(string Key, JsonNode Value)> Mods(JsonObject? row) => row is null ? [] : row["mods"] is JsonArray m ? m.Select(x => (x![0]!.GetValue<string>(), x[1]!)) : row["set"]!.AsObject().Select(x => (x.Key, x.Value!));
    string Name(Kind k, string id)
    {
        var o = Objects().FirstOrDefault(x => x.K == k && x.Id == id); int max = -1; string? name = null;
        foreach (var (key, v) in Mods(o.Row)) if (key.StartsWith(k.NameField) && v.GetValueKind() == JsonValueKind.String && max < 0) { name = Tr(v.GetValue<string>()); max = 0; }
        return name ?? MapGame.Name(k, MapGame.Has(k, id) ? id : o.Base ?? id);
    }

    public JsonObject Show(string what, bool all)
    {
        var res = new List<JsonObject>();
        foreach (var k in GameData.Kinds) if (Known(k, what)) res.Add(Card(MapGame, k, what, Objects().FirstOrDefault(o => o.K == k && o.Id == what), all));
        if (what.StartsWith('#') && int.TryParse(what[1..], out int n))
        {
            foreach (var f in new[] { "units", "doodads" }) if (Project.Json($"placed/{f}.json")?[f] is JsonArray a) foreach (var u in a) if (u!["n"]!.GetValue<int>() == n) { var c = u.DeepClone().AsObject(); c.Insert(0, "in", f); res.Add(c); }
        }
        foreach (var (f, l) in Placed.Skip(2)) if (Project.Json($"placed/{f}.json") is { } o) foreach (var x in o[l]!.AsArray()) if (x!["name"]!.GetValue<string>() == what) { var c = x.DeepClone().AsObject(); c.Insert(0, "in", f); res.Add(c); }
        if (Project.Json(MapFiles.Tree) is { } t)
        {
            int i = 0; var texts = Project.Json(MapFiles.Texts)!["texts"]!.AsArray();
            foreach (var x in t["triggers"]!.AsArray()) { if (x!["name"]!.GetValue<string>() == what) { var c = x.DeepClone().AsObject(); c.Insert(0, "in", "triggers"); if (i < texts.Count && texts[i]!["file"] is { } file) c["file"] = file.DeepClone(); res.Add(c); } i++; }
        }
        foreach (var f in Functions()) if (f.Name == what) res.Add(new() { ["in"] = "functions", ["name"] = f.Name, ["at"] = $"{ScriptPath()}:{f.Line}", ["body"] = f.Body });
        if (Tr(what) is var s && s != what) res.Add(new() { ["in"] = "strings", ["id"] = what, ["text"] = s });
        if (res.Count == 0) { var near = Find(what, [], null, 5, 0)["items"]!.AsArray(); throw new UserError("NOT_FOUND", $"в карте нет «{what}»", near.Select(x => (x!["id"] ?? x["name"] ?? x["archive"])!.ToString()).Distinct().ToArray()); }
        return res.Count == 1 ? res[0] : new() { ["matches"] = new JsonArray(res.Select(x => (JsonNode)x).ToArray()) };
    }

    JsonObject Card(GameData g, Kind k, string id, (Kind K, string Id, string Base, JsonObject? Row) own, bool all)
    {
        var from = g.Has(k, id) ? id : own.Base; var mods = new Dictionary<string, JsonNode>(); foreach (var (key, v) in Mods(own.Row)) mods[key.EndsWith(":u") ? key[..^2] : key] = v;
        var r = new JsonObject { ["in"] = k.Name, ["id"] = id, ["name"] = own.Row is null ? g.Name(k, from) : Name(k, id) }; if (from != id) r["base"] = from; if (g.Dataset != "Custom_V1") r["dataset"] = g.Dataset;
        int levels = g.Levels(k, from); if (mods.GetValueOrDefault(k.Name == "ability" ? "alev" : "glvl") is { } lv && k.Name is "ability" or "upgrade" && mods.TryGetValue(k.Name == "ability" ? "alev" : "glvl", out var lvl)) levels = Math.Max(1, lvl.GetValue<int>());
        if (k.Name == "doodad") levels = 1; var fields = new JsonArray(); var used = new HashSet<string>(); var code = k.Name == "ability" ? g.Table("AbilityData").Get(from, "code") ?? from : from;
        foreach (var f in g.Fields(k))
        {
            if (f.Specific != "" && !f.Specific.Split(',').Any(s => s == from || s == code || s == id)) continue;
            var vals = new List<string?>(); bool changed = false; int cnt = f.Repeat > 0 ? Math.Min(levels, 100) : 1;
            for (int l = 1; l <= cnt; l++)
            {
                var v = from is null ? null : g.Value(k, from, f, l);
                foreach (var key in f.Repeat > 0 || f.Data > 0 ? new[] { $"{f.Id}@{l}.{f.Data}", $"{f.Id}@{l}" } : [f.Id, f.Id + "@0"]) if (mods.TryGetValue(key, out var mv)) { v = mv.GetValueKind() == JsonValueKind.String ? Tr(mv.GetValue<string>()) : mv.ToJsonString(); changed = true; used.Add(key); break; }
                vals.Add(v is null ? null : g.Label(v));
            }
            if (!all && !changed && vals.All(string.IsNullOrEmpty)) continue;
            var o = new JsonObject { ["field"] = f.Id, ["label"] = f.Label, ["value"] = vals.Distinct().Count() == 1 ? vals[0] : new JsonArray(vals.Select(v => (JsonNode?)v).ToArray()) }; if (changed) o["changed"] = true; fields.Add((JsonNode)o);
        }
        r["levels"] = levels; if (levels == 1) r.Remove("levels"); r["fields"] = fields;
        var rest = mods.Keys.Where(x => !used.Contains(x)).ToArray(); if (rest.Length > 0) r["other"] = new JsonObject(rest.Select(x => KeyValuePair.Create(x, (JsonNode?)mods[x].DeepClone())));
        return r;
    }

    // ---------- данные игры ----------
    public JsonObject DataFind(string text, string? kind, int limit, int offset)
    {
        var hits = new List<(int Rank, JsonObject O)>(); void Add(string k, string id, string name, JsonObject o) { int r = id.Equals(text, StringComparison.OrdinalIgnoreCase) || name.Equals(text, StringComparison.OrdinalIgnoreCase) ? 0 : name.StartsWith(text, StringComparison.OrdinalIgnoreCase) || id.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 1 : 2; hits.Add((r, o)); }
        bool M(params string?[] v) => v.Any(x => x?.Contains(text, StringComparison.OrdinalIgnoreCase) == true);
        if (kind is null or not ("native" or "field")) foreach (var k in kind is null ? GameData.Kinds : [GameData.KindOf(kind)])
        {
            var tab = Game.Table(k.Tables[0]);
            foreach (var id in Game.Ids(k)) { var n = Game.Name(k, id); var cm = tab.Get(id, "comment") ?? tab.Get(id, "comments") ?? tab.Get(id, "comment(s)"); if (!M(id, n, cm)) continue; var o = new JsonObject { ["in"] = k.Name, ["id"] = id, ["name"] = n }; if (!string.IsNullOrWhiteSpace(cm)) o["comment"] = cm.Trim(); Add(k.Name, id, n, o); }
        }
        if (kind is null or "native") foreach (var (n, l) in Natives()) if (M(n)) Add("native", n, n, new() { ["in"] = "native", ["name"] = n, ["signature"] = l });
        if (kind == "field") foreach (var k in GameData.Kinds) foreach (var f in Game.Fields(k)) if (M(f.Id, f.Label, f.Name)) Add("field", f.Id, f.Label, new() { ["in"] = "field", ["kind"] = k.Name, ["id"] = f.Id, ["label"] = f.Label, ["type"] = f.Type });
        return Page(hits.OrderBy(h => h.Rank).Select(h => h.O).ToList(), limit, offset, "in");
    }
    public JsonObject DataShow(string id, bool all)
    {
        var res = GameData.Kinds.Where(k => Game.Has(k, id)).Select(k => Card(Game, k, id, (k, id, id, null), all)).ToList();
        foreach (var (n, l) in Natives()) if (n == id) res.Add(new() { ["in"] = "native", ["name"] = n, ["signature"] = l });
        if (res.Count == 0) throw new UserError("NOT_FOUND", $"в данных игры нет «{id}»", DataFind(id, null, 5, 0)["items"]!.AsArray().Select(x => (x!["id"] ?? x["name"])!.ToString()).ToArray());
        return res.Count == 1 ? res[0] : new() { ["matches"] = new JsonArray(res.Select(x => (JsonNode)x).ToArray()) };
    }
    IEnumerable<(string, string)> Natives() => new[] { "common.j", "Blizzard.j" }.SelectMany(f => NativeLine().Matches(Game.Text(@"Scripts\" + f)).Select(m => (m.Groups[1].Value, m.Value.Trim())));
    [GeneratedRegex(@"^[ \t]*(?:constant\s+)?(?:native|function)\s+(\w+)\s+takes[^\r\n]*", RegexOptions.Multiline)] private static partial Regex NativeLine();

    // ---------- скрипт ----------
    sealed record Fn(string Name, int Line, int Lines, string Body); List<Fn>? _fns;
    string? ScriptPath() => MapFiles.Script.Select(s => Project.Meta["files"]!.AsArray().FirstOrDefault(f => f!["archive"]!.GetValue<string>().Equals(s, StringComparison.OrdinalIgnoreCase))?["path"]!.GetValue<string>()).FirstOrDefault(p => p is not null && File.Exists(Project.At(p)));
    List<Fn> Functions()
    {
        if (_fns is not null) return _fns; _fns = []; if (ScriptPath() is not { } p) return _fns;
        var lines = BinJson.FromBytes(File.ReadAllBytes(Project.At(p))).Replace("\r\n", "\n").Split('\n', '\r'); string? name = null; int from = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            if (name is null) { if (FnHead().Match(lines[i]) is { Success: true } m) { name = m.Groups[1].Value; from = i; } }
            else if (lines[i].AsSpan().Trim().StartsWith("endfunction")) { _fns.Add(new(name, from + 1, i - from + 1, string.Join("\n", lines[from..(i + 1)]))); name = null; }
        }
        return _fns;
    }
    [GeneratedRegex(@"^\s*(?:constant\s+)?function\s+(\w+)\s+takes\b")] private static partial Regex FnHead();
}
