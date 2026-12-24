using System.Text.Json;
using System.Text.Json.Nodes;
using W3Kit.Formats;
using W3Kit.Game;
using W3Kit.World;

namespace W3Kit.Edit;

/// <summary>Terrain: brushes and recalculation of everything that depends on it.</summary>
public sealed partial class Editor
{
    const string W3e = "terrain/war3map.w3e", Wpm = "terrain/war3map.wpm", Shd = "terrain/war3map.shd";
    Terrain? _terrain, _before; bool _doodads, _icons, _picture; Pathing? _pathing;
    Terrain Ground => _terrain ??= Terrain.Read(st.Bytes(W3e) ?? throw new UserError("NO_TERRAIN", "the map has no terrain"));
    Pathing Paths => _pathing ??= new(game);
    /// <summary>Terrain being edited: the old one is remembered so that only the changes are recalculated at the end.</summary>
    Terrain Shape() { _before ??= Terrain.Read(Ground.Write()); _picture = true; return Ground; }

    double[] MapBox => [Ground.OffsetX, Ground.OffsetY, Ground.OffsetX + Ground.Width * 128, Ground.OffsetY + Ground.Height * 128];
    Area AreaOf(OpArgs a)
    {
        var given = new[] { "circle", "rect", "path", "all" }.Where(a.Has).ToArray(); if (given.Length != 1) throw new UserError("MISSING", "exactly one area is required: circle [x, y, radius], rect [left, bottom, right, top], path [[x, y], ...] with width or all: true");
        double w = a.Num("width") ?? 256; if (given[0] != "path" && a.Has("width")) throw new UserError("BAD_VALUE", "width is only used with path"); Area r;
        switch (given[0])
        {
            case "circle": var c = a.Nums("circle", 3)!; if (c[2] <= 0) throw new UserError("BAD_VALUE", "circle: the radius must be greater than 0"); r = Area.Circle(c[0], c[1], c[2]); break;
            case "rect": var q = a.Nums("rect", 4)!; if (q[0] >= q[2] || q[1] >= q[3]) throw new UserError("BAD_VALUE", "rect: the order is left, bottom, right, top"); r = Area.Rect(q[0], q[1], q[2], q[3]); break;
            case "path":
                if (w is < 64 or > 100000 || a.Node("path") is not JsonArray { Count: > 1 } l) throw new UserError("BAD_VALUE", "path: two or more points [x, y], width from 64");
                r = Area.Path(l.Select(p => p is JsonArray { Count: 2 } z && z.All(v => v is not null && OpArgs.ToNum(v) is not null) ? z.Select(v => OpArgs.ToNum(v!)!.Value).ToArray() : throw new UserError("BAD_VALUE", "path: each point is - [x, y]")).ToArray(), w); break;
            default: if (a.Bool("all") != true) throw new UserError("BAD_VALUE", "all: only true"); r = Area.All(MapBox); break;
        }
        var m = MapBox; if (r.Box[2] < m[0] || r.Box[3] < m[1] || r.Box[0] > m[2] || r.Box[1] > m[3]) throw new UserError("OUT_OF_MAP", $"the area is outside the map: x from {N(m[0])} to {N(m[2])}, y from {N(m[1])} to {N(m[3])}"); return r;
    }
    /// <summary>Grid corners inside the area and the depth of each from the edge.</summary>
    List<(int X, int Y, double D)> Corners(Area a)
    {
        var t = Ground; var r = new List<(int, int, double)>(); int I(double v, double o, int max) => (int)Math.Clamp((v - o) / 128, 0, max);
        for (int y = I(a.Box[1], t.OffsetY, t.Height); y <= Math.Min(t.Height, I(a.Box[3], t.OffsetY, t.Height) + 1); y++) for (int x = I(a.Box[0], t.OffsetX, t.Width); x <= Math.Min(t.Width, I(a.Box[2], t.OffsetX, t.Width) + 1); x++)
            if (a.Depth(t.OffsetX + x * 128, t.OffsetY + y * 128) is >= 0 and var d) r.Add((x, y, d));
        return r.Count > 0 ? r : throw new UserError("EMPTY_AREA", "the area is smaller than the grid step (128) and covers no corner: make it larger");
    }
    static double Falloff(OpArgs a, string def, out string mode) { mode = a.Str("falloff") ?? def; return mode is "smooth" or "flat" ? 0 : throw new UserError("BAD_VALUE", "falloff: smooth (smooth towards the edge) or flat (even up to the edge)", "smooth", "flat"); }
    static double Power(string mode, double d, Area a) { if (mode == "flat" || double.IsInfinity(a.Half)) return 1; double k = Math.Clamp(d / a.Half, 0, 1); return k * k * (3 - 2 * k); }
    static void SetGround(ref Terrain.Corner c, double offset) => c.Ground = (ushort)Math.Clamp(Math.Round(offset * 4 + 0x2000), 0, 65535);
    static double GroundOf(in Terrain.Corner c) => (c.Ground - 0x2000) / 4.0;
    int Seed(OpArgs a) => a.Int("seed") ?? 1;

