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
        using var icon = Icon.ExtractIcon(Application.ExecutablePath, 0, 80);
        if (icon != null) g.DrawIcon(icon, new Rectangle(85, 104, 80, 80));

        using var face = new FontFamily("Arial");
        using var word = new GraphicsPath();
        word.AddString("HASSAMP", face, (int)FontStyle.Bold, 48, Point.Empty, StringFormat.GenericTypographic);
        using var fit = new Matrix(word.GetBounds(), [new Point(171, 122), new Point(367, 122), new Point(171, 166)]);
        word.Transform(fit);
        using var gold = new LinearGradientBrush(new Point(0, 121), new Point(0, 167), Color.Gold, Color.Orange);
        using var edge = new Pen(Color.Black, 4) { LineJoin = LineJoin.Round };
        g.DrawPath(edge, word);
        g.FillPath(gold, word);
        return image;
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
