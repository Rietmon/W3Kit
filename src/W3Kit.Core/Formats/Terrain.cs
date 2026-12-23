using System.Buffers.Binary;
using System.Text;

namespace W3Kit.Formats;

/// <summary>war3map.w3e v11. Коды тайлов и клиффов не ограничены списком: допустимость решают таблицы игры.</summary>
public sealed class Terrain
{
    public char Tileset; public int CustomTileset; public string[] Tiles = [], Cliffs = [];
    /// <summary>Число углов: ширина и высота карты + 1.</summary>
    public int Columns, Rows; public float OffsetX, OffsetY; public Corner[] Corners = [];

    public struct Corner
    {
        public ushort Ground, Water; public bool MapEdge;
        public byte Tile, Flags, GroundVariation, CliffVariation, Layer, CliffType;
        public readonly bool Ramp => (Flags & 1) != 0; public readonly bool Blight => (Flags & 2) != 0;
        public readonly bool HasWater => (Flags & 4) != 0; public readonly bool Boundary => (Flags & 8) != 0;
        public readonly float Height => (Ground - 0x2000 + (Layer - 2) * 0x200) / 4f;
        internal byte WaterHigh;
    }
    public int Width => Columns - 1; public int Height => Rows - 1;
    public ref Corner At(int x, int y) => ref Corners[y * Columns + x];

    public static Terrain Read(byte[] d)
    {
        int p = 0; ReadOnlySpan<byte> Take(int n) { if (n < 0 || p + (long)n > d.Length) throw new InvalidDataException("w3e обрывается"); p += n; return d.AsSpan(p - n, n); }
        int I() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
        if (Encoding.Latin1.GetString(Take(4)) != "W3E!") throw new InvalidDataException("нет подписи W3E!");
        int v = I(); if (v != 11) throw new InvalidDataException($"w3e версии {v}, нужна 11");
        var t = new Terrain { Tileset = (char)Take(1)[0], CustomTileset = I() };
        string[] Codes() { int n = I(); if (n is < 0 or > 256) throw new InvalidDataException("число тайлов"); var r = new string[n]; for (int i = 0; i < n; i++) r[i] = Encoding.Latin1.GetString(Take(4)); return r; }
        t.Tiles = Codes(); t.Cliffs = Codes(); t.Columns = I(); t.Rows = I();
        t.OffsetX = BitConverter.Int32BitsToSingle(I()); t.OffsetY = BitConverter.Int32BitsToSingle(I());
        if (t.Columns < 1 || t.Rows < 1 || (long)t.Columns * t.Rows * 7 != d.Length - p) throw new InvalidDataException("размер w3e не сходится");
        t.Corners = new Corner[t.Columns * t.Rows];
        for (int i = 0; i < t.Corners.Length; i++)
        {
            var b = Take(7); int w = b[2] | b[3] << 8;
            t.Corners[i] = new() { Ground = (ushort)(b[0] | b[1] << 8), Water = (ushort)(w & 0x3FFF), MapEdge = (w & 0x4000) != 0, WaterHigh = (byte)(w >> 15),
                Tile = (byte)(b[4] & 15), Flags = (byte)(b[4] >> 4), GroundVariation = (byte)(b[5] & 31), CliffVariation = (byte)(b[5] >> 5), Layer = (byte)(b[6] & 15), CliffType = (byte)(b[6] >> 4) };
        }
        return t;
    }

    public byte[] Write()
    {
        var m = new MemoryStream(); using var w = new BinaryWriter(m, Encoding.Latin1);
        w.Write("W3E!"u8); w.Write(11); w.Write((byte)Tileset); w.Write(CustomTileset);
        foreach (var l in new[] { Tiles, Cliffs }) { w.Write(l.Length); foreach (var c in l) w.Write(Encoding.Latin1.GetBytes(c)); }
        w.Write(Columns); w.Write(Rows); w.Write(OffsetX); w.Write(OffsetY);
        foreach (var c in Corners)
        {
            w.Write(c.Ground); w.Write((ushort)(c.Water | (c.MapEdge ? 0x4000 : 0) | c.WaterHigh << 15));
            w.Write((byte)(c.Tile | c.Flags << 4)); w.Write((byte)(c.GroundVariation | c.CliffVariation << 5)); w.Write((byte)(c.Layer | c.CliffType << 4));
        }
        w.Flush(); return m.ToArray();
    }
}
