using System.Text.Json;
using System.Text.Json.Nodes;

namespace W3Kit.Formats;

/// <summary>Descriptions of map files. Each works in both directions.</summary>
public static class Codecs
{
    public static void Info(BinJson io, JsonObject o)
    {
        int v = io.Int(o, "version"); if (v is not (18 or 25 or 28 or 31 or 33)) throw new InvalidDataException($"w3i version {v}");
        io.Int(o, "saves"); io.Int(o, "editorVersion");
        if (v >= 27) for (int i = 0; i < 4; i++) io.Int(o, "gameVersion" + i);
        io.Str(o, "name"); io.Str(o, "author"); io.Str(o, "description"); io.Str(o, "recommendedPlayers");
        foreach (var k in new[] { "left", "bottom", "right", "top", "left2", "top2", "right2", "bottom2" }) io.Float(o, "camera." + k);
        foreach (var k in new[] { "left", "right", "bottom", "top" }) io.Int(o, "margin." + k);
        io.Int(o, "playableWidth"); io.Int(o, "playableHeight"); io.Int(o, "flags"); Tileset(io, o, "tileset");
        io.Int(o, "loadingScreen", -1); if (v > 19) io.Str(o, "loadingScreenPath", "");
        io.Str(o, "loadingText", ""); io.Str(o, "loadingTitle", ""); io.Str(o, "loadingSubtitle", "");
        io.Int(o, "gameDataSet", 0); if (v > 19) io.Str(o, "prologuePath", "");
        io.Str(o, "prologueText", ""); io.Str(o, "prologueTitle", ""); io.Str(o, "prologueSubtitle", "");
        if (v >= 19)
        {
            io.Int(o, "fog.type"); io.Float(o, "fog.start"); io.Float(o, "fog.end"); io.Float(o, "fog.density"); io.Hex(o, "fog.rgba", 4);
            io.Code(o, "weather", ""); io.Str(o, "soundEnvironment", ""); Tileset(io, o, "lightEnvironment"); io.Hex(o, "water.rgba", 4, "FFFFFFFF");
        }
        if (v >= 28) io.Int(o, "scriptLanguage"); if (v >= 29) io.Int(o, "graphicsModes"); if (v >= 30) io.Int(o, "gameDataVersion");
        if (v >= 32) { io.Int(o, "zoom.default"); io.Int(o, "zoom.max"); } if (v >= 33) io.Int(o, "zoom.min");
        io.List(o, "players", p =>
        {
            io.Int(p, "slot"); io.Int(p, "type"); io.Int(p, "race"); io.Int(p, "fixedStart", 0); io.Str(p, "name"); io.Float(p, "x"); io.Float(p, "y");
            io.Int(p, "allyLow", 0); io.Int(p, "allyHigh", 0); if (v >= 31) { io.Int(p, "enemyLow", 0); io.Int(p, "enemyHigh", 0); }
        }, true);
        io.List(o, "forces", f => { io.Int(f, "flags"); io.Int(f, "players"); io.Str(f, "name"); }, true);
        if (io.Optional(o, "upgrades")) io.List(o, "upgrades", u => { io.Int(u, "players"); io.Code(u, "id"); io.Int(u, "level"); io.Int(u, "available"); }, true);
        if (io.Optional(o, "tech")) io.List(o, "tech", t => { io.Int(t, "players"); io.Code(t, "id"); }, true);
        if (io.Optional(o, "randomUnits")) io.List(o, "randomUnits", g =>
        {
            io.Int(g, "id"); io.Str(g, "name"); io.List(g, "columns", c => io.Int(c, "type"), true); int cols = g["columns"]!.AsArray().Count;
            io.List(g, "rows", r => { io.Int(r, "chance"); for (int i = 0; i < cols; i++) io.Code(r, "c" + i, ""); });
        }, true);
        if (v >= 24 && io.Optional(o, "randomItems")) io.List(o, "randomItems", t => { io.Int(t, "id"); io.Str(t, "name"); io.List(t, "sets", s => io.List(s, "items", i => { io.Int(i, "chance"); io.Code(i, "id", ""); })); }, true);
    }
    static void Tileset(BinJson io, JsonObject o, string k)
    {
        if (!io.Writing) { int c = io.Take(1)[0]; o[k] = c == 0 ? "" : ((char)c).ToString(); return; }
        var s = o[k]!.GetValue<string>(); io.WriteBytes([(byte)(s == "" ? 0 : s[0])]);
    }

    static void Place(BinJson io, JsonObject d, bool skin)
    {
        io.Code(d, "id"); io.Int(d, "variation", 0); io.Float(d, "x"); io.Float(d, "y"); io.Float(d, "z"); io.Angle(d, "angle");
        io.Float(d, "sx", 1); io.Float(d, "sy", 1); io.Float(d, "sz", 1); if (skin) io.Code(d, "skin");
    }
    static void Drops(BinJson io, JsonObject d) => io.List(d, "drops", s => io.List(s, "items", i => { io.Code(i, "id", ""); io.Int(i, "chance"); }));

