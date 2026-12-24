using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using W3Kit.Formats;
using W3Kit.Game;
using W3Kit.Project;

namespace W3Kit.Edit;

/// <summary>Edit operations. They only change <see cref="Staging"/>.</summary>
public sealed partial class Editor(Staging st, GameData game, string scriptPath)
{
    static readonly Dictionary<string, Action<Editor, OpArgs>> Ops = new()
    {
        ["object.create"] = (e, a) => e.ObjectCreate(a), ["object.set"] = (e, a) => e.ObjectSet(a), ["object.reset"] = (e, a) => e.ObjectReset(a), ["object.delete"] = (e, a) => e.ObjectDelete(a),
        ["unit.add"] = (e, a) => e.UnitAdd(a), ["unit.set"] = (e, a) => e.UnitSet(a), ["unit.remove"] = (e, a) => e.UnitRemove(a),
        ["doodad.add"] = (e, a) => e.DoodadAdd(a), ["doodad.set"] = (e, a) => e.DoodadSet(a), ["doodad.remove"] = (e, a) => e.DoodadRemove(a),
        ["region.add"] = (e, a) => e.RegionAdd(a), ["region.set"] = (e, a) => e.RegionSet(a), ["region.remove"] = (e, a) => e.RegionRemove(a),
        ["trigger.add"] = (e, a) => e.TriggerAdd(a), ["trigger.set"] = (e, a) => e.TriggerSet(a), ["trigger.remove"] = (e, a) => e.TriggerRemove(a),
        ["variable.add"] = (e, a) => e.VariableAdd(a), ["function.set"] = (e, a) => e.FunctionSet(a), ["function.remove"] = (e, a) => e.FunctionRemove(a),
        ["terrain.raise"] = (e, a) => e.TerrainRaise(a), ["terrain.flatten"] = (e, a) => e.TerrainFlatten(a), ["terrain.smooth"] = (e, a) => e.TerrainSmooth(a), ["terrain.noise"] = (e, a) => e.TerrainNoise(a),
        ["terrain.cliff"] = (e, a) => e.TerrainCliff(a), ["terrain.ramp"] = (e, a) => e.TerrainRamp(a), ["terrain.water"] = (e, a) => e.TerrainWater(a), ["terrain.tile"] = (e, a) => e.TerrainTile(a),
        ["doodad.scatter"] = (e, a) => e.DoodadScatter(a), ["doodad.clear"] = (e, a) => e.DoodadClear(a),
        ["asset.add"] = (e, a) => e.AssetAdd(a), ["asset.remove"] = (e, a) => e.AssetRemove(a), ["icon.add"] = (e, a) => e.IconAdd(a),
        ["sound.add"] = (e, a) => e.SoundAdd(a), ["sound.remove"] = (e, a) => e.SoundRemove(a), ["camera.add"] = (e, a) => e.CameraAdd(a), ["camera.set"] = (e, a) => e.CameraSet(a), ["camera.remove"] = (e, a) => e.CameraRemove(a), ["cinematic.add"] = (e, a) => e.CinematicAdd(a),
        ["map.set"] = (e, a) => e.MapSet(a), ["player.set"] = (e, a) => e.PlayerSet(a), ["force.set"] = (e, a) => e.ForceSet(a), ["string.set"] = (e, a) => e.StringSet(a), ["constant.set"] = (e, a) => e.ConstantSet(a),
    };
    public static IEnumerable<string> Names => Ops.Keys;
    public JsonObject Created { get; } = []; public List<string> Warnings { get; } = [];

    public void Apply(JsonArray ops)
    {
        for (int i = 0; i < ops.Count; i++)
            try
            {
                if (ops[i] is not JsonObject o || o["op"] is not JsonValue v || v.GetValueKind() != JsonValueKind.String) throw new UserError("BAD_OP", "an operation is an object with the field op", Ops.Keys.ToArray());
                var name = v.GetValue<string>(); if (!Ops.TryGetValue(name, out var f)) throw new UserError("UNKNOWN_OP", $"no operation {name}", Close(name, Ops.Keys));
                var a = new OpArgs(o); f(this, a); a.Done();
            }
            catch (UserError e) { e.Op ??= i; throw; }
            catch (InvalidDataException e) { throw new UserError("BAD_VALUE", e.Message) { Op = i }; }
        Derive(); CheckModels(); if (_script is not null) st.SetText(scriptPath, _script.ToString());
    }
    void New(string kind, string id) { if (Created[kind] is not JsonArray a) Created[kind] = a = []; a.Add((JsonNode)id); }
    public static string[] Close(string s, IEnumerable<string> all)
    {
        int D(string a, string b) { var p = Enumerable.Range(0, b.Length + 1).ToArray(); for (int i = 1; i <= a.Length; i++) { int d = p[0]; p[0] = i; for (int j = 1; j <= b.Length; j++) { int t = p[j]; p[j] = Math.Min(Math.Min(p[j] + 1, p[j - 1] + 1), d + (a[i - 1] == b[j - 1] ? 0 : 1)); d = t; } } return p[^1]; }
        return all.Distinct().Select(x => (x, d: x.Contains(s, StringComparison.OrdinalIgnoreCase) ? 0 : D(s.ToLowerInvariant(), x.ToLowerInvariant()))).Where(t => t.d <= Math.Max(2, s.Length / 2)).OrderBy(t => t.d).Take(5).Select(t => t.x).ToArray();
    }
    static string N(double v, string f = "0.0") => (v == 0 ? 0 : v).ToString(f, CultureInfo.InvariantCulture);

    JassScript? _script;
    JassScript Script => _script ??= new(st.Text(scriptPath) ?? throw new UserError("NO_SCRIPT", "the map has no war3map.j"));

    // ---------- objects ----------
    JsonObject Table(Kind k) => st.Json($"objects/{k.File}.json", () => { foreach (var f in st.Project.Meta["files"]!.AsArray()) if (f!["kind"]!.GetValue<string>() == "raw" && MapFiles.Json.First(c => c.Path == $"objects/{k.File}.json").Archive == f["archive"]!.GetValue<string>()) throw new UserError("RAW_FILE", $"{f["archive"]} could not be parsed, objects of this kind cannot be edited"); return new() { ["version"] = 2, ["changed"] = new JsonArray(), ["custom"] = new JsonArray() }; });
    JsonObject? TableOrNull(Kind k) => st.Json($"objects/{k.File}.json");
    static string S(JsonNode n, string k) => n[k]!.GetValue<string>();
    JsonObject? Custom(Kind k, string id) => TableOrNull(k)?["custom"]!.AsArray().FirstOrDefault(x => S(x!, "id") == id)?.AsObject();
    public bool Known(Kind k, string id) => game.Has(k, id) || Custom(k, id) is not null;
    Kind? KindOfId(string id) => GameData.Kinds.FirstOrDefault(k => Known(k, id));
    /// <summary>An object of the game or of the map whose id differs only in letter case.</summary>
    string? Twin(string id) => game.Twin(id) ?? GameData.Kinds.Where(GameData.SharesTexts).SelectMany(k => TableOrNull(k)?["custom"]!.AsArray().Select(x => S(x!, "id")) ?? []).FirstOrDefault(x => x != id && x.Equals(id, StringComparison.OrdinalIgnoreCase));
    string BaseOf(Kind k, string id) => Custom(k, id) is { } c ? S(c, "base") : id;
    (Kind K, string Id) Target(OpArgs a)
    {
        var id = a.Need("id"); var k = a.Str("kind") is { } n ? GameData.KindOf(n) : KindOfId(id);
        if (k is null || !Known(k, id)) throw new UserError("NOT_FOUND", $"no object {id}", Close(id, GameData.Kinds.SelectMany(x => TableOrNull(x)?["custom"]!.AsArray().Select(c => S(c!, "id")) ?? [])));
        return (k, id);
    }

