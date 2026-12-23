using System.Globalization;
using System.Text.RegularExpressions;

namespace W3Kit.Edit;

/// <summary>Targeted editing of war3map.j. Untouched lines stay byte for byte.</summary>
public sealed partial class JassScript
{
    readonly List<string> _l = []; readonly string _eol;

    public JassScript(string text)
    {
        // Optimized maps may mix line endings: each line keeps its own.
        int crlf = 0, lf = 0, cr = 0;
        for (int p = 0; p < text.Length;)
        {
            int e = text.AsSpan(p).IndexOfAny('\r', '\n'); if (e < 0) { _l.Add(text[p..]); break; }
            e += p; if (text[e] == '\n') { lf++; e++; } else if (e + 1 < text.Length && text[e + 1] == '\n') { crlf++; e += 2; } else { cr++; e++; }
            _l.Add(text[p..e]); p = e;
        }
        _eol = lf > crlf ? "\n" : "\r\n"; // a lone \r does not end a comment
    }
    public override string ToString() => string.Concat(_l);

    static string Trim(string s) => s.Trim().TrimStart('\uFEFF');
    [GeneratedRegex(@"^\s*(?:constant\s+)?function\s+(\w+)\s+takes\b")] private static partial Regex Head();
    public static string? FunctionName(string line) => Head().Match(line) is { Success: true } m ? m.Groups[1].Value : null;
    public static List<string> FunctionNames(string text) => text.Split('\n', '\r').Select(FunctionName).OfType<string>().ToList();

    public (int From, int To)? Function(string name)
    {
        for (int i = 0; i < _l.Count; i++) if (FunctionName(_l[i]) == name) { int e = i; while (e < _l.Count && !Trim(_l[e]).StartsWith("endfunction")) e++; return e < _l.Count ? (i, e) : null; }
        return null;
    }
    public List<string> Functions() => _l.Select(FunctionName).OfType<string>().ToList();
    /// <summary>The function that contains the line (from zero) and the line number inside it from one.</summary>
    public (string? Name, int Line) Where(int line)
    {
        for (int i = Math.Min(line, _l.Count - 1); i >= 0; i--) { if (i < line && Trim(_l[i]).StartsWith("endfunction")) break; if (FunctionName(_l[i]) is { } n) return (n, line - i + 1); }
        return (null, 0);
    }
    IEnumerable<string> Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n').Split('\n').Select(l => l + _eol);
    void Insert(int at, string text) { if (at > 0 && _l[at - 1][^1] is not ('\n' or '\r')) _l[at - 1] += _eol; _l.InsertRange(at, Lines(text)); }

    /// <summary>Place for new code: before the first of the named functions.</summary>
    int Before(params string[] names) { foreach (var n in names) if (Function(n) is { } f) { int i = f.From; while (i > 0 && Trim(_l[i - 1]).StartsWith("//")) i--; return i; } throw new UserError("BAD_SCRIPT", "the script has no function main"); }

    /// <summary>Replaces a set of functions with text. New ones take the place of the old, or go before before.</summary>
    public void Replace(IEnumerable<string> old, string? text, params string[] before)
    {
        int at = -1;
        foreach (var n in old.Distinct()) if (Function(n) is { } f) { _l.RemoveRange(f.From, f.To - f.From + 1); at = at < 0 ? f.From : f.From < at ? Math.Min(f.From, at) : at; }
        if (text is not null) Insert(at >= 0 ? at : Before(before), text);
    }

    // ---------- globals ----------
    IEnumerable<(int From, int To)> Blocks() { for (int i = 0; i < _l.Count; i++) if (Trim(_l[i]) == "globals") { int e = i; while (e < _l.Count && Trim(_l[e]) != "endglobals") e++; yield return (i, e); i = e; } }
    int Global(string name) { var r = new Regex($@"^\s*(?:constant\s+)?\w+\s+(?:array\s+)?{Regex.Escape(name)}\s*(=|$|//)"); foreach (var (f, t) in Blocks()) for (int i = f + 1; i < t; i++) if (r.IsMatch(_l[i].TrimEnd())) return i; return -1; }
    public bool HasGlobal(string name) => Global(name) >= 0;
    public void AddGlobal(string line)
    {
        var b = Blocks().ToList(); if (b.Count > 0) { Insert(b[0].To, "    " + line); return; }
        int i = _l.FindIndex(l => FunctionName(l) is not null); Insert(Math.Max(i, 0), $"globals\n    {line}\nendglobals\n");
    }
    public void RemoveGlobal(string name) { int i = Global(name); if (i >= 0) _l.RemoveAt(i); }
    public bool Mentions(string text) => _l.Any(l => l.Contains(text, StringComparison.OrdinalIgnoreCase));
    public int Count(string word) { var r = new Regex($@"\b{Regex.Escape(word)}\b"); return _l.Sum(l => r.Count(l)); }

