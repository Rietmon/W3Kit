using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using W3Kit.Commands;
using W3Kit.Formats;
using W3Kit.Game;
using W3Kit.Render;

namespace W3Kit.Tests;

/// <summary>A scheme of every map, a scene of every twentieth. Counts what the render could not show.</summary>
static class RenderTests
{
    public static int Run(string game, List<string> maps)
    {
        int fail = 0, plans = 0, scenes = 0, slabs = 0; var root = Path.Combine(Path.GetTempPath(), "w3kit-render-test-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(root); var lost = new ConcurrentDictionary<string, string>(); double slow = 0;
        try
        {
            Parallel.ForEach(maps.Index(), new ParallelOptions { MaxDegreeOfParallelism = 3 }, x =>
            {
                var (i, f) = x; var n = Path.GetFileName(f); bool stock = !f.Contains("Download"); var dir = Path.Combine(root, i.ToString()); string step = "import"; void Check(bool c, string what) { if (!c) throw new Exception(what); }
                try
                {
                    using var w = new Workspace(game, dir); try { w.Import(f, dir); } catch (UserError e) when (e.Code is "BAD_ARCHIVE" or "NOT_127" or "NOT_A_MAP") { return; }
                    step = "scheme"; var clock = System.Diagnostics.Stopwatch.StartNew(); var r = w.RenderMap(new() { Layers = Workspace.Layers, Limit = 1000 }); slow = Math.Max(slow, clock.Elapsed.TotalSeconds); var png = File.ReadAllBytes(r["path"]!.GetValue<string>()); Check(png.Length > 5000 && png[1] == 'P', "empty picture"); Interlocked.Increment(ref plans);
                    // From a pixel back to a map point: the agent places objects by this number.
                    double k = r["unitsPerPixel"]!.GetValue<double>(), x0 = r["rect"]![0]!.GetValue<double>(), y1 = r["rect"]![3]!.GetValue<double>(); foreach (var o in r["objects"]!.AsArray()) Check(Math.Abs(x0 + (o!["px"]![0]!.GetValue<double>() - 58) * k - o["x"]!.GetValue<double>()) <= k + 1 && Math.Abs(y1 - (o["px"]![1]!.GetValue<double>() - 10) * k - o["y"]!.GetValue<double>()) <= k + 1, "the pixel does not match the point " + o.ToJsonString());
                    using (var g = new GameData(game)) { var rel = new Relief(Terrain.Read(File.ReadAllBytes(Path.Combine(dir, "terrain", "war3map.w3e"))), g); Interlocked.Add(ref slabs, rel.Ramps); foreach (var m in rel.Missing) lost.TryAdd("cliff " + m, n); if (stock) Check(rel.Missing.Count == 0, "no cliffs: " + string.Join(", ", rel.Missing)); }
                    if (i % 20 != 0) return; step = "scene"; foreach (var v in new[] { "over", "game" }) { var s = w.RenderScene(new() { View = v, Layers = Workspace.Layers }); Check(new FileInfo(s["path"]!.GetValue<string>()).Length > 15000, "empty scene"); foreach (var m in s["missing"]?.AsArray() ?? []) lost.TryAdd(m!.ToString(), n); } Interlocked.Increment(ref scenes);
                }
                catch (Exception e) { Interlocked.Increment(ref fail); Console.WriteLine($"  {n} [{step}] {e.GetType().Name}: {e.Message}{(e is UserError ? "" : "\n" + e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("W3Kit")))}"); }
                finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            });
        }
        finally { Directory.Delete(root, true); }
        foreach (var (what, map) in lost.OrderBy(l => l.Key).Take(40)) Console.WriteLine($"  not shown: {what} ({map})");
        Console.WriteLine($"schemes {plans}, the slowest {slow:F1} s, scenes {scenes}, ramp sides {slabs}, errors {fail}"); return fail;
    }
}
