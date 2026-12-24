using System.Text;
using W3Kit.Formats;

namespace W3Kit.Game;

public sealed record Kind(string Name, string Meta, string[] Tables, string NameField, string File);
public sealed record Field(string Id, string Name, string Slk, int Index, int Repeat, int Data, string Label, string Type, string Category, string Specific, bool Item, bool Unit);

/// <summary>Client data: tables, texts, field schemas. Map files can be laid over it.</summary>
public sealed class GameData : IDisposable
{
    public static readonly Kind[] Kinds =
    [
        new("unit", @"Units\UnitMetaData.slk", ["UnitData", "UnitBalance", "UnitUI", "UnitWeapons", "UnitAbilities"], "unam", "units"),
        new("item", @"Units\UnitMetaData.slk", ["ItemData"], "unam", "items"),
        new("ability", @"Units\AbilityMetaData.slk", ["AbilityData"], "anam", "abilities"),
        new("buff", @"Units\AbilityBuffMetaData.slk", ["AbilityBuffData"], "fnam", "buffs"),
        new("upgrade", @"Units\UpgradeMetaData.slk", ["UpgradeData"], "gnam", "upgrades"),
        new("destructable", @"Units\DestructableMetaData.slk", ["DestructableData"], "bnam", "destructables"),
        new("doodad", @"Doodads\DoodadMetaData.slk", ["DoodadData"], "dnam", "doodads"),
    ];
    static readonly string[] ProfileFiles =
    [
        .. from r in new[] { "Campaign", "Human", "Orc", "Undead", "NightElf", "Neutral" } from t in new[] { "Unit", "Ability", "Upgrade" } from k in new[] { "Func", "Strings" } select $@"Units\{r}{t}{k}.txt",
        @"Units\CommonAbilityFunc.txt", @"Units\CommonAbilityStrings.txt", @"Units\ItemFunc.txt", @"Units\ItemStrings.txt", @"Units\ItemAbilityFunc.txt", @"Units\ItemAbilityStrings.txt",
    ];
    /// <summary>Tables that map optimizers put inside the map.</summary>
    public static IEnumerable<string> TableNames => ProfileFiles.Concat(Kinds.SelectMany(k => k.Tables).Select(TablePath));
    static string TablePath(string t) => t == "DoodadData" ? @"Doodads\Doodads.slk" : $@"Units\{t}.slk";

    readonly List<Mpq> _chain = []; readonly Func<string, byte[]?>? _over; readonly string _set;
    readonly Dictionary<string, Slk> _slk = []; Dictionary<string, Dictionary<string, string>>? _profile; Dictionary<string, string>? _we;
    readonly Dictionary<string, List<Field>> _fields = [];

    /// <param name="over">Map files that override the client.</param>
    /// <param name="set">Balance set, see. SetOf.</param>
    public GameData(string dir, Func<string, byte[]?>? over = null, string set = "Custom_V1")
    {
        _over = over; _set = set; Dataset = set;
        foreach (var n in new[] { "War3Patch.mpq", "war3xlocal.mpq", "war3x.mpq", "war3.mpq" })
        {
            var p = Path.Combine(dir, n); if (!File.Exists(p)) { Dispose(); throw new UserError("NO_GAME", $"the game folder has no {n}: {dir}"); }
            _chain.Add(Mpq.Open(p));
        }
    }
    /// <summary>V0 - Reign of Chaos, V1 - The Frozen Throne. The client has no Melee_V1 folder: a TFT melee game uses the common folder Units.</summary>
    public static string SetOf(bool roc, bool melee) => (melee ? "Melee_V" : "Custom_V") + (roc ? 0 : 1);
    public string Dataset { get; }
    public void Dispose() { foreach (var a in _chain.Concat(_sets.Values.SelectMany(x => x))) a.Dispose(); }

