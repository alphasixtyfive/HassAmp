using System.Runtime.InteropServices;

namespace HassAmp.Classic;

// The playlist buttons expand upwards. The bottom action replaces the closed button.
internal sealed class PlaylistMenu : ClassicWindow
{
    internal sealed record Item(string Label, string Description, Action? Run);

    private const int WidthPixels = 25, RowHeight = 18, Rail = 3;
    private static readonly int[] ButtonColumns = [0, 54, 104, 154, 204];
    private static readonly int[] RailColumns = [48, 100, 150, 200, 250];
    private readonly ClassicSkin _skin;
    private readonly PixelSurface _surface;
    private readonly int _column;
    private readonly Item[] _items;
    private int _hot = -1;
    private int _pressed = -1;

    public PlaylistMenu(ClassicSkin skin, int zoom, int column, Item[] items) : base(zoom, RowHeight * items.Length)
    {
        _skin = skin.Fits("pledit", 253, 186) ? skin : ClassicSkin.Load();
        _surface = new(RowHeight * items.Length, WidthPixels);
        _column = column;
        _items = items;
        Text = "HassAmp Menu";
        StartPosition = FormStartPosition.Manual;
        SetSize(zoom, RowHeight * items.Length, WidthPixels);
        UsePointer("mainmenu");
    }

    public void Open(Form owner, int x, int y)
    {
        Location = owner.PointToScreen(new Point((x - Rail) * Zoom, (y + RowHeight) * Zoom - Height));
        Show(owner);
    }

    // The playlist uses capitals five pixels tall. Each group is one scan line.
    private static (int Width, int Bits) Glyph(char c) => c switch
    {
        'A' => (3, 0b010_101_111_101_101),
        'B' => (3, 0b110_101_110_101_110),
        'C' => (3, 0b011_100_100_100_011),
        'D' => (3, 0b110_101_101_101_110),
        'E' => (3, 0b111_100_110_100_111),
        'F' => (3, 0b111_100_110_100_100),
        'G' => (3, 0b011_100_101_101_011),
        'H' => (3, 0b101_101_111_101_101),
        'I' => (3, 0b111_010_010_010_111),
        'J' => (3, 0b001_001_001_101_010),
        'K' => (3, 0b101_101_110_101_101),
        'L' => (3, 0b100_100_100_100_111),
        'M' => (5, 0b10001_11011_11111_10101_10001),
        'N' => (4, 0b1001_1101_1111_1011_1001),
        'O' => (3, 0b111_101_101_101_111),
        'P' => (3, 0b110_101_110_100_100),
        'Q' => (3, 0b010_101_101_111_011),
        'R' => (3, 0b110_101_110_101_101),
        'S' => (3, 0b011_100_010_001_110),
        'T' => (3, 0b111_010_010_010_010),
        'U' => (3, 0b101_101_101_101_111),
        'V' => (3, 0b101_101_101_111_010),
        'W' => (5, 0b10001_10101_11111_11011_10001),
        'X' => (3, 0b101_101_010_101_101),
        'Y' => (3, 0b101_101_010_010_010),
        'Z' => (3, 0b111_001_010_100_111),
        _ => (3, 0)
    };

    private static void Label(Span<int> pixels, string line, int y, int ink, bool down)
    {
        var width = line.Sum(c => Glyph(c).Width + 1) - 1;
        var x = Rail + (22 - width) / 2 + (down ? 2 : 0);
        foreach (var c in line)
        {
            var (w, bits) = Glyph(c);
            for (int row = 4; row >= 0; row--)
            for (int col = w - 1; col >= 0; col--)
            {
                if ((bits & 1) != 0) pixels[(y + row) * WidthPixels + x + col] = ink;
                bits >>= 1;
            }
            x += w + 1;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var pixels = MemoryMarshal.Cast<byte, int>(_surface.Pixels.AsSpan());
        // ClassicSkin keeps the custom HASSAMP title only for the original playlist artwork.
        var original = _skin.Fits("playlistTitle", 108, 41);
        _skin.Draw(_surface.Pixels, "pledit", 0, 0, Rail, _items.Length * RowHeight,
            RailColumns[_column], 111, WidthPixels);
        for (int i = 0; i < _items.Length; i++)
        {
            var y = (_items.Length - 1 - i) * RowHeight;
            var item = _items[i];
            var down = i == _hot && item.Run != null;
            var left = ButtonColumns[_column] + (down ? 23 : 0);
            var top = item.Label switch { "REM SEL" or "MISC OPTS" or "LOAD LIST" => 149, _ => 111 };
            _skin.Draw(_surface.Pixels, "pledit", Rail, y, 22, RowHeight, left, top, WidthPixels);
            if (original && top == 149 && item.Run != null) continue;

            // Keep the skin's bevel. Replace file-specific labels with player actions.
            var face = !original ? new Rectangle(2, 2, 18, 14)
                : down ? new Rectangle(4, 4, 16, 12) : new Rectangle(2, 2, 17, 13);
            int fill = pixels[(y + face.Top) * WidthPixels + Rail + face.Left];
            for (int row = face.Top; row < face.Bottom; row++)
                pixels.Slice((y + row) * WidthPixels + Rail + face.Left, face.Width).Fill(fill);

            var lines = item.Label.Split(' ');
            var ink = item.Run == null ? 0x798a9e : Color.FromArgb(fill).GetBrightness() < 0.4f ? 0xffffff
                : down ? 0x000000 : 0x2f374d;
            int lineY = y + face.Top + (lines.Length == 1 ? 4 : 1);
            foreach (var line in lines)
            {
                Label(pixels, line, lineY, ink, original && down);
                lineY += 6;
            }
        }
        _surface.Paint(e.Graphics, Zoom);
    }

    private int Hit(Point location) => !ClientRectangle.Contains(location) || location.X < Rail * Zoom
        ? -1 : _items.Length - 1 - location.Y / (RowHeight * Zoom);

    private void Highlight(int index)
    {
        if (_hot == index) return;
        _hot = index;
        Hint(index < 0 ? null : _items[index].Description);
        Invalidate();
    }

    private void Choose(int index)
    {
        if (index < 0 || _items[index].Run is not { } action) return;
        Close();
        action();
    }

    protected override void OnMouseMove(MouseEventArgs e) => Highlight(Hit(e.Location));

    protected override void OnMouseLeave(EventArgs e) => Highlight(-1);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) Highlight(_pressed = Hit(e.Location));
        else Close();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && _pressed == Hit(e.Location)) Choose(_pressed);
    }

    private void Step(int direction)
    {
        var index = _hot < 0 && direction < 0 ? 0 : _hot;
        for (int i = 0; i < _items.Length; i++)
        {
            index = (index + direction + _items.Length) % _items.Length;
            if (_items[index].Run == null) continue;
            Highlight(index);
            return;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        switch (keys)
        {
            case Keys.Escape: Close(); break;
            case Keys.Enter or Keys.Space: Choose(_hot); break;
            case Keys.Up: Step(1); break;
            case Keys.Down: Step(-1); break;
            default: return base.ProcessCmdKey(ref msg, keys);
        }
        return true;
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (Visible && !Disposing) Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _surface.Dispose();
        base.Dispose(disposing);
    }
}