    // ---------- calls ----------
    public bool Calls(string fn, string target) => Function(fn) is { } f && Enumerable.Range(f.From, f.To - f.From).Any(i => Regex.IsMatch(_l[i], $@"^\s*call\s+{Regex.Escape(target)}\s*\("));
    /// <summary>Adds a line to a function: before the call to before, or if there is none, after the locals or at the end.</summary>
    public void AddLine(string fn, string line, string? before = null, bool start = false)
    {
        var f = Function(fn) ?? throw new UserError("BAD_SCRIPT", $"the script has no function {fn}"); int at = f.To;
        if (before is not null) for (int i = f.From; i < f.To; i++) if (Regex.IsMatch(_l[i], $@"^\s*call\s+{before}\s*\(")) { Insert(i, "    " + line); return; }
        if (start) { at = f.From + 1; for (int i = at; i < f.To; i++) if (Trim(_l[i]).StartsWith("local ")) at = i + 1; }
        Insert(at, "    " + line);
    }
    /// <summary>Removes lines only inside a function.</summary>
    public int RemoveLines(string fn, string regex) { int n = 0; if (Function(fn) is { } f) for (int i = f.To - 1; i > f.From; i--) if (Regex.IsMatch(_l[i], regex)) { _l.RemoveAt(i); n++; } return n; }
    public int RemoveLines(string regex) => _l.RemoveAll(l => Regex.IsMatch(l, regex));
    public int ReplaceAll(string regex, string to) { int n = 0; for (int i = 0; i < _l.Count; i++) if (Regex.IsMatch(_l[i], regex)) { _l[i] = Regex.Replace(_l[i], regex, _ => to); n++; } return n; }
    /// <summary>Replacement with groups: $1 and so on.</summary>
    public int ReplaceGroups(string regex, string to) { int n = 0; for (int i = 0; i < _l.Count; i++) if (Regex.IsMatch(_l[i], regex)) { _l[i] = Regex.Replace(_l[i], regex, to); n++; } return n; }

    // ---------- units and items ----------
    [GeneratedRegex(@"\bCreate(?:Unit|Item)\w*\s*\(")] private static partial Regex Create();
    public sealed record Creation(int Line, int End, bool Simple, List<(int At, int Len, string Text)> Args, bool Item);

    static List<(int, int, string)> SplitArgs(string l, int open)
    {
        var r = new List<(int, int, string)>(); int depth = 0, from = open + 1; bool q = false;
        for (int i = open; i < l.Length; i++)
        {
            char c = l[i]; if (c == '"' && l[i - 1] != '\\') q = !q; if (q) continue;
            if (c == '(') depth++;
            if (c == ')' && --depth == 0 || c == ',' && depth == 1) { int a = from, b = i; while (a < b && l[a] == ' ') a++; while (b > a && l[b - 1] == ' ') b--; r.Add((a, b - a, l[a..b])); from = i + 1; if (depth == 0) break; }
        }
        return r;
    }
    static double? Num(string s) => double.TryParse(s.Replace(" ", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

    /// <summary>All points where the script creates units and items.</summary>
    public List<(double X, double Y)> Creations()
    {
        var r = new List<(double, double)>();
        foreach (var l in _l) { if (!l.Contains("Create")) continue; var m = Create().Match(l); if (!m.Success) continue; var a = SplitArgs(l, m.Index + m.Length - 1); int c = m.Value.StartsWith("CreateItem") ? 1 : 2; if (a.Count > c + 1 && Num(a[c].Item3) is { } x && Num(a[c + 1].Item3) is { } y) r.Add((x, y)); }
        return r;
    }
    /// <summary>The script line that creates a unit or item at this point.</summary>
    public Creation? FindCreation(string id, double x, double y, double? facing)
    {
        Creation? best = null; double bestErr = double.MaxValue;
        for (int i = 0; i < _l.Count; i++)
        {
            if (!_l[i].Contains("Create")) continue; var m = Create().Match(_l[i]); if (!m.Success) continue;
            bool item = m.Value.StartsWith("CreateItem"); var a = SplitArgs(_l[i], m.Index + m.Length - 1); int c = item ? 1 : 2; if (a.Count <= c + 1) continue;
            if (Num(a[c].Item3) is not { } ax || Num(a[c + 1].Item3) is not { } ay || Math.Abs(ax - x) > 0.11 || Math.Abs(ay - y) > 0.11) continue;
            var type = a[c - 1].Item3; bool literal = type.StartsWith('\''); if (literal && type != $"'{id}'") continue;
            double err = literal ? 0 : 1000; if (!item && facing is { } f && a.Count > 4 && Num(a[4].Item3) is { } af) err += Math.Abs(((af - f) % 360 + 540) % 360 - 180);
            if (err >= bestErr) continue;
            int e = i + 1; bool simple = literal; if (!item) for (; e < _l.Count; e++) { var t = Trim(_l[e]); if (!(t.StartsWith("call ") || t.StartsWith("set ")) || Create().IsMatch(t) || t.Contains("ChooseRandom") || t.Contains("unitID")) break; }
            if (_l[i].Contains("gg_")) simple = false;
            best = new(i, e, simple, a, item); bestErr = err;
        }
        return best;
    }
    public void SetArg(Creation c, int arg, string value) { var (at, len, _) = c.Args[arg]; _l[c.Line] = _l[c.Line][..at] + value + _l[c.Line][(at + len)..]; int d = value.Length - len; for (int i = arg + 1; i < c.Args.Count; i++) c.Args[i] = (c.Args[i].At + d, c.Args[i].Len, c.Args[i].Text); }
    public void Remove(Creation c) => _l.RemoveRange(c.Line, c.End - c.Line);
}
