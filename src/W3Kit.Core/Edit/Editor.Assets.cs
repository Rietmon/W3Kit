using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using W3Kit.Check;
using W3Kit.Formats;
using W3Kit.Project;
using W3Kit.World;

namespace W3Kit.Edit;

/// <summary>Свои файлы в карте: модели, текстуры, иконки, звуки.</summary>
public sealed partial class Editor
{
    const string Folder = @"war3mapImported\"; readonly List<string> _models = [];

    /// <summary>Документ проекта, который можно завести с нуля, если в карте его не было.</summary>
    JsonArray Rows(string rel, string list, int version)
    {
        var codec = MapFiles.Json.First(c => c.Path == rel);
        if (st.Json(rel) is null && st.Project.Meta["files"]!.AsArray().Any(f => f!["kind"]!.GetValue<string>() == "raw" && f["archive"]!.GetValue<string>().Equals(codec.Archive, StringComparison.OrdinalIgnoreCase))) throw new UserError("RAW_FILE", $"{codec.Archive} не разобран, правка недоступна");
        return st.Json(rel, () => new() { ["version"] = version, [list] = new JsonArray() })[list]!.AsArray();
    }
    JsonArray Imports => Rows("imports.json", "imports", 1);

    byte[] Source(string path)
    {
        var f = Path.IsPathRooted(path) ? path : new[] { Path.GetFullPath(path), st.Project.At(path) }.FirstOrDefault(File.Exists) ?? path;
        if (!File.Exists(f)) throw new UserError("NOT_FOUND", $"нет файла {path}", "source: полный путь или путь от папки проекта"); return File.ReadAllBytes(f);
    }
    static string Archive(string p)
    {
        p = p.Replace('/', '\\'); if (!MapFiles.Safe(p) || p.Any(c => c > 126)) throw new UserError("BAD_NAME", $"путь в карте {p}: латиница, цифры и обычные знаки, папки через \\"); if (p.Length > 200) throw new UserError("BAD_NAME", "путь в карте длиннее 200 знаков");
        if (MapFiles.Json.Select(c => c.Archive).Concat(MapFiles.Terrain).Concat(MapFiles.Script).Concat(MapFiles.Service).Concat([MapFiles.Wts, MapFiles.Wtg, MapFiles.Wct, "war3mapMap.blp"]).Contains(p, StringComparer.OrdinalIgnoreCase)) throw new UserError("BAD_NAME", $"{p} - служебный файл карты, у него свои операции"); return p;
    }
    static string FileName(string source) => Regex.Replace(Path.GetFileName(source.Replace('\\', '/')), "[^A-Za-z0-9_.-]", "_") is var n && n.Split('.')[0].Trim('_') != "" ? n : throw new UserError("BAD_NAME", $"из имени {source} не вышло имени латиницей: задай path");
    static bool Is(string p, params string[] ext) => ext.Contains(Path.GetExtension(p).ToLowerInvariant());
    bool HasFile(string p) => st.Assets.TryGetValue(p, out var on) ? on : game.HasFile(p);
    /// <summary>Есть ли файл с учётом того, что игра сама подменяет mdl на mdx и tga на blp.</summary>
    bool Found(string p) => new[] { p, Path.ChangeExtension(p, Is(p, ".mdl", ".mdx") ? "mdx" : "blp"), Path.ChangeExtension(p, Is(p, ".mdl", ".mdx") ? "mdl" : "tga") }.Any(HasFile);

    void Put(string archive, byte[] data, bool replace)
    {
        if (st.Asset(archive) is not null && !replace) throw new UserError("EXISTS", $"в карте уже есть {archive}", "replace: true");
        st.SetAsset(archive, data); if (!Imports.Any(i => S(i!, "path").Equals(archive, StringComparison.OrdinalIgnoreCase) || (Folder + S(i!, "path")).Equals(archive, StringComparison.OrdinalIgnoreCase))) Imports.Add((JsonNode)new JsonObject { ["type"] = 13, ["path"] = archive }); New("file", archive);
    }

