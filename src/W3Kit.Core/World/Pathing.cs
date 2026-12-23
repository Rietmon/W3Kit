using W3Kit.Formats;
using W3Kit.Game;

namespace W3Kit.World;

/// <summary>A doodad as pathing sees it: where it stands and what footprint it leaves.</summary>
public sealed record Footprint(string Texture, double X, double Y, double Angle);

/// <summary>Pathing (war3map.wpm) from the terrain and doodad footprints. The rules were compared with stock maps.</summary>
public sealed class Pathing(GameData game)
{
    public const byte NoWalk = 2, NoFly = 4, NoBuild = 8, Blight = 0x20, Land = 0x40, High = 0x80;
    /// <summary>From this depth walking is impossible.</summary>
    public const float Deep = 52;

    readonly Dictionary<string, (int W, int H, byte[] Bits)?> _tex = new(StringComparer.OrdinalIgnoreCase);
    (int W, int H, byte[] Bits)? Texture(string path)
    {
        if (_tex.TryGetValue(path, out var t)) return t;
        return _tex[path] = game.Read(path) is { } b ? Tga(b) : null;
    }
    /// <summary>TGA uncompressed, 24 or 32 bit. Red blocks walking, green blocks flying, blue blocks building. Rows from bottom to top.</summary>
    static (int, int, byte[])? Tga(byte[] d)
    {
        if (d.Length < 18 || d[2] != 2 || d[16] is not (24 or 32)) return null;
        int w = d[12] | d[13] << 8, h = d[14] | d[15] << 8, n = d[16] / 8, p = 18 + d[0]; if (p + w * h * n > d.Length) return null; var r = new byte[w * h]; bool down = (d[17] & 0x20) != 0;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = p + ((down ? h - 1 - y : y) * w + x) * n; r[y * w + x] = (byte)((d[i + 2] > 127 ? NoWalk : 0) | (d[i + 1] > 127 ? NoFly : 0) | (d[i] > 127 ? NoBuild : 0));
        }
        return (w, h, r);
    }

    /// <summary>The water level relative to zero comes from the table: some tilesets have their own.</summary>
    public float WaterOffset(char tileset) => float.TryParse(game.Table(@"TerrainArt\Water.slk").Get(tileset + "Sha", "height"), System.Globalization.CultureInfo.InvariantCulture, out var h) ? h * 128 : -89.6f;

    public byte[] Compute(Terrain t, IEnumerable<Footprint> objects)
    {
        int cw = t.Width * 4, ch = t.Height * 4; var r = new byte[16 + cw * ch];
        "MP3W"u8.CopyTo(r); BitConverter.TryWriteBytes(r.AsSpan(8), cw); BitConverter.TryWriteBytes(r.AsSpan(12), ch);
        var terr = game.Table(@"TerrainArt\Terrain.slk"); float off = WaterOffset(t.Tileset);
        byte Bits(string id) => (byte)((terr.Get(id, "walkable") == "0" ? NoWalk : 0) | (terr.Get(id, "flyable") == "0" ? NoFly : 0) | (terr.Get(id, "buildable") == "0" ? NoBuild : 0));
        var ground = t.Tiles.Select(Bits).ToArray(); var depth = new float[t.Corners.Length];
        for (int i = 0; i < depth.Length; i++) depth[i] = t.Corners[i].HasWater ? (t.Corners[i].Water - 0x2000) / 4f + off - t.Corners[i].Height : -1;
        for (int y = 0; y < t.Height; y++) for (int x = 0; x < t.Width; x++)
        {
            int at = y * t.Columns + x; bool steep = t.Steep(x, y), edge = t.Corners[at].MapEdge, wet = depth[at] >= 0 && depth[at + 1] >= 0 && depth[at + t.Columns] >= 0 && depth[at + t.Columns + 1] >= 0;
            // A quarter of a tile is decided entirely by its corner: ground type, water, boundary.
            for (int q = 0; q < 4; q++)
            {
                int n = at + q % 2 + q / 2 * t.Columns; ref var c = ref t.Corners[n]; byte v;
                if (edge || c.Boundary) v = NoWalk | NoFly | NoBuild | Land | High;
                else
                {
                    v = (byte)((c.Tile < ground.Length ? ground[c.Tile] : 0) | (c.Blight ? Blight : 0)); if (steep) v |= NoWalk | NoBuild;
                    if (depth[n] >= 0) v |= NoBuild; if (depth[n] >= Deep) v |= NoWalk; if (!wet) v |= steep ? (byte)(Land | High) : Land;
                }
                for (int k = 0; k < 4; k++) r[16 + (y * 4 + q / 2 * 2 + k / 2) * cw + x * 4 + q % 2 * 2 + k % 2] = v;
            }
        }
        foreach (var o in objects) Stamp(r, t, cw, ch, o);
        return r;
    }

    public void Stamp(byte[] r, Terrain t, Footprint o) => Stamp(r, t, t.Width * 4, t.Height * 4, o);
    void Stamp(byte[] r, Terrain t, int cw, int ch, Footprint o)
    {
        if (Texture(o.Texture) is not { } tex) return; var (w, h, bits) = tex; int q = (int)Math.Round((o.Angle + 90) / 90) & 3; int dw = q % 2 == 0 ? w : h, dh = q % 2 == 0 ? h : w;
        int px = (int)Math.Floor((o.X - t.OffsetX) / 32 + 0.01) - dw / 2, py = (int)Math.Floor((o.Y - t.OffsetY) / 32 + 0.01) - dh / 2;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            if (bits[y * w + x] is not (> 0 and var b)) continue;
            var (dx, dy) = q switch { 0 => (x, y), 1 => (h - 1 - y, x), 2 => (w - 1 - x, h - 1 - y), _ => (y, w - 1 - x) }; dx += px; dy += py;
            if (dx < 0 || dy < 0 || dx >= cw || dy >= ch) continue; ref var v = ref r[16 + dy * cw + dx]; v |= b; if ((b & NoWalk) != 0) v |= High | Land;
        }
    }
}
