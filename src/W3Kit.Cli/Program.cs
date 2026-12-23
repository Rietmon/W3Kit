using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using W3Kit;
using W3Kit.Commands;

const string Usage = """
w3kit - карты Warcraft III 1.27b без запуска игры

  w3kit import <карта.w3x> <папка>   разложить карту в папку проекта (исходник не меняется)
  w3kit new <папка> [--size 64x64] [--tileset L] [--players 2] [--name имя]   пустая карта с нуля
  w3kit terrain [--rect л,н,п,в] [--step N] [--path x,y,x,y]   рельеф текстом, есть ли проход
  w3kit status                       сводка по карте и что изменено
  w3kit build [-o файл.w3x]          собрать карту, по умолчанию в build/
  w3kit find [текст]                 поиск внутри карты
      --in раздел,раздел             objects units doodads regions cameras sounds triggers functions strings files
      --near x,y,радиус              что стоит рядом с точкой
  w3kit show <что>                   объект по коду, #номер на карте, регион, триггер, функция, TRIGSTR_n
  w3kit edit <ops.json | ->          правка пачкой: всё или ничего; --dry-run только показать
  w3kit check                        ошибки, появившиеся после импорта; --all вся карта
  w3kit render map                   схема сверху с координатами, png
      --rect л,н,п,в | --at x,y | --n номер   что в кадре; --size точек; --layers units,doodads,regions,grid,labels,pathing
      --diff N                       что изменилось после правки N, 0 - с импорта
  w3kit render scene                 вид из игры, jpg; --view game|over|top --camera имя --distance N --pitch N --yaw N
  w3kit render object <код>          карточка: модель, иконка, подсказка
  w3kit undo | redo | log            откат, возврат, журнал правок
  w3kit help [тема]                  edit objects placement terrain triggers assets cinema settings render
  w3kit mcp                          сервер MCP для агента (stdin, stdout)
  w3kit data find <текст>            поиск по игре; --kind unit|item|ability|buff|upgrade|destructable|doodad|native|field
  w3kit data show <код>              карточка объекта игры или натив

Общее: -p <папка проекта>  --game <папка игры>  --json  --all (и пустые поля)  --limit N  --offset N
Сборка с новыми ошибками: build --force.
Папка игры: --game, иначе W3KIT_GAME, иначе w3kit.local.json {"game": "..."} в текущей папке, у программы или выше.
pjass: W3KIT_PJASS, иначе "pjass" в w3kit.local.json, иначе tools/pjass/pjass.exe выше программы.
""";
Console.OutputEncoding = new UTF8Encoding(false);
var pos = new List<string>(); var opt = new Dictionary<string, string>(); bool json = args.Contains("--json");
var line = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
try
{
    // --at=-600,0 то же, что --at -600,0.
    args = args.SelectMany(x => x.StartsWith("--") && x.IndexOf('=') is > 0 and var k ? new[] { x[..k], x[(k + 1)..] } : [x]).ToArray();
    for (int i = 0; i < args.Length; i++)
    {
        var a = args[i]; if (a is "-p") a = "--project"; if (a is "-o") a = "--output"; if (a is "-h" or "--help") { Console.WriteLine(Usage); return 0; }
        if (a is "--json" or "--all" or "--dry-run" or "--force") opt[a] = "";
        else if (a is "--project" or "--output" or "--in" or "--near" or "--kind" or "--limit" or "--offset" or "--game" or "--tileset" or "--players" or "--name" or "--rect" or "--step" or "--path" or "--at" or "--n" or "--size" or "--layers" or "--diff" or "--view" or "--camera" or "--distance" or "--pitch" or "--yaw") opt[a] = i + 1 < args.Length ? args[++i] : throw new UserError("BAD_ARGS", $"после {a} нужно значение");
        else if (a.StartsWith("--")) throw new UserError("BAD_ARGS", $"неизвестный ключ {a}", "w3kit --help");
        else pos.Add(a);
    }
    if (pos.Count == 0) { Console.WriteLine(Usage); return 0; }
    if (pos[0] == "help") { Console.WriteLine(pos.Count == 1 ? Usage + "\n" : Help.Get(pos[1])); return 0; }
    int Num(string k, int d) => !opt.TryGetValue(k, out var v) ? d : int.TryParse(v, out int n) && n >= 0 ? n : throw new UserError("BAD_ARGS", $"{k}: нужно целое число от 0");
    double[]? Four(string k) => !opt.TryGetValue(k, out var v) ? null : v.Split(',').Select(x => double.TryParse(x, CultureInfo.InvariantCulture, out var d) ? d : double.NaN).ToArray() is { Length: 4 } q && q.All(double.IsFinite) ? q : throw new UserError("BAD_ARGS", $"{k}: нужно четыре числа через запятую");
    double? Real(string k) => !opt.TryGetValue(k, out var v) ? null : double.TryParse(v, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : throw new UserError("BAD_ARGS", $"{k}: нужно число"); int? Whole(string k) => opt.ContainsKey(k) ? Num(k, 0) : null;
    Shot Shot() => new() { Rect = Four("--rect"), At = opt.TryGetValue("--at", out var p) ? Near(p + ",0")![..2].Select(x => (double)x).ToArray() : null, N = Whole("--n"), Camera = opt.GetValueOrDefault("--camera"), View = opt.GetValueOrDefault("--view"), Output = opt.GetValueOrDefault("--output"), Distance = Real("--distance"), Pitch = Real("--pitch"), Yaw = Real("--yaw"), Layers = opt.TryGetValue("--layers", out var l) ? l.Split(',', StringSplitOptions.RemoveEmptyEntries) : null, Size = Whole("--size"), Diff = Whole("--diff"), Limit = Num("--limit", 60) };
    string Arg(int i, string what) => pos.Count > i ? pos[i] : throw new UserError("BAD_ARGS", $"не хватает аргумента: {what}", "w3kit --help");
    string game = Setting(opt.GetValueOrDefault("--game"), "W3KIT_GAME", "game"), pjass = Setting(null, "W3KIT_PJASS", "pjass") is { Length: > 0 } pj ? pj : Up(Path.Combine("tools", "pjass", "pjass.exe")) ?? "";
    if (pos[0] == "mcp") return W3Kit.Cli.Mcp.Run(game, pjass);
    using var w = new Workspace(game, opt.GetValueOrDefault("--project", "."), pjass);
    int limit = Num("--limit", 30), offset = Num("--offset", 0); bool all = opt.ContainsKey("--all");
    var r = pos[0] switch
    {
        "import" => w.Import(Arg(1, "карта"), Arg(2, "папка проекта")),
        "new" => w.New(Arg(1, "папка проекта"), opt.GetValueOrDefault("--name"), opt.GetValueOrDefault("--size", "64x64"), opt.GetValueOrDefault("--tileset", "L"), Num("--players", 2)),
        "terrain" => w.Terrain(Four("--rect"), opt.ContainsKey("--step") ? Num("--step", 1) : null, Four("--path")),
        "render" => Arg(1, "map, scene или object") switch { "map" => w.RenderMap(Shot()), "scene" => w.RenderScene(Shot()), "object" => w.RenderObject(Arg(2, "код объекта"), opt.GetValueOrDefault("--output")), var x => throw new UserError("BAD_ARGS", $"нет вида {x}", "map", "scene", "object") },
        "status" => w.Status(),
        "build" => w.Build(opt.GetValueOrDefault("--output"), opt.ContainsKey("--force")),
        "edit" => EditFrom(w, Arg(1, "файл с операциями"), opt.ContainsKey("--dry-run")),
        "check" => w.Check(all, limit, offset),
        "undo" => w.Undo(false), "redo" => w.Undo(true), "log" => w.Log(limit),
        "find" => w.Find(pos.ElementAtOrDefault(1), opt.GetValueOrDefault("--in", "").Split(',', StringSplitOptions.RemoveEmptyEntries), Near(opt.GetValueOrDefault("--near")), limit, offset),
        "show" => w.Show(Arg(1, "что показать"), all),
        "data" => Arg(1, "find или show") switch { "find" => w.DataFind(Arg(2, "текст"), opt.GetValueOrDefault("--kind"), limit, offset), "show" => w.DataShow(Arg(2, "код"), all), var x => throw new UserError("BAD_ARGS", $"нет команды data {x}", "find", "show") },
        var x => throw new UserError("BAD_ARGS", $"нет команды {x}", "import", "new", "terrain", "render", "status", "build", "find", "show", "data", "edit", "check", "undo", "redo", "log", "help", "mcp"),
    };
    if (json) Console.WriteLine(r.ToJsonString(line)); else Print(r, "");
    return 0;
}
catch (Exception e) when (e is UserError or IOException or UnauthorizedAccessException or InvalidDataException)
{
    var u = e as UserError;
    if (json) Console.WriteLine(ErrorJson(e).ToJsonString(line));
    else { Console.Error.WriteLine($"ошибка {u?.Code ?? "IO"}{(u?.Op is { } n ? $" в операции {n}" : "")}: {e.Message}"); if (u?.Suggest.Length > 0) Console.Error.WriteLine("  попробуй: " + string.Join(" | ", u.Suggest)); }
    return 1;
}

static float[]? Near(string? s)
{
    if (s is null) return null; var p = s.Split(','); var r = new float[3];
    if (p.Length != 3 || !p.Select((x, i) => float.TryParse(x, CultureInfo.InvariantCulture, out r[i])).All(x => x)) throw new UserError("BAD_ARGS", "--near: нужно x,y,радиус");
    return r;
}
static JsonObject EditFrom(Workspace w, string file, bool dry)
{
    JsonNode? n; try { n = JsonNode.Parse(file == "-" ? new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)).ReadToEnd() : File.ReadAllText(file)); } catch (JsonException e) { throw new UserError("BAD_JSON", $"{file}: строка {e.LineNumber + 1}: {e.Message}"); }
    var ops = n as JsonArray ?? n?["ops"] as JsonArray ?? throw new UserError("BAD_OP", "нужен массив операций или {\"ops\": [...]}");
    return w.Edit(ops, dry || n is JsonObject o && o["dry_run"] is JsonValue v && v.TryGetValue(out bool d) && d, n is JsonObject q ? q["summary"]?.ToString() : null);
}
/// Файл в текущей папке, рядом с программой или выше.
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
/// Текст для чтения: простое поле - строка, запись списка - одна строка.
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
