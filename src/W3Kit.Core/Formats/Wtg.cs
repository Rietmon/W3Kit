using System.Text.Json.Nodes;

namespace W3Kit.Formats;

/// <summary>How many parameters trigger functions have. The wtg does not store it, the source is - UI\TriggerData.txt.</summary>
public sealed class TriggerFunctions
{
    readonly Dictionary<string, int>[] _by = [new(), new(), new(), new()];

    public static TriggerFunctions Parse(string text)
    {
        var r = new TriggerFunctions(); int s = -1;
        foreach (var raw in text.Split('\n'))
        {
            var l = raw.Trim(); if (l.Length == 0 || l.StartsWith("//")) continue;
            if (l[0] == '[') { s = l switch { "[TriggerEvents]" => 0, "[TriggerConditions]" => 1, "[TriggerActions]" => 2, "[TriggerCalls]" => 3, _ => -1 }; continue; }
            int e = l.IndexOf('='); if (s < 0 || e < 0 || l[0] == '_') continue;
            r._by[s][l[..e]] = l[(e + 1)..].Split(',').Skip(s == 3 ? 3 : 1).Count(a => a.Trim() is not ("" or "nothing"));
        }
        return r;
    }
    public int? Count(int type, string name)
    {
        if (type is >= 0 and < 4 && _by[type].TryGetValue(name, out int n)) return n;
        foreach (var d in _by) if (d.TryGetValue(name, out n)) return n;
        return null;
    }
}

/// <summary>
/// war3map.wtg v4 and v7. If a function is unknown or has a different number of parameters (a map from an extended editor),
/// the number is picked so that the file parses further. The result is accepted only if parsing ends exactly at the end.
/// </summary>
public static class Wtg
{
    sealed class Desync(string m) : Exception(m);

    public static (JsonObject Tree, IReadOnlyDictionary<string, int> Guessed) Decode(byte[] d, TriggerFunctions fn)
    {
        var over = new Dictionary<string, int>(); int budget = 4000;
        (JsonObject?, int Pos, List<string> Recent, string Err) Try(Dictionary<string, int> ov)
        {
            var io = new BinJson(d); var o = new JsonObject(); var recent = new List<string>();
            try { new Pass(io, fn, ov, recent).Tree(o); if (io.Pos != d.Length) return (null, io.Pos, recent, "extra bytes at the end"); return (o, io.Pos, recent, ""); }
            catch (Exception e) when (e is InvalidDataException or Desync) { return (null, io.Pos, recent, e.Message); }
        }
        var cur = Try(over);
        while (cur.Item1 is null)
        {
            (int Pos, Dictionary<string, int> Ov, JsonObject? O, List<string> R, string E)? best = null;
            foreach (var name in cur.Recent.AsEnumerable().Reverse().Distinct().Take(8))
                for (int n = 0; n <= 12 && budget-- > 0; n++)
                {
                    var ov = new Dictionary<string, int>(over) { [name] = n }; var t = Try(ov);
                    if (t.Item1 is not null || t.Pos > (best?.Pos ?? cur.Pos)) best = (t.Item1 is null ? t.Pos : int.MaxValue, ov, t.Item1, t.Recent, t.Err);
                    if (t.Item1 is not null) break;
                }
            if (best is not { } b) throw new InvalidDataException($"the trigger tree goes out of step at byte {cur.Pos}: {cur.Err}");
            over = b.Ov; cur = (b.O, b.Pos, b.R, b.E);
        }
        return (cur.Item1, over);
    }
    public static void Format(BinJson io, JsonObject o) => new Pass(io, null, [], []).Tree(o);

    sealed class Pass(BinJson io, TriggerFunctions? fn, Dictionary<string, int> over, List<string> recent)
    {
        int _v;
        public void Tree(JsonObject o)
        {
            io.Magic("WTG!"); _v = io.Int(o, "version"); if (_v is not (4 or 7)) throw new InvalidDataException($"wtg version {_v}");
            io.List(o, "categories", c => { io.Int(c, "id"); io.Str(c, "name"); if (_v == 7) io.Int(c, "comment", 0); }, true);
            io.Int(o, "unknown");
            io.List(o, "variables", v => { io.Str(v, "name"); io.Str(v, "type"); io.Int(v, "unknown", 1); Bool(v, "array", 0); if (_v == 7) io.Int(v, "size", 1); Bool(v, "initialized", 0); io.Str(v, "value", ""); }, true);
            io.List(o, "triggers", t =>
            {
                io.Str(t, "name"); io.Str(t, "description", ""); if (_v == 7) io.Int(t, "comment", 0); // nonzero means a comment, any number may occur
                Bool(t, "enabled", 1); Bool(t, "customText", 0); Bool(t, "initiallyOff", 0); Bool(t, "runOnInit", 0); io.Int(t, "category");
                io.List(t, "functions", f => Function(f, false));
            }, true);
        }
        void Bool(JsonObject o, string k, int def) { int v = io.Int(o, k, def); if (v is not (0 or 1)) throw new Desync($"{k}={v}"); }
        void Function(JsonObject f, bool child)
        {
            int type = io.Int(f, "type"); if (type is < 0 or > 3) throw new Desync($"function type {type}");
            if (child) io.Int(f, "branch"); var name = Name(f); Bool(f, "enabled", 1); Params(f, type, name);
            if (_v == 7) io.List(f, "children", c => Function(c, true));
        }
        string Name(JsonObject o)
        {
            var n = io.Str(o, "name"); if (!io.Writing && (n.Length is 0 or > 200 || n.Any(c => c < ' '))) throw new Desync("function name");
            if (!io.Writing) recent.Add(n); return n;
        }
        void Params(JsonObject o, int type, string name)
        {
            if (io.Writing) { foreach (var p in o["params"]?.AsArray() ?? []) Param(p!.AsObject()); return; }
            int n = over.TryGetValue(name, out int x) ? x : fn!.Count(type, name) ?? throw new Desync($"unknown function {name}");
            var a = new JsonArray(); for (int i = 0; i < n; i++) { var p = new JsonObject(); Param(p); a.Add((JsonNode)p); }
            if (n > 0) o["params"] = a;
        }
        void Param(JsonObject p)
        {
            int type = io.Int(p, "type"); if (type is < -1 or > 3) throw new Desync($"parameter type {type}");
            io.Str(p, "value", ""); int sub = io.Writing ? io.RawInt(p["call"] is null ? 0 : 1) : io.RawInt(); if (sub is not (0 or 1)) throw new Desync("call flag");
            if (sub == 1)
            {
                if (!io.Writing) p["call"] = new JsonObject(); var c = p["call"]!.AsObject();
                int t = io.Int(c, "type"); if (t is < 0 or > 3) throw new Desync($"call type {t}"); var n = Name(c);
                int begin = io.Int(c, "begin", 1); if (begin is not (0 or 1)) throw new Desync("start of parameters"); if (begin == 1) Params(c, t, n);
            }
            if (_v == 4 && type == 2) { io.Int(p, "end", 0); return; }
            if (sub == 1) io.Int(p, "end", 0);
            int arr = io.Writing ? io.RawInt(p["index"] is null ? 0 : 1) : io.RawInt(); if (arr is not (0 or 1)) throw new Desync("array flag");
            if (arr == 1) { if (!io.Writing) p["index"] = new JsonObject(); Param(p["index"]!.AsObject()); }
        }
    }
}
