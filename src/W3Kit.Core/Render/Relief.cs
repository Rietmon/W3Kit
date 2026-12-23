using W3Kit.Formats;
using W3Kit.Game;

namespace W3Kit.Render;

/// <summary>Model of a cliff or a ramp slope. X, Y is the lower right corner of the footprint, Z is the height of the lower level.</summary>
public sealed record CliffPiece(string Model, int Type, float X, float Y, float Z);
/// <summary>A ground layer on a tile. Base is the bottom layer with a pattern variation, for the upper ones Cell is a corner mask.</summary>
public readonly record struct Layer(int Tile, int Texture, int Cell, bool Base);

/// <summary>What the visible ground is made of: texture layers, cliffs, ramp slopes.</summary>
public sealed class Relief
{
    public List<string> Textures { get; } = []; public List<string> CliffTextures { get; } = [];
    public List<Layer> Layers { get; } = []; public List<CliffPiece> Pieces { get; } = [];
    /// <summary>Cliff models that the game does not have: the picture has a hole in their place.</summary>
    public SortedSet<string> Missing { get; } = [];
    public int Ramps { get; private set; }

    static readonly Dictionary<char, string> Blights = new()
    {
        ['A'] = "Ashen", ['B'] = "Barrens", ['C'] = "Felwood", ['D'] = "Cave", ['F'] = "Lordf", ['G'] = "Dungeon", ['I'] = "Ice", ['J'] = "DRuins", ['K'] = "Citadel", ['L'] = "Lords",
        ['N'] = "North", ['O'] = "Outland", ['Q'] = "VillageFall", ['V'] = "Village", ['W'] = "Lordw", ['X'] = "Village", ['Y'] = "Village", ['Z'] = "Ruins",
    };

    public Relief(Terrain t, GameData game)
    {
        var terr = game.Table(@"TerrainArt\Terrain.slk"); var types = game.Table(@"TerrainArt\CliffTypes.slk"); var exists = new Dictionary<string, bool>();
        bool Has(string m) => exists.TryGetValue(m, out var h) ? h : exists[m] = game.HasFile(m);
        foreach (var c in t.Tiles) Textures.Add($@"{terr.Get(c, "dir")}\{terr.Get(c, "file")}.blp"); int blight = Textures.Count; Textures.Add($@"TerrainArt\Blight\{Blights.GetValueOrDefault(t.Tileset, "Lords")}_Blight.blp");
        foreach (var c in t.Cliffs) CliffTextures.Add($@"{types.Get(c, "texDir")}\{types.Get(c, "texFile")}.blp");
        int w = t.Width, h = t.Height; var covered = new bool[w * h]; var cliff = new bool[w * h]; var slab = new bool[w * h];
        // Type 15 in old maps means the second cliff of the map.
        int Type(int x, int y) => t.At(x, y).CliffType is var c && c < t.Cliffs.Length ? c : Math.Min(1, t.Cliffs.Length - 1);
        string Dir(int type, string col) => type < 0 ? "Cliffs" : types.Get(t.Cliffs[type], col) is { Length: > 1 } d ? d : col == "rampModelDir" ? "CliffTrans" : "Cliffs";
        bool Uneven(int x, int y) => t.At(x, y).Layer is var l && (t.At(x + 1, y).Layer != l || t.At(x, y + 1).Layer != l || t.At(x + 1, y + 1).Layer != l);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) cliff[y * w + x] = Uneven(x, y);

