using System.Text.Json;
using System.Text.Json.Nodes;
using W3Kit.Check;
using W3Kit.Edit;
using W3Kit.Formats;
using W3Kit.Project;

namespace W3Kit.Commands;

public sealed partial class Workspace
{
    static string List(IEnumerable<Issue> l) { var a = l.ToList(); return string.Join("\n", a.Take(10).Select(i => $"{i.Rule} {i.Where}: {i.Message}")) + (a.Count > 10 ? $"\n... и ещё {a.Count - 10}" : ""); }
    static List<Issue> Except(List<Issue> now, List<Issue> before)
    {
        // Строка внутри функции могла сместиться, поэтому ошибки JASS сверяем по функции и тексту.
        static string K(Issue i) => i.Rule == "JASS" ? $"{i.Where.Split(':')[0]}|{i.Message}" : i.Key;
        var left = before.GroupBy(K).ToDictionary(g => g.Key, g => g.Count()); var r = new List<Issue>();
        foreach (var i in now) if (left.TryGetValue(K(i), out int n) && n > 0) left[K(i)] = n - 1; else r.Add(i);
        return r;
    }

    /// <summary>Ошибки и предупреждения, которых не было в исходной карте.</summary>
    List<Issue> NewIssues()
    {
        using var src = Project.OpenSource(); var st = new Staging(Project); var was = MapView.Of(src); var now = MapView.Of(st, ScriptPath(), src);
        bool same = was.Script() == now.Script();
        return Except(new Checker(now, MapGame, pjass).Run(!same), new Checker(was, MapGame, pjass).Run(!same));
    }

    /// <param name="all">Вместе с тем, что было в исходной карте.</param>
    public JsonObject Check(bool all, int limit, int offset)
    {
        List<Issue> l;
        if (all) { using var src = Project.OpenSource(); l = new Checker(MapView.Of(new Staging(Project), ScriptPath(), src), MapGame, pjass).Run(); } else l = NewIssues();
        var r = new JsonObject { ["ok"] = !l.Any(i => i.Error), ["errors"] = l.Count(i => i.Error), ["warnings"] = l.Count(i => !i.Error), ["scope"] = all ? "вся карта" : "только появившееся после импорта, вся карта - с all" };
        r["issues"] = new JsonArray(l.Skip(offset).Take(limit).Select(i => (JsonNode)i.Json()).ToArray()); if (offset + limit < l.Count) r["next"] = offset + limit; return r;
    }

    public JsonObject Edit(JsonArray ops, bool dryRun, string? summary)
    {
        if (ops.Count == 0) throw new UserError("BAD_OP", "список операций пуст");
        using var history = new History(Project); _project = MapProject.Open(Project.Root); _mapGame?.Dispose(); _mapGame = null; _objects = null; _strings = null; _fns = null;
        var script = ScriptPath() ?? throw new UserError("NO_SCRIPT", "в карте нет war3map.j");
        var st = new Staging(Project); var ed = new Editor(st, MapGame, script); ed.Apply(ops); var files = st.Result();
        foreach (var c in MapFiles.Json) if (files.TryGetValue(c.Path, out var b) && b is not null)
            try { BinJson.Encode(BinJson.Parse(System.Text.Encoding.UTF8.GetString(b)), c.Format); } catch (Exception e) when (e is InvalidDataException or OverflowException) { throw new UserError("BAD_VALUE", $"{c.Path}: {e.Message}"); }

        bool js = files.ContainsKey(script); using var src = Project.OpenSource();
        var fresh = Except(new Checker(MapView.Of(st, script, src), MapGame, pjass).Run(js), new Checker(MapView.Of(new Staging(Project), script, src), MapGame, pjass).Run(js));
        if (fresh.Any(i => i.Error)) throw new UserError("CHECK_FAILED", "ничего не записано, правка ломает карту:\n" + List(fresh.Where(i => i.Error)));
        if (((int)(OpArgs.ToNum(st.Json("info.json")?["flags"] ?? 0) ?? 0) & 4) != 0 && ops.Any(o => o!["op"]!.GetValue<string>() is var n && !n.StartsWith("map.") && !n.StartsWith("string.") && !n.StartsWith("doodad."))) ed.Warnings.Add("карта помечена как обычная битва (melee), для своей логики сними флаг: map.set с melee: false");

        var r = new JsonObject { ["ok"] = true }; if (dryRun) r["dry_run"] = true;
        r["rev"] = files.Count == 0 || dryRun ? history.Head : history.Commit(files, summary ?? string.Join(", ", ops.GroupBy(o => o!["op"]!.GetValue<string>()).Select(g => g.Count() == 1 ? g.Key : $"{g.Key} x{g.Count()}")));
        r["changed"] = new JsonArray(files.Keys.Order().Select(f => (JsonNode)f).ToArray()); if (ed.Created.Count > 0) r["created"] = ed.Created;
        if (ed.Stale.Count > 0) r["stale"] = new JsonArray(ed.Stale.Select(s => (JsonNode)s).ToArray());
        r["warnings"] = new JsonArray(ed.Warnings.Concat(fresh.Select(i => $"{i.Rule} {i.Where}: {i.Message}")).Take(20).Select(s => (JsonNode)s).ToArray()); return r;
    }

    public JsonObject Undo(bool redo) { using var h = new History(Project); return h.Step(redo); }
    public JsonObject Log(int limit) { using var h = new History(Project); return h.Log(limit); }
}
