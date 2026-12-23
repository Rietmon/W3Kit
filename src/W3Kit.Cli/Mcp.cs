using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using W3Kit.Commands;
using W3Kit.Game;

namespace W3Kit.Cli;

/// <summary>Сервер MCP через stdin и stdout: одно сообщение JSON-RPC на строку. Логики здесь нет, только вызовы Workspace.</summary>
static class Mcp
{
    static readonly JsonSerializerOptions Line = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static readonly string[] Versions = ["2025-06-18", "2025-03-26", "2024-11-05"];

    const string ToolsJson = """
    [
     {"name":"map","description":"Карта Warcraft III 1.27b как проект в папке. new: пустая карта с нуля (project, size, tileset, players, name); import: разложить .w3x (map, project); status: сводка; build: собрать .w3x (output, force). Игра не запускается, исходная карта не меняется.",
      "inputSchema":{"type":"object","properties":{"action":{"enum":["new","import","status","build"]},"project":{"type":"string","description":"папка проекта, полный путь"},"map":{"type":"string"},"name":{"type":"string"},"size":{"type":"string","description":"ширина и высота в тайлах, кратные 32: 64x64"},"tileset":{"type":"string","description":"буква: L Лордерон, A Ясеневый лес, B Степи, W зима, N Нортренд, I Ледяная Корона, C Осквернённый лес, F осень, V деревня, Y город, Z руины, O Запределье"},"players":{"type":"integer"},"output":{"type":"string"},"force":{"type":"boolean","description":"собрать, даже если правки внесли ошибки"}},"required":["action","project"]}},
     {"name":"find","description":"Поиск внутри карты по тексту, разделам или рядом с точкой. show: одна запись целиком - код объекта, #номер юнита, имя региона, триггера или функции.",
      "inputSchema":{"type":"object","properties":{"project":{"type":"string"},"text":{"type":"string"},"show":{"type":"string"},"in":{"type":"array","items":{"enum":["objects","units","doodads","regions","cameras","sounds","triggers","functions","strings","files"]}},"near":{"type":"array","items":{"type":"number"},"minItems":3,"maxItems":3,"description":"x, y, радиус"},"all":{"type":"boolean","description":"для show: и пустые поля"},"limit":{"type":"integer"},"offset":{"type":"integer"}},"required":["project"]}},
     {"name":"data","description":"Данные самой игры 1.27b: юниты, предметы, способности, поля объектов (kind=field), функции JASS (kind=native). text - поиск, show - карточка по коду.",
      "inputSchema":{"type":"object","properties":{"text":{"type":"string"},"show":{"type":"string"},"kind":{"enum":["unit","item","ability","buff","upgrade","destructable","doodad","native","field"]},"all":{"type":"boolean"},"limit":{"type":"integer"},"offset":{"type":"integer"}}}},
     {"name":"edit","description":"Правка карты пачкой операций: всё или ничего, с проверкой скрипта и ссылок. Операции: object.create/set/reset/delete, unit.add/set/remove, doodad.*, region.*, terrain.raise/flatten/smooth/noise/cliff/ramp/water/tile, trigger.add/set/remove, variable.add, function.set/remove, map.set, player.set, string.set, constant.set. Параметры - в help.",
      "inputSchema":{"type":"object","properties":{"project":{"type":"string"},"ops":{"type":"array","items":{"type":"object","properties":{"op":{"type":"string"}},"required":["op"]}},"dry_run":{"type":"boolean"},"summary":{"type":"string"}},"required":["project","ops"]}},
     {"name":"terrain","description":"Рельеф карты текстом, север сверху: уровни клиффов, рампы, вода, деревья, старты. path: дойдёт ли юнит из точки в точку. Правится через edit, тема help - terrain.",
      "inputSchema":{"type":"object","properties":{"project":{"type":"string"},"rect":{"type":"array","items":{"type":"number"},"minItems":4,"maxItems":4,"description":"слева, снизу, справа, сверху"},"step":{"type":"integer","description":"тайлов на символ"},"path":{"type":"array","items":{"type":"number"},"minItems":4,"maxItems":4,"description":"x1, y1, x2, y2"}},"required":["project"]}},
     {"name":"check","description":"Проверка карты: скрипт (pjass), ссылки, файлы, расстановка, рельеф. По умолчанию только то, чего не было в исходной карте; all - всё.",
      "inputSchema":{"type":"object","properties":{"project":{"type":"string"},"all":{"type":"boolean"},"limit":{"type":"integer"},"offset":{"type":"integer"}},"required":["project"]}},
     {"name":"history","description":"Журнал правок: log, undo, redo.",
      "inputSchema":{"type":"object","properties":{"project":{"type":"string"},"action":{"enum":["log","undo","redo"]},"limit":{"type":"integer"}},"required":["project","action"]}},
     {"name":"help","description":"Параметры операций edit с примерами. Темы: edit, objects, placement, terrain, triggers, settings.",
      "inputSchema":{"type":"object","properties":{"topic":{"type":"string"}}}}
    ]
    """;