    void TerrainRaise(OpArgs a)
    {
        var area = AreaOf(a); double by = a.Num("by") ?? throw new UserError("MISSING", "missing by: how many units to raise, a minus lowers"); Falloff(a, "smooth", out var mode); if (Math.Abs(by) > 2000) throw new UserError("BAD_VALUE", "by: from -2000 to 2000");
        var t = Shape(); foreach (var (x, y, d) in Corners(area)) { ref var c = ref t.At(x, y); SetGround(ref c, GroundOf(c) + by * Power(mode, d, area)); }
    }
    void TerrainFlatten(OpArgs a)
    {
        var area = AreaOf(a); double to = a.Num("to") ?? 0; Falloff(a, "flat", out var mode); if (Math.Abs(to) > 2000) throw new UserError("BAD_VALUE", "to: from -2000 to 2000");
        var t = Shape(); foreach (var (x, y, d) in Corners(area)) { ref var c = ref t.At(x, y); double p = Power(mode, d, area); SetGround(ref c, GroundOf(c) * (1 - p) + to * p); }
    }
    void TerrainSmooth(OpArgs a)
    {
        var area = AreaOf(a); int n = a.Int("passes") ?? 2; if (n is < 1 or > 50) throw new UserError("BAD_VALUE", "passes: from 1 to 50"); var t = Shape(); var l = Corners(area);
        for (; n > 0; n--)
        {
            var now = l.Select(p => { double s = 0; int c = 0; for (int q = 0; q < 9; q++) { int x = p.X - 1 + q % 3, y = p.Y - 1 + q / 3; if (x < 0 || y < 0 || x > t.Width || y > t.Height) continue; s += GroundOf(t.At(x, y)); c++; } return s / c; }).ToArray();
            for (int i = 0; i < now.Length; i++) SetGround(ref t.At(l[i].X, l[i].Y), now[i]);
        }
    }
    void TerrainNoise(OpArgs a)
    {
        var area = AreaOf(a); double h = a.Num("height") ?? 48, size = a.Num("size") ?? 1024; Falloff(a, "smooth", out var mode); if (h is < 0 or > 1000 || size is < 128 or > 20000) throw new UserError("BAD_VALUE", "height: from 0 to 1000, size: from 128 to 20000");
        int seed = Seed(a); var t = Shape(); foreach (var (x, y, d) in Corners(area)) { ref var c = ref t.At(x, y); SetGround(ref c, GroundOf(c) + Noise.Smooth(x * 128 / size, y * 128 / size, seed) * h * Power(mode, d, area)); }
    }