    void ObjectCreate(OpArgs a)
    {
        var k = GameData.KindOf(a.Need("kind")); var from = a.Need("base"); if (!Known(k, from)) throw new UserError("NOT_FOUND", $"no base {from} of kind {k.Name}", Close(from, game.Ids(k)));
        var src = Custom(k, from); var b = src is null ? from : S(src, "base"); var id = a.Str("id");
        if (id is null) id = FreeId(k, b);
        else
        {
            if (!Regex.IsMatch(id, "^[A-Za-z0-9]{4}$")) throw new UserError("BAD_ID", $"id {id}: 4 Latin letters or digits are required");
            if (KindOfId(id) is { } busy) throw new UserError("EXISTS", $"id {id} is already taken ({busy.Name})", FreeId(k, b));
            if (GameData.SharesTexts(k) && Twin(id) is { } twin) throw new UserError("BAD_ID", $"id {id} differs from {twin} only in letter case: the game mixes up their data and can crash while loading", FreeId(k, b));
            if (k.Name == "unit" && char.IsUpper(id[0]) != char.IsUpper(b[0])) throw new UserError("BAD_ID", char.IsUpper(b[0]) ? "a hero id starts with a capital letter, otherwise the game does not treat it as a hero" : "a regular unit id starts with a lowercase letter: with a capital one the game would treat it as a hero", FreeId(k, b));
        }
        var row = new JsonObject { ["base"] = b, ["id"] = id }; if (src?["mods"] is { } m) row["mods"] = m.DeepClone(); else row["set"] = src?["set"]?.DeepClone() ?? new JsonObject(); if (src?["end"] is { } en) row["end"] = en.DeepClone();
        Table(k)["custom"]!.AsArray().Add((JsonNode)row); var set = a.Obj("set"); Set(k, id, row, set); Tips(k, id, row, from, set); New(k.Name, id);
    }
    string FreeId(Kind k, string b)
    {
        char p = k.Name switch { "unit" => b[0], "item" => 'I', "ability" => 'A', "buff" => 'B', "upgrade" => 'R', "destructable" => 'B', _ => 'D' }; const string d = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        for (int i = 0; i < 36 * 36 * 36; i++) { var id = $"{p}{d[i / 1296]}{d[i / 36 % 36]}{d[i % 36]}"; if (KindOfId(id) is null && Twin(id) is null) return id; }
        throw new UserError("NO_ID", "there are no free ids left");
    }
    void ObjectSet(OpArgs a) { var (k, id) = Target(a); var set = a.Obj("set") ?? throw new UserError("MISSING", "missing parameter set"); var row = Row(k, id); Set(k, id, row, set); if (Custom(k, id) is not null) Tips(k, id, row, BaseOf(k, id), set); }
    static readonly string[] TipFields = ["atp1", "aub1", "aret", "arut", "aut1", "auu1"];
    /// <summary>
    /// The player sees tooltips, not the ability name. A new ability inherits them from the base: old name and base numbers.
    /// We change the name and number references in them unless the agent set its own.
    /// </summary>
    void Tips(Kind k, string id, JsonObject row, string from, JsonObject? set)
    {
        if (k.Name != "ability" || set?["anam"] is not { } name) return; var b = BaseOf(k, id); string old = game.Name(k, b), now = name.ToString(); int levels = Level(k, row, b); bool renamed = false;
        foreach (var code in TipFields)
        {
            if (set.Any(s => s.Key.Split('@')[0] == code) || game.FieldOf(k, code) is not { } f) continue;
            for (int l = 1; l <= (f.Repeat > 0 ? levels : 1); l++)
            {
                var key = f.Repeat > 0 ? $"{code}@{l}" : code; if ((Find(row, key)?.ToString() ?? game.Value(k, b, f, l)) is not { Length: > 0 } s) continue;
                var text = s.Replace($"<{b},", $"<{id},").Replace($"<{from},", $"<{id},"); if (old.Length > 2 && text.Contains(old)) { text = text.Replace(old, now); renamed = true; } if (text != s) Mod(row, key, f, JsonValue.Create(text));
            }
        }
        if (!renamed && !set.Any(s => s.Key.StartsWith("atp1"))) Warnings.Add($"{id}: the game shows the name in tooltips, and they still have the base name: set atp1 and aret"); if (!set.ContainsKey("aart") && Find(row, "aart") is null) Warnings.Add($"{id}: the icon and the action description are the same as in {b} ({old}), the player may not notice the difference: set aart, arar and aub1");
    }
    JsonObject Row(Kind k, string id)
    {
        if (Custom(k, id) is { } c) return c; var ch = Table(k)["changed"]!.AsArray();
        if (ch.FirstOrDefault(x => S(x!, "base") == id) is { } r) return r.AsObject(); var row = new JsonObject { ["base"] = id, ["set"] = new JsonObject() }; ch.Add((JsonNode)row); return row;
    }
    void Set(Kind k, string id, JsonObject row, JsonObject? set)
    {
        if (set is null) return; var b = BaseOf(k, id);
        foreach (var (name, v) in set)
        {
            int at = name.IndexOf('@'); var code = at < 0 ? name : name[..at]; int? only = at < 0 ? null : int.TryParse(name[(at + 1)..], out int q) && q > 0 ? q : throw new UserError("BAD_VALUE", $"{name}: the level is written as field@3");
            var f = Field(k, code); if (v is null) throw new UserError("BAD_VALUE", $"{name}: null is not allowed, to reset use object.reset");
            if (f.Specific != "" && !f.Specific.Split(',').Any(s => s == b || s == id || s == game.Table(k.Tables[0]).Get(b, "code"))) throw new UserError("WRONG_FIELD", $"field {code} ({f.Label}) does not apply to {b}, it is for {f.Specific}");
            if (f.Repeat == 0) { if (only is not null) throw new UserError("BAD_VALUE", $"field {code} has no levels"); Mod(row, code, f, v is JsonArray l && IsText(f) ? JsonValue.Create(string.Join(",", l.Select(x => x!.ToString()))) : v); continue; }
            int levels = k.Name == "doodad" ? 1 : Level(k, row, b); string sfx = f.Data > 0 ? "." + f.Data : "";
            if (only is { } o1) Mod(row, $"{code}@{o1}{sfx}", f, v);
            else if (v is JsonArray arr) { if (arr.Count == 0) throw new UserError("BAD_VALUE", $"{name}: empty list of levels"); for (int i = 0; i < arr.Count; i++) Mod(row, $"{code}@{i + 1}{sfx}", f, arr[i]!); if (arr.Count != levels) Warnings.Add($"{id}.{code}: values {arr.Count}, but levels {levels}"); }
            else for (int i = 1; i <= levels; i++) Mod(row, $"{code}@{i}{sfx}", f, v);
        }
    }
    int Level(Kind k, JsonObject row, string b) { var f = k.Name == "ability" ? "alev" : "glvl"; return Find(row, f) is { } v && OpArgs.ToNum(v) is { } n ? Math.Max(1, (int)n) : game.Levels(k, b); }
    Field Field(Kind k, string code) => game.FieldOf(k, code) ?? throw new UserError("UNKNOWN_FIELD", $"kind {k.Name} has no field {code}", game.Fields(k).Where(f => f.Label.Contains(code, StringComparison.OrdinalIgnoreCase)).Select(f => $"{f.Id} ({f.Label})").Concat(Close(code, game.Fields(k).Select(f => f.Id)).Select(x => $"{x} ({game.FieldOf(k, x)!.Label})")).Distinct().Take(6).ToArray());
    static readonly HashSet<string> Ints = ["int", "bool", "attackBits", "channelFlags", "channelType", "deathType", "defenseTypeInt", "detectionType", "fullFlags", "interactionFlags", "morphFlags", "pickFlags", "silenceFlags", "spellDetail", "stackFlags", "teamColor", "techAvail", "versionFlags"];
    static bool IsText(Field f) => f.Type is not ("real" or "unreal") && !Ints.Contains(f.Type);
    static JsonNode? Find(JsonObject row, string key) => row["mods"] is JsonArray m ? m.FirstOrDefault(x => S0(x!) == key || S0(x!) == key + ":u")?[1] : row["set"]![key] ?? row["set"]![key + ":u"];
    static string S0(JsonNode x) => x[0]!.GetValue<string>();
    static void Mod(JsonObject row, string key, Field f, JsonNode v)
    {
        JsonNode val; var kind = v.GetValueKind();
        if (IsText(f)) val = kind == JsonValueKind.String ? v.DeepClone() : kind == JsonValueKind.Number ? JsonValue.Create(v.ToJsonString()) : throw new UserError("BAD_VALUE", $"{key} ({f.Label}): a string is required");
        else
        {
            var n = kind switch { JsonValueKind.True => 1, JsonValueKind.False => 0, _ => OpArgs.ToNum(v) ?? throw new UserError("BAD_VALUE", $"{key} ({f.Label}): expected a number") };
            if (Ints.Contains(f.Type)) { if (n != Math.Floor(n) || Math.Abs(n) > int.MaxValue) throw new UserError("BAD_VALUE", $"{key} ({f.Label}): an integer is required"); val = JsonValue.Create((int)n); }
            else { val = Codecs.Real((float)n); if (f.Type == "unreal") key += ":u"; }
        }
        Unset(row, key.EndsWith(":u") ? key[..^2] : key);
        if (row["mods"] is JsonArray m) m.Add((JsonNode)new JsonArray(key, val, "")); else row["set"]![key] = val;
    }
    static int Unset(JsonObject row, string key)
    {
        if (row["mods"] is JsonArray m) { var d = m.Where(x => S0(x!) == key || S0(x!) == key + ":u").ToList(); foreach (var x in d) m.Remove(x); return d.Count; }
        var s = row["set"]!.AsObject(); return (s.Remove(key) ? 1 : 0) + (s.Remove(key + ":u") ? 1 : 0);
    }
    void ObjectReset(OpArgs a)
    {
        var (k, id) = Target(a); var row = Row(k, id); var fields = a.Node("fields") as JsonArray ?? throw new UserError("MISSING", "missing fields: a list of field codes");
        foreach (var f in fields)
        {
            var c = f!.ToString(); Field(k, c.Split('@')[0]); var keys = row["mods"] is JsonArray m ? m.Select(x => S0(x!)) : row["set"]!.AsObject().Select(x => x.Key);
            foreach (var key in keys.Where(x => x == c || x == c + ":u" || x.StartsWith(c + "@") || x.StartsWith(c + ".")).ToList()) Unset(row, key.EndsWith(":u") ? key[..^2] : key);
        }
        if (Custom(k, id) is null && (row["set"]?.AsObject().Count ?? row["mods"]!.AsArray().Count) == 0) Table(k)["changed"]!.AsArray().Remove(row);
    }
    void ObjectDelete(OpArgs a)
    {
        var (k, id) = Target(a); if (Custom(k, id) is not { } c) throw new UserError("NOT_CUSTOM", $"{id} - a game object, it cannot be deleted", "object.reset");
        var used = new List<string>();
        foreach (var f in new[] { "units", "doodads" }) if (st.Json($"placed/{f}.json")?[f]!.AsArray().Count(u => S(u!, "id") == id) is > 0 and var n) used.Add($"stands on the map: {n}");
        foreach (var o in GameData.Kinds) if (TableOrNull(o) is { } t) foreach (var x in t["custom"]!.AsArray().Concat(t["changed"]!.AsArray())) if (x != c && (x!["set"] ?? x["mods"])!.ToJsonString() is var s && Regex.IsMatch(s, $"[\",]{id}[\",]")) used.Add($"{o.Name} {(x["id"] ?? x["base"])}");
        if (_script is not null || st.Text(scriptPath) is not null) if (Script.ToString().Contains($"'{id}'")) used.Add("script");
        if (used.Count > 0) throw new UserError("IN_USE", $"{id} is still used: {string.Join("; ", used.Take(6))}"); Table(k)["custom"]!.AsArray().Remove(c);
    }

