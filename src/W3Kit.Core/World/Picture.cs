using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace W3Kit.World;

/// <summary>An image from PNG, JPG or BMP: argb pixels, rows from top to bottom.</summary>
public sealed record Picture(int[] Px, int W, int H)
{
    public bool Alpha => Px.Any(p => (uint)p >> 24 < 250);
    public static Picture Load(byte[] d, int? width = null, int? height = null, int limit = 512)
    {
        Bitmap src; try { src = new Bitmap(new MemoryStream(d)); } catch (ArgumentException) { throw new InvalidDataException("the image cannot be read, use PNG, JPG or BMP"); }
        using (src)
        {
            static int Pow(int v, int max) { int p = 1; while (p < v && p < max) p *= 2; return p; } int w = width ?? Pow(src.Width, limit), h = height ?? Pow(src.Height, limit);
            using var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b)) using (var wrap = new ImageAttributes())
            {
                wrap.SetWrapMode(WrapMode.TileFlipXY); g.CompositingMode = CompositingMode.SourceCopy; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.InterpolationMode = w == src.Width && h == src.Height ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, wrap);
            }
            var l = b.LockBits(new(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); var px = new int[w * h]; System.Runtime.InteropServices.Marshal.Copy(l.Scan0, px, 0, px.Length); b.UnlockBits(l); return new(px, w, h);
        }
    }
    public static Picture Solid(int rgb) => new(Enumerable.Repeat(rgb | unchecked((int)0xFF000000), 64).ToArray(), 8, 8);
    static int Rgb(int p, Func<int, int> f) => p & unchecked((int)0xFF000000) | Math.Clamp(f(p >> 16 & 255), 0, 255) << 16 | Math.Clamp(f(p >> 8 & 255), 0, 255) << 8 | Math.Clamp(f(p & 255), 0, 255);
    /// <summary>Button frame: light top and left edges, dark bottom and right ones. Passive buttons have none.</summary>
    public Picture Bevel() => this with { Px = Px.Select((p, i) => { int x = i % W, y = i / W, near = Math.Min(x, y), far = Math.Min(W - 1 - x, H - 1 - y); return Math.Min(near, far) >= 4 ? p : Math.Min(near, far) == 0 ? Rgb(p, c => c / 6) : near <= far ? Rgb(p, c => c + (170 - c) * 6 / 10) : Rgb(p, c => c * 4 / 10); }).ToArray() };
    /// <summary>Disabled button: dim and almost colorless.</summary>
    public Picture Disabled() => this with { Px = Px.Select(p => { int g = ((p >> 16 & 255) * 3 + (p >> 8 & 255) * 6 + (p & 255)) / 10; return Rgb(p, c => (g * 3 + c) / 4 * 45 / 100); }).ToArray() };
    public byte[] Blp() => World.Blp.Write(Px, W, H, Alpha);
}