    // ---------- cliffs ----------
    void TerrainCliff(OpArgs a)
    {
        var area = AreaOf(a); int? to = a.Int("level"), by = a.Int("by"); if (to is null == by is null) throw new UserError("MISSING", "one parameter is required: level (level 0-14, normal ground is 2) or by (how many levels)");
        var t = Shape(); var l = Corners(area); int type = CliffType(a.Str("cliff"));
        foreach (var (x, y, _) in l) { int v = to ?? t.At(x, y).Layer + by!.Value; if (v is < 0 or > 14) throw new UserError("BAD_VALUE", $"cliff level {v}: allowed from 0 to 14"); }
        Levels(l.Select(p => (p.X, p.Y, to ?? t.At(p.X, p.Y).Layer + by!.Value)).ToList(), type);
    }
    int CliffType(string? code)
    {
        var t = Ground; if (code is null) return -1; int i = Array.IndexOf(t.Cliffs, code); if (i >= 0) return i;
        if (!game.Table(@"TerrainArt\CliffTypes.slk").Has(code)) throw new UserError("NOT_FOUND", $"no cliff type {code}", t.Cliffs); if (t.Cliffs.Length >= 15) throw new UserError("BAD_VALUE", "the map already has 15 cliff types", t.Cliffs);
        Shape(); t.Cliffs = [.. t.Cliffs, code]; return t.Cliffs.Length - 1;
    }
    /// <summary>Sets levels and pulls the neighbors along: adjacent corners differ by 2 at most, otherwise World Editor rewrites them itself.</summary>
    void Levels(List<(int X, int Y, int L)> set, int type)
    {
        var t = Shape(); var fix = set.Select(p => (p.X, p.Y)).ToHashSet(); var changed = new HashSet<(int X, int Y)>(); var q = new Queue<(int X, int Y)>();
        void Put(int x, int y, int l) { ref var c = ref t.At(x, y); if (c.Layer == l) return; c.Layer = (byte)l; changed.Add((x, y)); q.Enqueue((x, y)); }
        foreach (var (x, y, l) in set) { Put(x, y, l); q.Enqueue((x, y)); }
        while (q.TryDequeue(out var p)) foreach (var (nx, ny) in Around(p.X, p.Y)) if (!fix.Contains((nx, ny)) && t.At(p.X, p.Y).Layer is var l && t.At(nx, ny).Layer is var m && Math.Clamp((int)m, l - 2, l + 2) is var z && z != m) Put(nx, ny, z);
        int extra = changed.Count(c => !fix.Contains(c)); if (extra > 0) Warnings.Add($"near the area the level was also changed for {extra} corners: the game does not draw steps of more than 2");
        if (changed.Count == 0) return;
        // A ramp with a shifted corner stops being a ramp: remove it completely.
        var ramp = new Queue<(int, int)>(changed.SelectMany(c => Around(c.X, c.Y).Append(c)).Where(c => t.At(c.Item1, c.Item2).Ramp)); int gone = 0;
        while (ramp.TryDequeue(out var r)) { ref var c = ref t.At(r.Item1, r.Item2); if (!c.Ramp) continue; c.Flags &= 0xE; gone++; foreach (var n in Around(r.Item1, r.Item2)) ramp.Enqueue(n); }
        if (gone > 0) Warnings.Add("a ramp next to the changed cliff was removed: place it again with terrain.ramp"); Faces(changed, type);
    }
    IEnumerable<(int X, int Y)> Around(int x, int y) { for (int i = 0; i < 9; i++) if (i != 4 && x - 1 + i % 3 is var a && y - 1 + i / 3 is var b && a >= 0 && b >= 0 && a <= Ground.Width && b <= Ground.Height) yield return (a, b); }
    /// <summary>Wall type and look: corners next to a cliff or ramp get the cliff type, the others get 15.</summary>
    void Faces(HashSet<(int X, int Y)> changed, int type)
    {
        var t = Ground; if (t.Cliffs.Length == 0) throw new UserError("NO_CLIFFS", "the map has no cliff types", "cliff: a code from TerrainArt\\CliffTypes.slk");
        foreach (var (x, y) in changed.SelectMany(c => Around(c.X, c.Y).Append(c)).ToHashSet())
        {
            bool near = false; for (int i = 0; i < 4; i++) if (x - i % 2 is >= 0 and var a && y - i / 2 is >= 0 and var b && a < t.Width && b < t.Height && (t.Steep(a, b) || t.At(a, b).Ramp || t.At(a + 1, b).Ramp || t.At(a, b + 1).Ramp || t.At(a + 1, b + 1).Ramp)) near = true;
            ref var c = ref t.At(x, y); if (!near) { c.CliffType = 15; continue; }
            if (type >= 0) c.CliffType = (byte)type; else if (c.CliffType >= t.Cliffs.Length) c.CliffType = (byte)(Around(x, y).Select(n => (int)t.At(n.X, n.Y).CliffType).FirstOrDefault(k => k < t.Cliffs.Length, t.Cliffs.Length - 1));
            if (x == t.Width || y == t.Height || !t.Steep(x, y)) continue; int[] l = [t.At(x, y + 1).Layer, t.At(x + 1, y + 1).Layer, t.At(x + 1, y).Layer, c.Layer]; var name = string.Concat(l.Select(v => (char)('A' + v - l.Min()))); int have = 0;
            while (have < 3 && game.HasFile($@"Doodads\Terrain\Cliffs\Cliffs{name}{have}.mdx")) have++; c.CliffVariation = (byte)(have == 0 ? 0 : (int)(Noise.At(x, y, 7) * have));
        }
    }

