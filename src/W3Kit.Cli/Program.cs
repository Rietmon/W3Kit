using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using W3Kit;
using W3Kit.Commands;

const string Help = """
w3kit - карты Warcraft III 1.27b без запуска игры

  w3kit import <карта.w3x> <папка>   разложить карту в папку проекта (исходник не меняется)
  w3kit status                       сводка по карте и что изменено
  w3kit build [-o файл.w3x]          собрать карту, по умолчанию в build/
  w3kit find [текст]                 поиск внутри карты
      --in раздел,раздел             objects units doodads regions cameras sounds triggers functions strings files
      --near x,y,радиус              что стоит рядом с точкой
  w3kit show <что>                   объект по коду, #номер на карте, регион, триггер, функция, TRIGSTR_n
  w3kit data find <текст>            поиск по игре; --kind unit|item|ability|buff|upgrade|destructable|doodad|native|field
  w3kit data show <код>              карточка объекта игры или натив

Общее: -p <папка проекта>  --game <папка игры>  --json  --all (и пустые поля)  --limit N  --offset N
Папка игры: --game, иначе W3KIT_GAME, иначе w3kit.local.json {"game": "..."} в текущей папке или выше.
""";
Console.OutputEncoding = new UTF8Encoding(false);
var pos = new List<string>(); var opt = new Dictionary<string, string>(); bool json = args.Contains("--json");
var line = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
try
{
    for (int i = 0; i < args.Length; i++)
    {
        var a = args[i]; if (a is "-p") a = "--project"; if (a is "-o") a = "--output"; if (a is "-h" or "--help") { Console.WriteLine(Help); return 0; }
        if (a is "--json" or "--all") opt[a] = "";
        else if (a is "--project" or "--output" or "--in" or "--near" or "--kind" or "--limit" or "--offset" or "--game") opt[a] = i + 1 < args.Length ? args[++i] : throw new UserError("BAD_ARGS", $"после {a} нужно значение");
        else if (a.StartsWith("--")) throw new UserError("BAD_ARGS", $"неизвестный ключ {a}", "w3kit --help");
        else pos.Add(a);
    }
    if (pos.Count == 0 || pos[0] == "help") { Console.WriteLine(Help); return 0; }
    int Num(string k, int d) => !opt.TryGetValue(k, out var v) ? d : int.TryParse(v, out int n) && n >= 0 ? n : throw new UserError("BAD_ARGS", $"{k}: нужно целое число от 0");
    string Arg(int i, string what) => pos.Count > i ? pos[i] : throw new UserError("BAD_ARGS", $"не хватает аргумента: {what}", "w3kit --help");
    using var w = new Workspace(GameDir(opt.GetValueOrDefault("--game")), opt.GetValueOrDefault("--project", "."));
    int limit = Num("--limit", 30), offset = Num("--offset", 0); bool all = opt.ContainsKey("--all");
    var r = pos[0] switch
    {
        "import" => w.Import(Arg(1, "карта"), Arg(2, "папка проекта")),
        "status" => w.Status(),
        "build" => w.Build(opt.GetValueOrDefault("--output")),
        "find" => w.Find(pos.ElementAtOrDefault(1), opt.GetValueOrDefault("--in", "").Split(',', StringSplitOptions.RemoveEmptyEntries), Near(opt.GetValueOrDefault("--near")), limit, offset),
        "show" => w.Show(Arg(1, "что показать"), all),
        "data" => Arg(1, "find или show") switch { "find" => w.DataFind(Arg(2, "текст"), opt.GetValueOrDefault("--kind"), limit, offset), "show" => w.DataShow(Arg(2, "код"), all), var x => throw new UserError("BAD_ARGS", $"нет команды data {x}", "find", "show") },
        var x => throw new UserError("BAD_ARGS", $"нет команды {x}", "import", "status", "build", "find", "show", "data"),
    };
    if (json) Console.WriteLine(r.ToJsonString(line)); else Print(r, "");
    return 0;
}
catch (Exception e) when (e is UserError or IOException or UnauthorizedAccessException or InvalidDataException)
{
    var u = e as UserError;
    if (json) Console.WriteLine(new JsonObject { ["ok"] = false, ["error"] = new JsonObject { ["code"] = u?.Code ?? "IO", ["message"] = e.Message, ["suggest"] = new JsonArray((u?.Suggest ?? []).Select(s => (JsonNode)s).ToArray()) } }.ToJsonString(line));
    else { Console.Error.WriteLine($"ошибка {u?.Code ?? "IO"}: {e.Message}"); if (u?.Suggest.Length > 0) Console.Error.WriteLine("  попробуй: " + string.Join(" | ", u.Suggest)); }
    return 1;
}

static float[]? Near(string? s)
{
    if (s is null) return null; var p = s.Split(','); var r = new float[3];
    if (p.Length != 3 || !p.Select((x, i) => float.TryParse(x, CultureInfo.InvariantCulture, out r[i])).All(x => x)) throw new UserError("BAD_ARGS", "--near: нужно x,y,радиус");
    return r;
}
static string GameDir(string? opt)
{
    if (opt is not null) return opt; if (Environment.GetEnvironmentVariable("W3KIT_GAME") is { Length: > 0 } e) return e;
    for (var d = new DirectoryInfo(Environment.CurrentDirectory); d is not null; d = d.Parent)
        if (Path.Combine(d.FullName, "w3kit.local.json") is var f && File.Exists(f))
            try { return JsonNode.Parse(File.ReadAllText(f))?["game"]?.GetValue<string>() ?? ""; } catch (JsonException x) { throw new UserError("BAD_JSON", $"{f}: {x.Message}"); }
    return "";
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
