using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace HassAmp.Classic;

internal sealed class PixelSurface(int height, int width = 275) : IDisposable
{
    private readonly Bitmap _bitmap = new(width, height, PixelFormat.Format32bppRgb);
    public byte[] Pixels { get; } = new byte[width * height * 4];

    public void Paint(Graphics g, int zoom, Action<Graphics>? drawText = null)
    {
        var source = new Rectangle(0, 0, width, height);
        var bits = _bitmap.LockBits(source, ImageLockMode.WriteOnly, _bitmap.PixelFormat);
        try { Marshal.Copy(Pixels, 0, bits.Scan0, Pixels.Length); }
        finally { _bitmap.UnlockBits(bits); }

        if (drawText != null)
        {
            using var canvas = Graphics.FromImage(_bitmap);
            canvas.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
            drawText(canvas);
        }

        var state = g.Save();
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.DrawImage(_bitmap, new Rectangle(0, 0, width * zoom, height * zoom), source, GraphicsUnit.Pixel);
        g.Restore(state);
    }

    public static void Line(Graphics canvas, string text, Font font, Rectangle rect, Color color,
        StringAlignment alignment = StringAlignment.Near)
    {
        using var ink = new SolidBrush(color);
        using var format = StringFormat.GenericTypographic;
        format.FormatFlags = StringFormatFlags.NoWrap;
        format.Alignment = alignment;
        format.LineAlignment = StringAlignment.Center;
        format.Trimming = StringTrimming.EllipsisCharacter;
        canvas.DrawString(text, font, ink, rect, format);
    }

    public void Dispose() => _bitmap.Dispose();
}
