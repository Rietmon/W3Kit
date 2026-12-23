using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace W3Kit.Edit;

/// <summary>Параметры одной операции. Лишний ключ - ошибка: опечатка не должна пройти молча.</summary>
public sealed class OpArgs(JsonObject o)
{
    readonly HashSet<string> _used = ["op"];
    static UserError Bad(string k, string need) => new("BAD_VALUE", $"{k}: нужно {need}");
    public bool Has(string k) { if (!o.ContainsKey(k)) return false; _used.Add(k); return true; }
    public JsonNode? Node(string k) { _used.Add(k); return o[k]; }
    public string? Str(string k) => Node(k) is not { } n ? null : n.GetValueKind() == JsonValueKind.String ? n.GetValue<string>() : n.GetValueKind() == JsonValueKind.Number ? n.ToJsonString() : throw Bad(k, "строка");
    public string Need(string k) => Str(k) is { Length: > 0 } s ? s : throw new UserError("MISSING", $"нужен параметр {k}");
    public double? Num(string k) => Node(k) is not { } n ? null : ToNum(n) ?? throw Bad(k, "число");
    public int? Int(string k) => Num(k) is not { } d ? null : d == Math.Floor(d) && Math.Abs(d) < int.MaxValue ? (int)d : throw Bad(k, "целое число");
    public bool? Bool(string k) => Node(k) is not { } n ? null : n.GetValueKind() switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => throw Bad(k, "true или false") };
    public double[]? Nums(string k, int count) => Node(k) is not { } n ? null : n is JsonArray a && a.Count == count && a.Select(x => x is null ? null : ToNum(x)).ToArray() is var v && v.All(x => x is not null) ? v.Select(x => x!.Value).ToArray() : throw Bad(k, $"массив из {count} чисел");
    public JsonObject? Obj(string k) => Node(k) is not { } n ? null : n as JsonObject ?? throw Bad(k, "объект {поле: значение}");
    public static double? ToNum(JsonNode n) => n.GetValueKind() == JsonValueKind.Number && double.TryParse(n.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : null;
    public void Done() { foreach (var (k, _) in o) if (!_used.Contains(k)) throw new UserError("UNKNOWN_KEY", $"у операции {o["op"]} нет параметра {k}", _used.Where(u => u != "op").ToArray()); }
}
