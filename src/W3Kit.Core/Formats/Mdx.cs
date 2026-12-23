using System.Text;

namespace W3Kit.Formats;

/// <summary>Модель MDX: состав для проверок и сборка неподвижной модели из сетки.</summary>
public sealed class Mdx
{
    public int Version; public string Name = ""; public List<string> Animations = [], Textures = [], Attached = []; public int Geosets, Vertices, Faces, Bones, Cameras; public float[] Min = new float[3], Max = new float[3];

    public static Mdx Read(byte[] d)
    {
        if (d.Length < 12 || !d.AsSpan(0, 4).SequenceEqual("MDLX"u8)) throw new InvalidDataException(d.Length > 8 && Encoding.Latin1.GetString(d, 0, Math.Min(d.Length, 400)).Contains("Version {") ? "это текстовый MDL, нужен двоичный MDX" : "это не модель MDX");
        var m = new Mdx(); using var r = new BinaryReader(new MemoryStream(d)); r.BaseStream.Position = 4; string S(int n) { var s = Encoding.UTF8.GetString(r.ReadBytes(n)); int z = s.IndexOf('\0'); return z < 0 ? s : s[..z]; }
        try
        {
            while (r.BaseStream.Position + 8 <= d.Length)
            {
                var tag = Encoding.Latin1.GetString(r.ReadBytes(4)); long n = r.ReadUInt32(), at = r.BaseStream.Position, end = at + n; if (end > d.Length) throw new InvalidDataException($"модель обрывается в блоке {tag}");
                switch (tag)
                {
                    case "VERS": m.Version = r.ReadInt32(); break;
                    case "MODL": m.Name = S(80); r.BaseStream.Position += 264; for (int i = 0; i < 6; i++) (i < 3 ? m.Min : m.Max)[i % 3] = r.ReadSingle(); break;
                    case "SEQS": for (long p = at; p + 132 <= end; p += 132) { r.BaseStream.Position = p; m.Animations.Add(S(80)); } break;
                    case "TEXS": for (long p = at; p + 268 <= end; p += 268) { r.BaseStream.Position = p; int id = r.ReadInt32(); var s = S(260); if (id == 0 && s != "") m.Textures.Add(s); } break;
                    case "BONE": for (long p = at; p < end;) { r.BaseStream.Position = p; m.Bones++; p += Step(r.ReadUInt32()) + 8; } break;
                    case "CAMS": for (long p = at; p < end;) { r.BaseStream.Position = p; m.Cameras++; p += Step(r.ReadUInt32()); } break;
                    case "ATCH": for (long p = at; p < end;) { r.BaseStream.Position = p; long s = Step(r.ReadUInt32()), node = Step(r.ReadUInt32()); r.BaseStream.Position = p + 4 + node; var f = S(260); if (f.Contains('.')) m.Attached.Add(f); p += s; } break;
                    case "GEOS":
                        for (long p = at; p < end;)
                        {
                            r.BaseStream.Position = p; long s = Step(r.ReadUInt32()); m.Geosets++;
                            for (int k = 0; k < 5 && r.BaseStream.Position < p + s; k++) { var t = Encoding.Latin1.GetString(r.ReadBytes(4)); int c = r.ReadInt32(); if (c < 0) throw new InvalidDataException("сетка модели повреждена"); if (t == "VRTX") m.Vertices += c; if (t == "PVTX") m.Faces += c / 3; r.BaseStream.Position += (long)c * (t is "VRTX" or "NRMS" ? 12 : t == "PVTX" ? 2 : 4); }
                            p += s;
                        }
                        break;
                }
                r.BaseStream.Position = end;
            }
        }
        catch (EndOfStreamException) { throw new InvalidDataException("модель обрывается"); }
        if (m.Version == 0) throw new InvalidDataException("в модели нет версии"); return m;
        static long Step(uint n) => n >= 4 ? n : throw new InvalidDataException("блок модели нулевой длины");
    }

    /// <param name="Texture">Путь текстуры в карте; null - цвет игрока.</param>
    public sealed record Part(string? Texture, bool Alpha, List<float[]> Points, List<float[]> Normals, List<float[]> Uv, List<ushort> Index);