        // Ramp side: one model for two tiles, the cliff with the step and the next tile down the slope.
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            if (!t.Steep(x, y)) continue; int type = Type(x, y), low = Low(t, x, y);
            foreach (var (ax, ay, bx, by) in new[] { (1, 0, 1, 1), (0, 0, 0, 1), (0, 1, 1, 1), (0, 0, 1, 0) })
            {
                ref var a = ref t.At(x + ax, y + ay); ref var b = ref t.At(x + bx, y + by); int n = 0; for (int k = 0; k < 4; k++) if (t.At(x + k % 2, y + k / 2).Ramp) n++;
                if (n != 2 || !a.Ramp || !b.Ramp || Math.Abs(a.Layer - b.Layer) != 1) continue; bool vertical = ax == bx, up = b.Layer > a.Layer;
                if (!(vertical ? t.Slope(ax == 1 ? x + 1 : x - 1, y) : t.Slope(x, ay == 1 ? y + 1 : y - 1))) continue;
                int dx = vertical ? 0 : up ? -1 : 1, dy = vertical ? up ? -1 : 1 : 0; if (x + dx < 0 || y + dy < 0 || x + dx >= w || y + dy >= h || slab[(y + dy) * w + x + dx]) continue;
                char C(int i, int j) { ref var c = ref t.At(x + i, y + j); int d = c.Layer - low; return c.Ramp ? d switch { 0 => 'L', 1 => 'H', 2 => 'X', _ => '?' } : (char)('A' + d); }
                var dir = Dir(type, "rampModelDir"); var m = $@"Doodads\Terrain\{dir}\{dir}{C(0, 0)}{C(0, 1)}{C(1, 1)}{C(1, 0)}0.mdx"; if (!Has(m)) continue;
                Pieces.Add(new(m, Math.Max(0, type), t.OffsetX + (Math.Max(x, x + dx) + 1) * 128, t.OffsetY + Math.Min(y, y + dy) * 128, (low - 2) * 128)); slab[y * w + x] = slab[(y + dy) * w + x + dx] = true; Ramps++; break;
            }
        }
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = y * w + x; covered[i] = slab[i]; if (slab[i] || !t.Steep(x, y)) continue; int type = Type(x, y), low = Low(t, x, y); covered[i] = true;
            char C(int a, int b) => (char)('A' + t.At(x + a, y + b).Layer - low); var dir = Dir(type, "cliffModelDir"); var name = $@"Doodads\Terrain\{dir}\{dir}{C(0, 0)}{C(0, 1)}{C(1, 1)}{C(1, 0)}"; int v = t.At(x, y).CliffVariation; while (v > 0 && !Has($"{name}{v}.mdx")) v--;
            if (Has($"{name}{v}.mdx")) Pieces.Add(new($"{name}{v}.mdx", Math.Max(0, type), t.OffsetX + (x + 1) * 128, t.OffsetY + y * 128, (low - 2) * 128)); else Missing.Add($"{name}0.mdx");
        }

        // Corners at a cliff and a ramp are painted with the ground of that cliff.
        var under = t.Cliffs.Select(c => Array.IndexOf(t.Tiles, types.Get(c, "groundTile"))).ToArray(); var paint = new int[t.Corners.Length];
        for (int y = 0; y <= h; y++) for (int x = 0; x <= w; x++)
        {
            ref var c = ref t.At(x, y); int p = c.Blight ? blight : Math.Min((int)c.Tile, blight - 1);
            for (int k = 0; k < 4; k++) { int a = x - 1 + k % 2, b = y - 1 + k / 2; if (a >= 0 && b >= 0 && a < w && b < h && (cliff[b * w + a] || slab[b * w + a]) && Type(a, b) is >= 0 and var q && under[q] is >= 0 and var g) { p = g; break; } }
            paint[y * (w + 1) + x] = p;
        }
        Span<int> q4 = stackalloc int[4];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = y * w + x; if (covered[i]) continue; int at = y * (w + 1) + x; q4[0] = paint[at + 1]; q4[1] = paint[at]; q4[2] = paint[at + w + 2]; q4[3] = paint[at + w + 1]; int last = -1;
            for (bool first = true; ; first = false) { int next = int.MaxValue; foreach (var p in q4) if (p > last && p < next) next = p; if (next == int.MaxValue) break; int mask = 0; for (int k = 0; k < 4; k++) if (q4[k] == next) mask |= 1 << k; Layers.Add(new(i, next, first ? t.At(x, y).GroundVariation : mask, first)); last = next; }
        }
    }
    static int Low(Terrain t, int x, int y) => Math.Min(Math.Min(t.At(x, y).Layer, t.At(x + 1, y).Layer), Math.Min(t.At(x, y + 1).Layer, t.At(x + 1, y + 1).Layer));
}
