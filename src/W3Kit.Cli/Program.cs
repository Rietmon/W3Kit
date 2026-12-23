using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using W3Kit;
using W3Kit.Commands;

const string Usage = """
w3kit - Warcraft III 1.27b maps without launching the game

  w3kit import <map.w3x> <folder>    unpack a map into a project folder (the source is not changed)
  w3kit new <folder> [--size 64x64] [--tileset L] [--players 2] [--name name]   an empty map from scratch
  w3kit terrain [--rect l,b,r,t] [--step N] [--path x,y,x,y]   terrain as text, is there a way through
  w3kit status                       map summary and what has changed
  w3kit build [-o file.w3x]          assemble the map, by default into build/
  w3kit find [text]                  search inside the map
      --in section,section           objects units doodads regions cameras sounds triggers functions strings files
      --near x,y,radius              what stands near a point
  w3kit show <what>                  object by id, #number on the map, region, trigger, function, TRIGSTR_n
  w3kit edit <ops.json | ->          batch edit: all or nothing; --dry-run only shows the result
  w3kit check                        errors that appeared after import; --all the whole map
  w3kit render map                   top-down scheme with coordinates, png
      --rect l,b,r,t | --at x,y | --n number   what to frame; --size pixels; --layers units,doodads,regions,grid,labels,pathing
      --diff N                       what changed after edit N, 0 means since import
  w3kit render scene                 in-game view, jpg; --view game|over|top --camera name --distance N --pitch N --yaw N
  w3kit render object <id>            card: model, icon, tooltip
  w3kit undo | redo | log            undo, redo, edit history
  w3kit help [topic]                 edit objects placement terrain triggers assets cinema settings render
  w3kit mcp                          MCP server for an agent (stdin, stdout)
  w3kit data find <text>             search the game data; --kind unit|item|ability|buff|upgrade|destructable|doodad|native|field
  w3kit data show <id>               card of a game object or native

Common: -p <project folder>  --game <game folder>  --json  --all (include empty fields)  --limit N  --offset N
To build despite new errors: build --force.
Game folder: --game, else W3KIT_GAME, else w3kit.local.json {"game": "..."} in the current folder, next to the program or above.
pjass: W3KIT_PJASS, else "pjass" in w3kit.local.json, else tools/pjass/pjass.exe above the program.
""";
Console.OutputEncoding = new UTF8Encoding(false);
var pos = new List<string>(); var opt = new Dictionary<string, string>(); bool json = args.Contains("--json");
var line = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
try
{
    // --at=-600,0 is the same as --at -600,0.
    args = args.SelectMany(x => x.StartsWith("--") && x.IndexOf('=') is > 0 and var k ? new[] { x[..k], x[(k + 1)..] } : [x]).ToArray();
    for (int i = 0; i < args.Length; i++)
    {
        var a = args[i]; if (a is "-p") a = "--project"; if (a is "-o") a = "--output"; if (a is "-h" or "--help") { Console.WriteLine(Usage); return 0; }
        if (a is "--json" or "--all" or "--dry-run" or "--force") opt[a] = "";
        else if (a is "--project" or "--output" or "--in" or "--near" or "--kind" or "--limit" or "--offset" or "--game" or "--tileset" or "--players" or "--name" or "--rect" or "--step" or "--path" or "--at" or "--n" or "--size" or "--layers" or "--diff" or "--view" or "--camera" or "--distance" or "--pitch" or "--yaw") opt[a] = i + 1 < args.Length ? args[++i] : throw new UserError("BAD_ARGS", $"after {a} a value is required");
        else if (a.StartsWith("--")) throw new UserError("BAD_ARGS", $"unknown option {a}", "w3kit --help");
        else pos.Add(a);
    }
    if (pos.Count == 0) { Console.WriteLine(Usage); return 0; }
    if (pos[0] == "help") { Console.WriteLine(pos.Count == 1 ? Usage + "\n" : Help.Get(pos[1])); return 0; }
    int Num(string k, int d) => !opt.TryGetValue(k, out var v) ? d : int.TryParse(v, out int n) && n >= 0 ? n : throw new UserError("BAD_ARGS", $"{k}: expected an integer from 0");
    double[]? Four(string k) => !opt.TryGetValue(k, out var v) ? null : v.Split(',').Select(x => double.TryParse(x, CultureInfo.InvariantCulture, out var d) ? d : double.NaN).ToArray() is { Length: 4 } q && q.All(double.IsFinite) ? q : throw new UserError("BAD_ARGS", $"{k}: expected four comma-separated numbers");
    double? Real(string k) => !opt.TryGetValue(k, out var v) ? null : double.TryParse(v, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : throw new UserError("BAD_ARGS", $"{k}: expected a number"); int? Whole(string k) => opt.ContainsKey(k) ? Num(k, 0) : null;
    Shot Shot() => new() { Rect = Four("--rect"), At = opt.TryGetValue("--at", out var p) ? Near(p + ",0")![..2].Select(x => (double)x).ToArray() : null, N = Whole("--n"), Camera = opt.GetValueOrDefault("--camera"), View = opt.GetValueOrDefault("--view"), Output = opt.GetValueOrDefault("--output"), Distance = Real("--distance"), Pitch = Real("--pitch"), Yaw = Real("--yaw"), Layers = opt.TryGetValue("--layers", out var l) ? l.Split(',', StringSplitOptions.RemoveEmptyEntries) : null, Size = Whole("--size"), Diff = Whole("--diff"), Limit = Num("--limit", 60) };
    string Arg(int i, string what) => pos.Count > i ? pos[i] : throw new UserError("BAD_ARGS", $"missing argument: {what}", "w3kit --help");
    string game = Setting(opt.GetValueOrDefault("--game"), "W3KIT_GAME", "game"), pjass = Setting(null, "W3KIT_PJASS", "pjass") is { Length: > 0 } pj ? pj : Up(Path.Combine("tools", "pjass", "pjass.exe")) ?? "";
    if (pos[0] == "mcp") return W3Kit.Cli.Mcp.Run(game, pjass);
    using var w = new Workspace(game, opt.GetValueOrDefault("--project", "."), pjass);
    int limit = Num("--limit", 30), offset = Num("--offset", 0); bool all = opt.ContainsKey("--all");
    var r = pos[0] switch
    {
        "import" => w.Import(Arg(1, "map"), Arg(2, "project folder")),
        "new" => w.New(Arg(1, "project folder"), opt.GetValueOrDefault("--name"), opt.GetValueOrDefault("--size", "64x64"), opt.GetValueOrDefault("--tileset", "L"), Num("--players", 2)),
        "terrain" => w.Terrain(Four("--rect"), opt.ContainsKey("--step") ? Num("--step", 1) : null, Four("--path")),
        "render" => Arg(1, "map, scene or object") switch { "map" => w.RenderMap(Shot()), "scene" => w.RenderScene(Shot()), "object" => w.RenderObject(Arg(2, "object id"), opt.GetValueOrDefault("--output")), var x => throw new UserError("BAD_ARGS", $"unknown kind {x}", "map", "scene", "object") },
        "status" => w.Status(),
        "build" => w.Build(opt.GetValueOrDefault("--output"), opt.ContainsKey("--force")),
        "edit" => EditFrom(w, Arg(1, "operations file"), opt.ContainsKey("--dry-run")),
        "check" => w.Check(all, limit, offset),
        "undo" => w.Undo(false), "redo" => w.Undo(true), "log" => w.Log(limit),
        "find" => w.Find(pos.ElementAtOrDefault(1), opt.GetValueOrDefault("--in", "").Split(',', StringSplitOptions.RemoveEmptyEntries), Near(opt.GetValueOrDefault("--near")), limit, offset),
        "show" => w.Show(Arg(1, "what to show"), all),
        "data" => Arg(1, "find or show") switch { "find" => w.DataFind(Arg(2, "text"), opt.GetValueOrDefault("--kind"), limit, offset), "show" => w.DataShow(Arg(2, "id"), all), var x => throw new UserError("BAD_ARGS", $"no command data {x}", "find", "show") },
        var x => throw new UserError("BAD_ARGS", $"no command {x}", "import", "new", "terrain", "render", "status", "build", "find", "show", "data", "edit", "check", "undo", "redo", "log", "help", "mcp"),
    };
    if (json) Console.WriteLine(r.ToJsonString(line)); else Print(r, "");
    return 0;
}
catch (Exception e) when (e is UserError or IOException or UnauthorizedAccessException or InvalidDataException)
{
    var u = e as UserError;
    if (json) Console.WriteLine(ErrorJson(e).ToJsonString(line));
    else { Console.Error.WriteLine($"error {u?.Code ?? "IO"}{(u?.Op is { } n ? $" in operation {n}" : "")}: {e.Message}"); if (u?.Suggest.Length > 0) Console.Error.WriteLine("  try: " + string.Join(" | ", u.Suggest)); }
    return 1;
}

static float[]? Near(string? s)
{
    if (s is null) return null; var p = s.Split(','); var r = new float[3];
    if (p.Length != 3 || !p.Select((x, i) => float.TryParse(x, CultureInfo.InvariantCulture, out r[i])).All(x => x)) throw new UserError("BAD_ARGS", "--near: expected x,y,radius");
    return r;
}
static JsonObject EditFrom(Workspace w, string file, bool dry)
{
    JsonNode? n; try { n = JsonNode.Parse(file == "-" ? new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)).ReadToEnd() : File.ReadAllText(file)); } catch (JsonException e) { throw new UserError("BAD_JSON", $"{file}: line {e.LineNumber + 1}: {e.Message}"); }
    var ops = n as JsonArray ?? n?["ops"] as JsonArray ?? throw new UserError("BAD_OP", "expected an array of operations or {\"ops\": [...]}");
    return w.Edit(ops, dry || n is JsonObject o && o["dry_run"] is JsonValue v && v.TryGetValue(out bool d) && d, n is JsonObject q ? q["summary"]?.ToString() : null);
}
/// A file in the current folder, next to the program or above.
static string? Up(string name)
{
    foreach (var start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory }) for (var d = new DirectoryInfo(start); d is not null; d = d.Parent) if (Path.Combine(d.FullName, name) is var f && File.Exists(f)) return f;
    return null;
}
static string Setting(string? opt, string env, string key)
{
    if (opt is not null) return opt; if (Environment.GetEnvironmentVariable(env) is { Length: > 0 } e) return e; if (Up("w3kit.local.json") is not { } f) return "";
    try { return JsonNode.Parse(File.ReadAllText(f))?[key]?.GetValue<string>() ?? ""; } catch (JsonException x) { throw new UserError("BAD_JSON", $"{f}: {x.Message}"); }
}
/// Text for reading: a plain field is a line, a list record is one line.
void Print(JsonObject o, string pad)
{
    foreach (var (k, v) in o)
        if (v is JsonArray { Count: > 0 } a && a[0] is JsonObject) { Console.WriteLine($"{pad}{k}:"); foreach (var x in a) if (k == "matches") { Print(x!.AsObject(), pad + "  "); Console.WriteLine(); } else Console.WriteLine(pad + "  " + Row(x!.AsObject())); }
        else if (v is JsonArray { Count: > 0 } l && l[0] is JsonValue t && t.GetValueKind() == JsonValueKind.String) { Console.WriteLine($"{pad}{k}:"); foreach (var x in l) Console.WriteLine($"{pad}  {x}"); }
        else if (v is JsonObject c) { Console.WriteLine($"{pad}{k}:"); Print(c, pad + "  "); }
        else Console.WriteLine($"{pad}{k}: {(v is JsonArray { Count: 0 } ? "-" : Val(v))}");
}
string Val(JsonNode? v) => v is null ? "-" : v is JsonValue s && s.GetValueKind() == JsonValueKind.String ? s.GetValue<string>() : v.ToJsonString(line);
string Row(JsonObject o) => o.ContainsKey("field") ? $"{(o["changed"] is null ? " " : "*")}{o["field"]} {o["label"]} = {Val(o["value"])}" : string.Join("  ", o.Select((p, i) => i == 0 ? Val(p.Value) : $"{p.Key}={Val(p.Value)}"));

partial class Program
{
    public static JsonObject ErrorJson(Exception e)
    {
        var u = e as UserError; var o = new JsonObject { ["code"] = u?.Code ?? "IO" }; if (u?.Op is { } n) o["op"] = n;
        o["message"] = e.Message; o["suggest"] = new JsonArray((u?.Suggest ?? []).Select(s => (JsonNode)s).ToArray()); return new() { ["ok"] = false, ["error"] = o };
    }
}