    // ---------- points on the map ----------
    float Height(double x, double y)
    {
        var t = Ground; double fx = (x - t.OffsetX) / 128, fy = (y - t.OffsetY) / 128;
        if (!(fx >= 0 && fy >= 0 && fx <= t.Width && fy <= t.Height)) throw new UserError("OUT_OF_MAP", $"point {N(x)}, {N(y)} outside the map: x from {N(t.OffsetX)} to {N(t.OffsetX + t.Width * 128)}, y from {N(t.OffsetY)} to {N(t.OffsetY + t.Height * 128)}");
        return t.HeightAt(x, y);
    }
    JsonArray Placed(string f)
    {
        var o = st.Json($"placed/{f}.json", () =>
        {
            if (st.Project.Meta["files"]!.AsArray().Any(x => S(x!, "kind") == "raw" && S(x!, "archive") == (f == "units" ? "war3mapUnits.doo" : "war3map.doo"))) throw new UserError("RAW_FILE", $"placement {f} could not be parsed, editing is not available");
            return new() { ["version"] = 8, ["subversion"] = 11, [f] = new JsonArray() };
        }); return o[f]!.AsArray();
    }
    static double D(JsonNode n, string k, double def = 0) => n[k] is { } v ? OpArgs.ToNum(v) ?? def : def;
    JsonObject ByN(string f, OpArgs a) { int n = a.Int("n") ?? throw new UserError("MISSING", "missing n: the number from find"); return Placed(f).FirstOrDefault(u => (int)D(u!, "n") == n)?.AsObject() ?? throw new UserError("NOT_FOUND", $"in {f} there is no number {n}"); }
    static double Turn(double d) => ((d % 360) + 360) % 360;
    static int Owner(OpArgs a, int def)
    {
        if (a.Node("owner") is not { } n) return def;
        int v = n.ToString() switch { "hostile" => 12, "victim" => 13, "extra" => 14, "passive" => 15, var s => int.TryParse(s, out int i) ? i : -1 };
        return v is >= 0 and <= 15 ? v : throw new UserError("BAD_VALUE", "owner: player 0-11, hostile or passive (peaceful)");
    }

