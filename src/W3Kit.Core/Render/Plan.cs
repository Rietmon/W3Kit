using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using W3Kit.Formats;
using W3Kit.Game;
using W3Kit.World;

namespace W3Kit.Render;

public enum Mark { Unit, Building, Item, Start, Tree, Gate, Doodad }
public sealed record Placed(Mark Kind, int N, string Id, string Name, double X, double Y, double Angle, double Size, int Owner);
/// <summary>What changed: terrain corners and objects. From is the previous place.</summary>
public sealed record Change(Placed What, string Kind, (double X, double Y)? From);

/// <summary>Top-down map scheme. Drawn without a browser, north is up.</summary>
public sealed class Plan
{
    const int Left = 58, Top = 10, Right = 14, Bottom = 50;
    readonly double _k; readonly double[] _r; public int Width { get; } public int Height { get; }
    public double UnitsPerPixel => 1 / _k; public (int X, int Y) Origin => (Left, Top);
    public int HiddenLabels { get; private set; } public int Grid { get; private set; }

    public Plan(double[] rect, int size)
    {
        _r = rect; double w = rect[2] - rect[0], h = rect[3] - rect[1]; _k = Math.Min(size / w, size / h); Width = Left + (int)Math.Round(w * _k) + Right; Height = Top + (int)Math.Round(h * _k) + Bottom;
    }
    public PointF At(double x, double y) => new((float)(Left + (x - _r[0]) * _k), (float)(Top + (_r[3] - y) * _k));

    public static Color Team(int o) => o is >= 0 and < 12 ? Color.FromArgb(Convert.ToInt32(Minimap.Colors[o][4..6], 16), Convert.ToInt32(Minimap.Colors[o][2..4], 16), Convert.ToInt32(Minimap.Colors[o][..2], 16)) : o == 12 ? Color.FromArgb(70, 70, 70) : Color.FromArgb(210, 210, 190);

