using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using War3Net.IO.Compression;

namespace W3Kit.Formats;

/// <summary>
/// MPQ v1 archive. Reads as tolerantly as the game: the version number and archive size in the header are not checked,
/// tables may lie before the header, fake headers are skipped.
/// Editing (<see cref="Rebuild"/>) does not touch the source data: new data is appended to the end.
/// </summary>
public sealed class Mpq : IDisposable
{
    const uint Empty = 0xFFFFFFFF, Deleted = 0xFFFFFFFE;
    const uint Exists = 0x80000000, SingleUnit = 0x01000000, FixKey = 0x00020000, Encrypted = 0x00010000, Compressed = 0x200, Imploded = 0x100;
    const int MaxFile = 512 << 20;
    static readonly uint[] Table = MakeTable();

    readonly Source _d;
    readonly long _start;
    readonly int _sector;
    readonly uint _hashSize;
    readonly uint[] _hash, _block;

    Mpq(Source data, long start)
    {
        _d = data; _start = start;
        _sector = 512 << (U16(start + 14) & 15);
        _hashSize = U32(start + 24) & 0xFFFFF;
        if (_hashSize == 0 || (_hashSize & (_hashSize - 1)) != 0) throw new InvalidDataException("the hash table size is not a power of two");
        _hash = ReadTable(start + (int)U32(start + 16), _hashSize, "(hash table)");
        _block = ReadTable(start + (int)U32(start + 20), U32(start + 28) & 0xFFFFF, "(block table)");
        if (_hash.Length == 0 || _block.Length == 0) throw new InvalidDataException("the archive tables are outside the file");
    }

    /// <summary>Archive bytes: in memory or from a file opened read-only. Thread-safe.</summary>
    sealed class Source(byte[]? mem, Microsoft.Win32.SafeHandles.SafeFileHandle? file) : IDisposable
    {
        public long Length { get; } = mem?.Length ?? RandomAccess.GetLength(file!);
        public byte[] Read(long at, int n)
        {
            if (at < 0 || n < 0 || at + n > Length) throw new InvalidDataException("the data is outside the archive");
            var b = new byte[n]; if (mem is not null) { Array.Copy(mem, at, b, 0, n); return b; }
            for (int k = 0; k < n;) { int g = RandomAccess.Read(file!, b.AsSpan(k), at + k); if (g == 0) throw new InvalidDataException("the file breaks off"); k += g; }
            return b;
        }
        public void Dispose() => file?.Dispose();
    }
    public void Dispose() => _d.Dispose();