    const string UnitsFn = "w3kit_CreateUnits";
    void UnitFunction()
    {
        if (Script.Function(UnitsFn) is not null) return;
        Script.Replace([], $"// Units and items added by w3kit\nfunction {UnitsFn} takes nothing returns nothing\n    local unit u\nendfunction\n", "main");
        Script.AddLine("main", $"call {UnitsFn}(  )", "InitBlizzard", true);
    }
    void Emit(JsonObject u, bool item)
    {
        UnitFunction(); string id = S(u, "id"), x = N(D(u, "x")), y = N(D(u, "y"));
        if (item) { Script.AddLine(UnitsFn, $"call CreateItem( '{id}', {x}, {y} )"); return; }
        void L(string s) => Script.AddLine(UnitsFn, s);
        L($"set u = CreateUnit( Player({(int)D(u, "owner")}), '{id}', {x}, {y}, {N(D(u, "angle"), "0.000")} )");
        if (D(u, "level", 1) is > 1 and var lv && char.IsUpper(id[0])) L($"call SetHeroLevel( u, {lv}, false )");
        if (D(u, "hp", -1) is >= 0 and var hp) L($"call SetUnitState( u, UNIT_STATE_LIFE, {N(hp / 100, "0.00")} * GetUnitState( u, UNIT_STATE_MAX_LIFE ) )");
        if (D(u, "mana", -1) is >= 0 and var mp) L($"call SetUnitState( u, UNIT_STATE_MANA, {mp} )");
        if (D(u, "gold") is > 0 and var g) L($"call SetResourceAmount( u, {g} )");
        if (D(u, "acquisition", -1) is not -1 and var ac) L($"call SetUnitAcquireRange( u, {N(ac == -2 ? 200 : ac)} )");
    }
    JassScript.Creation Creation(JsonObject u) => Script.FindCreation(S(u, "id"), D(u, "x"), D(u, "y"), D(u, "angle")) ?? throw new UserError("NOT_IN_SCRIPT", $"unit #{u["n"]} is in the placement data, but its creation was not found in the script: edit the function with function.set");
    bool IsItem(string id) { if (Known(GameData.KindOf("unit"), id)) return false; if (Known(GameData.KindOf("item"), id)) return true; throw new UserError("NOT_FOUND", $"no unit or item {id}", Close(id, TableOrNull(GameData.KindOf("unit"))?["custom"]!.AsArray().Select(c => S(c!, "id")) ?? [])); }

    static readonly (string Arg, string Key)[] Props = [("hp", "hp"), ("mana", "mana"), ("level", "level"), ("gold", "gold"), ("acquire", "acquisition")];
    bool Properties(OpArgs a, JsonObject u, string id)
    {
        bool any = false;
        foreach (var (arg, key) in Props) if (a.Num(arg) is { } v)
        {
            if (arg == "hp" && v is < 1 or > 100 && arg == "hp") throw new UserError("BAD_VALUE", "hp: percent from 1 to 100"); if (arg == "level" && (!char.IsUpper(id[0]) || v is < 1 or > 10000)) throw new UserError("BAD_VALUE", "level: heroes only, from 1");
            if (v < 0 && arg != "acquire") throw new UserError("BAD_VALUE", $"{arg}: not less than 0"); u[key] = arg == "acquire" ? JsonValue.Create(v) : JsonValue.Create(checked((int)v)); any = true;
        }
        return any;
    }
    void UnitAdd(OpArgs a)
    {
        var id = a.Need("type"); bool item = IsItem(id); var at = a.Nums("at", 2) ?? throw new UserError("MISSING", "missing parameter at: [x, y]"); var list = Placed("units"); double f = Turn(a.Num("facing") ?? 270); int owner = Owner(a, item ? 15 : throw0(a));
        float z = Height(at[0], at[1]); double x = Math.Round(at[0], 1), y = Math.Round(at[1], 1);
        if (list.Any(q => S(q!, "id") == id && Math.Abs(D(q!, "x") - x) < 0.1 && Math.Abs(D(q!, "y") - y) < 0.1 && D(q!, "owner") == owner)) { Warnings.Add($"{id} already stands at {N(x)}, {N(y)}: a second one was not added"); foreach (var p in Props) a.Num(p.Arg); return; }
        int n = list.Count == 0 ? 0 : (int)list.Max(q => D(q!, "n")) + 1; var u = new JsonObject { ["id"] = id, ["x"] = x, ["y"] = y, ["z"] = z, ["angle"] = f, ["owner"] = owner };
        Properties(a, u, id); u["n"] = n; list.Add((JsonNode)u); _icons = true; Fresh.Add(u); Emit(u, item); New("unit", "#" + n);
    }
    static int throw0(OpArgs a) => a.Has("owner") ? 0 : throw new UserError("MISSING", "missing owner: player 0-11, hostile or passive");
    void UnitSet(OpArgs a)
    {
        var u = ByN("units", a); var id = S(u, "id"); if (id == "sloc") throw new UserError("USE_PLAYER", "a start location is moved by player.set with the parameter start"); var c = Creation(u);
        var at = a.Nums("at", 2); double? f = a.Num("facing"); int owner = Owner(a, (int)D(u, "owner")); bool rebuild = owner != (int)D(u, "owner");
        if (at is not null) { u["z"] = Height(at[0], at[1]); u["x"] = Math.Round(at[0], 1); u["y"] = Math.Round(at[1], 1); _icons = true; Fresh.Add(u); } if (f is { } ang) u["angle"] = Turn(ang); u["owner"] = owner; rebuild |= Properties(a, u, id);
        if (rebuild)
        {
            if (!c.Simple || u["drops"] is not null || u["itemTable"] is not null || u["abilities"] is not null || u["inventory"] is not null || D(u, "random") != 0 || D(u, "waygate", -1) != -1 || D(u, "color", -1) != -1) throw new UserError("UNSUPPORTED", $"unit #{u["n"]} has drops, items, a random type or a trigger reference: only these can be changed: at and facing");
            Script.Remove(c); Emit(u, c.Item); return;
        }
        int i = c.Item ? 1 : 2; Script.SetArg(c, i, N(D(u, "x"))); Script.SetArg(c, i + 1, N(D(u, "y"))); if (!c.Item) Script.SetArg(c, i + 2, N(D(u, "angle"), "0.000"));
    }
    void UnitRemove(OpArgs a)
    {
        var u = ByN("units", a); if (S(u, "id") == "sloc") throw new UserError("UNSUPPORTED", "a start location cannot be deleted"); var c = Creation(u);
        if (!c.Simple) throw new UserError("UNSUPPORTED", $"unit #{u["n"]} is random or a trigger refers to it: remove it from the function with function.set"); Script.Remove(c); Placed("units").Remove(u); _icons = true;
    }

