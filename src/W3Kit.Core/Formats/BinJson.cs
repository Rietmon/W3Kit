using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace W3Kit.Formats;

/// <summary>
/// Двусторонний кодек: одно описание формата и читает байты в JSON, и пишет JSON в байты.
/// Поля со значением по умолчанию в JSON не попадают.
/// </summary>
public sealed class BinJson
{
    static readonly UTF8Encoding Strict = new(false, true);
    readonly byte[] _in = []; int _pos;
    readonly MemoryStream _out = new();
    public bool Writing { get; }
    public int Pos => _pos;
    public bool End => !Writing && _pos >= _in.Length;

    public BinJson(byte[] data) => _in = data;
    public BinJson() => Writing = true;

    public static JsonObject Decode(byte[] data, Action<BinJson, JsonObject> format)
    {
        var io = new BinJson(data); var o = new JsonObject(); format(io, o);
        int rest = data.Length - io._pos;
        if (rest > 64) throw new InvalidDataException($"лишние {rest} байт в конце");
        if (rest > 0) o["tail"] = Convert.ToHexString(data.AsSpan(io._pos)); // мусор защитников карт храним как есть
        return o;
    }
    public static byte[] Encode(JsonObject o, Action<BinJson, JsonObject> format) { var io = new BinJson(); format(io, o); if (o["tail"] is { } t) io.WriteBytes(Convert.FromHexString(t.GetValue<string>())); return io._out.ToArray(); }

    public ReadOnlySpan<byte> Take(int n)
    {
        if (n < 0 || _pos + (long)n > _in.Length) throw new InvalidDataException($"файл обрывается на {_pos}");
        var s = _in.AsSpan(_pos, n); _pos += n; return s;
    }
    static JsonNode Need(JsonObject o, string k) => o[k] ?? throw new InvalidDataException($"нет поля {k}");
    static T Get<T>(JsonNode n, string k)
    {
        try { return n.GetValue<T>(); } catch (Exception e) when (e is FormatException or InvalidOperationException) { throw new InvalidDataException($"поле {k}: неверное значение {n.ToJsonString()}"); }
    }

    public int RawInt(int v = 0)
    {
        if (!Writing) return BinaryPrimitives.ReadInt32LittleEndian(Take(4));
        Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteInt32LittleEndian(b, v); _out.Write(b); return v;
    }
    public int Int(JsonObject o, string k, int? def = null)
    {
        if (!Writing) { int v = RawInt(); if (v != def) o[k] = v; return v; }
        return RawInt(o[k] is { } n ? Get<int>(n, k) : def ?? Get<int>(Need(o, k), k));
    }
    public int Byte(JsonObject o, string k, int? def = null)
    {
        if (!Writing) { int v = Take(1)[0]; if (v != def) o[k] = v; return v; }
        int w = o[k] is { } n ? Get<int>(n, k) : def ?? Get<int>(Need(o, k), k); _out.WriteByte(checked((byte)w)); return w;
    }
    public void Float(JsonObject o, string k, float? def = null)
    {
        if (!Writing) { float v = BitConverter.Int32BitsToSingle(RawInt()); if (def is null || BitConverter.SingleToInt32Bits(v) != BitConverter.SingleToInt32Bits(def.Value)) o[k] = FloatNode(v); return; }
        RawInt(BitConverter.SingleToInt32Bits(o[k] is { } n ? ToFloat(n, k) : def ?? ToFloat(Need(o, k), k)));
    }
    public static JsonNode FloatNode(float v) => float.IsFinite(v) ? JsonValue.Create(v) : JsonValue.Create("bits:" + BitConverter.SingleToInt32Bits(v).ToString("X8"));
    public static float ToFloat(JsonNode n, string k)
    {
        if (n.GetValueKind() == JsonValueKind.String && n.GetValue<string>() is { } s && s.StartsWith("bits:")) return BitConverter.Int32BitsToSingle(int.Parse(s.AsSpan(5), NumberStyles.HexNumber));
        return Get<float>(n, k);
    }
    /// <summary>В файле радианы, в JSON градусы. Точность подбирается так, чтобы обратный перевод дал те же биты.</summary>
    public void Angle(JsonObject o, string k)
    {
        if (Writing) { double d = Get<double>(Need(o, k), k); RawInt(BitConverter.SingleToInt32Bits((float)(d * Math.PI / 180))); return; }
        float r = BitConverter.Int32BitsToSingle(RawInt()); double deg = r * 180.0 / Math.PI;
        for (int p = 0; p <= 12; p++) { double t = Math.Round(deg, p); if (BitConverter.SingleToInt32Bits((float)(t * Math.PI / 180)) == BitConverter.SingleToInt32Bits(r)) { deg = t; break; } }
        o[k] = deg;
    }
    public string Str(JsonObject o, string k, string? def = null)
    {
        if (!Writing) { string v = RawStr(); if (v != def) o[k] = v; return v; }
        return RawStr(o[k] is { } n ? Get<string>(n, k) : def ?? Get<string>(Need(o, k), k));
    }
    public string RawStr(string s = "")
    {
        if (Writing) { _out.Write(ToBytes(s)); _out.WriteByte(0); return s; }
        int e = Array.IndexOf(_in, (byte)0, _pos); if (e < 0) throw new InvalidDataException($"строка без конца на {_pos}");
        var r = FromBytes(_in.AsSpan(_pos, e - _pos)); _pos = e + 1; return r;
    }
    /// <summary>Битые байты UTF-8 хранятся символами U+F700..U+F7FF и возвращаются на место при записи.</summary>
    public static string FromBytes(ReadOnlySpan<byte> b)
    {
        try { return Strict.GetString(b); } catch (DecoderFallbackException) { }
        var sb = new StringBuilder();
        while (b.Length > 0)
        {
            if (Rune.DecodeFromUtf8(b, out var r, out int n) == System.Buffers.OperationStatus.Done) { sb.Append(r); b = b[n..]; }
            else { sb.Append((char)(0xF700 + b[0])); b = b[1..]; }
        }
        return sb.ToString();
    }
    public static byte[] ToBytes(string s)
    {
        if (!s.Any(c => c is >= '\uF700' and <= '\uF7FF')) return Encoding.UTF8.GetBytes(s);
        var m = new MemoryStream(); int from = 0;
        for (int i = 0; i <= s.Length; i++) if (i == s.Length || s[i] is >= '\uF700' and <= '\uF7FF') { m.Write(Encoding.UTF8.GetBytes(s[from..i])); if (i < s.Length) m.WriteByte((byte)(s[i] - 0xF700)); from = i + 1; }
        return m.ToArray();
    }
    /// <summary>Код из 4 символов, пустой = нули.</summary>
    public string RawCode(string c = "")
    {
        if (!Writing) { var v = Encoding.Latin1.GetString(Take(4)); return v == "\0\0\0\0" ? "" : v; }
        if (c == "") c = "\0\0\0\0";
        if (c.Length != 4 || c.Any(x => x > 255)) throw new InvalidDataException($"код должен быть из 4 символов: {c}");
        _out.Write(Encoding.Latin1.GetBytes(c)); return c;
    }
    public string Code(JsonObject o, string k, string? def = null)
    {
        if (!Writing) { var v = RawCode(); if (v != def) o[k] = v; return v; }
        return RawCode(o[k] is { } n ? Get<string>(n, k) : def ?? Get<string>(Need(o, k), k));
    }
    public void Hex(JsonObject o, string k, int n, string? def = null)
    {
        if (!Writing) { var v = Convert.ToHexString(Take(n)); if (v != def) o[k] = v; return; }
        var b = Convert.FromHexString(o[k] is { } x ? Get<string>(x, k) : def ?? Get<string>(Need(o, k), k));
        if (b.Length != n) throw new InvalidDataException($"поле {k}: нужно {n} байт"); _out.Write(b);
    }
    public void Magic(string m) { if (Writing) _out.Write(Encoding.ASCII.GetBytes(m)); else if (Encoding.Latin1.GetString(Take(m.Length)) != m) throw new InvalidDataException($"нет подписи {m}"); }

