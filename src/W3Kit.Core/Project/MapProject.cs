using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using W3Kit.Formats;

namespace W3Kit.Project;

/// <summary>
/// Карта, разложенная в папку. Рядом лежит исходный архив: всё, что не меняли, при сборке берётся из него байт в байт.
/// </summary>
public sealed class MapProject
{
    public const string Manifest = "w3kit.json", Source = "source.w3x";
    public string Root { get; }
    public JsonObject Meta { get; }

    MapProject(string root, JsonObject meta) { Root = root; Meta = meta; }

    public static MapProject Open(string dir)
    {
        for (var d = new DirectoryInfo(Path.GetFullPath(dir)); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, Manifest)))
            {
                var m = Load(Path.Combine(d.FullName, Manifest));
                if (m["format"]?.GetValue<int>() != 1) throw new UserError("PROJECT_VERSION", "проект создан другой версией w3kit");
                return new(d.FullName, m);
            }
        throw new UserError("NO_PROJECT", $"в {Path.GetFullPath(dir)} и выше нет проекта карты (файла {Manifest})", "w3kit import <карта.w3x> <папка>");
    }
    static JsonObject Load(string path)
    {
        try { return BinJson.Parse(File.ReadAllText(path)); }
        catch (JsonException e) { throw new UserError("BAD_JSON", $"{path}: строка {e.LineNumber + 1}: {e.Message}"); }
    }
    public string At(string rel) => Path.Combine(Root, rel.Replace('/', Path.DirectorySeparatorChar));
    public JsonObject? Json(string rel) => File.Exists(At(rel)) ? Load(At(rel)) : null;
    public Mpq OpenSource()
    {
        if (!File.Exists(At(Source))) throw new UserError("NO_SOURCE", $"нет {Source}: без него не собрать нетронутые файлы");
        return Mpq.Open(File.ReadAllBytes(At(Source)));
    }
    static string Hash(byte[] b) => Convert.ToHexStringLower(SHA256.HashData(b));

    public static MapProject Import(string map, string dir, TriggerFunctions fn, IEnumerable<string> gameTables)
    {
        if (!File.Exists(map)) throw new UserError("NO_FILE", $"нет файла {map}");
        dir = Path.GetFullPath(dir);
        if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any()) throw new UserError("NOT_EMPTY", $"папка {dir} не пуста, импорт в неё не делается");
        var data = File.ReadAllBytes(map); Mpq a;
        try { a = Mpq.Open(data); }
        catch (InvalidDataException e)
        {
            var hint = data.AsSpan().StartsWith("SERZ"u8) ? " Файл упакован (SERZ), этот формат не поддерживается." : "";
            throw new UserError("BAD_ARCHIVE", e.Message + "." + hint);
        }
        byte[]? w3i; try { w3i = a.Read("war3map.w3i"); } catch (InvalidDataException) { w3i = null; }
        if (w3i is null || w3i.Length < 4) throw new UserError("NOT_A_MAP", "в архиве нет war3map.w3i: это не карта");
        int v = BitConverter.ToInt32(w3i); if (v > 25) throw new UserError("NOT_127", $"карта сохранена редактором новее 1.27b (w3i версии {v}, нужна не выше 25)");

        var parent = Path.GetDirectoryName(dir)!; Directory.CreateDirectory(parent);
        var tmp = Path.Combine(parent, "." + Path.GetFileName(dir) + "-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(tmp);
        try
        {
            var files = new JsonArray(); var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Manifest, Source, ".gitignore", ".gitattributes" }; var notes = new JsonArray();
            void Put(string rel, byte[] b) { var p = Path.Combine(tmp, rel.Replace('/', Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllBytes(p, b); used.Add(rel); }
            void Entry(string archive, string rel, string kind, byte[] original, string? note = null)
            {
                var o = new JsonObject { ["archive"] = archive, ["path"] = rel, ["kind"] = kind, ["sha256"] = Hash(original) }; if (note is not null) o["note"] = note; files.Add((JsonNode)o);
            }
            var names = MapFiles.Names(a, gameTables); var unreadable = new JsonArray(); var left = new Dictionary<string, byte[]>();
            foreach (var n in names) try { left[n] = a.Read(n)!; } catch (Exception e) when (e is not OutOfMemoryException) { unreadable.Add((JsonNode)new JsonObject { ["archive"] = n, ["why"] = e.Message }); }
            var why = new Dictionary<string, string>();
            byte[]? Take(string n) => names.FirstOrDefault(x => x.Equals(n, StringComparison.OrdinalIgnoreCase)) is { } k && left.TryGetValue(k, out var b) ? b : null;
            void Done(string n) => left.Remove(names.First(x => x.Equals(n, StringComparison.OrdinalIgnoreCase)));

            foreach (var c in MapFiles.Json)
            {
                if (Take(c.Archive) is not { Length: > 0 } d) continue;
                try
                {
                    var text = BinJson.Format(BinJson.Decode(d, c.Format));
                    if (!BinJson.Encode(BinJson.Parse(text), c.Format).AsSpan().SequenceEqual(d)) throw new InvalidDataException("обратная запись не совпала с исходником");
                    Put(c.Path, Encoding.UTF8.GetBytes(text)); Entry(c.Archive, c.Path, "json", d); Done(c.Archive);
                }
                catch (Exception e) when (e is InvalidDataException or JsonException or OverflowException) { why[c.Archive] = e.Message; }
            }
            if (Take(MapFiles.Wts) is { } s) { Put(MapFiles.Strings, Encoding.UTF8.GetBytes(BinJson.Format(Wts.Decode(s)))); Entry(MapFiles.Wts, MapFiles.Strings, "strings", s); Done(MapFiles.Wts); }

            bool tree = false;
            if (Take(MapFiles.Wtg) is { Length: > 0 } g && Take(MapFiles.Wct) is { Length: > 0 } ct)
                try
                {
                    var (t, guessed) = Wtg.Decode(g, fn); var text = BinJson.Format(t);
                    if (!BinJson.Encode(BinJson.Parse(text), Wtg.Format).AsSpan().SequenceEqual(g)) throw new InvalidDataException("обратная запись не совпала с исходником");
                    var x = BinJson.Decode(ct, Codecs.TriggerText); var trig = t["triggers"]!.AsArray(); int i = 0;
                    void Out(JsonObject o, string rel) { if (o["text"] is not { } q) return; Put(rel, BinJson.ToBytes(q.GetValue<string>())); o.Remove("text"); o["file"] = rel; }
                    Out(x, "triggers/header.j");
                    foreach (var o in x["texts"]!.AsArray()) { var name = i < trig.Count ? trig[i]!["name"]!.GetValue<string>() : "extra"; Out(o!.AsObject(), $"triggers/{i:D4}_{Slug(name)}.j"); i++; }
                    var p = Path.Combine(tmp, "triggers"); Directory.CreateDirectory(p);
                    if (!EncodeTexts(x, r => File.ReadAllBytes(Path.Combine(tmp, r))).AsSpan().SequenceEqual(ct)) throw new InvalidDataException("тексты триггеров не совпали при обратной записи");
                    Put(MapFiles.Tree, Encoding.UTF8.GetBytes(text)); Put(MapFiles.Texts, Encoding.UTF8.GetBytes(BinJson.Format(x)));
                    Entry(MapFiles.Wtg, MapFiles.Tree, "wtg", g, guessed.Count > 0 ? "функции не из 1.27b, число параметров подобрано: " + string.Join(", ", guessed.Keys) : null);
                    Entry(MapFiles.Wct, MapFiles.Texts, "wct", ct); Done(MapFiles.Wtg); Done(MapFiles.Wct); tree = true;
                }
                catch (Exception e) when (e is InvalidDataException or JsonException)
                {
                    why[MapFiles.Wtg] = e.Message; var p = Path.Combine(tmp, "triggers"); if (Directory.Exists(p)) Directory.Delete(p, true);
                }
            else if (Take(MapFiles.Wtg) is not null || Take(MapFiles.Wct) is not null) why[MapFiles.Wtg] = "дерево триггеров стёрто или неполное, правится скрипт";

            int bad = 0;
            foreach (var (n, b) in left)
            {
                var rel = MapFiles.Terrain.Contains(n, StringComparer.OrdinalIgnoreCase) ? "terrain/" + n : MapFiles.Script.Contains(n, StringComparer.OrdinalIgnoreCase) ? "script/" + n.Replace('\\', '_')
                    : n.StartsWith("war3map", StringComparison.OrdinalIgnoreCase) && !n.Contains('\\') || n.EndsWith(".slk", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ? "raw/" + n.Replace('\\', '/') : "assets/" + n.Replace('\\', '/');
                if (!MapFiles.Safe(n) || used.Contains(rel)) rel = $"raw/unsafe-{++bad:D4}.bin";
                Put(rel, b); Entry(n, rel, "raw", b, why.GetValueOrDefault(n));
            }
            var meta = new JsonObject
            {
                ["format"] = 1, ["target"] = "1.27b", ["name"] = Path.GetFileName(map), ["sourceSha256"] = Hash(data), ["triggers"] = tree ? "tree" : "none",
                ["unnamed"] = a.CountUnnamed(names.Concat(MapFiles.Service)), ["unreadable"] = unreadable, ["files"] = files,
            };
            File.WriteAllBytes(Path.Combine(tmp, Source), data);
            File.WriteAllText(Path.Combine(tmp, ".gitignore"), "build/\n.w3kit/\n"); File.WriteAllText(Path.Combine(tmp, ".gitattributes"), "* -text\n");
            File.WriteAllText(Path.Combine(tmp, Manifest), BinJson.Format(meta));
            if (Directory.Exists(dir)) Directory.Delete(dir);
            Disk.MoveDirectory(tmp, dir); return new(dir, meta);
        }
        catch { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); throw; }
    }

    static string Slug(string s) { var r = new string(s.Where(c => char.IsLetterOrDigit(c) || c is '_' or '-' or ' ').Take(40).ToArray()).Trim().Replace(' ', '_'); return r == "" ? "trigger" : r; }

    static byte[] EncodeTexts(JsonObject texts, Func<string, byte[]> read)
    {
        var o = texts.DeepClone().AsObject();
        void In(JsonObject x) { if (x["file"] is { } f) { x["text"] = BinJson.FromBytes(read(f.GetValue<string>())); x.Remove("file"); } }
        In(o); foreach (var x in o["texts"]!.AsArray()) In(x!.AsObject());
        return BinJson.Encode(o, Codecs.TriggerText);
    }

    Dictionary<string, string>? _raw;
    /// <summary>Где в проекте лежит неразобранный файл карты. Новым место в assets.</summary>
    public string AssetPath(string archive)
    {
        _raw ??= Meta["files"]!.AsArray().Where(f => f!["kind"]!.GetValue<string>() == "raw").GroupBy(f => f!["archive"]!.GetValue<string>(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First()!["path"]!.GetValue<string>(), StringComparer.OrdinalIgnoreCase);
        if (_raw.TryGetValue(archive, out var p)) return p; if (!MapFiles.Safe(archive)) return "assets/unsafe"; var rel = archive.Replace('\\', '/'); return File.Exists(At("raw/" + rel)) ? "raw/" + rel : "assets/" + rel;
    }

    /// <summary>Файлы карты, которые отличаются от исходника. null = удалён.</summary>
    public Dictionary<string, byte[]?> Changes(Mpq source)
    {
        var res = new Dictionary<string, byte[]?>(StringComparer.OrdinalIgnoreCase); var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in Meta["files"]!.AsArray())
        {
            string archive = n!["archive"]!.GetValue<string>(), rel = n["path"]!.GetValue<string>(), kind = n["kind"]!.GetValue<string>(); known.Add(rel);
            if (!File.Exists(At(rel)))
            {
                if (MapFiles.Required.Contains(archive, StringComparer.OrdinalIgnoreCase)) throw new UserError("MISSING_FILE", $"нет обязательного файла {rel}");
                res[archive] = null; continue;
            }
            byte[] b = EncodeFile(archive, rel, kind, source);
            if (Hash(b) != n["sha256"]!.GetValue<string>()) res[archive] = b;
        }
        foreach (var c in MapFiles.Json) if (!known.Contains(c.Path) && File.Exists(At(c.Path)) && !res.ContainsKey(c.Archive)) { known.Add(c.Path); res[c.Archive] = EncodeFile(c.Archive, c.Path, "json", source); }
        if (!known.Contains(MapFiles.Strings) && File.Exists(At(MapFiles.Strings))) res[MapFiles.Wts] = EncodeFile(MapFiles.Wts, MapFiles.Strings, "strings", source);
        foreach (var top in new[] { "assets", "raw" })
        {
            if (!Directory.Exists(At(top))) continue;
            foreach (var f in Directory.EnumerateFiles(At(top), "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(Root, f).Replace('\\', '/'); if (known.Contains(rel)) continue;
                var name = rel[(top.Length + 1)..].Replace('/', '\\'); if (!MapFiles.Safe(name)) throw new UserError("BAD_NAME", $"имя {rel} не подходит для архива");
                res[name] = File.ReadAllBytes(f);
            }
        }
        return res;
    }

    byte[] EncodeFile(string archive, string rel, string kind, Mpq source)
    {
        try
        {
            return kind switch
            {
                "json" => BinJson.Encode(Load(At(rel)), MapFiles.Json.First(c => c.Archive == archive).Format),
                "strings" => Wts.Encode(Load(At(rel)), source.Read(MapFiles.Wts)),
                "wtg" => BinJson.Encode(Load(At(rel)), Wtg.Format),
                "wct" => EncodeTexts(Load(At(rel)), Text),
                _ => File.ReadAllBytes(At(rel)),
            };
        }
        catch (Exception e) when (e is InvalidDataException or OverflowException or InvalidOperationException or FormatException) { throw new UserError("BAD_VALUE", $"{rel}: {e.Message}"); }
    }
    byte[] Text(string rel)
    {
        var p = Path.GetFullPath(At(rel)); if (!p.StartsWith(Path.GetFullPath(At("triggers")) + Path.DirectorySeparatorChar)) throw new UserError("BAD_NAME", $"текст триггера вне папки triggers: {rel}");
        return File.Exists(p) ? File.ReadAllBytes(p) : throw new UserError("MISSING_FILE", $"нет файла {rel}");
    }

    /// <summary>Собирает карту и перечитывает её: изменённое записалось, остальное совпадает с исходником.</summary>
    public (string Path, int Size, string[] Changed) Build(string? output)
    {
        var src = OpenSource(); var ch = Changes(src);
        var name = Meta["name"]!.GetValue<string>(); var path = Path.GetFullPath(output ?? At("build/" + name));
        if (path.Equals(Path.GetFullPath(At(Source)), StringComparison.OrdinalIgnoreCase)) throw new UserError("BAD_OUTPUT", "исходник проекта не перезаписывается");
        var write = new Dictionary<string, byte[]?>(ch, StringComparer.OrdinalIgnoreCase);
        if (ch.Count > 0)
        {
            // Контрольные суммы и подпись относятся к старому содержимому, список имён дополняем.
            foreach (var n in new[] { "(attributes)", "(signature)" }) if (src.Has(n)) write[n] = null;
            if (src.Has("(listfile)"))
            {
                var names = Encoding.UTF8.GetString(src.Read("(listfile)")!).Split('\r', '\n', ';').Where(l => l.Length > 0 && !(ch.TryGetValue(l, out var b) && b is null)).ToList();
                names.AddRange(ch.Where(c => c.Value is not null && !names.Contains(c.Key, StringComparer.OrdinalIgnoreCase)).Select(c => c.Key));
                write["(listfile)"] = Encoding.UTF8.GetBytes(string.Join("\r\n", names) + "\r\n");
            }
        }
        var data = src.Rebuild(write, Meta["files"]!.AsArray().Select(f => f!["archive"]!.GetValue<string>()).Concat(MapFiles.Service).ToList()); var back = Mpq.Open(data);
        foreach (var (n, b) in ch) if (b is null ? back.Has(n) : !b.AsSpan().SequenceEqual(back.Read(n))) throw new InvalidDataException($"проверка сборки: {n} записан неверно");
        foreach (var f in Meta["files"]!.AsArray()) { var n = f!["archive"]!.GetValue<string>(); if (!ch.ContainsKey(n) && Hash(back.Read(n)!) != f["sha256"]!.GetValue<string>()) throw new InvalidDataException($"проверка сборки: {n} повреждён"); }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!); var tmp = path + ".tmp"; File.WriteAllBytes(tmp, data); Disk.MoveFile(tmp, path);
        return (path, data.Length, ch.Select(c => (c.Value is null ? "-" : "*") + c.Key).Order().ToArray());
    }
}
