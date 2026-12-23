// Этап 0: читает и пишет ли War3Net карты 1.27b без потерь.
// dotnet run -c Release -- <папка игры> [ещё карты...]
// Игра и карты открываются только на чтение, результат остаётся в памяти.
using System.Collections.Concurrent;
using System.Text;
using War3Net.Build.Extensions;
using War3Net.Build.Script;
using War3Net.IO.Mpq;

Console.OutputEncoding = Encoding.UTF8;
var game = args[0];
var utf8 = new UTF8Encoding(false);

byte[]? Read(MpqArchive a, string name)
{
    if (!a.TryOpenFile(name, out var s)) return null;
    using (s) { var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }
}
FileStream Ro(string p) => new(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

TriggerData td;
using (var patch = MpqArchive.Open(Ro(Path.Combine(game, "War3Patch.mpq")), true))
using (var sr = new StringReader(Encoding.UTF8.GetString(Read(patch, @"UI\TriggerData.txt")!)))
    td = sr.ReadTriggerData();
Console.WriteLine($"TriggerData 1.27b: actions {td.TriggerActions.Count}, embedded: {TriggerData.Default.TriggerActions.Count}");

byte[] Bin(Action<BinaryWriter> w) { var m = new MemoryStream(); using (var b = new BinaryWriter(m, utf8, true)) w(b); return m.ToArray(); }
T In<T>(byte[] d, Func<BinaryReader, T> r)
{
    var m = new MemoryStream(d); using var b = new BinaryReader(m, utf8, true);
    var v = r(b);
    if (m.Position != m.Length) throw new InvalidDataException("trailing bytes");
    return v;
}
var codecs = new (string File, string Label, Func<byte[], byte[]> Rewrite)[]
{
    ("war3map.w3i", "", d => { var v = In(d, r => r.ReadMapInfo()); return Bin(w => w.Write(v)); }),
    ("war3map.w3e", "", d => { var v = In(d, r => r.ReadMapEnvironment()); return Bin(w => w.Write(v)); }),
    ("war3map.wpm", "", d => { var v = In(d, r => r.ReadMapPathingMap()); return Bin(w => w.Write(v)); }),
    ("war3map.shd", "", d => { var v = In(d, r => r.ReadMapShadowMap()); return Bin(w => w.Write(v)); }),
    ("war3map.mmp", "", d => { var v = In(d, r => r.ReadMapPreviewIcons()); return Bin(w => w.Write(v)); }),
    ("war3map.doo", "", d => { var v = In(d, r => r.ReadMapDoodads()); return Bin(w => w.Write(v)); }),
    ("war3mapUnits.doo", "", d => { var v = In(d, r => r.ReadMapUnits()); return Bin(w => w.Write(v)); }),
    ("war3map.w3r", "", d => { var v = In(d, r => r.ReadMapRegions()); return Bin(w => w.Write(v)); }),
    ("war3map.w3c", "", d => { var v = In(d, r => r.ReadMapCameras()); return Bin(w => w.Write(v)); }),
    ("war3map.w3s", "", d => { var v = In(d, r => r.ReadMapSounds()); return Bin(w => w.Write(v)); }),
    ("war3map.imp", "", d => { var v = In(d, r => r.ReadImportedFiles()); return Bin(w => w.Write(v)); }),
    ("war3map.w3u", "", d => { var v = In(d, r => r.ReadUnitObjectData()); return Bin(w => w.Write(v)); }),
    ("war3map.w3t", "", d => { var v = In(d, r => r.ReadItemObjectData()); return Bin(w => w.Write(v)); }),
    ("war3map.w3a", "", d => { var v = In(d, r => r.ReadAbilityObjectData()); return Bin(w => w.Write(v)); }),
    ("war3map.w3b", "", d => { var v = In(d, r => r.ReadDestructableObjectData()); return Bin(w => w.Write(v)); }),
    ("war3map.w3d", "", d => { var v = In(d, r => r.ReadDoodadObjectData()); return Bin(w => w.Write(v)); }),
    ("war3map.w3q", "", d => { var v = In(d, r => r.ReadUpgradeObjectData()); return Bin(w => w.Write(v)); }),
    ("war3map.w3h", "", d => { var v = In(d, r => r.ReadBuffObjectData()); return Bin(w => w.Write(v)); }),
    ("war3map.wtg", " (TriggerData 1.27b)", d => { var v = In(d, r => r.ReadMapTriggers(td)); return Bin(w => w.Write(v)); }),
    ("war3map.wtg", " (встроенный)", d => { var v = In(d, r => r.ReadMapTriggers()); return Bin(w => w.Write(v)); }),
    ("war3map.wct", "", d => { var v = In(d, r => r.ReadMapCustomTextTriggers(Encoding.UTF8)); return Bin(w => w.Write(v, utf8)); }),
    ("war3map.wts", "", d => {
        bool bom = d.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        using var sr = new StreamReader(new MemoryStream(d), utf8); var v = sr.ReadTriggerStrings();
        var m = new MemoryStream(); using (var sw = new StreamWriter(m, new UTF8Encoding(bom), leaveOpen: true)) sw.WriteTriggerStrings(v);
        return m.ToArray(); }),
};

var res = new ConcurrentBag<(string Key, bool Stock, string Outcome, string Map)>();
var maps = Directory.EnumerateFiles(Path.Combine(game, "Maps"), "*.w3?", SearchOption.AllDirectories).Concat(args.Skip(1)).ToList();
var clock = System.Diagnostics.Stopwatch.StartNew();
Parallel.ForEach(maps, new ParallelOptions { MaxDegreeOfParallelism = 6 }, path =>
{
    var name = Path.GetFileName(path);
    bool stock = !path.Contains("Download") && !args.Skip(1).Contains(path);
    MpqArchive a;
    try { a = MpqArchive.Open(Ro(path), true); }
    catch (Exception e) { res.Add(("открытие", stock, "FAIL " + e.GetType().Name, name)); return; }
    using (a)
    {
        res.Add(("открытие", stock, "OK", name));
        byte[]? info = null;
        try { info = Read(a, "war3map.w3i"); } catch { }
        if (info is null || info.Length < 4 || BitConverter.ToInt32(info) > 25) { res.Add(("пропуск: не 1.27b", stock, "OK", name)); return; }
        foreach (var c in codecs)
        {
            byte[]? d;
            try { d = Read(a, c.File); if (d is null) continue; }
            catch (Exception e) { res.Add((c.File + c.Label, stock, "UNPACK " + e.GetType().Name, name)); continue; }
            string o;
            try
            {
                var w = c.Rewrite(d);
                int at = d.AsSpan().CommonPrefixLength(w);
                o = at == d.Length && at == w.Length ? "OK" : $"DIFF len {d.Length}->{w.Length} at {at}";
            }
            catch (Exception e) { o = "PARSE " + e.GetType().Name + ": " + e.Message.Split('\n')[0]; }
            res.Add((c.File + c.Label, stock, o, name));
        }
        // Пересборка архива: меняем один файл, остальное обязано остаться прежним.
        try
        {
            var b = new MpqArchiveBuilder(a);
            var mark = Encoding.UTF8.GetBytes("w3kit");
            b.AddFile(MpqFile.New(new MemoryStream(mark), "w3kit.txt", false));
            var ms = new MemoryStream(); b.SaveTo(ms, true); ms.Position = 0;
            using var n = MpqArchive.Open(ms, true);
            var names = codecs.Select(c => c.File).Append("war3map.j").Append(@"scripts\war3map.j").Append("war3mapMap.blp").ToHashSet(StringComparer.OrdinalIgnoreCase);
            var lf = Read(a, "(listfile)");
            if (lf is not null) foreach (var l in Encoding.UTF8.GetString(lf).Split('\r', '\n', ';')) if (l.Length > 0 && l[0] != '(') names.Add(l);
            int lost = 0; string first = "";
            foreach (var f in names)
            {
                byte[]? x; try { x = Read(a, f); } catch { continue; }
                if (x is null) continue;
                byte[]? y = null; try { y = Read(n, f); } catch { }
                if (y is null || !x.AsSpan().SequenceEqual(y)) { lost++; if (first == "") first = f; }
            }
            bool added = Read(n, "w3kit.txt")?.AsSpan().SequenceEqual(mark) == true;
            res.Add(("пересборка архива", stock, lost == 0 && added ? "OK" : $"DIFF {lost} files, {first}, added={added}", name));
        }
        catch (Exception e) { res.Add(("пересборка архива", stock, "FAIL " + e.GetType().Name + ": " + e.Message.Split('\n')[0], name)); }
    }
});
Console.WriteLine($"карт {maps.Count}, {clock.Elapsed.TotalSeconds:F1} с");
Console.WriteLine($"{"",-34}{"стандартные",14}{"сторонние",14}");
foreach (var g in res.GroupBy(r => r.Key).OrderBy(g => g.Key))
{
    string Cell(bool s) { var x = g.Where(r => r.Stock == s).ToList(); return $"{x.Count(r => r.Outcome == "OK")}/{x.Count}"; }
    Console.WriteLine($"{g.Key,-34}{Cell(true),14}{Cell(false),14}");
    foreach (var bad in g.Where(r => r.Outcome != "OK").GroupBy(r => r.Outcome.Split(' ')[0] + (r.Stock ? " стандартная" : " сторонняя")))
        foreach (var b in bad.Take(3)) Console.WriteLine($"      {bad.Key}: {b.Map}: {b.Outcome}");
}
foreach (var m in args.Skip(1)) Console.WriteLine(Path.GetFileName(m) + ": " + string.Join("; ", res.Where(r => r.Map == Path.GetFileName(m) && r.Outcome != "OK").Select(r => r.Key + " " + r.Outcome)));
