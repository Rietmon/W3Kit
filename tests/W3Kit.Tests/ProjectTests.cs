using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using W3Kit.Commands;
using W3Kit.Formats;
using W3Kit.Project;

namespace W3Kit.Tests;

/// <summary>The whole path: import into a folder, search, a build without edits byte for byte, a build with edits and a second import.</summary>
static class ProjectTests
{
    public static int Run(string game, List<string> maps)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew(); int ok = 0, edited = 0, notes = 0; var refused = new ConcurrentBag<string>(); var fails = new ConcurrentBag<string>();
        var root = Path.Combine(Path.GetTempPath(), "w3kit-test-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(root);
        void Check(bool c, string what) { if (!c) throw new Exception(what); }
        try
        {
            foreach (var bad in new[] { @"..\x", @"a\..\..\x", @"C:\x", @"\\srv\x", "con.txt", "a.", " a", "a\\\\b", "a\0b" }) Check(!MapFiles.Safe(bad), "a dangerous name was accepted: " + bad);
            Check(MapFiles.Safe(@"war3mapImported\My file (1).mdx"), "an ordinary name was rejected");
            var t0 = Wts.Encode(new JsonObject { ["7"] = "a\nb" }, "STRING 7\r\n// c\r\n{\r\nold\r\n}\r\n"u8.ToArray()); Check(Wts.Decode(t0)["7"]!.GetValue<string>() == "a\nb" && BinJson.FromBytes(t0).Contains("// c"), "wts: edits");
            Parallel.ForEach(maps.Select((f, i) => (f, i)), new ParallelOptions { MaxDegreeOfParallelism = 6 }, m =>
            {
                var dir = Path.Combine(root, m.i.ToString()); var n = Path.GetFileName(m.f);
                try
                {
                    using var w = new Workspace(game, dir); var s = w.Import(m.f, dir); Interlocked.Add(ref notes, s["notes"]!.AsArray().Count);
                    var b = w.Build(null); Check(b["identical"]!.GetValue<bool>() && File.ReadAllBytes(b["path"]!.GetValue<string>()).AsSpan().SequenceEqual(File.ReadAllBytes(m.f)), "a build without edits differs");
                    var all = w.Find(null, [], null, 1, 0); Check(all["total"]!.GetValue<int>() > 0, "the search is empty");
                    if (w.Find(null, ["objects"], null, 1, 0)["items"]!.AsArray().FirstOrDefault() is { } o) w.Show(o["id"]!.GetValue<string>(), true);

                    var p = MapProject.Open(dir); if (p.Json("info.json") is not { } info) { Interlocked.Increment(ref ok); return; }
                    info["name"] = "Check w3kit"; File.WriteAllText(p.At("info.json"), BinJson.Format(info));
                    Directory.CreateDirectory(p.At("assets/w3kit")); File.WriteAllBytes(p.At("assets/w3kit/new.bin"), new byte[5000]);
                    if (p.Json("placed/units.json") is { } u && u["units"]!.AsArray().Count > 0) { u["units"]![0]!["x"] = 64.5; File.WriteAllText(p.At("placed/units.json"), BinJson.Format(u)); }
                    var e = w.Build(null); var dir2 = dir + "b"; using var w2 = new Workspace(game, dir2); w2.Import(e["path"]!.GetValue<string>(), dir2); var q = MapProject.Open(dir2);
                    Check(q.Json("info.json")!["name"]!.GetValue<string>() == "Check w3kit", "the name edit is lost");
                    using (var back = Mpq.Open(e["path"]!.GetValue<string>())) Check(back.Read(@"w3kit\new.bin")?.Length == 5000, "the new file is lost");
                    foreach (var f in new[] { "placed/units.json", "placed/doodads.json", "objects/units.json", "objects/abilities.json", "strings.json", "terrain/war3map.w3e", "script/war3map.j", "triggers/tree.json" })
                        if (File.Exists(p.At(f))) Check(File.ReadAllBytes(p.At(f)).AsSpan().SequenceEqual(File.ReadAllBytes(q.At(f))), f + " changed after the rebuild");
                    Interlocked.Increment(ref ok); Interlocked.Increment(ref edited);
                }
                catch (UserError x) when (x.Code is "NOT_127" or "BAD_ARCHIVE") { refused.Add(x.Code + (m.f.Contains("Download") ? "" : " STOCK " + n)); }
                catch (Exception x) { fails.Add($"{n}: {x.GetType().Name}: {x.Message}\n{x.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("W3Kit"))}"); }
                finally { foreach (var d in new[] { dir, dir + "b" }) if (Directory.Exists(d)) Directory.Delete(d, true); }
            });
        }
        finally { Directory.Delete(root, true); }
        Console.WriteLine($"projects: {ok} of {maps.Count}, with edits {edited}, notes {notes}, refused: {string.Join(", ", refused.GroupBy(r => r).Select(g => $"{g.Key} x{g.Count()}"))}, {clock.Elapsed.TotalSeconds:F1} s");
        foreach (var f in fails.Take(20)) Console.WriteLine("  REFUSAL " + f); return fails.Count;
    }
}
