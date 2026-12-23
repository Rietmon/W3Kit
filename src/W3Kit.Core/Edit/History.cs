using System.Security.Cryptography;
using System.Text.Json.Nodes;
using W3Kit.Formats;
using W3Kit.Project;

namespace W3Kit.Edit;

/// <summary>
/// Журнал правок в .w3kit/history. Запись создаётся раньше, чем меняются файлы: если процесс прервали,
/// следующая команда вернёт прежнее состояние.
/// </summary>
public sealed class History : IDisposable
{
    const int Keep = 100;
    readonly MapProject _p; readonly string _dir; readonly FileStream _lock;

    public History(MapProject p)
    {
        _p = p; _dir = p.At(".w3kit/history"); Directory.CreateDirectory(_dir);
        try { _lock = new FileStream(p.At(".w3kit/lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { throw new UserError("BUSY", "проект сейчас правит другая команда, повтори позже"); }
        try { Recover(); } catch { _lock.Dispose(); throw; }
    }
    public void Dispose() => _lock.Dispose();

    string Entry(int rev) => Path.Combine(_dir, rev.ToString("D5"));
    string HeadFile => Path.Combine(_dir, "head");
    public int Head => File.Exists(HeadFile) ? int.Parse(File.ReadAllText(HeadFile)) : 0;
    void SetHead(int r) { File.WriteAllText(HeadFile + ".tmp", r.ToString()); W3Kit.Project.Disk.MoveFile(HeadFile + ".tmp", HeadFile); }
    IEnumerable<int> Revs => Directory.EnumerateDirectories(_dir).Select(d => int.Parse(Path.GetFileName(d))).Order();
    static string? Hash(string path) => File.Exists(path) ? Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))) : null;
    JsonObject Meta(int rev) => BinJson.Parse(File.ReadAllText(Path.Combine(Entry(rev), "meta.json")));

    void Recover()
    {
        foreach (var r in Revs.ToList())
        {
            if (File.Exists(Path.Combine(Entry(r), "done"))) continue;
            if (File.Exists(Path.Combine(Entry(r), "meta.json"))) foreach (var f in Meta(r)["files"]!.AsArray()) if (Hash(_p.At(S(f!, "path")!)) == S(f!, "after")) Restore(r, f!, "before");
            Directory.Delete(Entry(r), true);
        }
    }
    static string? S(JsonNode n, string k) => n[k]?.GetValue<string>();
    void Restore(int rev, JsonNode f, string side)
    {
        var path = _p.At(S(f, "path")!); if (S(f, side) is null) { File.Delete(path); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.Copy(Path.Combine(Entry(rev), side + "-" + f["i"]), path + ".tmp", true); W3Kit.Project.Disk.MoveFile(path + ".tmp", path);
    }

    public int Commit(Dictionary<string, byte[]?> files, string summary)
    {
        int head = Head, rev = head + 1; foreach (var r in Revs.Where(r => r > head).ToList()) Directory.Delete(Entry(r), true);
        var dir = Entry(rev); Directory.CreateDirectory(dir); var list = new JsonArray(); int i = 0;
        foreach (var (rel, data) in files)
        {
            var path = _p.At(rel); var o = new JsonObject { ["path"] = rel, ["i"] = i };
            if (Hash(path) is { } h) { o["before"] = h; File.Copy(path, Path.Combine(dir, "before-" + i)); }
            if (data is not null) { File.WriteAllBytes(Path.Combine(dir, "after-" + i), data); o["after"] = Convert.ToHexStringLower(SHA256.HashData(data)); }
            list.Add((JsonNode)o); i++;
        }
        var meta = new JsonObject { ["rev"] = rev, ["time"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"), ["summary"] = summary, ["files"] = list };
        File.WriteAllText(Path.Combine(dir, "meta.json"), BinJson.Format(meta));
        foreach (var f in list) Restore(rev, f!, "after");
        SetHead(rev); File.WriteAllText(Path.Combine(dir, "done"), "");
        foreach (var r in Revs.Where(r => r <= rev - Keep).ToList()) Directory.Delete(Entry(r), true);
        return rev;
    }

    /// <param name="redo">true - вернуть отменённое.</param>
    public JsonObject Step(bool redo)
    {
        int head = Head, rev = redo ? head + 1 : head; if (rev == 0 || !Directory.Exists(Entry(rev))) throw new UserError("NOTHING", redo ? "возвращать нечего" : "отменять нечего");
        var m = Meta(rev); string from = redo ? "before" : "after", to = redo ? "after" : "before";
        var bad = m["files"]!.AsArray().Where(f => Hash(_p.At(S(f!, "path")!)) != S(f!, from)).Select(f => S(f!, "path")!).ToArray();
        if (bad.Length > 0) throw new UserError("CHANGED_OUTSIDE", $"файлы изменены руками после правки {rev}, шаг их затрёт: {string.Join(", ", bad)}");
        foreach (var f in m["files"]!.AsArray()) Restore(rev, f!, to);
        SetHead(redo ? rev : rev - 1);
        return new() { ["ok"] = true, ["rev"] = Head, [redo ? "redone" : "undone"] = m["summary"]!.DeepClone(), ["files"] = new JsonArray(m["files"]!.AsArray().Select(f => (JsonNode)S(f!, "path")!).ToArray()) };
    }
    /// <summary>Файлы проекта такими, какими были после правки rev; 0 - до первой правки.</summary>
    public Func<string, byte[]?> At(int rev)
    {
        var old = new Dictionary<string, byte[]?>(); for (int r = Head; r > rev; r--) { if (!Directory.Exists(Entry(r))) throw new UserError("NOTHING", $"правки {r} уже нет в журнале, хранятся последние {Keep}"); foreach (var f in Meta(r)["files"]!.AsArray()) old[S(f!, "path")!] = S(f!, "before") is null ? null : File.ReadAllBytes(Path.Combine(Entry(r), "before-" + f!["i"])); }
        return rel => old.TryGetValue(rel, out var b) ? b : File.Exists(_p.At(rel)) ? File.ReadAllBytes(_p.At(rel)) : null;
    }
    public JsonObject Log(int limit)
    {
        int head = Head; var a = new JsonArray();
        foreach (var r in Revs.Reverse().Take(limit)) { var m = Meta(r); var o = new JsonObject { ["rev"] = r, ["time"] = m["time"]!.DeepClone(), ["summary"] = m["summary"]!.DeepClone() }; if (r > head) o["undone"] = true; a.Add((JsonNode)o); }
        return new() { ["rev"] = head, ["items"] = a };
    }
}