    /// <summary>Неподвижная модель: Stand и Death (уходит под землю), точки Origin, Chest и Overhead, область для выбора мышью.</summary>
    public static byte[] Build(string name, List<Part> parts)
    {
        float[] lo = [.. Enumerable.Range(0, 3).Select(i => parts.Min(p => p.Points.Min(v => v[i])))], hi = [.. Enumerable.Range(0, 3).Select(i => parts.Max(p => p.Points.Max(v => v[i])))]; float radius = parts.Max(p => p.Points.Max(v => MathF.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2])));
        var file = new MemoryStream(); using var w = new BinaryWriter(file); w.Write("MDLX"u8);
        void Text(string s, int n) { var b = new byte[n]; var t = Encoding.UTF8.GetBytes(s); if (t.Length >= n) throw new InvalidDataException($"имя длиннее {n - 1} байт: {s}"); t.CopyTo(b, 0); w.Write(b); }
        void Vec(float[] v) { foreach (var x in v) w.Write(x); } void Extent() { w.Write(radius); Vec(lo); Vec(hi); }
        void Sized(Action body, bool self) { long at = file.Position; w.Write(0); body(); long end = file.Position; file.Position = at; w.Write((int)(end - at - (self ? 0 : 4))); file.Position = end; }
        void Chunk(string tag, Action body) { w.Write(Encoding.Latin1.GetBytes(tag)); Sized(body, false); }
        void List(string tag, int n) { w.Write(Encoding.Latin1.GetBytes(tag)); w.Write(n); }
        int next = 0; void Node(string n, int flags, Action? tracks = null) => Sized(() => { Text(n, 80); w.Write(next++); w.Write(-1); w.Write(flags); tracks?.Invoke(); }, true);
        Chunk("VERS", () => w.Write(800)); Chunk("MODL", () => { Text(name, 80); Text("", 260); Extent(); w.Write(150); });
        Chunk("SEQS", () => { foreach (var (n, a, b, once) in new[] { ("Stand", 0, 1000, 0), ("Death", 1100, 3100, 1) }) { Text(n, 80); w.Write(a); w.Write(b); w.Write(0f); w.Write(once); w.Write(0f); w.Write(0); Extent(); } });
        Chunk("MTLS", () => { for (int i = 0; i < parts.Count; i++) { int t = i; Sized(() => { w.Write(0); w.Write(0); w.Write("LAYS"u8); w.Write(1); Sized(() => { w.Write(parts[t].Alpha ? 1 : 0); w.Write(0); w.Write(t); w.Write(-1); w.Write(0); w.Write(1f); }, true); }, true); } });
        Chunk("TEXS", () => { foreach (var p in parts) { w.Write(p.Texture is null ? 1 : 0); Text(p.Texture ?? "", 260); w.Write(3); } });
        Chunk("GEOS", () =>
        {
            for (int i = 0; i < parts.Count; i++) { var p = parts[i]; int t = i; Sized(() =>
            {
                List("VRTX", p.Points.Count); p.Points.ForEach(Vec); List("NRMS", p.Normals.Count); p.Normals.ForEach(Vec); List("PTYP", 1); w.Write(4); List("PCNT", 1); w.Write(p.Index.Count); List("PVTX", p.Index.Count); p.Index.ForEach(w.Write);
                List("GNDX", p.Points.Count); w.Write(new byte[p.Points.Count]); List("MTGC", 1); w.Write(1); List("MATS", 1); w.Write(0); w.Write(t); w.Write(0); w.Write(0); Extent(); w.Write(2); Extent(); Extent(); List("UVAS", 1); List("UVBS", p.Uv.Count); p.Uv.ForEach(Vec);
            }, true); }
        });
        Chunk("BONE", () => { Node("Root", 256, () => { w.Write("KGTR"u8); w.Write(4); w.Write(1); w.Write(-1); foreach (var (f, z) in new[] { (0, 0f), (1000, 0f), (1100, 0f), (3100, -hi[2] - 10) }) { w.Write(f); Vec([0, 0, z]); } }); w.Write(parts.Count == 1 ? 0 : -1); w.Write(-1); });
        (string, float)[] points = [("Origin Ref", 0), ("Chest Ref", hi[2] * .6f), ("Overhead Ref", hi[2] + 20)];
        Chunk("ATCH", () => { for (int i = 0; i < points.Length; i++) { int t = i; Sized(() => { Node(points[t].Item1, 2048); Text("", 260); w.Write(t); }, true); } });
        // Камера портрета: без неё в окне портрета пусто. Модель смотрит по оси X.
        float mid = hi[2] * .55f, far = MathF.Max(hi[2], MathF.Max(hi[1] - lo[1], hi[0] - lo[0])) * 1.6f + hi[0]; Chunk("CAMS", () => Sized(() => { Text("Portrait", 80); Vec([far, 0, mid + hi[2] * .15f]); w.Write(.7f); w.Write(far * 10); w.Write(8f); Vec([0, 0, mid]); }, true));
        Chunk("CLID", () => { Node("Collision", 8192); w.Write(0); Vec(lo); Vec(hi); });
        Chunk("PIVT", () => { Vec([0, 0, 0]); foreach (var p in points) Vec([0, 0, p.Item2]); Vec([0, 0, 0]); });
        w.Flush(); return file.ToArray();
    }
}
