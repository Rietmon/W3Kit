// Corpus check of the codecs: bytes -> JSON text -> bytes.
// dotnet run -c Release --project tests/W3Kit.Tests -- [projects] <game folder> [more maps...]
// projects - the whole path through a project folder instead of codecs. edits is a batch of edits on every map.
// new - maps from scratch on all tilesets.
// render - a scheme of every map and a scene of every twentieth.
// projects:1/4, edits:1/8 - only a part of the maps.
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json.Nodes;
using W3Kit.Formats;
Console.OutputEncoding = Encoding.UTF8;
bool edits = args[0].StartsWith("edits"), render = args[0].StartsWith("render"), projects = edits || render || args[0].StartsWith("projects"); int part = 0, parts = 1;
if (projects) { if (args[0].Split(':') is [_, var s]) { var q = s.Split('/'); part = int.Parse(q[0]) - 1; parts = int.Parse(q[1]); } args = args[1..]; }
bool fresh = args[0] == "new"; if (fresh) args = args[1..];
var game = args[0]; var clock = System.Diagnostics.Stopwatch.StartNew();
var fn = TriggerFunctions.Parse(Encoding.UTF8.GetString(Mpq.Open(Path.Combine(game, "War3Patch.mpq")).Read(@"UI\TriggerData.txt")!));
var res = new ConcurrentBag<(string Key, bool Stock, string Out, string Map)>();
var maps = Directory.EnumerateFiles(Path.Combine(game, "Maps"), "*.w3?", SearchOption.AllDirectories).Concat(args.Skip(1)).ToList();
if (projects) maps = maps.Where((_, i) => i % parts == part).ToList();
if (fresh) return W3Kit.Tests.NewTests.Run(game, Path.GetFullPath("tools/pjass/pjass.exe")) == 0 ? 0 : 1;
if (edits) return W3Kit.Tests.EditTests.Run(game, Path.GetFullPath("tools/pjass/pjass.exe"), maps) == 0 ? 0 : 1;
if (render) return W3Kit.Tests.RenderTests.Run(game, maps) == 0 ? 0 : 1;
if (projects) return W3Kit.Tests.ProjectTests.Run(game, maps) == 0 ? 0 : 1;
Parallel.ForEach(maps, new ParallelOptions { MaxDegreeOfParallelism = 6 }, f =>
{
    var n = Path.GetFileName(f); bool stock = !f.Contains("Download") && !args.Skip(1).Contains(f);
    void Add(string k, string o) => res.Add((k, stock, o, n));
    Mpq a; try { a = Mpq.Open(f); } catch (Exception e) { Add("opening", e.Message); return; }
    Add("opening", "OK");
    byte[]? R(string x) { try { return a.Read(x); } catch (Exception e) { Add("unpacking", x + ": " + e.Message); return null; } }
    var i = R("war3map.w3i"); int v = i is { Length: > 4 } ? BitConverter.ToInt32(i) : 0; if (v is 0 or > 25) { Add("not 1.27b", "OK"); return; }
    void T(string file, Func<byte[], byte[]> rt) { if (R(file) is not { } d) return; if (d.Length == 0) { Add("empty " + file, "OK"); return; } try { Add(file, rt(d).AsSpan().SequenceEqual(d) ? "OK" : "differs"); } catch (Exception e) { Add(file, e.GetType().Name + ": " + e.Message); } }
    void J(string file, Action<BinJson, JsonObject> c) => T(file, d => BinJson.Encode(BinJson.Parse(BinJson.Format(BinJson.Decode(d, c))), c));
    J("war3map.w3i", Codecs.Info); J("war3map.doo", Codecs.Doodads(false)); J("war3mapUnits.doo", Codecs.Units(false)); J("war3map.w3r", Codecs.Regions); J("war3map.w3c", Codecs.Cameras(false)); J("war3map.w3s", Codecs.Sounds);
    J("war3map.imp", Codecs.Imports); J("war3map.mmp", Codecs.Icons); foreach (var c in "utbh") J("war3map.w3" + c, Codecs.Objects(false)); foreach (var c in "adq") J("war3map.w3" + c, Codecs.Objects(true));
    J("war3map.wct", Codecs.TriggerText); T("war3map.w3e", d => Terrain.Read(d).Write());
    T("war3map.wtg", d => { var (t, g) = Wtg.Decode(d, fn); if (g.Count > 0) Add("wtg: inferred", "OK " + string.Join(",", g.Take(6))); return BinJson.Encode(BinJson.Parse(BinJson.Format(t)), Wtg.Format); });
    try
    {
        var names = W3Kit.Project.MapFiles.Names(a, []).Concat(W3Kit.Project.MapFiles.Service).ToList(); var add = new byte[9000]; new Random(1).NextBytes(add); var b = Mpq.Open(a.Rebuild(new Dictionary<string, byte[]?> { ["w3kit\\t.bin"] = add, ["war3map.w3i"] = i!.Append((byte)7).ToArray(), ["war3map.shd"] = null }, names));
        bool ok = b.Read("w3kit\\t.bin")!.AsSpan().SequenceEqual(add) && b.Read("war3map.w3i")!.Length == i!.Length + 1 && !b.Has("war3map.shd");
        foreach (var x in new[] { "war3map.w3e", "war3map.j", "scripts\\war3map.j", "war3map.doo", "war3mapMap.blp", "(listfile)" }) if (R(x) is { } p) ok &= b.Read(x)!.AsSpan().SequenceEqual(p);
        var many = Enumerable.Range(0, 300).ToDictionary(k => $"w3kit\\many{k}.bin", k => (byte[]?)BitConverter.GetBytes(k)); var big = Mpq.Open(b.Rebuild(many, names.Append("w3kit\\t.bin").ToList()));
        ok &= many.All(m => big.Read(m.Key)!.AsSpan().SequenceEqual(m.Value)) && !big.Has("war3map.shd") && !big.Has("w3kit\\none.bin") && big.Read("war3map.w3i")!.Length == i!.Length + 1;
        foreach (var x in new[] { "war3map.w3e", "war3map.j", "scripts\\war3map.j", "war3map.doo", "(listfile)" }) if (R(x) is { } p) ok &= big.Read(x)!.AsSpan().SequenceEqual(p);
        Add("rebuild", ok ? "OK" : "losses");
    }
    catch (Exception e) { Add("rebuild", e.GetType().Name + ": " + e.Message); }
});
int fail = 0;
foreach (var g in res.GroupBy(r => r.Key).OrderBy(g => g.Key))
{
    string C(bool s) => $"{g.Count(r => r.Stock == s && r.Out.StartsWith("OK"))}/{g.Count(r => r.Stock == s)}"; Console.WriteLine($"{g.Key,-20}{C(true),10}{C(false),10}");
    foreach (var b in g.Where(r => !r.Out.StartsWith("OK") || g.Key.StartsWith("wtg:")).OrderBy(r => r.Out).Take(30)) { Console.WriteLine($"     {b.Map}: {b.Out}"); }
    fail += g.Count(r => r.Stock && !r.Out.StartsWith("OK"));
}
Console.WriteLine($"maps {maps.Count}, {clock.Elapsed.TotalSeconds:F1} s, failures on stock maps: {fail}"); return fail == 0 ? 0 : 1;