    void TerrainRamp(OpArgs a)
    {
        var at = a.Nums("at", 2) ?? throw new UserError("MISSING", "missing at: [x, y] at a straight cliff edge"); double w = a.Num("width") ?? 512; var up = a.Str("up"); if (up is not (null or "north" or "south" or "east" or "west")) throw new UserError("BAD_VALUE", "up: the uphill side", "north", "south", "east", "west");
        int need = Math.Max(3, (int)Math.Round(w / 128) + 1); if (w is < 256 or > 4096) throw new UserError("BAD_VALUE", "width: from 256 to 4096"); Height(at[0], at[1]); var t = Ground; double fx = (at[0] - t.OffsetX) / 128 - .5, fy = (at[1] - t.OffsetY) / 128 - .5;
        // Axis s runs along the edge, axis u runs uphill: o is the lower row, o+1 the upper one, o-1 one more lower row.
        (int S, int O, string Up)? best = null; double bd = double.MaxValue; int two = 0;
        foreach (var (dir, vert, sign) in new[] { ("north", true, 1), ("south", true, -1), ("east", false, 1), ("west", false, -1) })
        {
            if (up is not null && up != dir) continue;
            for (int j = -4; j <= 4; j++) for (int i = -4; i <= 4; i++)
            {
                int x = (int)Math.Round(fx) + i, y = (int)Math.Round(fy) + j; int s = vert ? x : y, o = vert ? (sign > 0 ? y : y + 1) : sign > 0 ? x : x + 1; if (!Fits(s, o, dir, out bool steep2) || !Fits(s + 1, o, dir, out _)) { if (steep2) two++; continue; }
                double d = (x - fx) * (x - fx) + (y - fy) * (y - fy); if (d < bd) { bd = d; best = (s, o, dir); }
            }
        }
        if (best is not { } b) throw new UserError("NO_CLIFF", two > 0 ? "the step here is 2 levels, a ramp only covers 1: make an intermediate step" : $"near {N(at[0])}, {N(at[1])} there is no straight cliff edge 1 level high with even ground in front of it", "terrain.cliff");
        int lo = b.S, hi = b.S + 1; bool grow = true; while (hi - lo + 1 < need && grow) { grow = false; if (Fits(hi + 1, b.O, b.Up, out _)) { hi++; grow = true; } if (hi - lo + 1 < need && Fits(lo - 1, b.O, b.Up, out _)) { lo--; grow = true; } }
        if (hi - lo < 2) throw new UserError("TOO_NARROW", "the straight part of the cliff is shorter than 256: a ramp needs at least three corners in a row", "terrain.cliff"); if (hi - lo + 1 < need) Warnings.Add($"the ramp came out narrower: {(hi - lo) * 128} instead of {(need - 1) * 128}, the edge is not straight further on");
        Shape(); bool v = b.Up is "north" or "south"; int k = b.Up is "north" or "east" ? 1 : -1; var touched = new HashSet<(int X, int Y)>();
        for (int s = lo; s <= hi; s++) for (int r = -1; r <= 1; r++) { var p = v ? (s, b.O + r * k) : (b.O + r * k, s); t.At(p.Item1, p.Item2).Flags |= 1; touched.Add(p); }
        Faces(touched, -1); double c0 = (lo + hi) / 2.0 * 128, c1 = (b.O + k * .5) * 128; New("ramp", v ? $"{N(t.OffsetX + c0)},{N(t.OffsetY + c1)}" : $"{N(t.OffsetX + c1)},{N(t.OffsetY + c0)}");

        bool Fits(int s, int o, string dir, out bool two)
        {
            two = false; bool vt = dir is "north" or "south"; int g = dir is "north" or "east" ? 1 : -1; int L(int r, out bool ramp) { ramp = false; int x = vt ? s : o + r * g, y = vt ? o + r * g : s; if (x < 0 || y < 0 || x > t.Width || y > t.Height) return -99; ref var c = ref t.At(x, y); ramp = c.Ramp; return c.Layer; }
            int l0 = L(0, out var r0), l1 = L(1, out var r1), l2 = L(-1, out var r2), l3 = L(2, out _); if (l0 < 0 || l1 < 0 || l2 < 0) return false; two = l1 - l0 == 2 && l2 == l0; return l1 == l0 + 1 && l2 == l0 && l3 == l1 && !r0 && !r1 && !r2;
        }
    }

