namespace W3Kit.Game;

/// <summary>SYLK table: the first row holds column names, the first column holds the id.</summary>
public sealed class Slk
{
    readonly Dictionary<string, Dictionary<string, string>> _rows = []; readonly List<string> _ids = [];
    public IReadOnlyList<string> Ids => _ids;
    public bool Has(string id) => _rows.ContainsKey(id);
    public string? Get(string id, string col) => _rows.TryGetValue(id, out var r) && r.TryGetValue(col, out var v) ? v : null;

    public static Slk Parse(string text)
    {
        var cells = new SortedDictionary<int, Dictionary<int, string>>(); int x = 0, y = 0;
        foreach (var raw in text.Split('\n'))
        {
            var l = raw.TrimEnd('\r'); if (l.Length < 2 || l[0] is not ('C' or 'F') || l[1] != ';') continue;
            int p = 2; string? v = null;
            while (p < l.Length)
            {
                char c = l[p];
                if (c == 'K') { v = l[(p + 1)..]; if (v.StartsWith('"')) { int e = v.LastIndexOf('"'); v = e > 0 ? v[1..e] : v[1..]; } else { int e = v.IndexOf(';'); if (e >= 0) v = v[..e]; } break; }
                int s = l.IndexOf(';', p); if (s < 0) s = l.Length;
                if (c is 'X' or 'Y' && int.TryParse(l.AsSpan(p + 1, s - p - 1), out int n)) { if (c == 'X') x = n; else y = n; }
                p = s + 1;
            }
            if (v is null || l[0] != 'C') continue;
            if (!cells.TryGetValue(y, out var row)) cells[y] = row = []; row[x] = v.Replace(";;", ";");
        }
        var t = new Slk(); if (cells.Count == 0) return t;
        var head = cells.First().Value;
        foreach (var row in cells.Values.Skip(1))
        {
            if (!row.TryGetValue(1, out var id) || id.Length == 0 || t._rows.ContainsKey(id)) continue;
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var (i, v) in row) if (head.TryGetValue(i, out var h)) d.TryAdd(h, v);
            t._rows[id] = d; t._ids.Add(id);
        }
        return t;
    }
}
