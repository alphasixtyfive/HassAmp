using System.Runtime.InteropServices;

namespace HassAmp.Classic;

internal static class DialogChrome
{
    // GEN.BMP cells contain uneven side padding. Use the visible columns of each letter.
    private static readonly (int Start, int Width)[] Alphabet =
    [
        (1, 6), (9, 5), (16, 6), (24, 6), (32, 5), (38, 5), (46, 5), (53, 6), (61, 2),
        (66, 3), (72, 6), (80, 4), (87, 7), (95, 5), (102, 6), (109, 6), (117, 6),
        (125, 5), (132, 5), (139, 5), (145, 6), (153, 5), (159, 8), (169, 6), (176, 5), (183, 5)
    ];

    public static readonly Color PanelColor = Color.FromArgb(42, 41, 64);

    public static void DrawPanel(this ClassicSkin skin, byte[] frame, int height, bool active,
        string title = "", bool closing = false)
    {
        MemoryMarshal.Cast<byte, int>(frame.AsSpan()).Fill(PanelColor.ToArgb());
        title = title.ToUpperInvariant();
        var row = active ? 0 : 21;
        var span = title.Sum(LetterWidth) + Math.Max(0, title.Length - 1);
        var left = (275 - span) / 2;
        var right = left + span;

        skin.Draw(frame, "gen", 0, 0, 25, 20, 0, row);
        Tile(25, left - 28, 104);
        skin.Draw(frame, "gen", left - 28, 0, 25, 20, 26, row);
        Tile(left - 3, right + 3, 52);
        skin.Draw(frame, "gen", right + 3, 0, 25, 20, 78, row);
        Tile(right + 28, 250, 104);
        skin.Draw(frame, "gen", 250, 0, 25, 20, 130, row);
        if (closing) skin.Draw(frame, "gen", 264, 3, 9, 9, 148, 42);

        foreach (var letter in title)
        {
            var width = LetterWidth(letter);
            if (letter is >= 'A' and <= 'Z')
                skin.Draw(frame, "gen", left, 5, width, 6, Alphabet[letter - 'A'].Start, active ? 89 : 97);
            left += width + 1;
        }

        for (var y = 20; y < height - 14; y += 29)
        {
            var part = Math.Min(29, height - 14 - y);
            skin.Draw(frame, "gen", 0, y, 11, part, 127, 42);
            skin.Draw(frame, "gen", 267, y, 8, part, 139, 42);
        }
        skin.Draw(frame, "gen", 0, height - 14, 125, 14, 0, 42);
        skin.Draw(frame, "gen", 125, height - 14, 25, 14, 127, 72);
        skin.Draw(frame, "gen", 150, height - 14, 125, 14, 0, 57);

        // GEN includes a resize grip. Dialogs have a fixed size.
        skin.Draw(frame, "gen", 262, height - 13, 7, 7, 105, 58);

        void Tile(int start, int end, int source)
        {
            for (var x = start; x < end; x += 25)
                skin.Draw(frame, "gen", x, 0, Math.Min(25, end - x), 20, source, row);
        }
    }

    public static void Inset(Graphics graphics, Rectangle field, int zoom)
    {
        using var shadow = new SolidBrush(Color.FromArgb(24, 24, 36));
        using var light = new SolidBrush(Color.FromArgb(104, 104, 124));
        graphics.FillRectangle(light, Rectangle.Inflate(field, zoom, zoom));
        graphics.FillRectangle(shadow, field.X - zoom, field.Y - zoom, field.Width + zoom, field.Height + zoom);
        graphics.FillRectangle(Brushes.Black, field);
    }

    private static int LetterWidth(char letter) => letter is >= 'A' and <= 'Z'
        ? Alphabet[letter - 'A'].Width : 2;
}

internal sealed class DialogButton : Button
{
    private readonly ClassicSkin _skin;
    private readonly int _zoom;
    private readonly PixelSurface _surface = new(15);
    private bool _pressed;

    public DialogButton(ClassicSkin skin, int zoom)
    {
        _skin = skin;
        _zoom = zoom;
        Cursor = Cursors.Hand;
        FlatStyle = FlatStyle.Flat;
        DoubleBuffered = true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _pressed = e.Button == MouseButtons.Left;
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (Capture)
        {
            _pressed = ClientRectangle.Contains(e.Location);
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space) { _pressed = true; Invalidate(); }
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnKeyUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var down = _pressed;
        var sourceY = down ? 15 : 0;
        var width = Width / _zoom;
        _skin.Draw(_surface.Pixels, "genex", 0, 0, 4, 15, 0, sourceY);
        for (var x = 4; x < width - 4; x += 39)
            _skin.Draw(_surface.Pixels, "genex", x, 0, Math.Min(39, width - 4 - x), 15, 4, sourceY);
        _skin.Draw(_surface.Pixels, "genex", width - 4, 0, 4, 15, 43, sourceY);
        var shift = down ? 1 : 0;
        var textLeft = (width - Text.Length * 5 + 1) / 2 + shift;
        var ink = Enabled ? 0x222a3e : 0x6c7988;
        _skin.DrawText(_surface.Pixels, Text, textLeft, 4 + shift, Text.Length, ink: ink);
        _surface.Paint(e.Graphics, _zoom);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -2 * _zoom, -2 * _zoom));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _surface.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class DialogCheckBox(int zoom, Font font) : CheckBox
{
    protected override void OnPaint(PaintEventArgs e)
    {
        using var row = new PixelSurface(15, Width / zoom);
        row.Paint(e.Graphics, zoom, canvas =>
        {
            canvas.Clear(BackColor);
            DialogChrome.Inset(canvas, new Rectangle(1, 3, 9, 9), 1);
            if (Checked)
            {
                for (var i = 0; i < 7; i++)
                    canvas.FillRectangle(Brushes.Lime, 2 + i, i < 3 ? 6 + i : 10 - i, 1, 2);
            }
            PixelSurface.Line(canvas, Text, font, new Rectangle(14, 0, Width / zoom - 14, 15), ForeColor);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(canvas, new Rectangle(12, 0, Width / zoom - 12, 15));
        });
    }
}

internal sealed class DialogLabel(int zoom, Font font) : Label
{
    protected override void OnPaint(PaintEventArgs e)
    {
        using var row = new PixelSurface(15);
        row.Paint(e.Graphics, zoom, canvas =>
        {
            canvas.Clear(BackColor);
            PixelSurface.Line(canvas, Text, font, new Rectangle(2, 0, Width / zoom - 4, 15), ForeColor);
        });
    }
}