    // ---------- water ----------
    void TerrainWater(OpArgs a)
    {
        var area = AreaOf(a); var kind = a.Str("depth") ?? "shallow"; if (kind is not ("shallow" or "deep" or "none")) throw new UserError("BAD_VALUE", "depth: shallow (can wade), deep (cannot walk) or none (remove water)", "shallow", "deep", "none"); var bank = a.Str("bank") ?? "slope"; if (bank is not ("slope" or "cliff")) throw new UserError("BAD_VALUE", "bank: slope (a gentle bank) or cliff (a drop)", "slope", "cliff");
        double? level = a.Num("level"); var t = Shape(); var l = Corners(area); if (kind == "none") { foreach (var (x, y, _) in l) t.At(x, y).Flags &= 0xB; return; } float off = Paths.WaterOffset(t.Tileset); bool deep = kind == "deep";
        if (bank == "cliff")
        {
            if (level is not null) throw new UserError("BAD_VALUE", "level only works with bank: slope, with a cliff bank the water level is set by the cliff"); int top = l.Where(p => !t.At(p.X, p.Y).HasWater).Select(p => (int)t.At(p.X, p.Y).Layer).DefaultIfEmpty(-1).GroupBy(x => x).MaxBy(g => g.Count())!.Key; if (top < 0) { Warnings.Add("the area is already water: nothing changed"); return; } int bed = top - (deep ? 2 : 1); if (bed < 0) throw new UserError("BAD_VALUE", "the ground is already at the lowest cliff level: raise it with terrain.cliff or use bank: slope");
            Levels(l.Select(p => (p.X, p.Y, bed)).ToList(), -1); foreach (var (x, y, _) in l) { ref var c = ref t.At(x, y); c.Flags |= 4; c.Water = (ushort)Math.Clamp(0x2000 + (top - 2) * 0x200, 0, 0x3FFF); } return;
        }
        // Gentle bank: the bottom goes under water from the edge to the middle, the cliff level does not change.
        double surface = level ?? l.Where(p => p.D < 192 || double.IsInfinity(p.D)).Select(p => (double)t.At(p.X, p.Y).Height).DefaultIfEmpty(l.Min(p => (double)t.At(p.X, p.Y).Height)).Min() - 24, down = deep ? 160 : 40, shore = Math.Min(deep ? 320 : 192, area.Half * .75); int wet = 0;
        foreach (var (x, y, d) in l)
        {
            ref var c = ref t.At(x, y); double k = double.IsInfinity(d) ? 1 : Math.Clamp(d / shore, 0, 1), h = c.Height, z = Math.Min(h, h * (1 - k) + (surface - down) * k); SetGround(ref c, GroundOf(c) + z - h);
            if (c.Height >= surface) continue; c.Flags |= 4; c.Water = (ushort)Math.Clamp(Math.Round((surface - off) * 4 + 0x2000), 0, 0x3FFF); wet++;
        }
        if (wet == 0) Warnings.Add("no water is visible: the area is too narrow, the width should be at least 384");
        // Corners around the water keep the same level, otherwise the water edge breaks.
        foreach (var (x, y, _) in l) if (t.At(x, y).HasWater) foreach (var n in Around(x, y)) { ref var c = ref t.At(n.X, n.Y); if (!c.HasWater) { c.Flags |= 4; c.Water = t.At(x, y).Water; } }
    }

