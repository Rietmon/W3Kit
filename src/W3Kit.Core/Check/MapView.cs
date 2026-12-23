using System.Text.Json;
using System.Text.Json.Nodes;
using W3Kit.Edit;
using W3Kit.Formats;
using W3Kit.Project;

namespace W3Kit.Check;

/// <summary>The map as the checks see it: a project with edits or the source archive.</summary>
public sealed record MapView(Func<string, JsonObject?> Json, Func<string?> Script, Func<string, byte[]?> Terrain, Func<string, bool> HasFile, Func<string, byte[]?> Read)
{
    public static MapView Of(Staging st, string? script, Mpq source)
    {
        var p = st.Project; var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var gone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in p.Meta["files"]!.AsArray()) { var a = f!["archive"]!.GetValue<string>(); if (File.Exists(p.At(f["path"]!.GetValue<string>()))) files.Add(a); else gone.Add(a); }
        foreach (var top in new[] { "assets", "raw" }) if (Directory.Exists(p.At(top))) foreach (var f in Directory.EnumerateFiles(p.At(top), "*", SearchOption.AllDirectories)) files.Add(Path.GetRelativePath(p.At(top), f).Replace('/', '\\'));
        foreach (var (a, on) in st.Assets) if (on) { files.Add(a); gone.Remove(a); } else { files.Remove(a); gone.Add(a); }
        return new(st.Json, () => script is null ? null : st.Text(script), n => st.Bytes("terrain/" + n), n => files.Contains(n) || !gone.Contains(n) && source.Has(n), st.Asset);
    }
    public static MapView Of(Mpq a)
    {
        var cache = new Dictionary<string, JsonObject?>();
        JsonObject? Load(string rel)
        {
            try
            {
                if (rel == MapFiles.Strings) return a.Read(MapFiles.Wts) is { } w ? Wts.Decode(w) : null;
                return MapFiles.Json.FirstOrDefault(c => c.Path == rel) is { } c && a.Read(c.Archive) is { Length: > 0 } d ? BinJson.Parse(BinJson.Format(BinJson.Decode(d, c.Format))) : null;
            }
            catch (Exception e) when (e is InvalidDataException or JsonException) { return null; }
        }
        return new(r => cache.TryGetValue(r, out var o) ? o : cache[r] = Load(r), () => MapFiles.Script.Where(a.Has).Select(s => BinJson.FromBytes(a.Read(s)!)).FirstOrDefault(), a.Read, a.Has, a.Read);
    }
}
