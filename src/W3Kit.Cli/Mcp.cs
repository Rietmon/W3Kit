using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using W3Kit.Commands;
using W3Kit.Game;

namespace W3Kit.Cli;

/// <summary>MCP server over stdin and stdout: one JSON-RPC message per line. No logic here, only calls to Workspace.</summary>
static class Mcp
{
    static readonly JsonSerializerOptions Line = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static readonly string[] Versions = ["2025-06-18", "2025-03-26", "2024-11-05"];

    const string ToolsJson = """
    [
     {"name":"map","description":"A Warcraft III 1.27b map as a project folder. new: an empty map from scratch (project, size, tileset, players, name); import: unpack a .w3x (map, project); status: summary; build: assemble the .w3x (output, force). The game is never launched, the source map is never changed.",
      "inputSchema":{"type":"object","properties":{"action":{"enum":["new","import","status","build"]},"project":{"type":"string","description":"project folder, full path"},"map":{"type":"string"},"name":{"type":"string"},"size":{"type":"string","description":"width and height in tiles, multiples of 32: 64x64"},"tileset":{"type":"string","description":"letter: L Lordaeron, A Ashenvale, B Barrens, W winter, N Northrend, I Icecrown, C Felwood, F fall, V village, Y city, Z ruins, O Outland"},"players":{"type":"integer"},"output":{"type":"string"},"force":{"type":"boolean","description":"build even if the edits introduced errors"}},"required":["action","project"]}},
     {"name":"find","description":"Search inside the map by text, by section or near a point. show: one full record - object id, unit #number, region, trigger or function name.",
      "inputSchema":{"type":"object","properties":{"project":{"type":"string"},"text":{"type":"string"},"show":{"type":"string"},"in":{"type":"array","items":{"enum":["objects","units","doodads","regions","cameras","sounds","triggers","functions","strings","files"]}},"near":{"type":"array","items":{"type":"number"},"minItems":3,"maxItems":3,"description":"x, y, radius"},"all":{"type":"boolean","description":"for show: include empty fields"},"limit":{"type":"integer"},"offset":{"type":"integer"}},"required":["project"]}},
     {"name":"data","description":"Data of the 1.27b game itself: units, items, abilities, object fields (kind=field), JASS functions (kind=native). text searches, show prints a card by id.",
      "inputSchema":{"type":"object","properties":{"text":{"type":"string"},"show":{"type":"string"},"kind":{"enum":["unit","item","ability","buff","upgrade","destructable","doodad","native","field"]},"all":{"type":"boolean"},"limit":{"type":"integer"},"offset":{"type":"integer"}}}},
     {"name":"edit","description":"Edit the map with a batch of operations: all or nothing, with script and reference checks. Operations: object.create/set/reset/delete, unit.add/set/remove, doodad.*, region.*, terrain.raise/flatten/smooth/noise/cliff/ramp/water/tile, asset.add/remove (custom models, textures, sound), icon.add, sound.add/remove, camera.add/set/remove, cinematic.add (a cutscene from shots), trigger.add/set/remove, variable.add, function.set/remove, map.set, player.set, force.set, string.set, constant.set. Parameters are in help.",
      "inputSchema":{"type":"object","properties":{"project":{"type":"string"},"ops":{"type":"array","items":{"type":"object","properties":{"op":{"type":"string"}},"required":["op"]}},"dry_run":{"type":"boolean"},"summary":{"type":"string"}},"required":["project","ops"]}},
     {"name":"terrain","description":"Map terrain as text, north is up: cliff levels, ramps, water, trees, start locations. path: can a unit walk from one point to another. Edited with edit, see help topic terrain.",
      "inputSchema":{"type":"object","properties":{"project":{"type":"string"},"rect":{"type":"array","items":{"type":"number"},"minItems":4,"maxItems":4,"description":"left, bottom, right, top"},"step":{"type":"integer","description":"tiles per character"},"path":{"type":"array","items":{"type":"number"},"minItems":4,"maxItems":4,"description":"x1, y1, x2, y2"}},"required":["project"]}},
     {"name":"render","description":"A picture of the map without launching the game. map: top-down scheme with a coordinate grid, fast; diff shows what changed after edit N. scene: the in-game look with models, ramps and water; view game at a point, over the whole map, top straight down. object: an object card by id with model, icon and tooltip. The reply lists object numbers and their place in the frame.",
      "inputSchema":{"type":"object","properties":{"project":{"type":"string"},"what":{"enum":["map","scene","object"]},"id":{"type":"string","description":"object id for object"},"rect":{"type":"array","items":{"type":"number"},"minItems":4,"maxItems":4,"description":"left, bottom, right, top"},"at":{"type":"array","items":{"type":"number"},"minItems":2,"maxItems":2},"n":{"type":"integer","description":"instead of at: number of a unit or doodad"},"view":{"enum":["game","over","top"]},"camera":{"type":"string","description":"a camera from the map"},"distance":{"type":"number","description":"in game 1650"},"pitch":{"type":"number","description":"tilt, in game 56"},"yaw":{"type":"number","description":"view direction, 90 is north"},"layers":{"type":"array","items":{"enum":["units","doodads","regions","grid","labels","pathing"]}},"size":{"type":"integer"},"diff":{"type":"integer"},"limit":{"type":"integer"}},"required":["project","what"]}},
     {"name":"check","description":"Map check: script (pjass), references, files, placement, terrain. By default only problems the source map did not have; all shows everything.",
      "inputSchema":{"type":"object","properties":{"project":{"type":"string"},"all":{"type":"boolean"},"limit":{"type":"integer"},"offset":{"type":"integer"}},"required":["project"]}},
     {"name":"history","description":"Edit history: log, undo, redo.",
      "inputSchema":{"type":"object","properties":{"project":{"type":"string"},"action":{"enum":["log","undo","redo"]},"limit":{"type":"integer"}},"required":["project","action"]}},
     {"name":"help","description":"Parameters of edit operations with examples. Topics: edit, objects, placement, terrain, triggers, assets, cinema, settings, render.",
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
                var m = JsonNode.Parse(line) as JsonObject ?? throw new JsonException("an object is required"); id = m["id"]?.DeepClone(); if (m["method"]?.GetValue<string>() is not { } method) continue; if (id is null) continue;
                var p = m["params"] as JsonObject ?? [];
                JsonNode? result = method switch
                {
                    "initialize" => new JsonObject { ["protocolVersion"] = p["protocolVersion"]?.GetValue<string>() is { } v && Versions.Contains(v) ? v : Versions[0], ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() }, ["serverInfo"] = new JsonObject { ["name"] = "w3kit", ["version"] = "0.6.0" }, ["instructions"] = "Warcraft III 1.27b map editor. Order: map import, find and data, help on the topic you need, edit, check, render, map build. After placement and terrain edits look at the result with render." },
                    "ping" => new JsonObject(), "tools/list" => new JsonObject { ["tools"] = JsonNode.Parse(ToolsJson) },
                    "tools/call" => Call(p["name"]?.GetValue<string>() ?? "", p["arguments"] as JsonObject ?? []), _ => null,
                };
                reply = result is null ? Fail(id, -32601, $"no method {method}") : new() { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };
            }
            catch (JsonException e) { reply = Fail(id, -32700, e.Message); }
            catch (Exception e) when (e is InvalidOperationException or FormatException) { reply = Fail(id, -32602, "invalid parameters: " + e.Message); }
            output.WriteLine(reply.ToJsonString(Line));
        }
        game?.Dispose(); return 0;

        JsonObject Call(string name, JsonObject a)
        {
            string text; bool error = false; JsonObject? picture = null;
            try { text = Tool(name, a, ref picture); }
            catch (Exception e) when (e is UserError or IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or FormatException or JsonException) { text = Program.ErrorJson(e).ToJsonString(Line); error = true; }
            var r = new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }) }; if (picture is not null) r["content"]!.AsArray().Add((JsonNode)picture); if (error) r["isError"] = true; return r;
        }
        string Tool(string name, JsonObject a, ref JsonObject? picture)
        {
            string? S(string k) => a[k]?.GetValue<string>(); int I(string k, int d) => a[k] is { } n ? Math.Max(0, n.GetValue<int>()) : d; bool B(string k) => a[k]?.GetValue<bool>() ?? false;
            string Need(string k) => S(k) is { Length: > 0 } v ? v : throw new UserError("MISSING", $"missing parameter {k}");
            double[]? Four(string k) => a[k] is not { } n ? null : n is JsonArray { Count: 4 } q ? q.Select(x => x!.GetValue<double>()).ToArray() : throw new UserError("BAD_VALUE", $"{k}: four numbers required");
            double? D(string k) => a[k]?.GetValue<double>(); int? W(string k) => a[k]?.GetValue<int>();
            Shot Shot() => new() { Rect = Four("rect"), At = a["at"] is not { } p ? null : p is JsonArray { Count: 2 } q ? q.Select(x => x!.GetValue<double>()).ToArray() : throw new UserError("BAD_VALUE", "at: two numbers required"), N = W("n"), Camera = S("camera"), View = S("view"), Distance = D("distance"), Pitch = D("pitch"), Yaw = D("yaw"), Layers = a["layers"]?.AsArray().Select(x => x!.GetValue<string>()).ToArray(), Size = W("size"), Diff = W("diff"), Limit = I("limit", 60) };
            if (name == "help") return Help.Get(S("topic"));
            if (gameDir != "") game ??= new(gameDir); using var w = new Workspace(gameDir, name == "data" ? "." : Need("project"), pjass, game); int limit = I("limit", 30), offset = I("offset", 0);
            JsonObject r = name switch
            {
                "map" => Need("action") switch { "import" => w.Import(Need("map"), Need("project")), "new" => w.New(Need("project"), S("name"), S("size") ?? "64x64", S("tileset") ?? "L", I("players", 2)), "status" => w.Status(), "build" => w.Build(S("output"), B("force")), var x => throw new UserError("BAD_ARGS", $"no action {x}", "new", "import", "status", "build") },
                "terrain" => w.Terrain(Four("rect"), a["step"]?.GetValue<int>(), Four("path")),
                "render" => Need("what") switch { "map" => w.RenderMap(Shot()), "scene" => w.RenderScene(Shot()), "object" => w.RenderObject(Need("id"), null), var x => throw new UserError("BAD_ARGS", $"unknown kind {x}", "map", "scene", "object") },
                "find" => S("show") is { } s ? w.Show(s, B("all")) : w.Find(S("text"), a["in"]?.AsArray().Select(x => x!.GetValue<string>()).ToArray() ?? [], a["near"]?.AsArray().Select(x => x!.GetValue<float>()).ToArray() is { } q ? q.Length == 3 ? q : throw new UserError("BAD_VALUE", "near: expected [x, y, radius]") : null, limit, offset),
                "data" => S("show") is { } s ? w.DataShow(s, B("all")) : w.DataFind(Need("text"), S("kind"), limit, offset),
                "edit" => w.Edit(a["ops"]?.AsArray() ?? throw new UserError("MISSING", "missing parameter ops"), B("dry_run"), S("summary")),
                "check" => w.Check(B("all"), limit, offset),
                "history" => Need("action") switch { "log" => w.Log(limit), "undo" => w.Undo(false), "redo" => w.Undo(true), var x => throw new UserError("BAD_ARGS", $"no action {x}", "log", "undo", "redo") },
                _ => throw new UserError("UNKNOWN_TOOL", $"no tool {name}"),
            };
            if (name == "render") { var f = r["path"]!.GetValue<string>(); picture = new() { ["type"] = "image", ["data"] = Convert.ToBase64String(File.ReadAllBytes(f)), ["mimeType"] = f.EndsWith(".jpg") ? "image/jpeg" : "image/png" }; }
            return r.ToJsonString(Line);
        }
    }
    static JsonObject Fail(JsonNode? id, int code, string message) => new() { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } };
}