    // ---------- ground ----------
    void TerrainTile(OpArgs a)
    {
        var area = AreaOf(a); var code = a.Need("tile"); double part = a.Num("density") ?? 1; int seed = Seed(a); if (part is <= 0 or > 1) throw new UserError("BAD_VALUE", "density: a share from 0 to 1"); var t = Shape(); int i = Array.IndexOf(t.Tiles, code);
        if (i < 0)
        {
            var all = game.Table(@"TerrainArt\Terrain.slk"); if (!all.Has(code)) throw new UserError("NOT_FOUND", $"no ground type {code}", all.Ids.Where(x => x[0] == t.Tileset).ToArray());
            if (t.Tiles.Length >= 16) { var used = t.Corners.Select(c => (int)c.Tile).ToHashSet(); i = Enumerable.Range(0, 16).FirstOrDefault(k => !used.Contains(k), -1); if (i < 0) throw new UserError("PALETTE_FULL", "the map already has 16 ground types, no more are allowed", t.Tiles); t.Tiles[i] = code; }
            else { i = t.Tiles.Length; t.Tiles = [.. t.Tiles, code]; }
            if (t.HasForeignTiles) t.CustomTileset = 1;
        }
        foreach (var (x, y, _) in Corners(area)) if (part == 1 || Noise.Smooth(x / 5.0, y / 5.0, seed) * .5 + .25 + Noise.At(x, y, seed) * .5 < part) { ref var c = ref t.At(x, y); c.Tile = (byte)i; c.GroundVariation = Variation(x, y); }
        if (game.Table(@"TerrainArt\Terrain.slk") is var s && s.Get(code, "walkable") == "0") Warnings.Add($"{code}: this ground cannot be walked on"); else if (s.Get(code, "buildable") == "0") Warnings.Add($"{code}: this ground cannot be built on");
    }
    /// <summary>Tile variation with the same frequencies as in World Editor.</summary>
    public static byte Variation(int x, int y) { double r = Noise.At(x, y, 3); if (r < .9) return new byte[] { 0, 8, 4, 12, 16, 17 }[(int)(r / .15)]; r = (r - .9) * 10; return r < .7 ? new byte[] { 1, 5, 9, 13 }[(int)(r / .175)] : new byte[] { 2, 6, 10, 14 }[Math.Min(3, (int)((r - .7) / .075))]; }

