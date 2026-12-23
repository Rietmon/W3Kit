using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using W3Kit.Commands;
using W3Kit.Edit;
using W3Kit.Formats;
using W3Kit.Project;

namespace W3Kit.Tests;

/// <summary>Одна и та же пачка правок на каждой карте: применить, собрать, перечитать, откатить.</summary>
static class EditTests
{
    const string Trigger = "function Trig_W3kitTest_Actions takes nothing returns nothing\n    call DisplayTextToForce(GetPlayersAll(), \"w3kit\")\nendfunction\nfunction InitTrig_W3kitTest takes nothing returns nothing\n    set gg_trg_W3kitTest = CreateTrigger()\n    call TriggerRegisterTimerEvent(gg_trg_W3kitTest, 1.0, false)\n    call TriggerAddAction(gg_trg_W3kitTest, function Trig_W3kitTest_Actions)\nendfunction";

    public static int Run(string game, string pjass, List<string> maps)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew(); int ok = 0, moved = 0, removed = 0, replaced = 0; var refused = new ConcurrentBag<string>(); var fails = new ConcurrentBag<string>();
        var root = Path.Combine(Path.GetTempPath(), "w3kit-test-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(root);
        void Check(bool c, string what) { if (!c) throw new Exception(what); }
        try
        {
            Parallel.ForEach(maps.Select((f, i) => (f, i)), new ParallelOptions { MaxDegreeOfParallelism = 6 }, m =>
            {
                var dir = Path.Combine(root, m.i.ToString()); var n = Path.GetFileName(m.f); bool stock = !m.f.Contains("Download"); string step = "импорт";
                JsonObject E(Workspace w, params JsonObject[] ops) => w.Edit(new JsonArray(ops.Select(o => (JsonNode)o).ToArray()), false, null);
                try
                {
                    using var w = new Workspace(game, dir, pjass); w.Import(m.f, dir); var p = MapProject.Open(dir); if (p.Json("info.json") is not { } info) return;
                    var pl = info["players"]![0]!; double x = pl["x"]!.GetValue<double>(), y = pl["y"]!.GetValue<double>(); var before = Snapshot(dir); step = "добавление";
                    var r = E(w, new() { ["op"] = "object.create", ["kind"] = "unit", ["base"] = "Hpal", ["set"] = new JsonObject { ["unam"] = "Тест", ["uhpm"] = 777 } }, new() { ["op"] = "unit.add", ["type"] = "hfoo", ["owner"] = 0, ["at"] = new JsonArray(x + 1.3, y), ["hp"] = 50 },
                        new() { ["op"] = "region.add", ["name"] = "w3kit test", ["rect"] = new JsonArray(x, y, x + 64, y + 64) }, new() { ["op"] = "variable.add", ["name"] = "W3kitTest", ["type"] = "integer", ["value"] = 5 }, new() { ["op"] = "trigger.add", ["name"] = "W3kitTest", ["text"] = Trigger });
                    Check(r["rev"]!.GetValue<int>() == 1, "нет ревизии"); var h = r["created"]!["unit"]![1]!.GetValue<string>()[1..];
                    step = "перемещение"; E(w, new() { ["op"] = "unit.set", ["n"] = int.Parse(h), ["at"] = new JsonArray(x + 32, y + 32), ["owner"] = 1 }, new() { ["op"] = "region.set", ["name"] = "w3kit test", ["rect"] = new JsonArray(x, y, x + 96, y + 96) });
                    var unit = p.Json("placed/units.json")?["units"]!.AsArray().FirstOrDefault(u => u!["n"]!.ToString() != h && u["id"]!.GetValue<string>() is var i && i != "sloc" && u["drops"] is null && !i.StartsWith("YY") && i != "uDNR" && i != "bDNR" && i != "iDNR");
                    if (unit is not null)
                        try
                        {
                            var k = unit["n"]!.GetValue<int>(); step = "свой юнит: сдвиг"; E(w, new JsonObject { ["op"] = "unit.set", ["n"] = k, ["at"] = new JsonArray(x, y - 32) }); Interlocked.Increment(ref moved);
                            step = "свой юнит: удаление"; E(w, new JsonObject { ["op"] = "unit.remove", ["n"] = k }); Interlocked.Increment(ref removed);
                        }
                        catch (UserError e) when (e.Code is "UNSUPPORTED" or "NOT_IN_SCRIPT" or "CHECK_FAILED") { refused.Add($"{step}: {e.Code}"); }
                    step = "замена триггера"; if (p.Json(MapFiles.Tree)?["triggers"]!.AsArray().FirstOrDefault(t => t!["comment"] is null && t["enabled"] is null && t["customText"] is null) is { } tr)
                        try { var name = tr["name"]!.GetValue<string>(); var j = System.Text.RegularExpressions.Regex.Replace(name, "[^A-Za-z0-9_]", "_"); E(w, new JsonObject { ["op"] = "trigger.set", ["name"] = name, ["text"] = $"function InitTrig_{j} takes nothing returns nothing\n    set gg_trg_{j} = CreateTrigger()\nendfunction" }); Interlocked.Increment(ref replaced); }
                        catch (UserError e) when (!stock || e.Code == "CHECK_FAILED") { refused.Add($"{step}: {e.Code}"); }
                    step = "сборка"; var b = w.Build(null); var dir2 = dir + "b"; using (var w2 = new Workspace(game, dir2)) w2.Import(b["path"]!.GetValue<string>(), dir2); var q = MapProject.Open(dir2);
                    Check(q.Json("placed/units.json")!["units"]!.AsArray().Any(u => u!["n"]!.ToString() == h && u["owner"]!.GetValue<int>() == 1), "юнит потерян"); Check(File.ReadAllText(q.At("script/" + Path.GetFileName(Directory.GetFiles(p.At("script"))[0]))).Contains("InitTrig_W3kitTest"), "триггер потерян");
                    step = "откат"; while (w.Log(1)["rev"]!.GetValue<int>() > 0) w.Undo(false); foreach (var (f, d) in Snapshot(dir)) Check(before.TryGetValue(f, out var o) && o.AsSpan().SequenceEqual(d), "откат: " + f); Interlocked.Increment(ref ok);
                }
                catch (UserError e) when (step == "импорт" && e.Code is "NOT_127" or "BAD_ARCHIVE") { }
                catch (UserError e) when (!stock) { refused.Add($"{step}: {e.Code}"); if (step != "добавление") fails.Add($"{n} [{step}] {e.Code}: {e.Message}"); else Console.WriteLine($"  {n}: {e.Code} {e.Message.Split('\n').ElementAtOrDefault(1) ?? e.Message}"); }
                catch (Exception e) { fails.Add($"{n} [{step}] {e.GetType().Name}: {e.Message}\n{e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("W3Kit"))}"); }
                finally { foreach (var d in new[] { dir, dir + "b" }) if (Directory.Exists(d)) Directory.Delete(d, true); }
            });
        }
        finally { Directory.Delete(root, true); }
        Console.WriteLine($"правка: {ok} из {maps.Count}, сдвинуто {moved}, удалено {removed}, триггеров заменено {replaced}, {clock.Elapsed.TotalSeconds:F1} с"); foreach (var g in refused.GroupBy(r => r)) Console.WriteLine($"  отказ {g.Key} x{g.Count()}");
        foreach (var f in fails.Take(15)) Console.WriteLine("  ОШИБКА " + f); return fails.Count;
    }
    static Dictionary<string, byte[]> Snapshot(string dir) => Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Select(f => (R: Path.GetRelativePath(dir, f), F: f)).Where(t => !t.R.StartsWith(".w3kit") && !t.R.StartsWith("build")).ToDictionary(t => t.R, t => File.ReadAllBytes(t.F));
}
