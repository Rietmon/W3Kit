using System.Text.Json.Nodes;
using W3Kit.Commands;
using W3Kit.Formats;
using W3Kit.Project;

namespace W3Kit.Tests;

/// <summary>Карта с нуля на каждом тайлсете: проверка чистая, клифф с рампой проходим, подсказки новой способности свои.</summary>
static class NewTests
{
    public static int Run(string game, string pjass)
    {
        int fail = 0; var root = Path.Combine(Path.GetTempPath(), "w3kit-new-test-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(root); (string, int)[] size = [("64x64", 2), ("32x32", 1), ("96x64", 4), ("128x128", 12)]; int i = 0;
        void Check(bool c, string what) { if (!c) throw new Exception(what); }
        try
        {
            foreach (var t in "ABCFIJKLNOQVWXYZ")
            {
                var (s, n) = size[i++ % size.Length]; var dir = Path.Combine(root, t.ToString()); string step = "создание";
                try
                {
                    using var w = new Workspace(game, dir, pjass); w.New(dir, "Тест", s, t.ToString(), n); var c = w.Check(true, 50, 0); Check(c["issues"]!.AsArray().Count == 0, c.ToJsonString()); step = "рельеф"; var p = MapProject.Open(dir);
                    JsonObject E(string ops) => w.Edit(JsonNode.Parse(ops)!.AsArray(), false, null);
                    JsonArray Way() => w.Terrain(null, null, [0, 0, 0, -1100]) is var r && r["reachable"]!.GetValue<bool>() ? new(1) : [];
                    E("""[{"op":"unit.add","type":"hfoo","owner":0,"at":[0,0]},{"op":"terrain.cliff","rect":[-600,-600,600,600],"level":3}]"""); Check(Way().Count == 0, "клифф без рампы проходим");
                    var z = p.Json("placed/units.json")!["units"]!.AsArray().First(u => u!["id"]!.ToString() == "hfoo")!["z"]!.GetValue<double>(); Check(Math.Abs(z - 128) < 1, $"юнит не поднялся: {z}");
                    foreach (var up in new[] { "north", "south", "east", "west" })
                    {
                        step = "рампа " + up; int k = up is "north" or "east" ? -1 : 1; var at = up is "north" or "south" ? $"0,{600 * k}" : $"{600 * k},0"; E($$"""[{"op":"terrain.ramp","at":[{{at}}],"up":"{{up}}","width":384}]"""); Check(Way().Count == 1, "по рампе не пройти");
                        var g = Terrain.Read(File.ReadAllBytes(p.At("terrain/war3map.w3e"))); Check(g.Corners.Count(q => q.Ramp) == 12 && g.Corners.Where(q => q.Ramp).All(q => q.CliffType < g.Cliffs.Length), "узор рампы"); using (var data = new W3Kit.Game.GameData(game)) { var rel = new W3Kit.Render.Relief(g, data); Check(rel.Ramps == 2 && rel.Missing.Count == 0, $"рампа в рендере: боков {rel.Ramps}, нет моделей {string.Join(", ", rel.Missing)}"); } w.Undo(false);
                    }
                    step = "вода"; E("""[{"op":"terrain.water","path":[[-9000,-900],[9000,-900]],"width":700,"depth":"deep"}]""".Replace("9000", "2000")); Check(p.Json("info.json") is not null, "info");
                    if (n > 1)
                    {
                        step = "команды"; string all = string.Join(",", Enumerable.Range(0, n - 1)); E($$"""[{"op":"player.set","slot":{{n - 1}},"controller":"computer"},{"op":"force.set","forces":[{"name":"Люди","players":[{{all}}]},{"name":"Враги","players":[{{n - 1}}]}]}]""");
                        var j = File.ReadAllText(p.At("script/war3map.j")); Check(j.Contains($"SetPlayerController( Player({n - 1}), MAP_CONTROL_COMPUTER )") && j.Contains($"SetPlayerTeam( Player({n - 1}), 1 )") && j.Contains("call InitCustomTeams(  )") && !j.Contains("SetPlayerSlotAvailable"), "команды в скрипте");
                        try { E("""[{"op":"force.set","forces":[{"name":"Одни","players":[0]}]}]"""); Check(false, "игрок без команды прошёл"); } catch (UserError) { }
                    }
                    step = "способность"; E("""[{"op":"object.create","kind":"ability","base":"AHhb","id":"A000","set":{"anam":"Моя способность"}}]"""); var o = File.ReadAllText(p.At("objects/abilities.json")); Check(o.Contains("<A000,DataA1>") && !o.Contains("<AHhb,") && o.Contains("Моя способность, ["), "подсказки остались от основы");
                    step = "сборка"; var b = w.Build(null)["path"]!.GetValue<string>(); using var w2 = new Workspace(game, dir + "2", pjass); w2.Import(b, dir + "2"); Check(!w2.Check(true, 50, 0)["issues"]!.AsArray().Any(q => q!["severity"]!.ToString() == "error"), "ошибки после сборки");
                }
                catch (Exception e) { fail++; Console.WriteLine($"  {t} {s} [{step}] {e.GetType().Name}: {e.Message}\n{e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("W3Kit"))}"); }
            }
        }
        finally { Directory.Delete(root, true); }
        Console.WriteLine($"новых карт {i}, ошибок {fail}"); return fail;
    }
}