    // ---------- doodads by area ----------
    string? Prop(string id, string name)
    {
        foreach (var kind in new[] { "destructable", "doodad" }) { var k = GameData.KindOf(kind); if (!Known(k, id)) continue; if (Custom(k, id) is { } c && game.Fields(k).FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } f && Find(c, f.Id) is { } v) return v.ToString(); return game.Table(k.Tables[0]).Get(BaseOf(k, id), name); }
        return null;
    }
    readonly Dictionary<string, (string? Tex, double Rot, bool Dest)> _prints = [];
    (string? Tex, double Rot, bool Dest) Print(string id)
    {
        if (_prints.TryGetValue(id, out var p)) return p; var tex = Prop(id, "pathTex"); return _prints[id] = (tex is { Length: > 4 } ? tex : null, double.TryParse(Prop(id, "fixedRot"), System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : -1, Known(GameData.KindOf("destructable"), id));
    }
    /// <param name="alive">true - trees and gates, false means doodads: only those are written into the pathing file.</param>
    IEnumerable<Footprint> Prints(JsonArray? list, bool alive)
    {
        foreach (var u in list ?? []) { var (tex, rot, dest) = Print(S(u!, "id")); if (tex is not null && dest == alive && ((int)D(u!, "flags", 2) & 2) != 0) yield return new(tex, D(u!, "x"), D(u!, "y"), rot >= 0 ? rot : D(u!, "angle")); }
    }
    void DoodadScatter(OpArgs a)
    {
        var area = AreaOf(a); var types = (a.Node("types") as JsonArray)?.Select(x => x!.ToString()).ToArray() ?? throw new UserError("MISSING", "missing types: a list of doodad ids"); if (types.Length == 0) throw new UserError("BAD_VALUE", "types: the list is empty"); var sc = a.Nums("scale", 2) ?? [.8, 1.2]; double gap = a.Num("spacing") ?? 128, part = a.Num("density") ?? 1; int seed = Seed(a);
        foreach (var id in types) if (!Known(GameData.KindOf("destructable"), id) && !Known(GameData.KindOf("doodad"), id)) throw new UserError("NOT_FOUND", $"no doodad {id}", "data find <name> kind=destructable"); if (gap is < 32 or > 4096 || part is <= 0 or > 1 || sc[0] < .05 || sc[1] > 20 || sc[0] > sc[1]) throw new UserError("BAD_VALUE", "spacing: from 32 to 4096, density: from 0 to 1, scale: [from, to]");
        var t = Ground; var list = Placed("doodads"); var units = st.Json("placed/units.json")?["units"]!.AsArray() ?? []; int cw = t.Width * 4; var map = Paths.Compute(t, Prints(list, false).Concat(Prints(list, true))); var m = MapBox; double step = types.Any(x => Print(x).Dest) ? Math.Max(64, Math.Ceiling(gap / 64) * 64) : gap;
        var near = list.Select(u => (X: D(u!, "x"), Y: D(u!, "y"))).GroupBy(p => ((int)Math.Floor(p.X / step), (int)Math.Floor(p.Y / step))).ToDictionary(g => g.Key, g => g.ToList()); int first = list.Count == 0 ? 0 : (int)list.Max(q => D(q!, "n")) + 1, n = first;
        for (int j = (int)Math.Ceiling(Math.Max(area.Box[1], m[1]) / step); j * step <= Math.Min(area.Box[3], m[3]); j++) for (int i = (int)Math.Ceiling(Math.Max(area.Box[0], m[0]) / step); i * step <= Math.Min(area.Box[2], m[2]); i++)
        {
            var id = types[(int)(Noise.At(i, j, seed + 11) * types.Length)]; var (tex, rot, dest) = Print(id); double jit = dest ? 0 : step * .35, x = i * step + (Noise.At(i, j, seed + 12) - .5) * 2 * jit, y = j * step + (Noise.At(i, j, seed + 13) - .5) * 2 * jit;
            if (area.Depth(x, y) < 0 || part < 1 && Noise.Smooth(x / 768, y / 768, seed) * .5 + .25 + Noise.At(i, j, seed) * .5 >= part) continue;
            if (units.Any(u => Math.Abs(D(u!, "x") - x) < (S(u!, "id") == "sloc" ? 512 : 192) && Math.Abs(D(u!, "y") - y) < (S(u!, "id") == "sloc" ? 512 : 192))) continue;
            int gx = (int)Math.Floor(x / step), gy = (int)Math.Floor(y / step); bool busy = false; for (int q = 0; q < 9 && !busy; q++) busy = near.TryGetValue((gx - 1 + q % 3, gy - 1 + q / 3), out var o) && o.Any(p => (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y) < step * step * (dest ? .98 : .3)); if (busy) continue;
            // Under a tree the ground is flat and dry: no cliff, no water, no map edge.
            for (int q = 0; q < 16 && !busy; q++) { int cx = (int)((x - m[0]) / 32) - 2 + q % 4, cy = (int)((y - m[1]) / 32) - 2 + q / 4; busy = cx < 0 || cy < 0 || cx >= cw || cy >= t.Height * 4 || (map[16 + cy * cw + cx] & (Pathing.NoWalk | Pathing.NoFly)) != 0 || (map[16 + cy * cw + cx] & Pathing.Land) == 0; } if (busy) continue;
            double s = Math.Round(sc[0] + (sc[1] - sc[0]) * Noise.At(i, j, seed + 14), 3); var u2 = new JsonObject { ["id"] = id }; int vars = int.TryParse(Prop(id, "numVar"), out int nv) ? nv : 1; if ((int)(Noise.At(i, j, seed + 15) * vars) is > 0 and var va) u2["variation"] = va;
            u2["x"] = Math.Round(x, 1); u2["y"] = Math.Round(y, 1); u2["z"] = Height(x, y); u2["angle"] = rot >= 0 ? rot : Math.Round(Noise.At(i, j, seed + 16) * 360); if (s != 1) { u2["sx"] = s; u2["sy"] = s; u2["sz"] = s; } u2["n"] = n++; list.Add((JsonNode)u2); Fresh.Add(u2); if (!near.TryGetValue((gx, gy), out var cell)) near[(gx, gy)] = cell = []; cell.Add((x, y));
        }
        if (n == first) { Warnings.Add("no doodads were placed: the area is occupied, water or cliff"); return; } New("doodad", n - first == 1 ? $"#{first}" : $"#{first}-#{n - 1} ({n - first} pcs)"); _doodads = _picture = true;
    }
    void DoodadClear(OpArgs a)
    {
        var area = AreaOf(a); var types = (a.Node("types") as JsonArray)?.Select(x => x!.ToString()).ToHashSet(); var list = Placed("doodads"); var keep = list.Where(u => area.Depth(D(u!, "x"), D(u!, "y")) < 0 || types is not null && !types.Contains(S(u!, "id"))).ToList(); int gone = list.Count - keep.Count; if (gone == 0) { Warnings.Add("the area has no such doodads"); return; }
        list.Clear(); foreach (var u in keep) list.Add(u); New("cleared", $"{gone} pcs"); _doodads = _picture = true;
    }

    // ---------- recalculation ----------
    /// <summary>
    /// Pathing and shadows change only where the calculation changes them: manual edits and quirks of the source file around stay.
    /// </summary>
    void Derive()
    {
        if (_before is null && !_doodads && !_icons && !_picture) return; var t = Ground; var info = st.Json("info.json"); var field = PlayField.Of(t, info); var now = st.Json("placed/doodads.json")?["doodads"]?.AsArray(); var was = st.Project.Json("placed/doodads.json")?["doodads"]?.AsArray();
        if (_before is not null || _doodads)
        {
            var next = Paths.Compute(t, Prints(now, false)); Merge(Wpm, Paths.Compute(_before ?? t, Prints(was, false)), next);
            if (_before is not null) { Merge(Shd, Shadows.Compute(_before), Shadows.Compute(t)); st.SetBytes(W3e, t.Write()); Lift(); }
        }
        if (_picture)
        {
            string name = "war3mapMap.blp", rel = "raw/" + name; foreach (var f in st.Project.Meta["files"]!.AsArray()) if (S(f!, "archive").Equals(name, StringComparison.OrdinalIgnoreCase)) rel = S(f!, "path");
            var big = (now ?? []).Where(u => Print(S(u!, "id")) is { Dest: true, Tex: not null }).Select(u => (D(u!, "x"), D(u!, "y"))); st.SetBytes(rel, Minimap.Render(t, field, game, _ => null, big));
        }
        if (_icons) Icons(field);
    }
    void Merge(string rel, byte[] was, byte[] next)
    {
        var file = st.Bytes(rel); if (file is null) return; if (file.Length != next.Length) { st.SetBytes(rel, next); return; }
        for (int i = 0; i < next.Length; i++) if (was.Length != next.Length || was[i] != next[i]) file[i] = next[i]; st.SetBytes(rel, file);
    }
    /// <summary>Everything that stood on the changed ground moves up and down with it.</summary>
    void Lift()
    {
        foreach (var f in new[] { "units", "doodads" }) foreach (var u in st.Json($"placed/{f}.json")?[f]?.AsArray() ?? [])
        {
            double x = D(u!, "x"), y = D(u!, "y"); if (!_before!.Inside(x, y)) continue; if (Fresh.Contains(u!)) { u!["z"] = Ground.HeightAt(x, y); continue; } float d = Ground.HeightAt(x, y) - _before.HeightAt(x, y); if (Math.Abs(d) < .01) continue; u!["z"] = (float)(D(u!, "z") + d);
        }
    }
    /// <summary>Placed in this batch: the ground under them could change later, the height is taken again at the end.</summary>
    readonly HashSet<JsonNode> Fresh = new(ReferenceEqualityComparer.Instance);

    void Icons(PlayField field)
    {
        var o = st.Json("icons.json", () => new() { ["version"] = 0, ["icons"] = new JsonArray() }); var list = o["icons"]!.AsArray(); string B(string id) => id == "sloc" || !Known(GameData.KindOf("unit"), id) ? id : BaseOf(GameData.KindOf("unit"), id);
        static string K(JsonObject i) => i.ToJsonString(); var was = Minimap.Icons(st.Project.Json("placed/units.json")?["units"]?.AsArray() ?? [], field, game, B); var now = Minimap.Icons(st.Json("placed/units.json")?["units"]?.AsArray() ?? [], field, game, B); var a = was.Select(K).ToList(); var b = now.Select(K).ToList(); foreach (var k in a.ToList()) if (b.Remove(k)) a.Remove(k);
        foreach (var i in was.Where(i => a.Remove(K(i)))) if (list.FirstOrDefault(x => D(x!, "type") == D(i, "type") && Math.Abs(D(x!, "x") - D(i, "x")) <= 1 && Math.Abs(D(x!, "y") - D(i, "y")) <= 1) is { } old) list.Remove(old);
        foreach (var i in now.Where(i => b.Remove(K(i)))) list.Add((JsonNode)i);
    }
}