    void DoodadAdd(OpArgs a)
    {
        var id = a.Need("type"); bool dest = Known(GameData.KindOf("destructable"), id); if (!dest && !Known(GameData.KindOf("doodad"), id)) throw new UserError("NOT_FOUND", $"no doodad {id}", "w3kit data find <name> --kind doodad", "--kind destructable");
        var at = a.Nums("at", 2) ?? throw new UserError("MISSING", "missing parameter at: [x, y]"); bool snap = a.Bool("snap") ?? dest; if (snap) for (int i = 0; i < 2; i++) at[i] = Math.Round(at[i] / 64) * 64;
        var list = Placed("doodads"); if (list.Any(q => S(q!, "id") == id && Math.Abs(D(q!, "x") - at[0]) < 0.1 && Math.Abs(D(q!, "y") - at[1]) < 0.1)) { Warnings.Add($"{id} already stands at {N(at[0])}, {N(at[1])}: a second one was not added"); foreach (var k in new[] { "facing", "scale", "variation" }) a.Num(k); return; }
        int n = list.Count == 0 ? 0 : (int)list.Max(q => D(q!, "n")) + 1; double s = a.Num("scale") ?? 1; if (s is < 0.05 or > 20) throw new UserError("BAD_VALUE", "scale: from 0.05 to 20");
        var u = new JsonObject { ["id"] = id }; if (a.Int("variation") is > 0 and var v) u["variation"] = v; u["x"] = at[0]; u["y"] = at[1]; u["z"] = Height(at[0], at[1]); u["angle"] = Turn(a.Num("facing") ?? 270);
        if (s != 1) { u["sx"] = s; u["sy"] = s; u["sz"] = s; } u["n"] = n; list.Add((JsonNode)u); New("doodad", "#" + n); _doodads = true; Fresh.Add(u);
    }
    void DoodadSet(OpArgs a)
    {
        var u = ByN("doodads", a); if (a.Nums("at", 2) is { } at) { u["z"] = Height(at[0], at[1]); u["x"] = at[0]; u["y"] = at[1]; Fresh.Add(u); } if (a.Num("facing") is { } f) u["angle"] = Turn(f);
        if (a.Num("scale") is { } s) { if (s is < 0.05 or > 20) throw new UserError("BAD_VALUE", "scale: from 0.05 to 20"); foreach (var k in new[] { "sx", "sy", "sz" }) u[k] = s; } if (a.Int("variation") is { } v) u["variation"] = v; _doodads = true;
    }
    void DoodadRemove(OpArgs a) { Placed("doodads").Remove(ByN("doodads", a)); _doodads = true; }

    // ---------- regions ----------
    static string J(string name) => Regex.Replace(name, "[^A-Za-z0-9_]", "_");
    static string NewName(string n) => Regex.IsMatch(n, "^[A-Za-z][A-Za-z0-9_ ]{0,60}$") && !n.EndsWith(' ') && !n.EndsWith('_') ? n : throw new UserError("BAD_NAME", $"name {n}: Latin letters, digits, _ and spaces are allowed, starting with a letter");
    JsonArray Regions => st.Json("placed/regions.json", () => new() { ["version"] = 5, ["regions"] = new JsonArray() })["regions"]!.AsArray();
    JsonObject Region(string n) => Regions.FirstOrDefault(r => S(r!, "name") == n)?.AsObject() ?? throw new UserError("NOT_FOUND", $"no region {n}", Close(n, Regions.Select(r => S(r!, "name"))));
    double[] Rect(OpArgs a) { var r = a.Nums("rect", 4) ?? throw new UserError("MISSING", "missing rect: [left, bottom, right, top]"); if (r[0] >= r[2] || r[1] >= r[3]) throw new UserError("BAD_VALUE", "rect: the order is left, bottom, right, top"); Height(r[0], r[1]); Height(r[2], r[3]); return r; }
    static string RectCall(double[] r) => $"Rect( {N(r[0])}, {N(r[1])}, {N(r[2])}, {N(r[3])} )";
    void RegionAdd(OpArgs a)
    {
        var n = NewName(a.Need("name")); var r = Rect(a); var w = a.Str("weather"); if (w is not null && w.Length != 4) throw new UserError("BAD_VALUE", "weather: a weather code of 4 characters"); var g = "gg_rct_" + J(n);
        if (Regions.Any(x => S(x!, "name") == n) || Script.HasGlobal(g)) throw new UserError("EXISTS", $"region {n} already exists", "region.set");
        var o = new JsonObject { ["left"] = r[0], ["bottom"] = r[1], ["right"] = r[2], ["top"] = r[3], ["name"] = n, ["n"] = Regions.Count == 0 ? 0 : (int)Regions.Max(x => D(x!, "n")) + 1 }; if (w is not null) o["weather"] = w; o["bgr"] = "FF808000"; Regions.Add((JsonNode)o);
        Script.AddGlobal($"rect                    {g} = null");
        if (Script.Function("CreateRegions") is null) Script.Replace([], "function CreateRegions takes nothing returns nothing\nendfunction\n", "main");
        if (!Script.Calls("main", "CreateRegions")) Script.AddLine("main", "call CreateRegions(  )", Script.Calls("main", "CreateAllItems") ? "CreateAllItems" : Script.Calls("main", "CreateAllUnits") ? "CreateAllUnits" : Script.Calls("main", UnitsFn) ? UnitsFn : "InitBlizzard", true);
        Script.AddLine("CreateRegions", $"set {g} = {RectCall(r)}"); if (w is not null) Script.AddLine("CreateRegions", $"call EnableWeatherEffect( AddWeatherEffect( {g}, '{w}' ), true )"); New("region", n);
    }
    void RegionSet(OpArgs a)
    {
        var o = Region(a.Need("name")); var r = Rect(a); if (Script.ReplaceGroups($@"(\bgg_rct_{Regex.Escape(J(S(o, "name")))}\s*=\s*)Rect\([^)]*\)", "$1" + RectCall(r)) == 0) throw new UserError("NOT_IN_SCRIPT", "region creation was not found in the script");
        (o["left"], o["bottom"], o["right"], o["top"]) = (r[0], r[1], r[2], r[3]);
    }
    void RegionRemove(OpArgs a)
    {
        var o = Region(a.Need("name")); var g = "gg_rct_" + J(S(o, "name")); int all = Script.Count(g); Script.RemoveLines($@"^\s*set\s+{g}\s*="); Script.RemoveLines($@"^\s*(set\s+we\s*=\s*AddWeatherEffect|call\s+EnableWeatherEffect\(\s*AddWeatherEffect)\(\s*{g}\b"); Script.RemoveGlobal(g);
        if (Script.Count(g) is > 0 and var left) throw new UserError("IN_USE", $"region {S(o, "name")} is still mentioned in the script: {left} times of {all}"); Regions.Remove(o);
    }