    public static int Run(string gameDir, string pjass)
    {
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)); using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
        GameData? game = null;
        while (input.ReadLine() is { } line)
        {
            if (line.Trim().Length == 0) continue; JsonNode? id = null; JsonObject? reply;
            try
            {
                var m = JsonNode.Parse(line) as JsonObject ?? throw new JsonException("нужен объект"); id = m["id"]?.DeepClone(); if (m["method"]?.GetValue<string>() is not { } method) continue; if (id is null) continue;
                var p = m["params"] as JsonObject ?? [];
                JsonNode? result = method switch
                {
                    "initialize" => new JsonObject { ["protocolVersion"] = p["protocolVersion"]?.GetValue<string>() is { } v && Versions.Contains(v) ? v : Versions[0], ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() }, ["serverInfo"] = new JsonObject { ["name"] = "w3kit", ["version"] = "0.4.0" }, ["instructions"] = "Редактор карт Warcraft III 1.27b. Порядок: map import, find и data, help по нужной теме, edit, check, map build." },
                    "ping" => new JsonObject(), "tools/list" => new JsonObject { ["tools"] = JsonNode.Parse(ToolsJson) },
                    "tools/call" => Call(p["name"]?.GetValue<string>() ?? "", p["arguments"] as JsonObject ?? []), _ => null,
                };
                reply = result is null ? Fail(id, -32601, $"нет метода {method}") : new() { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };
            }
            catch (JsonException e) { reply = Fail(id, -32700, e.Message); }
            catch (Exception e) when (e is InvalidOperationException or FormatException) { reply = Fail(id, -32602, "неверные параметры: " + e.Message); }
            output.WriteLine(reply.ToJsonString(Line));
        }
        game?.Dispose(); return 0;

        JsonObject Call(string name, JsonObject a)
        {
            string text; bool error = false;
            try { text = Tool(name, a); }
            catch (Exception e) when (e is UserError or IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or FormatException or JsonException) { text = Program.ErrorJson(e).ToJsonString(Line); error = true; }
            var r = new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }) }; if (error) r["isError"] = true; return r;
        }
        string Tool(string name, JsonObject a)
        {
            string? S(string k) => a[k]?.GetValue<string>(); int I(string k, int d) => a[k] is { } n ? Math.Max(0, n.GetValue<int>()) : d; bool B(string k) => a[k]?.GetValue<bool>() ?? false;
            string Need(string k) => S(k) is { Length: > 0 } v ? v : throw new UserError("MISSING", $"нужен параметр {k}");
            double[]? Four(string k) => a[k] is not { } n ? null : n is JsonArray { Count: 4 } q ? q.Select(x => x!.GetValue<double>()).ToArray() : throw new UserError("BAD_VALUE", $"{k}: нужны четыре числа");
            if (name == "help") return Help.Get(S("topic"));
            if (gameDir != "") game ??= new(gameDir); using var w = new Workspace(gameDir, name == "data" ? "." : Need("project"), pjass, game); int limit = I("limit", 30), offset = I("offset", 0);
            JsonObject r = name switch
            {
                "map" => Need("action") switch { "import" => w.Import(Need("map"), Need("project")), "new" => w.New(Need("project"), S("name"), S("size") ?? "64x64", S("tileset") ?? "L", I("players", 2)), "status" => w.Status(), "build" => w.Build(S("output"), B("force")), var x => throw new UserError("BAD_ARGS", $"нет действия {x}", "new", "import", "status", "build") },
                "terrain" => w.Terrain(Four("rect"), a["step"]?.GetValue<int>(), Four("path")),
                "find" => S("show") is { } s ? w.Show(s, B("all")) : w.Find(S("text"), a["in"]?.AsArray().Select(x => x!.GetValue<string>()).ToArray() ?? [], a["near"]?.AsArray().Select(x => x!.GetValue<float>()).ToArray() is { } q ? q.Length == 3 ? q : throw new UserError("BAD_VALUE", "near: нужно [x, y, радиус]") : null, limit, offset),
                "data" => S("show") is { } s ? w.DataShow(s, B("all")) : w.DataFind(Need("text"), S("kind"), limit, offset),
                "edit" => w.Edit(a["ops"]?.AsArray() ?? throw new UserError("MISSING", "нужен параметр ops"), B("dry_run"), S("summary")),
                "check" => w.Check(B("all"), limit, offset),
                "history" => Need("action") switch { "log" => w.Log(limit), "undo" => w.Undo(false), "redo" => w.Undo(true), var x => throw new UserError("BAD_ARGS", $"нет действия {x}", "log", "undo", "redo") },
                _ => throw new UserError("UNKNOWN_TOOL", $"нет инструмента {name}"),
            };
            return r.ToJsonString(Line);
        }
    }
    static JsonObject Fail(JsonNode? id, int code, string message) => new() { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } };
}