    public byte[] Draw(Terrain t, PlayField f, GameData game, byte[]? pathing, IEnumerable<Placed> things, IEnumerable<(string Name, double[] Rect)> regions, bool grid, bool labels, bool[]? ground = null, List<Change>? changes = null)
    {
        using var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppRgb); using (var fill = Graphics.FromImage(bmp)) fill.Clear(Color.FromArgb(24, 27, 33)); Land(bmp, t, f, game, pathing, ground);
        using var g = Graphics.FromImage(bmp); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; using var font = new Font("Segoe UI", 12, FontStyle.Bold, GraphicsUnit.Pixel); using var small = new Font("Segoe UI", 11, GraphicsUnit.Pixel);
        var plot = new RectangleF(Left, Top, Width - Left - Right, Height - Top - Bottom); var taken = new List<RectangleF>();
        if (grid)
        {
            Grid = new[] { 128, 256, 512, 1024, 2048, 4096 }.First(s => s * _k >= 62 || s == 4096); using var pen = new Pen(Color.FromArgb(70, 255, 255, 255)); using var axis = new Pen(Color.FromArgb(150, 255, 255, 255)); float end = -99;
            for (double x = Math.Ceiling(_r[0] / Grid) * Grid; x <= _r[2]; x += Grid) { var p = At(x, _r[1]); g.DrawLine(x == 0 ? axis : pen, p.X, Top, p.X, p.Y); var s = x.ToString(CultureInfo.InvariantCulture); var w = g.MeasureString(s, small).Width; if (p.X - w / 2 > end) { g.DrawString(s, small, Brushes.Gainsboro, p.X - w / 2, p.Y + 3); end = p.X + w / 2; } }
            for (double y = Math.Ceiling(_r[1] / Grid) * Grid; y <= _r[3]; y += Grid) { var p = At(_r[0], y); g.DrawLine(y == 0 ? axis : pen, Left, p.Y, plot.Right, p.Y); var s = y.ToString(CultureInfo.InvariantCulture); g.DrawString(s, small, Brushes.Gainsboro, Left - 3 - g.MeasureString(s, small).Width, p.Y - 7); }
        }
        g.SetClip(plot);
        // The cliff level as a number in the middle of cells if there are several levels.
        if (t.Corners.Select(c => c.Layer).Distinct().Count() > 1)
        {
            using var dim = new SolidBrush(Color.FromArgb(150, 255, 255, 255)); double step = Math.Max(256, 90 / _k);
            for (double y = _r[1] + step / 2; y < _r[3]; y += step) for (double x = _r[0] + step / 2; x < _r[2]; x += step) if (t.Inside(x, y)) { int i = Math.Min((int)((x - t.OffsetX) / 128), t.Width - 1), j = Math.Min((int)((y - t.OffsetY) / 128), t.Height - 1); if (!t.Steep(i, j)) { var p = At(x, y); g.DrawString(t.At(i, j).Layer.ToString(), small, dim, p.X - 5, p.Y - 7); } }
        }
        void Label(string s, PointF p, Color c, float off)
        {
            var sz = g.MeasureString(s, font); foreach (var (dx, dy) in new[] { (off, -8f), (-sz.Width - off, -8f), (-sz.Width / 2, off), (-sz.Width / 2, -off - 15), (off, 5f), (off, -21f) })
            {
                var r = new RectangleF(Math.Clamp(p.X + dx, plot.Left, Math.Max(plot.Left, plot.Right - sz.Width)), p.Y + dy, sz.Width, 15); if (r.Top < plot.Top || r.Bottom > plot.Bottom || taken.Any(q => q.IntersectsWith(r))) continue; taken.Add(r);
                using var b = new SolidBrush(Color.FromArgb(220, 0, 0, 0)); foreach (var (a, e) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) }) g.DrawString(s, font, b, r.X + a, r.Y + e); using var q2 = new SolidBrush(c); g.DrawString(s, font, q2, r.X, r.Y); return;
            }
            HiddenLabels++;
        }
        var list = things.ToList(); foreach (var o in list.OrderByDescending(o => o.Kind)) Sign(g, o);
        using (var pen = new Pen(Color.FromArgb(120, 210, 255), 2)) foreach (var (_, r) in regions) { var a = At(r[0], r[3]); var b = At(r[2], r[1]); g.DrawRectangle(pen, a.X, a.Y, Math.Max(2, b.X - a.X), Math.Max(2, b.Y - a.Y)); }
        foreach (var c in changes ?? [])
        {
            var p = At(c.What.X, c.What.Y); float r = Radius(c.What) + 5; using var pen = new Pen(c.Kind == "added" ? Color.Lime : c.Kind == "removed" ? Color.Red : Color.Orange, 2.5f);
            if (c.Kind == "removed") { g.DrawLine(pen, p.X - r, p.Y - r, p.X + r, p.Y + r); g.DrawLine(pen, p.X - r, p.Y + r, p.X + r, p.Y - r); } else g.DrawEllipse(pen, p.X - r, p.Y - r, r * 2, r * 2); if (c.From is { } q) { pen.EndCap = LineCap.ArrowAnchor; g.DrawLine(pen, At(q.X, q.Y), p); }
        }
        if (labels)
        {
            foreach (var o in list.Where(o => o.Kind <= Mark.Start).OrderByDescending(o => o.Kind == Mark.Start).ThenByDescending(o => o.Kind == Mark.Building)) { var p = At(o.X, o.Y); if (plot.Contains(p)) Label(o.Kind == Mark.Start ? $"start {o.Owner + 1}" : $"{o.Name} #{o.N}", p, o.Kind == Mark.Item ? Color.Gold : Color.White, Radius(o) + 2); }
            foreach (var (n, r) in regions) { var p = At(Math.Max(r[0], _r[0]), Math.Min(r[3], _r[3])); if (r[2] > _r[0] && r[0] < _r[2] && r[3] > _r[1] && r[1] < _r[3]) Label(n, new(p.X, p.Y + 10), Color.FromArgb(150, 220, 255), 3); }
        }
        g.ResetClip(); float lx = Left; void Key(Color c, string s) { using var b = new SolidBrush(c); g.FillRectangle(b, lx, Height - 21, 11, 11); g.DrawRectangle(Pens.Black, lx, Height - 21, 11, 11); g.DrawString(s, small, Brushes.Gainsboro, lx + 14, Height - 23); lx += 24 + g.MeasureString(s, small).Width; }
        Key(Color.FromArgb(45, 35, 30), "cliff"); Key(Color.Orange, "ramp"); Key(Color.FromArgb(90, 160, 215), "shallow"); Key(Color.FromArgb(25, 60, 150), "deep"); Key(Color.FromArgb(20, 85, 30), "trees"); if (pathing is not null) { Key(Color.FromArgb(225, 50, 50), "no walking"); Key(Color.FromArgb(230, 200, 60), "no building"); }
        if (changes is not null) { Key(Color.Magenta, "terrain changed"); Key(Color.Lime, "added"); Key(Color.Orange, "moved"); Key(Color.Red, "removed"); }
        var m = new MemoryStream(); bmp.Save(m, ImageFormat.Png); return m.ToArray();
    }

    float Radius(Placed o) => o.Kind switch { Mark.Building => (float)Math.Max(5, o.Size * _k), Mark.Unit => (float)Math.Max(4.5, o.Size * _k), Mark.Start => 9, Mark.Item => 5, Mark.Tree => (float)Math.Max(1.5, 62 * _k), Mark.Gate => (float)Math.Max(3, 60 * _k), _ => (float)Math.Max(1.2, 22 * _k) };
    void Sign(Graphics g, Placed o)
    {
        var p = At(o.X, o.Y); float r = Radius(o); if (p.X < Left - r || p.Y < Top - r || p.X > Width - Right + r || p.Y > Height - Bottom + r) return;
        switch (o.Kind)
        {
            case Mark.Tree: using (var b = new SolidBrush(Color.FromArgb(215, 20, 85, 30))) g.FillEllipse(b, p.X - r, p.Y - r, r * 2, r * 2); break;
            case Mark.Gate: using (var b = new SolidBrush(Color.FromArgb(200, 150, 95, 40))) g.FillRectangle(b, p.X - r, p.Y - r, r * 2, r * 2); break;
            case Mark.Doodad: using (var b = new SolidBrush(Color.FromArgb(170, 190, 180, 160))) g.FillRectangle(b, p.X - r, p.Y - r, r * 2, r * 2); break;
            case Mark.Item: g.FillPolygon(Brushes.Gold, new PointF[] { new(p.X, p.Y - r), new(p.X + r, p.Y), new(p.X, p.Y + r), new(p.X - r, p.Y) }); g.DrawPolygon(Pens.Black, new PointF[] { new(p.X, p.Y - r), new(p.X + r, p.Y), new(p.X, p.Y + r), new(p.X - r, p.Y) }); break;
            case Mark.Start: using (var pen = new Pen(Color.Black, 5)) g.DrawEllipse(pen, p.X - r, p.Y - r, r * 2, r * 2); using (var pen = new Pen(Team(o.Owner), 3)) g.DrawEllipse(pen, p.X - r, p.Y - r, r * 2, r * 2); break;
            default:
                using (var b = new SolidBrush(Team(o.Owner))) using (var pen = new Pen(o.Owner == 12 ? Color.OrangeRed : Color.Black, 1.5f))
                { if (o.Kind == Mark.Building) { g.FillRectangle(b, p.X - r, p.Y - r, r * 2, r * 2); g.DrawRectangle(pen, p.X - r, p.Y - r, r * 2, r * 2); } else { g.FillEllipse(b, p.X - r, p.Y - r, r * 2, r * 2); g.DrawEllipse(pen, p.X - r, p.Y - r, r * 2, r * 2); double a = o.Angle * Math.PI / 180; g.DrawLine(Pens.White, p.X, p.Y, p.X + (float)Math.Cos(a) * (r + 3), p.Y - (float)Math.Sin(a) * (r + 3)); } }
                break;
        }
    }

    unsafe void Land(Bitmap bmp, Terrain t, PlayField f, GameData game, byte[]? pathing, bool[]? changed)
    {
        var terr = game.Table(@"TerrainArt\Terrain.slk"); float off = new Pathing(game).WaterOffset(t.Tileset);
        var col = t.Tiles.Select(c => terr.Get(c, "dir") is { } d && game.Read($@"{d}\{terr.Get(c, "file")}.blp") is { } b && Blp.Average(b) is { } a ? a : (R: 90.0, G: 90.0, B: 70.0)).ToArray(); var z = new float[t.Corners.Length]; for (int y = 0; y <= t.Height; y++) for (int x = 0; x <= t.Width; x++) z[y * t.Columns + x] = t.Surface(x, y);
        int pw = Width - Left - Right, ph = Height - Top - Bottom, cw = t.Width * 4; var data = bmp.LockBits(new(Left, Top, pw, ph), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        try
        {
            for (int py = 0; py < ph; py++)
            {
                var row = (byte*)data.Scan0 + py * data.Stride;
                for (int px = 0; px < pw; px++)
                {
                    double x = _r[0] + (px + .5) / _k, y = _r[3] - (py + .5) / _k; if (!t.Inside(x, y)) { row[px * 4] = row[px * 4 + 1] = row[px * 4 + 2] = 12; continue; }
                    double fx = (x - t.OffsetX) / 128, fy = (y - t.OffsetY) / 128; int ix = Math.Min((int)fx, t.Width - 1), iy = Math.Min((int)fy, t.Height - 1), cx = (int)Math.Round(fx), cy = (int)Math.Round(fy), at = iy * t.Columns + ix; ref var c = ref t.At(cx, cy); double u = fx - ix, v = fy - iy;
                    var (r, g, b) = c.Tile < col.Length ? col[c.Tile] : (90, 90, 70); double gx = (z[at + 1] - z[at]) * (1 - v) + (z[at + t.Columns + 1] - z[at + t.Columns]) * v, gy = (z[at + t.Columns] - z[at]) * (1 - u) + (z[at + t.Columns + 1] - z[at + 1]) * u;
                    // Light from the north-west: this way the eye reads high ground as high.
                    double k = Math.Clamp(1.12 + (gx - gy) * .0065, .55, 1.6); r *= k; g *= k; b *= k; bool steep = t.Steep(ix, iy);
                    if (steep) { r = r * .3 + 28; g = g * .3 + 21; b = b * .3 + 17; } else if (Ramp(t, ix, iy) && ((int)((x + y) / Math.Max(24, 6 / _k)) & 1) == 0) { r = r * .4 + 150; g = g * .4 + 98; b *= .4; }
                    if (!steep && (c.HasWater || t.At(ix, iy).HasWater) && t.Depth(fx, fy, off) is > 0 and var d) { double a = d >= Pathing.Deep ? .8 : .6; var (wr, wg, wb) = d >= Pathing.Deep ? (18, 50, 140) : (85, 165, 225); r = r * (1 - a) + wr * a; g = g * (1 - a) + wg * a; b = b * (1 - a) + wb * a; }
                    if (pathing is not null) { int q = 16 + Math.Min((int)(fy * 4), t.Height * 4 - 1) * cw + Math.Min((int)(fx * 4), cw - 1); if (q < pathing.Length) { var p = pathing[q]; if ((p & Pathing.NoWalk) != 0) { r = r * .45 + 125; g *= .45; b *= .45; } else if ((p & Pathing.NoBuild) != 0) { r = r * .6 + 90; g = g * .6 + 76; b *= .6; } } }
                    if (changed is not null && changed[cy * t.Columns + cx]) { r = r * .5 + 127; g *= .5; b = b * .5 + 127; }
                    if (x < f.X || y < f.Y || x > f.X + f.W || y > f.Y + f.H) { r *= .35; g *= .35; b *= .35; }
                    row[px * 4] = (byte)Math.Clamp(b, 0, 255); row[px * 4 + 1] = (byte)Math.Clamp(g, 0, 255); row[px * 4 + 2] = (byte)Math.Clamp(r, 0, 255);
                }
            }
        }
        finally { bmp.UnlockBits(data); }
    }
    static bool Ramp(Terrain t, int x, int y) { ref var a = ref t.At(x, y); ref var b = ref t.At(x + 1, y); ref var c = ref t.At(x, y + 1); ref var d = ref t.At(x + 1, y + 1); return a.Ramp && b.Ramp && c.Ramp && d.Ramp; }
}