    public byte[]? Read(string name)
    {
        if (_over?.Invoke(name) is { } o) return o;
        if (name.StartsWith(@"Units\", StringComparison.OrdinalIgnoreCase)) foreach (var a in _chain) if (a.Has(_set + "\\" + name)) return a.Read(_set + "\\" + name);
        foreach (var a in _chain) if (a.Has(name)) return a.Read(name);
        return null;
    }
    /// <summary>A file with the tileset taken into account: its trees, cliffs and water lie in a separate archive inside the game archive.</summary>
    public byte[]? Read(string name, char tileset)
    {
        if (_over?.Invoke(name) is { } o) return o; if (!_sets.TryGetValue(tileset, out var l)) { _sets[tileset] = l = []; foreach (var a in _chain) if (a.Has(tileset + ".mpq") && a.Read(tileset + ".mpq") is { } b) l.Add(Mpq.Open(b)); }
        foreach (var a in l) if (a.Has(name)) return a.Read(name); return Read(name);
    }
    readonly Dictionary<char, List<Mpq>> _sets = [];
    public bool HasFile(string name) => _over?.Invoke(name) is not null || _chain.Any(a => a.Has(name));
    public string Text(string name) => Read(name) is { } b ? Encoding.UTF8.GetString(b).TrimStart('\uFEFF') : "";
    public TriggerFunctions Triggers() => TriggerFunctions.Parse(Text(@"UI\TriggerData.txt"));

    public Slk Table(string t) { var p = t.Contains('\\') ? t : TablePath(t); return _slk.TryGetValue(p, out var s) ? s : _slk[p] = Slk.Parse(Text(p)); }

    Dictionary<string, Dictionary<string, string>> Profile
    {
        get
        {
            if (_profile is not null) return _profile;
            _profile = [];
            foreach (var f in ProfileFiles)
            {
                Dictionary<string, string>? cur = null;
                foreach (var raw in Text(f).Split('\n'))
                {
                    var l = raw.Trim(); if (l.Length < 3 || l.StartsWith("//")) continue;
                    if (l[0] == '[' && l.IndexOf(']') is > 0 and var e) { var id = l[1..e]; if (!_profile.TryGetValue(id, out cur)) _profile[id] = cur = new(StringComparer.OrdinalIgnoreCase); continue; }
                    int q = l.IndexOf('='); if (q > 0 && cur is not null) cur.TryAdd(l[..q].Trim(), l[(q + 1)..].Trim());
                }
            }
            return _profile;
        }
    }

    /// <summary>WESTRING_* label in the client language.</summary>
    public string Label(string key)
    {
        if (!key.StartsWith("WESTRING")) return key;
        if (_we is null)
        {
            _we = new(StringComparer.OrdinalIgnoreCase);
            foreach (var f in new[] { @"UI\WorldEditStrings.txt", @"UI\WorldEditGameStrings.txt" }) foreach (var l in Text(f).Split('\n')) { int q = l.IndexOf('='); if (q > 0) _we.TryAdd(l[..q].Trim(), l[(q + 1)..].Trim().Trim('"')); }
        }
        for (int i = 0; i < 4 && key.StartsWith("WESTRING") && _we.TryGetValue(key, out var v); i++) key = v;
        return key;
    }

    public static Kind KindOf(string n) => Kinds.FirstOrDefault(k => k.Name == n || k.File == n) ?? throw new UserError("UNKNOWN_KIND", $"no object kind {n}", Kinds.Select(k => k.Name).ToArray());

    public List<Field> Fields(Kind k)
    {
        if (_fields.TryGetValue(k.Name, out var r)) return r;
        r = []; var t = Table(k.Meta); int I(string id, string c) => int.TryParse(t.Get(id, c), out int n) ? n : 0;
        foreach (var id in t.Ids)
        {
            bool item = I(id, "useItem") == 1, unit = I(id, "useUnit") + I(id, "useHero") + I(id, "useBuilding") > 0;
            if (k.Name == "item" && !item || k.Name == "unit" && !unit) continue;
            r.Add(new(id, t.Get(id, "field") ?? "", t.Get(id, "slk") ?? "", I(id, "index"), I(id, "repeat"), I(id, "data"), Label(t.Get(id, "displayName") ?? ""), t.Get(id, "type") ?? "", t.Get(id, "category") ?? "", t.Get(id, "useSpecific") ?? "", item, unit));
        }
        return _fields[k.Name] = r;
    }
    public Field? FieldOf(Kind k, string id) => Fields(k).FirstOrDefault(f => f.Id == id);

    public IEnumerable<string> Ids(Kind k) => Table(k.Tables[0]).Ids;
    public bool Has(Kind k, string id) => Table(k.Tables[0]).Has(id);
    /// <summary>Kinds whose texts and icons the game keeps in one store, by id.</summary>
    public static bool SharesTexts(Kind k) => k.Name is "unit" or "item" or "ability" or "buff" or "upgrade";
    ILookup<string, string>? _byName;
    /// <summary>
    /// A game id that differs from this one only in letter case. The game counts list values (animations, tips, requirements) ignoring case,
    /// but reads them by the exact id: with ADEV on the map it finds a list for the stock Adev, gets no string and crashes at the end of loading.
    /// </summary>
    public string? Twin(string id) => (_byName ??= Kinds.Where(SharesTexts).SelectMany(Ids).Distinct().ToLookup(x => x, StringComparer.OrdinalIgnoreCase))[id].FirstOrDefault(x => x != id);
    public int Levels(Kind k, string id) => k.Name is "ability" or "upgrade" && int.TryParse(Table(k.Tables[0]).Get(id, k.Name == "ability" ? "levels" : "maxlevel"), out int n) ? Math.Max(1, n) : 1;

    /// <summary>Field value of a client object. level starts from 1, fields without levels ignore it.</summary>
    public string? Value(Kind k, string id, Field f, int level = 1)
    {
        if (f.Slk == "Profile")
        {
            if (!Profile.TryGetValue(id, out var s) || !s.TryGetValue(f.Name, out var v)) return null;
            var parts = Split(v);
            if (f.Repeat > 0) return parts.ElementAtOrDefault(level - 1) ?? parts.LastOrDefault();
            if (Fields(k).Count(x => x.Slk == f.Slk && x.Name == f.Name) > 1) return parts.ElementAtOrDefault(f.Index);
            return parts.Count == 1 ? parts[0] : v;
        }
        var col = f.Data > 0 ? $"Data{(char)('A' + f.Data - 1)}{level}" : f.Repeat > 0 ? k.Name == "doodad" ? $"{f.Name}{level:D2}" : k.Name == "ability" ? f.Name + level : f.Name : f.Name;
        var t = k.Tables.Contains(f.Slk) ? f.Slk : k.Tables[0]; var r = Table(t).Get(id, col);
        // The table has 4 levels, after that the game repeats the last one.
        if (r is null && level > 4 && k.Name == "ability") return Value(k, id, f, 4);
        return r?.Trim() is null or "-" or "_" ? null : r;
    }
    static List<string> Split(string v)
    {
        var r = new List<string>(); var sb = new StringBuilder(); bool q = false;
        foreach (var c in v) if (c == '"') q = !q; else if (c == ',' && !q) { r.Add(sb.ToString()); sb.Clear(); } else sb.Append(c);
        r.Add(sb.ToString()); return r;
    }
    public string Name(Kind k, string id) => FieldOf(k, k.NameField) is { } f && Value(k, id, f) is { Length: > 0 } v ? Label(v)
        : k.Name == "buff" && Fields(k).FirstOrDefault(x => x.Name == "Bufftip") is { } b && Value(k, id, b) is { } w ? w : Table(k.Tables[0]).Get(id, "comments") ?? id;
}