    // ---------- triggers and script ----------
    JsonObject? Tree => st.Json(MapFiles.Tree); JsonArray? Triggers => Tree?["triggers"]!.AsArray();
    static string Text(OpArgs a) => a.Need("text").Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n') + "\n";
    static bool Flag(JsonNode t, string k) => D(t, k) != 0;
    /// <summary>Functions of a trigger: by its text and by the names given by World Editor.</summary>
    List<string> TriggerFunctions(string name, string? text)
    {
        var n = J(name); var all = Triggers?.Select(t => J(S(t!, "name"))).ToList() ?? []; var r = new List<string>(text is null ? [] : JassScript.FunctionNames(text)); r.Add("InitTrig_" + n);
        foreach (var f in Script.Functions()) if (f.StartsWith($"Trig_{n}_") && !all.Any(o => o.Length > n.Length && f.StartsWith($"Trig_{o}_"))) r.Add(f); return r;
    }
    void CheckText(string name, string text)
    {
        var fns = JassScript.FunctionNames(text); if (!fns.Contains("InitTrig_" + J(name))) throw new UserError("NO_INIT", $"the trigger text needs the function InitTrig_{J(name)}: the map calls it at start", $"function InitTrig_{J(name)} takes nothing returns nothing");
        if (fns.GroupBy(f => f).FirstOrDefault(g => g.Count() > 1) is { } d) throw new UserError("DUPLICATE", $"function {d.Key} appears twice in the text"); if (Regex.IsMatch(text, @"^\s*(globals|library|scope|struct|endglobals)\b", RegexOptions.Multiline)) throw new UserError("VJASS", "vJass and globals blocks are not supported in the trigger text", "variable.add");
    }
    static string FileFor(int i, string name) => $"triggers/{i:D4}_{J(name)}.j";
    void Init(string name)
    {
        var n = J(name); if (!Script.HasGlobal("gg_trg_" + n)) Script.AddGlobal($"trigger                 gg_trg_{n} = null");
        if (Script.Function("InitCustomTriggers") is null) { Script.Replace([], "function InitCustomTriggers takes nothing returns nothing\nendfunction\n", "main"); Script.AddLine("main", "call InitCustomTriggers(  )"); }
        if (!Script.Calls("InitCustomTriggers", "InitTrig_" + n)) Script.AddLine("InitCustomTriggers", $"call InitTrig_{n}(  )");
    }
    void TriggerAdd(OpArgs a)
    {
        var name = NewName(a.Need("name")); var text = Text(a); var cat = a.Str("category"); CheckText(name, text);
        if (Triggers?.Any(t => J(S(t!, "name")) == J(name)) == true || Script.Function("InitTrig_" + J(name)) is not null) throw new UserError("EXISTS", $"trigger {name} already exists", "trigger.set");
        foreach (var f in JassScript.FunctionNames(text)) if (Script.Function(f) is not null) throw new UserError("EXISTS", $"function {f} already exists in the script");
        if (Tree is { } tree)
        {
            var cats = tree["categories"]!.AsArray(); cat ??= "w3kit"; var c = cats.FirstOrDefault(x => S(x!, "name") == cat); if (c is null) { c = new JsonObject { ["id"] = cats.Count == 0 ? 0 : (int)cats.Max(x => D(x!, "id")) + 1, ["name"] = cat }; cats.Add(c); }
            int i = Triggers!.Count; Triggers.Add((JsonNode)new JsonObject { ["name"] = name, ["customText"] = 1, ["category"] = (int)D(c, "id") }); SetText(i, name, text);
        }
        else if (cat is not null) Warnings.Add("the map has no trigger tree, the category was not saved");
        Script.Replace([], text, "InitCustomTriggers", "main"); Init(name); New("trigger", name);
    }
    void SetText(int i, string name, string? text)
    {
        var list = st.Json(MapFiles.Texts)!["texts"]!.AsArray(); while (list.Count <= i) list.Add((JsonNode)new JsonObject()); var o = list[i]!.AsObject(); if (o["file"]?.GetValue<string>() is { } old && text is null) { st.SetText(old, null); o.Remove("file"); }
        o.Remove("noZero"); if (text is null) return; var f = o["file"]?.GetValue<string>() ?? FileFor(i, name); o["file"] = f; st.SetText(f, text.Replace("\n", "\r\n"));
    }
    (int I, JsonObject? T, string Name) Trigger(string name)
    {
        if (Triggers is { } l) for (int i = 0; i < l.Count; i++) if (S(l[i]!, "name") == name) return (i, l[i]!.AsObject(), name);
        if (Script.Function("InitTrig_" + J(name)) is not null) return (-1, null, name);
        throw new UserError("NOT_FOUND", $"no trigger {name}", Close(name, Triggers?.Select(t => S(t!, "name")) ?? Script.Functions().Where(f => f.StartsWith("InitTrig_")).Select(f => f[9..])));
    }
    string? OldText(int i) => i >= 0 && i < st.Json(MapFiles.Texts)!["texts"]!.AsArray().Count && st.Json(MapFiles.Texts)!["texts"]![i]!["file"]?.GetValue<string>() is { } f ? st.Text(f) : null;
    void TriggerSet(OpArgs a)
    {
        var (i, t, name) = Trigger(a.Need("name")); var text = Text(a); CheckText(name, text); var old = TriggerFunctions(name, t is not null && Flag(t, "customText") ? OldText(i) : null);
        foreach (var f in JassScript.FunctionNames(text)) if (!old.Contains(f) && Script.Function(f) is not null) throw new UserError("EXISTS", $"function {f} already exists outside this trigger");
        if (t is not null) { if (!Flag(t, "customText")) Warnings.Add($"{name}: the block (GUI) trigger became a text one"); t["customText"] = 1; t.Remove("functions"); t.Remove("enabled"); SetText(i, name, text); }
        Script.Replace(old, text, "InitCustomTriggers", "main"); Init(name);
    }
    void TriggerRemove(OpArgs a)
    {
        var (i, t, name) = Trigger(a.Need("name")); var n = J(name); Script.Replace(TriggerFunctions(name, t is not null && Flag(t, "customText") ? OldText(i) : null), null);
        Script.RemoveLines($@"^\s*call\s+InitTrig_{n}\s*\("); Script.RemoveLines($@"^\s*call\s+ConditionalTriggerExecute\(\s*gg_trg_{n}\s*\)"); Script.RemoveGlobal("gg_trg_" + n);
        if (Script.Count("gg_trg_" + n) is > 0 and var c) throw new UserError("IN_USE", $"trigger {name} is still mentioned in the script: {c} times");
        if (t is not null) { SetText(i, name, null); Triggers!.RemoveAt(i); var x = st.Json(MapFiles.Texts)!["texts"]!.AsArray(); if (i < x.Count) x.RemoveAt(i); }
    }
    void VariableAdd(OpArgs a)
    {
        var name = a.Need("name"); if (!Regex.IsMatch(name, "^[A-Za-z][A-Za-z0-9_]{0,60}$") || name.EndsWith('_')) throw new UserError("BAD_NAME", $"variable name {name}: Latin letters, digits and _"); var type = a.Need("type"); if (!Regex.IsMatch(type, "^[a-z]+$")) throw new UserError("BAD_VALUE", "type: a JASS type, for example integer, real, unit, timer");
        bool arr = a.Bool("array") ?? false; var val = a.Node("value"); var g = "udg_" + name; if (Script.HasGlobal(g)) throw new UserError("EXISTS", $"variable {g} already exists");
        string def = type switch { "integer" => "0", "real" => "0", "boolean" => "false", "string" => "\"\"", _ => "null" }; string? v = val is null ? null : val.GetValueKind() == JsonValueKind.String ? val.GetValue<string>() : val.ToJsonString();
        if (v is not null && (arr || type switch { "integer" => !int.TryParse(v, out _), "real" => !double.TryParse(v, CultureInfo.InvariantCulture, out _), "boolean" => v is not ("true" or "false"), "string" => v.Any(c => c is '"' or '\\' or '\n'), _ => true })) throw new UserError("BAD_VALUE", $"value does not fit type {type}; arrays and objects have no initial value");
        Script.AddGlobal(arr ? $"{type} array udg_{name}" : $"{type} {g} = {def}");
        var init = v is not null ? type == "string" ? $"\"{v}\"" : v : type switch { "group" => "CreateGroup()", "timer" => "CreateTimer()", "force" => "CreateForce()", _ => null };
        if (init is not null && !arr) { if (Script.Function("InitGlobals") is not null) Script.AddLine("InitGlobals", $"set {g} = {init}"); else Script.AddLine("main", $"set {g} = {init}", null, true); }
        if (Tree is { } t) { var o = new JsonObject { ["name"] = name, ["type"] = type }; if (arr) o["array"] = 1; if (v is not null) { o["initialized"] = 1; o["value"] = v; } t["variables"]!.AsArray().Add((JsonNode)o); }
        New("variable", g);
    }
    string? InTrigger(string f) => Triggers is null ? null : Triggers.Select((t, i) => (N: S(t!, "name"), F: Flag(t!, "customText") ? OldText(i) is { } x && JassScript.FunctionNames(x).Contains(f) : f.StartsWith($"Trig_{J(S(t!, "name"))}_") || f == "InitTrig_" + J(S(t!, "name")))).FirstOrDefault(x => x.F).N;
    void FunctionSet(OpArgs a)
    {
        var text = Text(a); var fns = JassScript.FunctionNames(text); if (fns.Count == 0) throw new UserError("BAD_VALUE", "there is no function in text"); var b = a.Str("before");
        foreach (var f in fns) if (InTrigger(f) is { } t) throw new UserError("USE_TRIGGER", $"function {f} belongs to trigger {t}", "trigger.set"); if (b is not null && Script.Function(b) is null) throw new UserError("NOT_FOUND", $"no function {b}", Close(b, Script.Functions()));
        var old = fns.Where(f => Script.Function(f) is not null).ToList(); Script.Replace(old, text, b is null ? ["InitCustomTriggers", "main"] : [b]); foreach (var f in fns.Except(old)) New("function", f); ScriptOnly();
    }
    void FunctionRemove(OpArgs a)
    {
        var n = a.Need("name"); if (n is "main" or "config") throw new UserError("UNSUPPORTED", $"function {n} cannot be deleted"); if (Script.Function(n) is null) throw new UserError("NOT_FOUND", $"no function {n}", Close(n, Script.Functions())); if (InTrigger(n) is { } t) throw new UserError("USE_TRIGGER", $"function {n} belongs to trigger {t}", "trigger.set");
        Script.Replace([n], null); if (Script.Count(n) is > 0 and var c) throw new UserError("IN_USE", $"{n} is still mentioned in the script: {c} times"); ScriptOnly();
    }
    void ScriptOnly() { const string w = "function.* only changes war3map.j: if the map is saved in World Editor, the edit is lost"; if (Tree is not null && !Warnings.Contains(w)) Warnings.Add(w); }

