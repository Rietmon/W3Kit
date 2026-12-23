namespace W3Kit.World;

/// <summary>Where one can walk: 32x32 cells, blocked by bit NoWalk.</summary>
public sealed class Walk(byte[] wpm, int width, double x0, double y0)
{
    readonly int _h = (wpm.Length - 16) / width;
    public int Cell(double x, double y) { int cx = (int)Math.Floor((x - x0) / 32), cy = (int)Math.Floor((y - y0) / 32); return cx < 0 || cy < 0 || cx >= width || cy >= _h ? -1 : cy * width + cx; }
    public bool Free(int c) => c >= 0 && (wpm[16 + c] & Pathing.NoWalk) == 0;
    /// <summary>The nearest free cell within four steps: a start location or building often stands on its own footprint.</summary>
    public int Near(int c) { if (c < 0 || Free(c)) return c; for (int r = 1; r <= 4; r++) for (int j = -r; j <= r; j++) for (int i = -r; i <= r; i++) { int x = c % width + i, y = c / width + j; if (x >= 0 && y >= 0 && x < width && y < _h && Free(y * width + x)) return y * width + x; } return -1; }
    /// <summary>Steps from the start to each cell, -1 is unreachable. A unit of usual size takes 2x2 cells.</summary>
    public int[] From(int start)
    {
        var d = new int[width * _h]; Array.Fill(d, -1); if (start < 0) return d; bool Fit(int c) => Free(c) && (c % width == width - 1 || Free(c + 1)) && (c / width == _h - 1 || Free(c + width));
        var q = new Queue<int>(); d[start] = 0; q.Enqueue(start);
        while (q.TryDequeue(out var c)) { int x = c % width, y = c / width; foreach (var (a, b) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) }) if (a >= 0 && b >= 0 && a < width && b < _h && b * width + a is var n && d[n] < 0 && Fit(n)) { d[n] = d[c] + 1; q.Enqueue(n); } }
        return d;
    }
}