    /// <param name="skin">The skinId field: only maps with w3i v31+ have it, the file itself does not show it.</param>
    public static Action<BinJson, JsonObject> Doodads(bool skin) => (io, o) =>
    {
        io.Magic("W3do"); int v = io.Int(o, "version"); io.Int(o, "subversion"); if (v is not (7 or 8)) throw new InvalidDataException($"doo version {v}");
        if (!io.Writing && skin) o["skins"] = true; bool s = o["skins"] is not null;
        io.List(o, "doodads", d => { Place(io, d, s); io.Byte(d, "flags", 2); io.Byte(d, "life", 100); if (v >= 8) { io.Int(d, "itemTable", -1); Drops(io, d); } io.Int(d, "n"); }, true);
        io.Int(o, "specialVersion", 0); io.List(o, "special", d => { io.Code(d, "id"); io.Int(d, "z"); io.Int(d, "x"); io.Int(d, "y"); });
    };

    public static Action<BinJson, JsonObject> Units(bool skin) => (io, o) =>
    {
        io.Magic("W3do"); int v = io.Int(o, "version"), sub = io.Int(o, "subversion"); if (v is not (7 or 8)) throw new InvalidDataException($"doo version {v}");
        if (!io.Writing && skin) o["skins"] = true; bool s = o["skins"] is not null;
        io.List(o, "units", d =>
        {
            Place(io, d, s); io.Byte(d, "flags", 2); io.Int(d, "owner"); io.Hex(d, "unknown", 2, "0000"); io.Int(d, "hp", -1); io.Int(d, "mana", -1);
            if (sub >= 11) io.Int(d, "itemTable", -1); Drops(io, d); io.Int(d, "gold", 0); io.Float(d, "acquisition", -1); io.Int(d, "level", 1);
            if (sub >= 11) { io.Int(d, "str", 0); io.Int(d, "agi", 0); io.Int(d, "int", 0); }
            io.List(d, "inventory", i => { io.Int(i, "slot"); io.Code(i, "id"); });
            io.List(d, "abilities", a => { io.Code(a, "id"); io.Int(a, "autocast"); io.Int(a, "level"); });
            switch (io.Int(d, "random", 0))
            {
                case 0: io.Hex(d, "randomAny", 4, "01000000"); break;
                case 1: io.Int(d, "randomGroup"); io.Int(d, "randomColumn"); break;
                case 2: io.List(d, "randomTable", r => { io.Code(r, "id"); io.Int(r, "chance"); }); break;
                default: break; // -1 or junk such as 641 in (4)Roundabout: no data follows it
            }
            io.Int(d, "color", -1); io.Int(d, "waygate", -1); io.Int(d, "n");
        }, true);
    };

    public static void Regions(BinJson io, JsonObject o)
    {
        io.Int(o, "version");
        io.List(o, "regions", r => { io.Float(r, "left"); io.Float(r, "bottom"); io.Float(r, "right"); io.Float(r, "top"); io.Str(r, "name"); io.Int(r, "n"); io.Code(r, "weather", ""); io.Str(r, "sound", ""); io.Hex(r, "bgr", 4); }, true);
    }

    public static Action<BinJson, JsonObject> Cameras(bool local) => (io, o) =>
    {
        io.Int(o, "version"); if (!io.Writing && local) o["local"] = true; bool l = o["local"] is not null;
        io.List(o, "cameras", c =>
        {
            foreach (var k in new[] { "x", "y", "zOffset", "rotation", "attack", "distance", "roll", "fov", "farZ", "nearZ" }) io.Float(c, k);
            if (l) foreach (var k in new[] { "localPitch", "localYaw", "localRoll" }) io.Float(c, k);
            io.Str(c, "name");
        }, true);
    };

    public static void Sounds(BinJson io, JsonObject o)
    {
        int v = io.Int(o, "version"); if (v != 1) throw new InvalidDataException($"w3s version {v}");
        io.List(o, "sounds", s =>
        {
            io.Str(s, "name"); io.Str(s, "path"); io.Str(s, "eax", ""); io.Int(s, "flags"); io.Int(s, "fadeIn"); io.Int(s, "fadeOut"); io.Int(s, "volume", -1);
            const float unset = 4294967296f;
            io.Float(s, "pitch", unset); io.Float(s, "u1", unset); io.Int(s, "u2", -1); io.Int(s, "channel"); io.Float(s, "minDistance", unset); io.Float(s, "maxDistance", unset); io.Float(s, "cutoff", unset);
            io.Float(s, "u3", unset); io.Float(s, "u4", unset); io.Int(s, "u5", -1); io.Float(s, "u6", unset); io.Float(s, "u7", unset); io.Float(s, "u8", unset);
        }, true);
    }

    public static void Imports(BinJson io, JsonObject o) { io.Int(o, "version"); io.List(o, "imports", i => { io.Byte(i, "type"); io.Str(i, "path"); }, true); }
    public static void Icons(BinJson io, JsonObject o) { io.Int(o, "version"); io.List(o, "icons", i => { io.Int(i, "type"); io.Int(i, "x"); io.Int(i, "y"); io.Hex(i, "bgra", 4); }, true); }