    /// <summary>Список с числом элементов впереди. Пустой список в JSON не попадает, если <paramref name="keep"/> не задан.</summary>
    public void List(JsonObject o, string k, Action<JsonObject> item, bool keep = false)
    {
        if (!Writing)
        {
            int n = RawInt(); if (n < 0 || n > _in.Length - _pos) throw new InvalidDataException($"неправдоподобное число записей {k}: {n}");
            var a = new JsonArray(); for (int i = 0; i < n; i++) { var x = new JsonObject(); item(x); a.Add((JsonNode)x); }
            if (n > 0 || keep) o[k] = a; return;
        }
        var arr = o[k]?.AsArray(); RawInt(arr?.Count ?? 0);
        if (arr is not null) foreach (var x in arr) item(x!.AsObject());
    }
    /// <summary>Хвостовой раздел, которого может не быть в файле.</summary>
    public bool Optional(JsonObject o, string k) => Writing ? o.ContainsKey(k) : _in.Length - _pos >= 4;

    public byte[] Bytes(int n) => Take(n).ToArray();
    public void WriteBytes(byte[] b) => _out.Write(b);

    static readonly JsonSerializerOptions Line = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Каждая запись списка на своей строке: так читается git diff.</summary>
    public static string Format(JsonObject o)
    {
        var sb = new StringBuilder("{\n"); int i = 0;
        foreach (var (k, v) in o)
        {
            sb.Append("  ").Append(JsonSerializer.Serialize(k, Line)).Append(": ");
            if (v is JsonArray { Count: > 0 } a && a[0] is JsonObject or JsonArray)
            {
                sb.Append("[\n"); int j = 0; foreach (var x in (JsonArray)v!) sb.Append("    ").Append(x!.ToJsonString(Line)).Append(++j < ((JsonArray)v).Count ? ",\n" : "\n"); sb.Append("  ]");
            }
            else sb.Append(v?.ToJsonString(Line) ?? "null");
            sb.Append(++i < o.Count ? ",\n" : "\n");
        }
        return sb.Append("}\n").ToString();
    }
    public static JsonObject Parse(string s) => JsonNode.Parse(s)?.AsObject() ?? throw new InvalidDataException("пустой JSON");
}
