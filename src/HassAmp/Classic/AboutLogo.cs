using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace HassAmp.Classic;

internal sealed class AboutLogo : Control
{
    private const int Columns = 226, Rows = 144;
    private readonly Bitmap _logo = DrawLogo();
    private readonly PixelSurface _flames = new(Rows, Columns);
    private readonly byte[] _heat = new byte[Columns * Rows];
    private readonly List<int> _fuel = [];
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 40 };

    public AboutLogo()
    {
        DoubleBuffered = true;
        BackColor = Color.Black;
        for (int y = 0; y < Rows; y++)
        for (int x = 0; x < Columns; x++)
            if (_logo.GetPixel(x * 2, y * 2).A > 128) _fuel.Add(y * Columns + x);
        for (int i = 0; i < 18; i++) Advance();
        _timer.Tick += (_, _) => { Advance(); Invalidate(); };
        VisibleChanged += (_, _) => _timer.Enabled = Visible && SystemInformation.UIEffectsEnabled;
    }

    private void Advance()
    {
        // Heat rises one row each frame. The opaque parts of the logo keep it lit.
        var pixels = MemoryMarshal.Cast<byte, int>(_flames.Pixels.AsSpan());
        foreach (int i in _fuel) _heat[i] = (byte)Random.Shared.Next(60, 256);
        for (int i = Columns; i < _heat.Length - Columns - 1; i++)
        {
            int below = i + Columns;
            int heat = _heat[below];
            if (heat != 0 || _heat[i] != 0)
            {
                int drift = Random.Shared.Next(-1, 2);
                heat = (heat + _heat[below + drift] * 2 + _heat[i]) / 4;
                heat = Math.Max(0, heat - Random.Shared.Next(3, 28));
            }
            _heat[i] = (byte)heat;
            pixels[i] = Math.Min(255, heat * 2) << 16 | Math.Max(0, heat - 100) << 8 | heat / 12;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.ScaleTransform(Width / (2f * Columns), Height / (2f * Rows));
        _flames.Paint(g, 2);
        g.DrawImage(_logo, 0, 0, Columns * 2, Rows * 2);
    }

    private static Bitmap DrawLogo()
    {
        var image = new Bitmap(Columns * 2, Rows * 2);
        using var g = Graphics.FromImage(image);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var llama = new GraphicsPath();
        llama.AddLines([new Point(192, 88), new(200, 80), new(203, 80), new(200, 68), new(208, 76),
            new(213, 66), new(213, 80), new(217, 89), new(224, 107)]);
        llama.AddBezier(224, 107, 235, 131, 267, 107, 282, 122);
        llama.AddLines([new Point(282, 122), new(291, 114), new(290, 125), new(285, 130),
            new(276, 171), new(276, 221), new(270, 221), new(266, 163), new(231, 163),
            new(226, 219), new(219, 219), new(216, 157), new(204, 137), new(205, 93), new(196, 94), new(192, 92)]);
        llama.CloseFigure();
        using var rim = new Pen(Color.FromArgb(111, 22, 6), 3) { LineJoin = LineJoin.Round };
        g.DrawPath(rim, llama);
        g.FillPath(Brushes.Black, llama);
        using var icon = Icon.ExtractIcon(Application.ExecutablePath, 0, 96);
        if (icon != null) g.DrawIcon(icon, new Rectangle(89, 116, 96, 96));

        using var face = new FontFamily("Arial");
        using var edge = new Pen(Color.Black, 4) { LineJoin = LineJoin.Round };
        using var gold = new LinearGradientBrush(new Point(0, 165), new Point(0, 209), Color.FromArgb(255, 185, 0), Color.FromArgb(255, 227, 37));
        using var copper = new LinearGradientBrush(new Point(0, 138), new Point(0, 163), Color.FromArgb(255, 190, 50), Color.FromArgb(210, 53, 8));
        Word("ALPHASIXTYFIVE", new Rectangle(172, 139, 181, 22), copper);
        Word("HASSAMP", new Rectangle(162, 166, 199, 41), gold);
        return image;

        void Word(string text, Rectangle bounds, Brush ink)
        {
            using var path = new GraphicsPath();
            path.AddString(text, face, (int)FontStyle.Bold, 48, Point.Empty, StringFormat.GenericTypographic);
            using var fit = new Matrix(path.GetBounds(), [bounds.Location, new Point(bounds.Right, bounds.Top), new Point(bounds.Left, bounds.Bottom)]);
            path.Transform(fit);
            g.DrawPath(edge, path);
            g.FillPath(ink, path);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _logo.Dispose();
            _flames.Dispose();
        }
        base.Dispose(disposing);
    }
}
