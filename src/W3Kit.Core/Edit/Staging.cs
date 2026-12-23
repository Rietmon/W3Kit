using System.Text;
using System.Text.Json.Nodes;
using W3Kit.Formats;
using W3Kit.Project;

namespace W3Kit.Edit;

/// <summary>Edits in memory. All of them reach the disk at once or none do.</summary>
public sealed class Staging(MapProject project)
{
    readonly Dictionary<string, (JsonObject Doc, string Before)> _json = []; readonly Dictionary<string, string?> _text = []; readonly Dictionary<string, byte[]?> _bytes = [];
    public MapProject Project => project;

    public JsonObject? Json(string rel)
    {
        if (_json.TryGetValue(rel, out var d)) return d.Doc;
        if (project.Json(rel) is not { } o) return null;
        _json[rel] = (o, BinJson.Format(o)); return o;
    }
    public JsonObject Json(string rel, Func<JsonObject> create) { if (Json(rel) is { } o) return o; o = create(); _json[rel] = (o, ""); return o; }
    public string? Text(string rel)
    {
        if (_text.TryGetValue(rel, out var t)) return t;
        return File.Exists(project.At(rel)) ? BinJson.FromBytes(File.ReadAllBytes(project.At(rel))) : null;
    }
    public byte[]? Bytes(string rel) => _bytes.TryGetValue(rel, out var b) ? b : File.Exists(project.At(rel)) ? File.ReadAllBytes(project.At(rel)) : null;
    public void SetBytes(string rel, byte[]? data) => _bytes[rel] = data;
    public void SetText(string rel, string? text) => _text[rel] = text;

    // ---------- custom files ----------
    readonly Dictionary<string, bool> _assets = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Map files added (true) and removed (false) in this batch, by archive name.</summary>
    public IReadOnlyDictionary<string, bool> Assets => _assets;
    public byte[]? Asset(string archive) => Bytes(project.AssetPath(archive));
    public void SetAsset(string archive, byte[]? data) { _assets[archive] = data is not null; SetBytes(project.AssetPath(archive), data); }

    public Dictionary<string, byte[]?> Result()
    {
        var r = new Dictionary<string, byte[]?>();
        foreach (var (rel, (doc, before)) in _json) if (BinJson.Format(doc) is var s && s != before) r[rel] = Encoding.UTF8.GetBytes(s);
        foreach (var (rel, t) in _text)
        {
            var old = File.Exists(project.At(rel)) ? File.ReadAllBytes(project.At(rel)) : null; var now = t is null ? null : BinJson.ToBytes(t);
            if (old is null ? now is not null : now is null || !old.AsSpan().SequenceEqual(now)) r[rel] = now;
        }
        foreach (var (rel, b) in _bytes) if (b is null ? File.Exists(project.At(rel)) : !File.Exists(project.At(rel)) || !File.ReadAllBytes(project.At(rel)).AsSpan().SequenceEqual(b)) r[rel] = b;
        return r;
    }
}