    void AssetAdd(OpArgs a)
    {
        string source = a.Need("source"), name = FileName(source); var want = a.Str("path"); bool replace = a.Bool("replace") ?? false; if (want is not null && want.EndsWith('\\')) want += name; int limit = Side(a) ?? 512; var data = Source(source);
        if (Is(source, ".obj")) { Obj(a, source, data, Archive(Path.ChangeExtension(want ?? Folder + name, "mdx")), limit, replace); return; }
        foreach (var k in new[] { "height", "scale", "up", "turn" }) if (a.Has(k)) throw new UserError("BAD_VALUE", $"{k} действует только при сборке модели из OBJ, у готовой MDX размер задаёт поле объекта (usca)");
        var path = Archive(want ?? Folder + name);
        if (Is(source, ".png", ".jpg", ".jpeg", ".bmp"))
        {
            path = Path.ChangeExtension(path, "blp"); var pic = Picture.Load(data, null, null, limit); Put(path, pic.Blp(), replace); return;
        }
        if (Path.GetExtension(path).ToLowerInvariant() != Path.GetExtension(source).ToLowerInvariant()) throw new UserError("BAD_NAME", $"расширение в path должно остаться {Path.GetExtension(source)}");
        switch (Path.GetExtension(source).ToLowerInvariant())
        {
            case ".mdx": if (Mdx.Read(data) is { Version: not 800 } m) throw new UserError("BAD_MODEL", $"{name}: модель версии {m.Version}, игра 1.27b открывает только 800. Это модель для Reforged"); _models.Add(path); break;
            case ".mdl": throw new UserError("UNSUPPORTED", "текстовый MDL не поддерживается, сохрани модель как MDX");
            case ".blp": if (data.Length < 160 || !data.AsSpan(0, 4).SequenceEqual("BLP1"u8)) throw new UserError("BAD_TEXTURE", $"{name}: нужен BLP1, другие версии игра 1.27b не читает"); Sides(name, BitConverter.ToInt32(data, 12), BitConverter.ToInt32(data, 16)); break;
            case ".tga": if (data.Length < 18 || data[2] != 2 || data[16] is not (24 or 32)) throw new UserError("BAD_TEXTURE", $"{name}: нужен TGA без сжатия, 24 или 32 бита", "сохрани как PNG, w3kit сам сделает BLP"); Sides(name, data[12] | data[13] << 8, data[14] | data[15] << 8); break;
            case ".wav" or ".mp3": if (Audio.Read(data).Problem is { } p) Warnings.Add($"{name}: {p}"); break;
            case ".slk" or ".txt" or ".ai" or ".pld" or ".fdf" or ".toc": break;
            case var e: throw new UserError("UNSUPPORTED", $"файл {e} игре не нужен", "модели mdx obj", "картинки png jpg bmp blp tga", "звук wav mp3");
        }
        Put(path, data, replace);
    }
    void Sides(string name, int w, int h) { if (w <= 0 || h <= 0 || (w & w - 1) != 0 || (h & h - 1) != 0) Warnings.Add($"{name}: размер {w}x{h}, стороны должны быть степенью двойки"); }
    static int? Side(OpArgs a) => a.Int("size") is not { } s ? null : s is >= 8 and <= 1024 && (s & s - 1) == 0 ? s : throw new UserError("BAD_VALUE", "size: степень двойки от 8 до 1024");