    public static Mpq Open(string path)
    {
        var s = new Source(null, File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        try { return Open(s); } catch { s.Dispose(); throw; }
    }
    public static Mpq Open(byte[] data) => Open(new Source(data, null));

    static Mpq Open(Source data)
    {
        Mpq? first = null; string why = "MPQ header not found";
        for (long o = 0; o + 32 <= data.Length; o += 512)
        {
            if (BitConverter.ToUInt32(data.Read(o, 4)) != 0x1A51504D) continue;
            try
            {
                var m = new Mpq(data, o);
                if (m.Has("war3map.w3i") || m.Has("(listfile)") || m.Has("war3map.w3e")) return m;
                first ??= m;
            }
            catch (Exception e) when (e is InvalidDataException or ArgumentOutOfRangeException) { why = e.Message; }
        }
        return first ?? throw new InvalidDataException("the archive was not opened: " + why);
    }

    /// <summary>An empty map archive with an HM3W header: <see cref="Rebuild"/> puts files into it.</summary>
    public static byte[] Blank(string name, int flags, int players)
    {
        var m = new MemoryStream(); using var w = new BinaryWriter(m); w.Write("HM3W"u8); w.Write(0); w.Write(Encoding.UTF8.GetBytes(name)); w.Write((byte)0); w.Write(flags); w.Write(players); w.Write(new byte[512 - m.Length]);
        const int n = 64; w.Write(0x1A51504D); w.Write(32); w.Write(32 + n * 16 + 16); w.Write((short)0); w.Write((short)3); w.Write(32); w.Write(32 + n * 16); w.Write(n); w.Write(1);
        var hash = new byte[n * 16]; Array.Fill(hash, (byte)255); Encrypt(hash, Hash("(hash table)", 3)); w.Write(hash); var block = new byte[16]; Encrypt(block, Hash("(block table)", 3)); w.Write(block); w.Flush(); return m.ToArray();
    }

    ushort U16(long o) => BitConverter.ToUInt16(_d.Read(o, 2));
    uint U32(long o) => BitConverter.ToUInt32(_d.Read(o, 4));

    uint[] ReadTable(long at, uint entries, string key)
    {
        if (at < 0 || at >= _d.Length) return [];
        int n = (int)Math.Min(entries, (_d.Length - at) / 16);
        var raw = _d.Read(at, n * 16);
        Decrypt(raw, Hash(key, 3));
        var t = new uint[n * 4]; Buffer.BlockCopy(raw, 0, t, 0, raw.Length);
        return t;
    }

    public bool Has(string name) => Slot(name) >= 0;

    int Slot(string name) => Slot(name, _hash, _block, _hashSize);

    static int Slot(string name, uint[] _hash, IReadOnlyList<uint> _block, uint _hashSize)
    {
        uint a = Hash(name, 1), b = Hash(name, 2); int n = _hash.Length / 4, found = -1;
        int i = (int)(Hash(name, 0) & (_hashSize - 1));
        for (int k = 0; k < n; k++, i = (i + 1) % n)
        {
            uint bi = _hash[i * 4 + 3];
            if (bi == Empty) break;
            if (_hash[i * 4] != a || _hash[i * 4 + 1] != b || bi * 4L >= _block.Count || (_block[(int)bi * 4 + 3] & Exists) == 0) continue;
            if ((_hash[i * 4 + 2] & 0xFFFF) == 0) return i;
            if (found < 0) found = i;
        }
        return found;
    }

    /// <summary>Archive entries whose names we do not know.</summary>
    public int CountUnnamed(IEnumerable<string> known)
    {
        var names = known.Select(n => (Hash(n, 1), Hash(n, 2))).ToHashSet(); int c = 0;
        for (int i = 0; i * 4 < _hash.Length; i++)
        {
            uint bi = _hash[i * 4 + 3];
            if (bi < _block.Length / 4 && (_block[bi * 4 + 3] & Exists) != 0 && _block[bi * 4 + 2] > 0 && !names.Contains((_hash[i * 4], _hash[i * 4 + 1]))) c++;
        }
        return c;
    }

    public byte[]? Read(string name)
    {
        int slot = Slot(name); if (slot < 0) return null;
        long bi = _hash[slot * 4 + 3];
        uint off = _block[bi * 4], csize = _block[bi * 4 + 1], size = _block[bi * 4 + 2], fl = _block[bi * 4 + 3];
        if (size == 0) return [];
        if (size > MaxFile) throw new InvalidDataException($"{name}: implausible size {size}");
        uint key = 0;
        if ((fl & Encrypted) != 0) { key = Hash(name[(name.LastIndexOfAny(['\\', '/']) + 1)..], 3); if ((fl & FixKey) != 0) key = (key + off) ^ size; }
        long at = _start + (int)off;
        bool packed = (fl & (Compressed | Imploded)) != 0;
        byte[] Part(long o, long len, uint k)
        {
            if (o < 0 || len < 0 || o + len > _d.Length) throw new InvalidDataException($"{name}: the data is outside the archive");
            var b = _d.Read(o, (int)len);
            if ((fl & Encrypted) != 0) Decrypt(b, k);
            return b;
        }
        if ((fl & SingleUnit) != 0) return Unpack(Part(at, csize, key), (int)size, fl);
        int n = (int)((size + _sector - 1) / _sector);
        uint[]? table = null;
        if (packed) { var t = Part(at, (n + 1) * 4, key - 1); table = new uint[n + 1]; Buffer.BlockCopy(t, 0, table, 0, t.Length); }
        var res = new byte[size];
        for (int i = 0; i < n; i++)
        {
            int want = (int)Math.Min(_sector, size - (long)i * _sector);
            long s = table is null ? (long)i * _sector : table[i], e = table is null ? s + want : table[i + 1];
            var b = Unpack(Part(at + s, e - s, key + (uint)i), want, fl);
            b.AsSpan(0, Math.Min(want, b.Length)).CopyTo(res.AsSpan(i * _sector));
        }
        return res;
    }

    static byte[] Unpack(byte[] b, int want, uint fl)
    {
        if ((fl & (Compressed | Imploded)) == 0 || b.Length >= want) return b;
        if ((fl & Imploded) != 0) return PKLibCompression.Decompress(b, (uint)want);
        int m = b[0]; b = b[1..];
        if ((m & ~0xDB) != 0) throw new InvalidDataException($"unknown compression 0x{m:X2}");
        if ((m & 0x10) != 0) b = BZip2Compression.Decompress(b, (uint)want);
        if ((m & 0x08) != 0) b = PKLibCompression.Decompress(b, (uint)want);
        if ((m & 0x02) != 0) b = Inflate(b, want);
        if ((m & 0x01) != 0) b = HuffmanCoding.Decompress(b);
        if ((m & 0x80) != 0) b = AdpcmCompression.Decompress(b, 2);
        if ((m & 0x40) != 0) b = AdpcmCompression.Decompress(b, 1);
        return b;
    }

    static byte[] Inflate(byte[] b, int want)
    {
        using var z = new ZLibStream(new MemoryStream(b), CompressionMode.Decompress);
        var r = new byte[want]; int n = z.ReadAtLeast(r, want, false);
        return n == want ? r : r[..n];
    }

    /// <summary>
    /// A new archive with replaced (bytes), added and removed (null) files.
    /// Returns the source bytes when nothing changed.
    /// </summary>
    /// <param name="known">Known file names: needed if the hash table has to grow.</param>
    public byte[] Rebuild(IReadOnlyDictionary<string, byte[]?> changes, IReadOnlyCollection<string> known)
    {
        var src = _d.Read(0, checked((int)_d.Length));
        if (changes.Count == 0) return src;
        var hash = (uint[])_hash.Clone(); var block = _block.ToList(); uint size = _hashSize;
        int Free() => Enumerable.Range(0, hash.Length / 4).Count(i => hash[i * 4 + 3] >= Deleted); int need = changes.Count(c => c.Value is not null && Slot(c.Key) < 0);
        if (hash.Length / 4 != size) { var full = new uint[size * 4]; Array.Fill(full, Empty); hash.CopyTo(full, 0); hash = full; }
        while (need > Free()) { hash = Grow(hash, known); size *= 2; }
        var tail = new MemoryStream(); int n = hash.Length / 4;
        uint Rel() => checked((uint)(_d.Length + tail.Length - _start));
        foreach (var (name, data) in changes)
        {
            int slot = Slot(name, hash, block, size);
            if (data is null) { for (; slot >= 0; slot = Slot(name, hash, block, size)) hash[slot * 4 + 3] = Deleted; continue; }
            if (slot < 0)
            {
                int i = (int)(Hash(name, 0) & (size - 1)), k = 0;
                while (k < n && hash[i * 4 + 3] < Deleted) { k++; i = (i + 1) % n; }
                if (k == n) throw new InvalidDataException("there is no room for a new file in the archive: the hash table is full");
                slot = i; hash[i * 4] = Hash(name, 1); hash[i * 4 + 1] = Hash(name, 2); hash[i * 4 + 2] = 0;
            }
            hash[slot * 4 + 3] = (uint)(block.Count / 4);
            uint at = Rel(); long before = tail.Length; bool packed = Pack(data, tail);
            block.AddRange([at, (uint)(tail.Length - before), (uint)data.Length, Exists | (packed ? Compressed : 0)]);
        }
        byte[] Table(uint[] t, string key) { var b = new byte[t.Length * 4]; Buffer.BlockCopy(t, 0, b, 0, b.Length); Encrypt(b, Hash(key, 3)); return b; }
        uint hashAt = Rel(); tail.Write(Table(hash, "(hash table)"));
        uint blockAt = Rel(); tail.Write(Table(block.ToArray(), "(block table)"));
        var res = new byte[_d.Length + tail.Length];
        src.CopyTo(res, 0); tail.ToArray().CopyTo(res, src.Length);
        var h = res.AsSpan((int)_start);
        if (U32(_start + 8) == _d.Length - _start) BinaryPrimitives.WriteUInt32LittleEndian(h[8..], (uint)(res.Length - _start));
        BinaryPrimitives.WriteUInt32LittleEndian(h[16..], hashAt);
        BinaryPrimitives.WriteUInt32LittleEndian(h[20..], blockAt);
        BinaryPrimitives.WriteUInt32LittleEndian(h[24..], (uint)n);
        BinaryPrimitives.WriteUInt32LittleEndian(h[28..], (uint)(block.Count / 4));
        return res;
    }

    /// <summary>
    /// A hash table twice as large. The place of an entry depends on its name. Files with known names are laid out again,
    /// unnamed ones go into both halves. Free places are marked as deleted: the search does not stop at them.
    /// </summary>
    static uint[] Grow(uint[] t, IReadOnlyCollection<string> known)
    {
        if (t.Length / 4 >= 0x80000) throw new InvalidDataException("there is no room for a new file in the archive");
        var r = new uint[t.Length * 2]; t.CopyTo(r, 0); t.CopyTo(r, t.Length);
        var home = new Dictionary<(uint, uint), uint>(); foreach (var k in known) home[(Hash(k, 1), Hash(k, 2))] = Hash(k, 0);
        var again = new List<(uint Home, uint[] Entry)>(); int n = r.Length / 4;
        for (int i = 0; i < n; i++)
        {
            var e = r.AsSpan(i * 4, 4); if (e[3] == Empty) e[3] = Deleted; if (e[3] == Deleted || !home.TryGetValue((e[0], e[1]), out var h)) continue;
            if (i < n / 2) again.Add((h, e.ToArray())); e[3] = Deleted;
        }
        foreach (var (h, e) in again) { int i = (int)(h & (uint)(n - 1)); while (r[i * 4 + 3] != Deleted) i = (i + 1) % n; e.CopyTo(r, i * 4); }
        return r;
    }

    bool Pack(byte[] data, MemoryStream to)
    {
        if (data.Length == 0) return false;
        int n = (data.Length + _sector - 1) / _sector; var table = new uint[n + 1]; var body = new MemoryStream();
        for (int i = 0; i < n; i++)
        {
            table[i] = (uint)((n + 1) * 4 + body.Length);
            var part = data.AsSpan(i * _sector, Math.Min(_sector, data.Length - i * _sector));
            var z = new MemoryStream(); z.WriteByte(2);
            using (var s = new ZLibStream(z, CompressionLevel.Optimal, true)) s.Write(part);
            if (z.Length < part.Length) body.Write(z.GetBuffer(), 0, (int)z.Length); else body.Write(part);
        }
        table[n] = (uint)((n + 1) * 4 + body.Length);
        if (table[n] >= data.Length) { to.Write(data); return false; }
        foreach (var t in table) to.Write(BitConverter.GetBytes(t));
        body.WriteTo(to); return true;
    }

    static uint[] MakeTable()
    {
        var t = new uint[0x500]; uint s = 0x100001;
        for (int i = 0; i < 256; i++) for (int j = 0, k = i; j < 5; j++, k += 256)
        {
            s = (s * 125 + 3) % 0x2AAAAB; uint a = (s & 0xFFFF) << 16;
            s = (s * 125 + 3) % 0x2AAAAB; t[k] = a | (s & 0xFFFF);
        }
        return t;
    }

    static uint Hash(string name, int type)
    {
        uint a = 0x7FED7FED, b = 0xEEEEEEEE;
        foreach (byte c0 in Encoding.UTF8.GetBytes(name))
        {
            uint c = c0 is >= (byte)'a' and <= (byte)'z' ? c0 - 32u : c0 == '/' ? '\\' : c0;
            a = Table[type * 256 + (int)c] ^ (a + b); b = c + a + b + (b << 5) + 3;
        }
        return a;
    }

    static void Decrypt(byte[] d, uint key) => Crypt(d, key, false);
    static void Encrypt(byte[] d, uint key) => Crypt(d, key, true);
    static void Crypt(byte[] d, uint key, bool enc)
    {
        uint s = 0xEEEEEEEE;
        for (int i = 0; i + 4 <= d.Length; i += 4)
        {
            s += Table[0x400 + (key & 0xFF)];
            uint v = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(i)), w = v ^ (key + s);
            key = ((~key << 21) + 0x11111111) | (key >> 11);
            s = (enc ? v : w) + s + (s << 5) + 3;
            BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(i), w);
        }
    }
}
