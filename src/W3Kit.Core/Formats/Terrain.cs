using System.Buffers.Binary;
using System.Text;

namespace W3Kit.Formats;

/// <summary>war3map.w3e v11. Tile and cliff codes are not limited to a list: the game tables decide what is allowed.</summary>
public sealed class Terrain
{
    public char Tileset; public int CustomTileset; public string[] Tiles = [], Cliffs = [];
    /// <summary>The palette holds ground of another tileset. Such a map needs CustomTileset = 1.</summary>
    public bool HasForeignTiles => Tiles.Any(c => c.Length > 0 && c[0] != Tileset);
    /// <summary>Number of corners: map width and height + 1.</summary>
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

    /// <summary>A tile with a cliff: corners at different levels and it is not a ramp (a ramp has all four corners marked).</summary>
    public bool Steep(int x, int y)
    {
        ref var a = ref At(x, y); ref var b = ref At(x + 1, y); ref var c = ref At(x, y + 1); ref var d = ref At(x + 1, y + 1);
        return (a.Layer != b.Layer || a.Layer != c.Layer || a.Layer != d.Layer) && !(a.Ramp && b.Ramp && c.Ramp && d.Ramp);
    }
    /// <summary>A straight ramp: all four corners are marked, two opposite sides are at different levels. There is no slope at ramp bends.</summary>
    public bool Slope(int x, int y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height) return false; ref var a = ref At(x, y); ref var b = ref At(x + 1, y); ref var c = ref At(x, y + 1); ref var d = ref At(x + 1, y + 1);
        return a.Ramp && b.Ramp && c.Ramp && d.Ramp && (a.Layer == b.Layer && c.Layer == d.Layer && a.Layer != c.Layer || a.Layer == c.Layer && b.Layer == d.Layer && a.Layer != b.Layer);
    }
    /// <summary>Corner height as it is seen: the game raises the lower ramp corner by half a level, so the slope takes two tiles.</summary>
    public float Surface(int x, int y)
    {
        ref var c = ref At(x, y); for (int j = y - 1; j <= y; j++) for (int i = x - 1; i <= x; i++) if (Slope(i, j) && c.Layer == Math.Min(Math.Min(At(i, j).Layer, At(i + 1, j).Layer), Math.Min(At(i, j + 1).Layer, At(i + 1, j + 1).Layer))) return c.Height + 64;
        return c.Height;
    }
    public bool Inside(double x, double y) => x >= OffsetX && y >= OffsetY && x <= OffsetX + Width * 128 && y <= OffsetY + Height * 128;
    /// <summary>Ground height at a map point. The point must be inside.</summary>
    public float HeightAt(double x, double y)
    {
        double fx = (x - OffsetX) / 128, fy = (y - OffsetY) / 128; int ix = Math.Min((int)fx, Width - 1), iy = Math.Min((int)fy, Height - 1); double u = fx - ix, v = fy - iy;
        return (float)((Surface(ix, iy) * (1 - u) + Surface(ix + 1, iy) * u) * (1 - v) + (Surface(ix, iy + 1) * (1 - u) + Surface(ix + 1, iy + 1) * u) * v);
    }
    /// <summary>Water depth at a point, coordinates in tiles.</summary>
    public float Depth(double fx, double fy, float waterOffset)
    {
        int x = Math.Clamp((int)fx, 0, Width - 1), y = Math.Clamp((int)fy, 0, Height - 1); double u = fx - x, v = fy - y; float D(in Corner c) => (c.Water - 0x2000) / 4f + waterOffset - c.Height;
        return (float)((D(At(x, y)) * (1 - u) + D(At(x + 1, y)) * u) * (1 - v) + (D(At(x, y + 1)) * (1 - u) + D(At(x + 1, y + 1)) * u) * v);
    }

    public static Terrain Read(byte[] d)
    {
        int p = 0; ReadOnlySpan<byte> Take(int n) { if (n < 0 || p + (long)n > d.Length) throw new InvalidDataException("w3e breaks off"); p += n; return d.AsSpan(p - n, n); }
        int I() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
        if (Encoding.Latin1.GetString(Take(4)) != "W3E!") throw new InvalidDataException("no signature W3E!");
        int v = I(); if (v != 11) throw new InvalidDataException($"w3e version {v}, required 11");
        var t = new Terrain { Tileset = (char)Take(1)[0], CustomTileset = I() };
        string[] Codes() { int n = I(); if (n is < 0 or > 256) throw new InvalidDataException("number of tiles"); var r = new string[n]; for (int i = 0; i < n; i++) r[i] = Encoding.Latin1.GetString(Take(4)); return r; }
        t.Tiles = Codes(); t.Cliffs = Codes(); t.Columns = I(); t.Rows = I();
        t.OffsetX = BitConverter.Int32BitsToSingle(I()); t.OffsetY = BitConverter.Int32BitsToSingle(I());
        if (t.Columns < 1 || t.Rows < 1 || (long)t.Columns * t.Rows * 7 != d.Length - p) throw new InvalidDataException("the w3e size does not add up");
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
