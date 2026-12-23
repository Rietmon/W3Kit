using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using W3Kit.Formats;

namespace W3Kit.Project;

/// <summary>Which map file lies where in the project.</summary>
public static partial class MapFiles
{
    public sealed record Codec(string Archive, string Path, Action<BinJson, JsonObject> Format);

    public static readonly Codec[] Json =
    [
        new("war3map.w3i", "info.json", Codecs.Info),
        new("war3map.w3u", "objects/units.json", Codecs.Objects(false)), new("war3map.w3t", "objects/items.json", Codecs.Objects(false)),
        new("war3map.w3a", "objects/abilities.json", Codecs.Objects(true)), new("war3map.w3h", "objects/buffs.json", Codecs.Objects(false)),
        new("war3map.w3q", "objects/upgrades.json", Codecs.Objects(true)), new("war3map.w3b", "objects/destructables.json", Codecs.Objects(false)),
        new("war3map.w3d", "objects/doodads.json", Codecs.Objects(true)),
        new("war3map.doo", "placed/doodads.json", Codecs.Doodads(false)), new("war3mapUnits.doo", "placed/units.json", Codecs.Units(false)),
        new("war3map.w3r", "placed/regions.json", Codecs.Regions), new("war3map.w3c", "placed/cameras.json", Codecs.Cameras(false)), new("war3map.w3s", "placed/sounds.json", Codecs.Sounds),
        new("war3map.imp", "imports.json", Codecs.Imports), new("war3map.mmp", "icons.json", Codecs.Icons),
    ];
    public const string Wts = "war3map.wts", Wtg = "war3map.wtg", Wct = "war3map.wct";
    public const string Strings = "strings.json", Tree = "triggers/tree.json", Texts = "triggers/texts.json";
    public static readonly string[] Terrain = ["war3map.w3e", "war3map.wpm", "war3map.shd"];
    public static readonly string[] Script = ["war3map.j", @"scripts\war3map.j"];
    public static readonly string[] Required = ["war3map.w3i", "war3map.w3e"];
    /// <summary>Service files of the archive: they do not get into the project, the build keeps them as they were.</summary>
    public static readonly string[] Service = ["(listfile)", "(attributes)", "(signature)"];

    static readonly string[] Other = ["war3mapMap.blp", "war3mapMap.b00", "war3mapMap.tga", "war3mapPreview.tga", "war3mapPreview.blp", "war3mapPath.tga", "war3mapMisc.txt", "war3mapSkin.txt", "war3mapExtra.txt", "war3map.w3o", "conversation.json"];

    /// <summary>Names we managed to learn: standard ones, from the archive list, from the import table, from the script and map data.</summary>
    public static List<string> Names(Mpq a, IEnumerable<string> gameTables)
    {
        var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Add(string n) { n = n.Replace('/', '\\'); if (n.Length is > 0 and < 260 && !all.ContainsKey(n) && a.Has(n)) all[n] = n; }
        byte[]? Read(string n) { try { return a.Read(n); } catch (Exception e) when (e is not OutOfMemoryException) { return null; } }
        foreach (var l in Encoding.UTF8.GetString(Read("(listfile)") ?? []).Split('\r', '\n', ';')) Add(l.Trim());
        foreach (var n in Json.Select(c => c.Archive).Concat([Wts, Wtg, Wct]).Concat(Terrain).Concat(Script).Concat(Other).Concat(gameTables)) Add(n);
        if (Read("war3map.imp") is { Length: > 0 } imp)
            try { foreach (var i in BinJson.Decode(imp, Codecs.Imports)["imports"]!.AsArray()) { var p = i!["path"]!.GetValue<string>(); Add(p); Add(@"war3mapImported\" + p); } } catch (InvalidDataException) { }
        var tried = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var scanned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int pass = 0; pass < 3; pass++)
        {
            var fresh = all.Values.Where(n => Searchable().IsMatch(n) && scanned.Add(n)).ToList(); if (fresh.Count == 0) break;
            foreach (var n in fresh)
                foreach (Match m in Asset().Matches(Encoding.Latin1.GetString(Read(n) ?? [])))
                {
                    var f = m.Value.Replace(@"\\", @"\"); if (!tried.Add(f)) continue; Add(f); Add(@"war3mapImported\" + f);
                    if (f.EndsWith(".mdl", StringComparison.OrdinalIgnoreCase)) { Add(f[..^1] + "x"); Add(f[..^4] + "_Portrait.mdx"); }
                    if (f.EndsWith(".mdx", StringComparison.OrdinalIgnoreCase)) Add(f[..^4] + "_Portrait.mdx");
                    if (f.EndsWith(".tga", StringComparison.OrdinalIgnoreCase)) Add(f[..^3] + "blp");
                    int b = f.LastIndexOf('\\'); if (f.EndsWith(".blp", StringComparison.OrdinalIgnoreCase)) { Add(@"ReplaceableTextures\CommandButtonsDisabled\DIS" + f[(b + 1)..]); }
                }
        }
        return all.Values.Where(n => !Service.Contains(n, StringComparer.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase).ToList();
    }
    [GeneratedRegex(@"\.(j|w3[uatbdhqis]|slk|txt|mdx|imp)$", RegexOptions.IgnoreCase)] private static partial Regex Searchable();
    [GeneratedRegex(@"[A-Za-z0-9_ ()\[\]'!&+.\\/-]{1,200}\.(mdx|mdl|blp|tga|wav|mp3|slk|txt|ai|toc|fdf)", RegexOptions.IgnoreCase)] private static partial Regex Asset();

    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase) { "con", "prn", "aux", "nul", "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9", "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9" };
    /// <summary>Names in the archive are not ours: they must not escape the project folder.</summary>
    public static bool Safe(string n) => n.Split('\\').All(s => s.Length > 0 && s.Trim() == s && !s.EndsWith('.') && s.All(c => c >= ' ' && c < '\uFFFD' && !"<>:\"/|?*".Contains(c)) && !Reserved.Contains(s.Split('.')[0]));
}