    // ---------- settings ----------
    JsonObject Info => st.Json("info.json") ?? throw new UserError("RAW_FILE", "the map settings (w3i) could not be parsed, editing is not available"); JsonObject Strings => st.Json(MapFiles.Strings, () => []);
    static readonly Dictionary<string, string> MapText = new() { ["name"] = "name", ["author"] = "author", ["description"] = "description", ["recommended"] = "recommendedPlayers", ["loadingTitle"] = "loadingTitle", ["loadingSubtitle"] = "loadingSubtitle", ["loadingText"] = "loadingText" };
    static string? StringId(string s) => s.StartsWith("TRIGSTR_") && int.TryParse(s[8..], out int n) ? n.ToString() : null;
    /// <summary>Text lives in the string table if the field refers to it: this way both the settings and the script see it.</summary>
    string PutText(string old, string text) { if (StringId(old) is { } id && Strings[id] is not null) { Strings[id] = text; return old; } if (text.Length < 200 && text.All(c => c < 128)) return text; return NewString(text); }
    string NewString(string text) { int id = Strings.Count == 0 ? 1 : Strings.Max(s => int.Parse(s.Key)) + 1; Strings[id.ToString()] = text; return $"TRIGSTR_{id:D3}"; }
    void MapSet(OpArgs a)
    {
        foreach (var (arg, key) in MapText) if (a.Str(arg) is { } v)
        {
            var was = Info[key]?.GetValue<string>() ?? ""; var now = PutText(was, v); Info[key] = now; if (now == was) continue;
            if (arg is "name" or "description") Script.ReplaceAll($@"(?<=\bSetMap{(arg == "name" ? "Name" : "Description")}\(\s*)""(?:[^""\\]|\\.)*""", '"' + now.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "|n") + '"');
        }
        if (a.Bool("melee") is { } m) { int f = (int)D(Info, "flags"); Info["flags"] = m ? f | 4 : f & ~4; }
    }
    static readonly string[] Races = ["selectable", "human", "orc", "undead", "nightelf"];
    void PlayerSet(OpArgs a)
    {
        int s = a.Int("slot") ?? throw new UserError("MISSING", "missing slot: player number from 0"); var p = Info["players"]!.AsArray().FirstOrDefault(x => (int)D(x!, "slot") == s)?.AsObject() ?? throw new UserError("NOT_FOUND", $"the map has no player {s}", Info["players"]!.AsArray().Select(x => x!["slot"]!.ToString()).ToArray());
        if (a.Str("name") is { } n) p["name"] = PutText(S(p, "name"), n);
        if (a.Str("race") is { } r)
        {
            int i = Array.IndexOf(Races, r); if (i < 0) throw new UserError("BAD_VALUE", $"race: no race {r}", Races); p["race"] = i; var pref = i switch { 1 => "HUMAN", 2 => "ORC", 3 => "UNDEAD", 4 => "NIGHTELF", _ => "RANDOM" };
            if (Script.ReplaceGroups($@"(\bSetPlayerRacePreference\(\s*Player\(\s*{s}\s*\)\s*,\s*)\w+", "$1RACE_PREF_" + pref) == 0) Warnings.Add($"the script has no race setting for player {s}: only the map data was changed");
            Script.ReplaceGroups($@"(\bSetPlayerRaceSelectable\(\s*Player\(\s*{s}\s*\)\s*,\s*)\w+", "$1" + (i == 0 ? "true" : "false"));
        }
        if (a.Str("controller") is { } c)
        {
            int i = Array.IndexOf(Controllers, c); if (i < 0) throw new UserError("BAD_VALUE", $"controller: unknown kind {c}", Controllers); p["type"] = i + 1; int hit = 0;
            foreach (var fn in new[] { "SetPlayerController", "SetPlayerSlotAvailable" }) hit += Script.ReplaceGroups($@"(\b{fn}\(\s*Player\(\s*{s}\s*\)\s*,\s*)\w+", "$1MAP_CONTROL_" + c.ToUpperInvariant());
            if (hit == 0) throw new UserError("NOT_IN_SCRIPT", $"the script has no controller setting for player {s}");
        }
        if (a.Nums("start", 2) is { } at)
        {
            float z = Height(at[0], at[1]); if (Script.ReplaceGroups($@"(\bDefineStartLocation\(\s*{s}\s*,)[^)]*\)", $"$1 {N(at[0])}, {N(at[1])} )") == 0) throw new UserError("NOT_IN_SCRIPT", $"the script has no start location for player {s}");
            p["x"] = at[0]; p["y"] = at[1]; if (Placed("units").FirstOrDefault(u => S(u!, "id") == "sloc" && (int)D(u!, "owner") == s) is { } l) { l["x"] = at[0]; l["y"] = at[1]; l["z"] = z; Fresh.Add(l); _icons = true; }
        }
    }
    static readonly string[] Controllers = ["user", "computer", "neutral", "rescuable"];
    /// <summary>Forces as a whole. The script is the same as World Editor makes for custom forces: places and races are fixed, alliances are set in InitCustomTeams.</summary>
    void ForceSet(OpArgs a)
    {
        var list = a.Node("forces") as JsonArray ?? throw new UserError("MISSING", "missing parameter forces: [{name, players: [0, 1], allied?, vision?}]"); var slots = Info["players"]!.AsArray().Select(x => (int)D(x!, "slot")).ToList(); var seen = new HashSet<int>(); var forces = new JsonArray(); var s = new System.Text.StringBuilder("function InitCustomTeams takes nothing returns nothing\n");
        if (list.Count == 0 || list.Count > 12) throw new UserError("BAD_VALUE", "forces: from 1 to 12 forces");
        if (Script.Function("InitCustomTeams") is null || Script.Function("config") is null || !Script.Calls("config", "InitCustomPlayerSlots")) throw new UserError("NOT_IN_SCRIPT", "the map script sets up players differently from World Editor: forces have to be changed in it by hand");
        for (int t = 0; t < list.Count; t++)
        {
            var f = new OpArgs(list[t] as JsonObject ?? throw new UserError("BAD_VALUE", "forces: each force is an object")); var name = f.Need("name"); bool ally = f.Bool("allied") ?? true, see = f.Bool("vision") ?? ally;
            var who = (f.Node("players") as JsonArray)?.Select(x => x is null ? null : OpArgs.ToNum(x)).ToList() ?? throw new UserError("MISSING", $"force {name} has no players"); f.Done(); int bits = 0;
            foreach (var w in who) { if (w is not { } v || !slots.Contains((int)v) || v != (int)v) throw new UserError("NOT_FOUND", $"the map has no player {w}", slots.Select(x => x.ToString()).ToArray()); if (!seen.Add((int)v)) throw new UserError("BAD_VALUE", $"player {v} is listed twice"); bits |= 1 << (int)v; }
            // World Editor assigns free slots to the first force.
            if (t == 0) bits |= Enumerable.Range(0, 32).Where(i => !slots.Contains(i)).Aggregate(0, (b, i) => b | 1 << i);
            var key = PutText("", name); forces.Add(new JsonObject { ["flags"] = (ally ? 1 : 0) | (see ? 8 : 0), ["players"] = bits, ["name"] = key }); s.Append($"\n    // Force: {key}\n"); foreach (int w in who.Select(x => (int)x!)) s.Append($"    call SetPlayerTeam( Player({w}), {t} )\n");
            foreach (var (on, fn) in new[] { (ally, "Ally"), (see, "Vision") }) if (on) foreach (int x in who.Select(x => (int)x!)) foreach (int y in who.Select(x => (int)x!)) if (x != y) s.Append($"    call SetPlayerAllianceState{fn}BJ( Player({x}), Player({y}), true )\n");
        }
        if (slots.Except(seen).ToList() is { Count: > 0 } lost) throw new UserError("BAD_VALUE", "players without a force: " + string.Join(", ", lost));
        Info["forces"] = forces; Info["flags"] = (int)D(Info, "flags") | 0x60; Script.Replace(["InitCustomTeams"], s.Append("\nendfunction").ToString(), "main", "config");
        Script.RemoveLines(@"^\s*call\s+(SetPlayerSlotAvailable|InitGenericPlayerSlots|ForcePlayerStartLocation)\s*\("); if (!Script.Calls("config", "InitCustomTeams")) Script.ReplaceGroups(@"^(\s*)call InitCustomPlayerSlots\(\s*\)(\r?\n?)$", "$1call InitCustomPlayerSlots(  )$2$1call InitCustomTeams(  )$2");
        Script.ReplaceGroups(@"^(\s*)call SetPlayerStartLocation\(\s*Player\((\d+)\)\s*,\s*(\d+)\s*\)(\r?\n?)$", "$1call SetPlayerStartLocation( Player($2), $3 )$4$1call ForcePlayerStartLocation( Player($2), $3 )$4"); foreach (var p in Info["players"]!.AsArray()) p!["fixedStart"] = 1;
        Script.ReplaceGroups(@"(\bSetTeams\(\s*)\d+", "${1}" + list.Count);
    }
    void StringSet(OpArgs a)
    {
        var text = a.Str("text") ?? throw new UserError("MISSING", "missing parameter text"); if (a.Str("id") is not { } id) { New("string", NewString(text)); return; }
        id = StringId(id) ?? id; if (!int.TryParse(id, out int n) || n < 0) throw new UserError("BAD_VALUE", "id: a string number or TRIGSTR_n"); Strings[n.ToString()] = text;
    }
    void ConstantSet(OpArgs a)
    {
        var file = a.Str("file") ?? "misc"; string name = file switch { "misc" => "war3mapMisc.txt", "skin" => "war3mapSkin.txt", _ => throw new UserError("BAD_VALUE", "file: misc (gameplay constants) or skin (interface)") }, rel = "raw/" + name;
        foreach (var f in st.Project.Meta["files"]!.AsArray()) if (S(f!, "archive").Equals(name, StringComparison.OrdinalIgnoreCase)) rel = S(f!, "path");
        string sec = a.Str("section") ?? (file == "misc" ? "Misc" : "CustomSkin"), key = a.Need("key"), val = a.Str("value") ?? throw new UserError("MISSING", "missing parameter value"); if ((sec + key + val).Any(c => c is '\n' or '\r') || key.Contains('=') || sec.Contains(']')) throw new UserError("BAD_VALUE", "a line break, = and ] are not allowed here");
        if (file == "misc" && sec == "Misc" && !new[] { @"Units\MiscGame.txt", @"Units\MiscData.txt", @"UI\MiscData.txt" }.Any(f => Regex.IsMatch(game.Text(f), $@"^\s*{Regex.Escape(key)}\s*=", RegexOptions.Multiline | RegexOptions.IgnoreCase))) throw new UserError("NOT_FOUND", $"the game data has no constant {key}");
        var l = (st.Text(rel) ?? "").Replace("\r\n", "\n").TrimEnd('\n').Split('\n').ToList(); int h = l.FindIndex(x => x.Trim().TrimStart('\uFEFF').Equals($"[{sec}]", StringComparison.OrdinalIgnoreCase)); if (h < 0) { if (l is [""]) l.Clear(); h = l.Count; l.Add($"[{sec}]"); }
        int e = l.FindIndex(h + 1, x => x.TrimStart().StartsWith('[')); if (e < 0) e = l.Count; int k = l.FindIndex(h + 1, e - h - 1, x => x.Split('=')[0].Trim().Equals(key, StringComparison.OrdinalIgnoreCase)); if (k >= 0) l[k] = $"{key}={val}"; else l.Insert(e, $"{key}={val}");
        st.SetText(rel, string.Join("\r\n", l) + "\r\n");
    }
}