    /// <summary>
    /// Object data. Key: a field code, for a level "code@level", for a cell of Data "code@level.column".
    /// An integer is int, a number with a point is real, the suffix ":u" - unreal.
    /// </summary>
    public static Action<BinJson, JsonObject> Objects(bool levels) => (io, o) =>
    {
        int v = io.Int(o, "version"); if (v is not (1 or 2)) throw new InvalidDataException($"object data of version {v}");
        foreach (var table in new[] { "changed", "custom" }) io.List(o, table, x =>
        {
            var b = io.Code(x, "base"); var id = io.Code(x, "id", "");
            if (!io.Writing)
            {
                int n = io.RawInt(); var set = new JsonObject(); var mods = new JsonArray(); string? end = null; bool odd = false;
                for (int i = 0; i < n; i++)
                {
                    var k = io.RawCode(); int t = io.RawInt(), lv = 0, col = 0; if (levels) { lv = io.RawInt(); col = io.RawInt(); }
                    JsonNode val = t switch { 0 => io.RawInt(), 1 or 2 => Real(BitConverter.Int32BitsToSingle(io.RawInt())), 3 => io.RawStr(), _ => throw new InvalidDataException($"field type {t}") };
                    var e = io.RawCode(); if (lv != 0 || col != 0) k += "@" + lv + (col != 0 ? "." + col : ""); if (t == 2) k += ":u";
                    if (end is not null && end != e || set.ContainsKey(k)) odd = true; end ??= e;
                    if (!odd) set[k] = val.DeepClone(); mods.Add((JsonNode)new JsonArray(k, val, e));
                }
                if (odd) x["mods"] = mods; else { x["set"] = set; if (end is not null && end != "") x["end"] = end == id ? "=id" : end == b ? "=base" : end; }
                return;
            }
            if (x["mods"] is JsonArray ms) { io.RawInt(ms.Count); foreach (var m in ms) Mod(io, m![0]!.GetValue<string>(), m[1]!, m[2]!.GetValue<string>(), levels); return; }
            var s = x["set"]?.AsObject() ?? []; var en = x["end"]?.GetValue<string>() switch { null => "", "=id" => id, "=base" => b, var q => q };
            io.RawInt(s.Count); foreach (var (k, val) in s) Mod(io, k, val!, en, levels);
        }, true);
    };
    public static JsonNode Real(float f)
    {
        var n = BinJson.FloatNode(f); var s = n.ToJsonString();
        return s.IndexOfAny(['.', 'E', '"']) >= 0 ? n : JsonNode.Parse(s + ".0")!;
    }
    static void Mod(BinJson io, string key, JsonNode v, string end, bool levels)
    {
        var k = key; bool unreal = k.EndsWith(":u") && k.Length > 4; if (unreal) k = k[..^2]; int lv = 0, col = 0;
        if (k.Length > 5 && k[4] == '@') { var p = k[5..].Split('.'); lv = int.Parse(p[0]); if (p.Length > 1) col = int.Parse(p[1]); k = k[..4]; }
        bool str = v.GetValueKind() == JsonValueKind.String; var raw = v.ToJsonString();
        int t = unreal ? 2 : str && !raw.StartsWith("\"bits:") ? 3 : str || raw.IndexOfAny(['.', 'E', 'e']) >= 0 ? 1 : 0;
        io.RawCode(k); io.RawInt(t); if (levels) { io.RawInt(lv); io.RawInt(col); } else if (lv != 0 || col != 0) throw new InvalidDataException($"{key}: objects of this kind have no levels");
        if (t == 0) io.RawInt(v.GetValue<int>()); else if (t == 3) io.RawStr(v.GetValue<string>()); else io.RawInt(BitConverter.SingleToInt32Bits(BinJson.ToFloat(v, key)));
        io.RawCode(end);
    }

    /// <summary>war3map.wct: trigger texts in tree order.</summary>
    public static void TriggerText(BinJson io, JsonObject o)
    {
        int v = io.Int(o, "version"); if (v is not (0 or 1)) throw new InvalidDataException($"wct version {v}");
        if (v == 1) { io.Str(o, "comment", ""); Text(io, o); }
        io.List(o, "texts", t => Text(io, t), true);
    }
    static void Text(BinJson io, JsonObject o)
    {
        if (io.Writing) { if (o["text"] is not { } t) io.RawInt(0); else { var b = BinJson.ToBytes(t.GetValue<string>()); bool z = o["noZero"] is null; io.RawInt(b.Length + (z ? 1 : 0)); io.WriteBytes(b); if (z) io.WriteBytes([0]); } return; }
        int n = io.RawInt(); if (n == 0) return; var s = io.Take(n); if (s[^1] != 0) { o["text"] = BinJson.FromBytes(s); o["noZero"] = true; return; } o["text"] = BinJson.FromBytes(s[..^1]);
    }
}