    void AssetRemove(OpArgs a)
    {
        var path = Archive(a.Need("path")); if (st.Asset(path) is null) throw new UserError("NOT_FOUND", $"в карте нет файла {path}", Close(path, Imports.Select(i => S(i!, "path")))); st.SetAsset(path, null);
        foreach (var i in Imports.Where(i => S(i!, "path").Equals(path, StringComparison.OrdinalIgnoreCase) || (Folder + S(i!, "path")).Equals(path, StringComparison.OrdinalIgnoreCase)).ToList()) Imports.Remove(i);
        if (Script.Mentions(path.Replace(@"\", @"\\"))) Warnings.Add($"{path} ещё упоминается в скрипте"); if (st.Json("placed/sounds.json")?["sounds"]?.AsArray().Any(s => S(s!, "path").Equals(path, StringComparison.OrdinalIgnoreCase)) == true) throw new UserError("IN_USE", $"{path} играет звук карты", "sound.remove");
    }

    void IconAdd(OpArgs a)
    {
        var name = a.Need("name"); if (!Regex.IsMatch(name, "^[A-Za-z0-9_]{1,40}$")) throw new UserError("BAD_NAME", $"имя иконки {name}: латинские буквы, цифры и _"); bool passive = a.Bool("passive") ?? false, replace = a.Bool("replace") ?? false; var pic = Picture.Load(Source(a.Need("source")), 64, 64);
        if (pic.Alpha) pic = pic with { Px = pic.Px.Select(p => { int k = (int)((uint)p >> 24); return unchecked((int)0xFF000000) | (p >> 16 & 255) * k / 255 << 16 | (p >> 8 & 255) * k / 255 << 8 | (p & 255) * k / 255; }).ToArray() };
        var on = passive ? pic : pic.Bevel(); var p = passive ? "PASBTN" : "BTN"; var dir = passive ? "PassiveButtons" : "CommandButtons"; if (HasFile($@"ReplaceableTextures\{dir}\{p}{name}.blp") && st.Asset($@"ReplaceableTextures\{dir}\{p}{name}.blp") is null && !replace) throw new UserError("EXISTS", $"иконка {name} уже есть в игре: возьми другое имя", "replace: true");
        Put($@"ReplaceableTextures\{dir}\{p}{name}.blp", on.Blp(), replace); Put($@"ReplaceableTextures\CommandButtonsDisabled\DIS{p}{name}.blp", on.Disabled().Blp(), replace);
    }

    /// <summary>Текстуры могли прийти позже модели в той же пачке, поэтому смотрим в конце.</summary>
    void CheckModels() { foreach (var p in _models.Distinct()) if (st.Asset(p) is { } d) { var m = Mdx.Read(d); foreach (var w in Checker.ModelProblems(m, Found)) Warnings.Add($"{p}: {w}"); if (m.Animations.Count == 0) Warnings.Add($"{p}: в модели нет анимаций, годится только для декораций"); else if (!m.Animations.Any(n => n.StartsWith("stand", StringComparison.OrdinalIgnoreCase))) Warnings.Add($"{p}: нет анимации Stand, есть: {string.Join(", ", m.Animations.Take(8))}"); } }

    // ---------- модель из OBJ ----------
    void Obj(OpArgs a, string source, byte[] data, string path, int limit, bool replace)
    {
        double? height = a.Num("height"), scale = a.Num("scale"); if (height is not null && scale is not null) throw new UserError("BAD_VALUE", "нужно что-то одно: height или scale"); if (height <= 0 || scale <= 0) throw new UserError("BAD_VALUE", "height и scale больше нуля"); var up = a.Str("up") ?? "y"; if (up is not ("y" or "z")) throw new UserError("BAD_VALUE", "up: y (обычно) или z"); double turn = (a.Num("turn") ?? 0) * Math.PI / 180;
        string dir = Path.GetDirectoryName(Path.IsPathRooted(source) ? source : File.Exists(source) ? Path.GetFullPath(source) : st.Project.At(source))!; var v = new List<float[]>(); var vt = new List<float[]>(); var vn = new List<float[]>(); var libs = new List<string>(); var faces = new Dictionary<string, List<(int V, int T, int N)[]>>(); string mat = "";
        float[] P(string[] f, int n) { var r = new float[n]; for (int i = 0; i < n; i++) if (f.Length <= i + 1 || !float.TryParse(f[i + 1], CultureInfo.InvariantCulture, out r[i]) || !float.IsFinite(r[i])) throw new InvalidDataException($"OBJ: плохая строка {string.Join(' ', f)}"); return r; }
        float[] Turn(float[] p) { var (x, y, z) = up == "y" ? (p[0], -p[2], p[1]) : (p[0], p[1], p[2]); return [(float)(x * Math.Cos(turn) - y * Math.Sin(turn)), (float)(x * Math.Sin(turn) + y * Math.Cos(turn)), z]; }
        foreach (var line in System.Text.Encoding.UTF8.GetString(data).Split('\n'))
        {
            var f = line.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries); if (f.Length == 0) continue;
            switch (f[0])
            {
                case "v": v.Add(Turn(P(f, 3))); break; case "vt": vt.Add(P(f, 2)); break; case "vn": vn.Add(Turn(P(f, 3))); break; case "mtllib": libs.Add(line.Trim()[7..].Trim()); break; case "usemtl": mat = line.Trim()[6..].Trim(); break;
                case "f":
                    int At(string s, int n) { if (s == "") return -1; int i = int.TryParse(s, out var q) ? q < 0 ? n + q : q - 1 : -1; return i >= 0 && i < n ? i : throw new InvalidDataException($"OBJ: грань ссылается на точку {s}, которой нет"); }
                    var c = f[1..].Select(s => s.Split('/')).Select(s => (At(s[0], v.Count), s.Length > 1 ? At(s[1], vt.Count) : -1, s.Length > 2 ? At(s[2], vn.Count) : -1)).ToArray(); if (!faces.TryGetValue(mat, out var l)) faces[mat] = l = []; for (int i = 2; i < c.Length; i++) l.Add([c[0], c[i - 1], c[i]]); break;
            }
        }
        if (faces.Values.Sum(l => l.Count) == 0) throw new UserError("BAD_MODEL", "в OBJ нет граней");
        var used = faces.Values.SelectMany(l => l).SelectMany(t => t).Select(t => t.V).Distinct().Select(i => v[i]).ToList(); double low = used.Min(p => p[2]), tall = used.Max(p => p[2]) - low; if (height is not null && tall <= 0) throw new UserError("BAD_VALUE", "модель плоская, height не подходит: задай scale"); float k = (float)(scale ?? (height ?? 128) / (tall > 0 ? tall : 128));
        var mats = Materials(libs.Select(l => Path.Combine(dir, l))); var name = Path.GetFileNameWithoutExtension(path); var parts = new List<Mdx.Part>(); int part = 0;
        foreach (var (m, tris) in faces)
        {
            string? tex = null; bool alpha = false;
            if (!Regex.IsMatch(m, "team", RegexOptions.IgnoreCase))
            {
                var mt = mats.GetValueOrDefault(m); Picture pic; if (mt.Map is { } f && !File.Exists(f)) throw new UserError("NOT_FOUND", $"нет текстуры {f} материала {m}"); pic = mt.Map is null ? Picture.Solid(mt.Color ?? 0xB0B0B0) : Is(mt.Map, ".png", ".jpg", ".jpeg", ".bmp") ? Picture.Load(File.ReadAllBytes(mt.Map), null, null, limit) : throw new UserError("UNSUPPORTED", $"текстура {Path.GetFileName(mt.Map)}: для OBJ нужна PNG, JPG или BMP");
                tex = $"{path[..^4]}_{++part}.blp"; alpha = pic.Alpha; Put(tex, pic.Blp(), replace);
            }
            var g = new Mdx.Part(tex, alpha, [], [], [], []); var seen = new Dictionary<(int, int, int), ushort>(); void Close() { if (g.Index.Count > 0) parts.Add(g); }
            foreach (var t in tris)
            {
                if (g.Points.Count > 65000) { Close(); g = new(tex, alpha, [], [], [], []); seen.Clear(); } float[] p = v[t[0].V], q = v[t[1].V], r = v[t[2].V]; float[] n = Unit([(q[1] - p[1]) * (r[2] - p[2]) - (q[2] - p[2]) * (r[1] - p[1]), (q[2] - p[2]) * (r[0] - p[0]) - (q[0] - p[0]) * (r[2] - p[2]), (q[0] - p[0]) * (r[1] - p[1]) - (q[1] - p[1]) * (r[0] - p[0])]);
                foreach (var c in t)
                {
                    if (c.N < 0 || !seen.TryGetValue(c, out var i)) { i = (ushort)g.Points.Count; if (c.N >= 0) seen[c] = i; g.Points.Add([v[c.V][0] * k, v[c.V][1] * k, (float)(v[c.V][2] - low) * k]); g.Normals.Add(c.N < 0 ? n : Unit(vn[c.N])); g.Uv.Add(c.T < 0 ? [0, 0] : [vt[c.T][0], 1 - vt[c.T][1]]); } g.Index.Add(i);
                }
            }
            Close();
        }
        if (parts.Sum(p => p.Points.Count) is > 8000 and var total) Warnings.Add($"{name}: точек {total}, у моделей игры их обычно до 2000: много таких юнитов замедлят игру"); Put(path, Mdx.Build(name, parts), replace); _models.Add(path);
    }
    static float[] Unit(float[] n) { var l = MathF.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]); return l > 1e-12 ? [n[0] / l, n[1] / l, n[2] / l] : [0, 0, 1]; }
    static Dictionary<string, (string? Map, int? Color)> Materials(IEnumerable<string> files)
    {
        var r = new Dictionary<string, (string? Map, int? Color)>(); var m = "";
        foreach (var file in files.Where(File.Exists)) foreach (var line in File.ReadLines(file).Select(l => l.Trim()))
            if (line.StartsWith("newmtl ")) r[m = line[7..].Trim()] = default; else if (line.StartsWith("map_Kd ") && r.TryGetValue(m, out var x)) r[m] = (Path.Combine(Path.GetDirectoryName(file)!, line[7..].Trim()), x.Color);
            else if (line.StartsWith("Kd ") && r.TryGetValue(m, out x) && line[3..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(s => float.TryParse(s, CultureInfo.InvariantCulture, out var f) ? (int)(Math.Pow(Math.Clamp(f, 0, 1), 1 / 2.2) * 255) : 128).ToArray() is { Length: >= 3 } c) r[m] = (x.Map, c[0] << 16 | c[1] << 8 | c[2]);
        return r;
    }

    // ---------- звуки ----------
    JsonArray Sounds => Rows("placed/sounds.json", "sounds", 1);
    static string Q(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "|n") + "\"";
    void EnsureInit(string fn, params string[] before)
    {
        if (Script.Function(fn) is null) Script.Replace([], $"function {fn} takes nothing returns nothing\nendfunction\n", "main");
        if (!Script.Calls("main", fn)) Script.AddLine("main", $"call {fn}(  )", before.FirstOrDefault(b => Script.Calls("main", b)) ?? "InitBlizzard", true);
    }
    void SoundAdd(OpArgs a)
    {
        var n = NewName(a.Need("name")); var g = "gg_snd_" + J(n); if (Sounds.Any(s => S(s!, "name") == g) || Script.HasGlobal(g)) throw new UserError("EXISTS", $"звук {n} уже есть", "sound.remove"); string? source = a.Str("source"), path = a.Str("path"); bool replace = a.Bool("replace") ?? false; if (source is null && path is null) throw new UserError("MISSING", "нужен source (свой файл) или path (файл игры или карты)");
        if (source is not null) { if (!Is(source, ".wav", ".mp3")) throw new UserError("UNSUPPORTED", "звук: WAV или MP3"); path = Archive(path ?? Folder + J(n) + Path.GetExtension(source).ToLowerInvariant()); var bytes = Source(source); Audio.Read(bytes); Put(path, bytes, replace); }
        path = path!.Replace('/', '\\'); var data = (st.Assets.ContainsKey(path) ? st.Asset(path) : game.Read(path)) ?? throw new UserError("NOT_FOUND", $"нет файла {path} ни в карте, ни в игре"); var au = Audio.Read(data); if (au.Problem is { } bad) Warnings.Add($"{n}: {bad}");
        bool music = a.Bool("music") ?? false, loop = a.Bool("loop") ?? false, is3d = a.Bool("is3d") ?? false; int volume = a.Int("volume") ?? 127; double pitch = a.Num("pitch") ?? 1; if (volume is < 0 or > 127) throw new UserError("BAD_VALUE", "volume: от 0 до 127"); if (pitch is < 0.1 or > 4) throw new UserError("BAD_VALUE", "pitch: от 0.1 до 4, 1 - как есть");
        if (music && (loop || is3d)) throw new UserError("BAD_VALUE", "музыка играет через PlayMusic и повторяется сама: loop и is3d не нужны"); if (is3d && au.Channels > 1) Warnings.Add($"{n}: для звука в точке карты нужен моно файл, стерео игра в пространстве не расположит");
        var o = new JsonObject { ["name"] = g, ["path"] = path }; if (is3d) o["eax"] = "DefaultEAXON"; o["flags"] = (loop ? 1 : 0) + (is3d ? 6 : 0) + (music ? 8 : 0); o["fadeIn"] = 10; o["fadeOut"] = 10; o["volume"] = volume; o["pitch"] = pitch; o["u1"] = 0; o["u2"] = 8; o["channel"] = 0; o["minDistance"] = is3d ? 600 : 0; o["maxDistance"] = 10000; o["cutoff"] = 3000; o["u3"] = 0; o["u4"] = 0; o["u5"] = 127; o["u6"] = 0; o["u7"] = 0; o["u8"] = 0; Sounds.Add((JsonNode)o);
        Script.AddGlobal(music ? $"string                  {g}" : $"sound                   {g} = null"); EnsureInit("InitSounds", "CreateRegions", "CreateCameras", "CreateAllDestructables", "CreateAllItems", "CreateAllUnits", UnitsFn); static string B(bool b) => b ? "true" : "false";
        void L(string s) => Script.AddLine("InitSounds", s); if (music) L($"set {g} = {Q(path)}");
        else { L($"set {g} = CreateSound( {Q(path)}, {B(loop)}, {B(is3d)}, {B(is3d)}, 10, 10, {(is3d ? "\"DefaultEAXON\"" : "\"\"")} )"); L($"call SetSoundDuration( {g}, {au.Ms} )"); L($"call SetSoundChannel( {g}, 0 )"); L($"call SetSoundVolume( {g}, {volume} )"); L($"call SetSoundPitch( {g}, {N(pitch, "0.0##")} )"); if (is3d) { L($"call SetSoundDistances( {g}, 600.0, 10000.0 )"); L($"call SetSoundDistanceCutoff( {g}, 3000.0 )"); } }
        New("sound", g);
    }
    JsonObject Sound(string n) => Sounds.FirstOrDefault(s => S(s!, "name") == n || S(s!, "name") == "gg_snd_" + J(n))?.AsObject() ?? throw new UserError("NOT_FOUND", $"нет звука {n}", Close(n, Sounds.Select(s => S(s!, "name"))));
    void SoundRemove(OpArgs a)
    {
        var o = Sound(a.Need("name")); var g = S(o, "name"); Script.RemoveLines("InitSounds", $@"^\s*(set\s+{g}\s*=|call\s+SetSound\w+\(\s*{g}\b)"); Script.RemoveGlobal(g); if (Script.Count(g) is > 0 and var c) throw new UserError("IN_USE", $"звук {g} ещё упоминается в скрипте: {c} раз"); Sounds.Remove(o);
    }
    int SoundMs(JsonObject o) => S(o, "path") is var p && (st.Assets.ContainsKey(p) ? st.Asset(p) : game.Read(p)) is { } d ? Audio.Read(d).Ms : throw new UserError("NOT_FOUND", $"нет файла {p}");
}
