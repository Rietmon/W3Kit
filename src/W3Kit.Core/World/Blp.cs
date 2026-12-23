using System.Buffers.Binary;

namespace W3Kit.World;

/// <summary>BLP1 images: average texture color and writing with a palette.</summary>
public static class Blp
{
    /// <summary>Average color (r, g, b). For JPEG the zero coefficients of blocks are enough.</summary>
    public static (double R, double G, double B)? Average(byte[] d)
    {
        if (d.Length < 160 || !d.AsSpan(0, 4).SequenceEqual("BLP1"u8)) return null;
        int I(int p) => BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p)); int w = I(12), h = I(16), at = I(28), len = I(92);
        if (I(4) == 1)
        {
            double r = 0, g = 0, b = 0; for (int i = 0; i < w * h; i++) { int c = 156 + d[at + i] * 4; b += d[c]; g += d[c + 1]; r += d[c + 2]; }
            return (r / (w * h), g / (w * h), b / (w * h));
        }
        int head = I(156); var j = new byte[head + len]; d.AsSpan(160, head).CopyTo(j); d.AsSpan(at, len).CopyTo(j.AsSpan(head)); return Jpeg(j);
    }

    /// <summary>JPEG of the client: ordinary sequential, channels are stored as B, G, R, A without color conversion.</summary>
    static (double, double, double)? Jpeg(byte[] d)
    {
        var q = new int[4]; var huff = new Dictionary<int, (int[] Min, int[] Max, int[] Ptr, byte[] Val)>(); (int Id, int H, int V, int Q)[] comp = []; int w = 0, h = 0, restart = 0, p = 2;
        while (p + 4 < d.Length)
        {
            if (d[p] != 0xFF) { p++; continue; } int m = d[p + 1]; if (m is 0xFF) { p++; continue; } if (m is 0xD8 or 0) { p += 2; continue; } int len = d[p + 2] << 8 | d[p + 3], s = p + 4, e = p + 2 + len;
            if (m == 0xDB) while (s < e) { int id = d[s] & 15; bool wide = d[s] >> 4 != 0; s++; q[id & 3] = wide ? d[s] << 8 | d[s + 1] : d[s]; s += wide ? 128 : 64; }
            else if (m is 0xC0 or 0xC1) { h = d[s + 1] << 8 | d[s + 2]; w = d[s + 3] << 8 | d[s + 4]; comp = Enumerable.Range(0, d[s + 5]).Select(i => ((int)d[s + 6 + i * 3], d[s + 7 + i * 3] >> 4, d[s + 7 + i * 3] & 15, (int)d[s + 8 + i * 3])).ToArray(); }
            else if (m == 0xC2) return null;
            else if (m == 0xDD) restart = d[s] << 8 | d[s + 1];
            else if (m == 0xC4) while (s < e)
            {
                int id = d[s++]; int[] min = new int[17], max = new int[17], ptr = new int[17]; int code = 0, k = 0; for (int i = 1; i <= 16; i++) { int n = d[s + i - 1]; min[i] = code; ptr[i] = k; max[i] = n == 0 ? -1 : code + n - 1; code = code + n << 1; k += n; }
                huff[id] = (min, max, ptr, d[(s + 16)..(s + 16 + k)]); s += 16 + k;
            }
            else if (m == 0xDA)
            {
                if (comp.Length < 3) return null; var tab = Enumerable.Range(0, d[s]).ToDictionary(i => (int)d[s + 1 + i * 2], i => (int)d[s + 2 + i * 2]); return Scan(e, tab);
            }
            p = e;
        }
        return null;

        (double, double, double)? Scan(int at, Dictionary<int, int> tab)
        {
            int bits = 0, buf = 0; int Bit() { if (bits == 0) { if (at >= d.Length) throw new InvalidDataException("JPEG breaks off"); buf = d[at++]; if (buf == 0xFF) { if (at < d.Length && d[at] == 0) at++; else throw new InvalidDataException("JPEG breaks off"); } bits = 8; } bits--; return buf >> bits & 1; }
            int Sym(int id) { var (min, max, ptr, val) = huff[id]; int c = 0; for (int i = 1; i <= 16; i++) { c = c << 1 | Bit(); if (max[i] >= c && c >= min[i]) return val[ptr[i] + c - min[i]]; } throw new InvalidDataException("id JPEG"); }
            int hm = comp.Max(c => c.H), vm = comp.Max(c => c.V), mcus = ((w + 8 * hm - 1) / (8 * hm)) * ((h + 8 * vm - 1) / (8 * vm)); var pred = new int[comp.Length]; var sum = new double[comp.Length]; var cnt = new int[comp.Length];
            for (int n = 0; n < mcus; n++)
            {
                if (restart > 0 && n > 0 && n % restart == 0) { bits = 0; at += 2; Array.Clear(pred); }
                for (int c = 0; c < comp.Length; c++) for (int b = 0; b < comp[c].H * comp[c].V; b++)
                {
                    int t = tab[comp[c].Id], s = Sym(t >> 4), v = 0; for (int i = 0; i < s; i++) v = v << 1 | Bit(); if (s > 0 && v < 1 << s - 1) v -= (1 << s) - 1; pred[c] += v; sum[c] += pred[c] * q[comp[c].Q & 3] / 8.0 + 128; cnt[c]++;
                    for (int k = 1; k < 64; k++) { int rs = Sym(0x10 | t & 15), z = rs & 15; if (z == 0) { if (rs >> 4 != 15) break; k += 15; continue; } k += rs >> 4; for (int i = 0; i < z; i++) Bit(); }
                }
            }
            return (sum[2] / cnt[2], sum[1] / cnt[1], sum[0] / cnt[0]);
        }
    }

    /// <summary>BLP1 with a palette of up to 256 colors: rgb with 3 bytes per pixel, rows from top to bottom.</summary>
    public static byte[] Write(byte[] rgb, int size) => Write(Enumerable.Range(0, size * size).Select(i => rgb[i * 3] << 16 | rgb[i * 3 + 1] << 8 | rgb[i * 3 + 2]).ToArray(), size, size, false);
    /// <summary>The same from argb pixels of any size, with 8 bit transparency if alpha is set.</summary>
    public static byte[] Write(int[] px, int width, int height, bool alpha)
    {
        const int Rgb = 0xFFFFFF; var pal = Palette(px.Select(p => p & Rgb).ToArray()); var near = new Dictionary<int, byte>(); int mips = (int)Math.Log2(Math.Max(width, height)) + 1, k = alpha ? 2 : 1; var m = new MemoryStream(); using var w = new BinaryWriter(m);
        byte Index(int c) { c &= Rgb; if (near.TryGetValue(c, out var b)) return b; int best = 0, bd = int.MaxValue; for (int i = 0; i < pal.Count; i++) { int r = (pal[i] >> 16) - (c >> 16), g = (pal[i] >> 8 & 255) - (c >> 8 & 255), l = (pal[i] & 255) - (c & 255), e = r * r * 3 + g * g * 4 + l * l * 2; if (e < bd) { bd = e; best = i; } } return near[c] = (byte)best; }
        w.Write("BLP1"u8); w.Write(1); w.Write(alpha ? 8 : 0); w.Write(width); w.Write(height); w.Write(alpha ? 4 : 5); w.Write(1); int at = 156 + 1024;
        int Size(int i) => i < mips ? Math.Max(1, width >> i) * Math.Max(1, height >> i) * k : 0;
        for (int i = 0; i < 16; i++) { w.Write(i < mips ? at : 0); at += Size(i); } for (int i = 0; i < 16; i++) w.Write(Size(i));
        for (int i = 0; i < 256; i++) w.Write(i < pal.Count ? pal[i] : 0);
        for (int i = 0, a = width, b = height; i < mips; i++)
        {
            foreach (var c in px) w.Write(Index(c)); if (alpha) foreach (var c in px) w.Write((byte)((uint)c >> 24)); if (i == mips - 1) break;
            int a2 = Math.Max(1, a / 2), b2 = Math.Max(1, b / 2); var half = new int[a2 * b2];
            for (int y = 0; y < b2; y++) for (int x = 0; x < a2; x++)
            {
                int x1 = Math.Min(x * 2 + 1, a - 1), y0 = Math.Min(y * 2, b - 1) * a, y1 = Math.Min(y * 2 + 1, b - 1) * a, x0 = Math.Min(x * 2, a - 1); int p = px[y0 + x0], q = px[y0 + x1], r = px[y1 + x0], t = px[y1 + x1], v = 0;
                for (int sh = 0; sh < 32; sh += 8) v |= ((p >> sh & 255) + (q >> sh & 255) + (r >> sh & 255) + (t >> sh & 255)) / 4 << sh; half[y * a2 + x] = v;
            }
            px = half; a = a2; b = b2;
        }
        w.Flush(); return m.ToArray();
    }
    /// <summary>Splitting along the longest channel until there are 256 groups.</summary>
    static List<int> Palette(int[] px)
    {
        var boxes = new List<(int[] C, int Sh, int Span)>(); void Add(int[] c) { int bs = 0, span = 0; for (int s = 0; s < 24; s += 8) { int r = c.Max(x => x >> s & 255) - c.Min(x => x >> s & 255); if (r > span) { span = r; bs = s; } } boxes.Add((c, bs, span)); }
        Add(px.Distinct().ToArray());
        while (boxes.Count < 256) { int i = boxes.Index().MaxBy(b => (long)b.Item.Span * b.Item.C.Length).Index; var (c, sh, span) = boxes[i]; if (span == 0) break; boxes.RemoveAt(i); Array.Sort(c, (a, b) => (a >> sh & 255) - (b >> sh & 255)); Add(c[..(c.Length / 2)]); Add(c[(c.Length / 2)..]); }
        return boxes.Select(b => (int)b.C.Average(x => x >> 16) << 16 | (int)b.C.Average(x => x >> 8 & 255) << 8 | (int)b.C.Average(x => x & 255)).ToList();
    }
}
