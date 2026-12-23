using System.Text;
using System.Text.Json.Nodes;

namespace W3Kit.Formats;

/// <summary>war3map.wts. An edit changes only the texts of the needed strings: comments and indents stay in place.</summary>
public static class Wts
{
    readonly record struct Entry(string Id, int From, int To);

    static List<Entry> Parse(string t)
    {
        var r = new List<Entry>(); int p = 0; string? id = null;
        int Next(int at) { int e = t.IndexOf('\n', at); return e < 0 ? t.Length : e + 1; }
        while (p < t.Length)
        {
            int e = Next(p); var l = t[p..e].Trim().TrimStart('\uFEFF');
            if (l.StartsWith("STRING ", StringComparison.OrdinalIgnoreCase) && int.TryParse(l[7..].Trim(), out int n)) id = n.ToString();
            else if (id is not null && l.StartsWith('{'))
            {
                int from = e, q = e; while (q < t.Length && !t[q..Next(q)].TrimStart().StartsWith('}')) q = Next(q);
                int to = q; if (to > from && t[to - 1] == '\n') to--; if (to > from && t[to - 1] == '\r') to--;
                r.Add(new(id, from, to)); id = null; e = Next(q);
            }
            p = e;
        }
        return r;
    }
    public static JsonObject Decode(byte[] d)
    {
        var t = BinJson.FromBytes(d); var o = new JsonObject();
        foreach (var e in Parse(t)) o.TryAdd(e.Id, t[e.From..e.To].Replace("\r\n", "\n"));
        return o;
    }
    public static byte[] Encode(JsonObject o, byte[]? original)
    {
        var t = original is null ? "\uFEFF" : BinJson.FromBytes(original); var sb = new StringBuilder(); int p = 0; var seen = new HashSet<string>();
        foreach (var e in Parse(t))
        {
            if (!seen.Add(e.Id)) continue;
            var old = t[e.From..e.To]; var now = o[e.Id]?.GetValue<string>() ?? "";
            if (now == old.Replace("\r\n", "\n")) continue;
            Check(e.Id, now); sb.Append(t, p, e.From - p).Append(now.Replace("\n", "\r\n")); if (e.From == e.To) sb.Append("\r\n"); p = e.To;
        }
        sb.Append(t, p, t.Length - p);
        foreach (var (k, v) in o) if (!seen.Contains(k))
        {
            if (!uint.TryParse(k, out _)) throw new InvalidDataException($"a string id must be a number: {k}");
            var s = v!.GetValue<string>(); Check(k, s); if (sb.Length > 1 && sb[^1] != '\n') sb.Append("\r\n");
            sb.Append("STRING ").Append(k).Append("\r\n{\r\n").Append(s.Replace("\n", "\r\n")).Append("\r\n}\r\n\r\n");
        }
        return BinJson.ToBytes(sb.ToString());
    }
    static void Check(string id, string s) { if (s.Split('\n').Any(l => l.TrimStart().StartsWith('}'))) throw new InvalidDataException($"line {id}: '}}' at the start of a line would close the text too early"); }
}
