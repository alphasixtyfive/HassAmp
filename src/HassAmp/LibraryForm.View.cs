using System.Runtime.InteropServices;

namespace HassAmp;

internal sealed partial class LibraryForm
{
    private const int DefaultHeight = 203;
    private const int RowHeight = 12;
    private int RowTop => ShowingQueue && !_query.Visible ? 20 : 33;
    private bool ShowQueueLink => _canBrowse && !_query.Visible && !ShowingQueue && _player.ActiveQueue != null;
    private static readonly string[] Actions = ["Add", "Remove", "Select", "Settings", "Options"];
    private static readonly string[] Transport = ["Previous", "Play", "Pause", "Stop", "Next", "Eject"];
    private Classic.PixelSurface _surface = new(DefaultHeight);
    private readonly Classic.PixelSurface _meter = new(38, 75);
    private int _width = 275;
    private int _footer = DefaultHeight - 38;
    private Point _grab;
    private int _thumbOffset;
    private int Extra => _width - 275;
    private int ThumbTop => 20 + (_footer - 38) * _first / Math.Max(1, LastScroll);
    private bool _shade;
    private string? _pressed, _hover;
    private HomeAssistant.MediaBrowseItem? _hintRow;
    private int VisibleRows => (_footer - RowTop) / RowHeight;
    private int LastScroll => Math.Max(0, _rows.Length - VisibleRows);
    private Rectangle Box(int x, int y, int width, int height) => new(x * Zoom, y * Zoom, width * Zoom, height * Zoom);

    public bool Shaded => _shade;

    protected override void WndProc(ref Message m)
    {
        const int Moving = 0x0216;
        if (m.Msg == Moving)
        {
            // WM_MOVING passes a screen RECT. Snap while dragging, before the mouse is released.
            var at = new Point(Marshal.ReadInt32(m.LParam), Marshal.ReadInt32(m.LParam, 4));
            if (_player.LibrarySnap(at) is Point snap)
            {
                Marshal.WriteInt32(m.LParam, snap.X);
                Marshal.WriteInt32(m.LParam, 4, snap.Y);
                Marshal.WriteInt32(m.LParam, 8, snap.X + Width);
                Marshal.WriteInt32(m.LParam, 12, snap.Y + Height);
                m.Result = 1;
                return;
            }
        }
        base.WndProc(ref m);
    }

    public void ToggleShade()
    {
        _shade = !_shade;
        _query.Visible = !_shade && _query.TextLength > 0;
        SetSize(Zoom, _shade ? 14 : _footer + 38, _width);
    }

    public void FitIn(int availableWidth, int availableHeight)
    {
        var requested = _player.LibrarySize;
        ResizeList(requested.Width, requested.Height, availableWidth, availableHeight);
    }

    public void ResetSize()
    {
        _player.RememberLibrarySize(275, DefaultHeight);
        var area = Screen.FromControl(this).WorkingArea;
        FitIn(area.Width, area.Bottom - Top);
    }

    // PLEDIT supplies 25 pixel horizontal tiles and 29 pixel side strips.
    private void ResizeList(int width, int height, int availableWidth, int availableHeight)
    {
        int columns = Math.Clamp((width - 275 + 12) / 25, 0, Math.Max(0, (availableWidth / Zoom - 275) / 25));
        int rows = Math.Clamp((height - 58 + 14) / 29, 1, Math.Max(1, (availableHeight / Zoom - 58) / 29));
        int footer = 20 + 29 * rows;
        width = 275 + columns * 25;
        if (_width == width && _footer == footer) return;
        _width = width;
        _footer = footer;
        _surface.Dispose();
        _surface = new(_footer + 38, width);
        SetSize(Zoom, _shade ? 14 : _footer + 38, width);
        _query.Width = (162 + Extra) * Zoom;
        ScrollTo(_first);
    }

    // At 350 pixels wide the skin has room for a second visualization.
    private bool ShowMeter => !_shade && Extra >= 75 && _skin.Fits("pledit", 280, 38);
    private Rectangle MeterBounds => Box(_width - 225, _footer, 75, 38);

    public void UpdateMeter()
    {
        if (Visible && ShowMeter) Invalidate(MeterBounds);
    }

    private void DrawMeter(Graphics graphics)
    {
        _skin.Draw(_meter.Pixels, "pledit", 0, 0, 75, 38, 205, 0, 75);
        _player.DrawPlaylistMeter(_meter.Pixels);
        var state = graphics.Save();
        graphics.TranslateTransform(MeterBounds.X, MeterBounds.Y);
        _meter.Paint(graphics, Zoom);
        graphics.Restore(state);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (ShowMeter && MeterBounds.Contains(e.ClipRectangle))
        {
            DrawMeter(e.Graphics);
            return;
        }

        var frame = _surface.Pixels;
        var active = ActiveWindow;
        var down = _pressed == _hover ? _pressed : null;
        MemoryMarshal.Cast<byte, int>(frame.AsSpan()).Fill(_background.ToArgb());
        if (_shade)
        {
            var source = active ? 42 : 57;
            Draw(0, 0, 25, 14, 72, 42);
            for (int x = 25; x < 225 + Extra; x += 25) Draw(x, 0, 25, 14, 72, 57);
            Draw(225 + Extra, 0, 50, 14, 99, source);
        }
        else
        {
            var source = active ? 0 : 21;
            Draw(0, 0, 25, 20, 0, source);
            for (int x = 25; x < 250 + Extra; x += 25) Draw(x, 0, 25, 20, 127, source);
            _skin.DrawPlaylistTitle(frame, _width, source);
            Draw(250 + Extra, 0, 25, 20, 153, source);
            for (var y = 20; y < _footer; y += 29)
            {
                Draw(0, y, 12, 29, 0, 42);
                Draw(255 + Extra, y, 20, 29, 31, 42);
            }
            Draw(260 + Extra, ThumbTop, 8, 18, _pressed == "Scroll" ? 61 : 52, 53);
            Draw(0, _footer, 125, 38, 0, 72);
            for (int x = 125; x < 125 + Extra; x += 25) Draw(x, _footer, 25, 38, 179, 0);
            Draw(125 + Extra, _footer, 150, 38, 126, 72);
            for (int i = 0; i < Actions.Length; i++)
            {
                if (down != Actions[i]) continue;
                int x = ButtonX(i);
                Draw(x + 1, _footer + 9, 22, 17, i == 4 ? 232 : x, 80);
            }
            var transport = Array.IndexOf(Transport, down);
            if (transport >= 0)
            {
                var x = 128 + transport * 10;
                Draw(x + Extra, _footer + 22, 10, 1, 128, 94);
                Draw(x + Extra + 1, _footer + 23, 9, 9, x + 1, 94);
            }

            _skin.DrawText(frame, FooterText().PadRight(18), 132 + Extra, _footer + 10, 18, stride: _width);
            if (_player.DisplayTime is > -6000 and < 6000 and double seconds)
            {
                var t = (int)Math.Abs(seconds);
                if (seconds < 0) _skin.DrawText(frame, "-", 192 + Extra, _footer + 23, 1, stride: _width);
                _skin.DrawText(frame, $"{t / 60:00}", 198 + Extra, _footer + 23, 2, stride: _width);
                _skin.DrawText(frame, $"{t % 60:00}", 211 + Extra, _footer + 23, 2, stride: _width);
            }
        }
        if (down == "Close") Draw(264 + Extra, 3, 9, 9, 52, 42);
        if (down == "Shade") Draw(254 + Extra, 3, 9, 9, _shade ? 150 : 62, 42);
        _surface.Paint(e.Graphics, Zoom, DrawList);
        if (ShowMeter) DrawMeter(e.Graphics);

        void Draw(int x, int y, int w, int h, int sx, int sy) => _skin.Draw(frame, "pledit", x, y, w, h, sx, sy, _width);
    }

    private string FooterText()
    {
        if (_request != null && _message is { } progress) return progress;
        if (_page?.QueueId != null && Selected?.Duration is double selected)
        {
            var total = _rows.All(item => item.Duration.HasValue) ? Duration(_rows.Sum(item => item.Duration!.Value)) : "?:??";
            return $"{Duration(selected)}/{total}";
        }
        if (_player.ActiveQueue is { Number: > 0, Count: > 0 } queue)
            return $"Queue {queue.Number}/{queue.Count}";
        return _rows.Length == 0 ? "0 items" : $"{_selected + 1} / {_rows.Length}";
    }

    private static string Duration(double seconds)
    {
        var time = (long)seconds;
        return time >= 3600 ? $"{time / 3600}:{time / 60 % 60:00}:{time % 60:00}" : $"{time / 60}:{time % 60:00}";
    }

    private void DrawList(Graphics graphics)
    {
        void Line(string text, int x, int y, int width, Color color) =>
            Classic.PixelSurface.Line(graphics, text, _font, new Rectangle(x, y, width, RowHeight), color);

        var state = _player.Playback;
        if (_shade)
        {
            var item = state?.DisplayTitle ?? Selected?.Title ?? "Music library";
            Line(item, 6, 1, 201 + Extra, _normal);
            if (_player.DisplayTime is double time)
                Classic.PixelSurface.Line(graphics, (time < 0 ? "-" : "") + Duration(Math.Abs(time)), _font,
                    new Rectangle(210 + Extra, 1, 33, RowHeight), _current, StringAlignment.Far);
            return;
        }

        if (RowTop > 20)
        {
            var title = _page?.Folder.Title;
            if (string.IsNullOrWhiteSpace(title)) title = _page?.Entry?.Title;
            var root = _history.Count == 0 && _page?.Entry == null;
            var prompt = _query.Visible ? (CanSearch ? "Search" : "Filter") : root ? "Music library" : $"[..] {title}";
            Line(prompt, 15, 20, _query.Visible ? 34 : (ShowQueueLink ? 154 : 193) + Extra, _current);
            if (ShowQueueLink) Line("[Queue]", 171 + Extra, 20, 40, _current);
            if (_canBrowse)
                Line(_query.Visible ? "[Clear]" : CanSearch ? "[Search]" : "[Filter]", 213 + Extra, 20, 42, _current);
        }

        if (!_canBrowse && state != null)
        {
            Line("No music library.", 15, RowTop, 83, _normal);
            Line("[Choose another player]", 99, RowTop, 152, _current);
            return;
        }
        var message = state is null ? "Waiting for the player..." : _page is null ? _message
            : _rows.Length > 0 ? null : _query.TextLength > 0 ? "No matches." : "No music found.";
        if (message is not null)
        {
            Line(message, 15, RowTop, 238 + Extra, _normal);
            return;
        }
        using var highlight = new SolidBrush(_selection);
        var digits = _rows.Length.ToString().Length;
        for (int i = _first; i < Math.Min(_first + VisibleRows, _rows.Length); i++)
        {
            var item = _rows[i];
            int y = RowTop + (i - _first) * RowHeight;
            if (i == _selected) graphics.FillRectangle(highlight, new Rectangle(12, y, 243 + Extra, RowHeight));
            var caption = item.CanExpand ? $"[{item.Title}]" : item.Title;
            if (item.TrackDetails?.Version is { } version) caption += $" ({version})";
            if (item.TrackDetails?.Album is { } album) caption += $" - {album}";
            var current = IsCurrent(item);
            var width = 238 + Extra;
            if ((item.Duration ?? (current ? state?.Duration : null)) is double duration)
            {
                var length = Duration(duration);
                var timeWidth = length.Length * 6;
                Classic.PixelSurface.Line(graphics, length, _font,
                    new Rectangle(253 + Extra - timeWidth, y, timeWidth, RowHeight), current ? _current : _normal, StringAlignment.Far);
                width -= timeWidth + 4;
            }
            // A figure space is as wide as one digit, keeping the titles lined up.
            var number = (i + 1).ToString().PadLeft(digits, '\u2007');
            Line($"{number}. {caption}", 15, y, width, current ? _current : _normal);
        }
    }

    private int ButtonX(int i) => i == 4 ? 231 + Extra : 14 + 29 * i;

    private string? Hit(Point p)
    {
        var (x, y) = (p.X, p.Y);
        if (x < 0 || x >= _width || y < 0 || y >= _footer + 38) return null;
        int right = x - Extra;
        if (y < 14) return right >= 264 ? "Close" : right >= 254 ? "Shade" : "Move";
        if (_shade) return null;
        if (right >= 255 && y >= _footer + 18) return "Resize";
        if (right >= 271) return "Width";
        if (y >= _footer + 33) return "Height";
        if (y < 20) return "Move";
        if (y < _footer)
        {
            if (right is >= 258 and <= 270) return "Scroll";
            if (x < 12 || right >= 255) return null;
            if (y < RowTop)
            {
                if (right >= 211 && _canBrowse) return _query.Visible ? "Back" : "Find";
                if (right >= 169 && ShowQueueLink) return "Queue";
                return _history.Count > 0 || _page?.Entry != null || _query.Visible ? "Back" : null;
            }
            if (!_canBrowse && _player.Playback != null && y < RowTop + RowHeight && x >= 97) return "Choose";
            if (_canBrowse && _message is null && y < RowTop + VisibleRows * RowHeight && RowAt(y) < _rows.Length)
                return "Row";
            return null;
        }
        y -= _footer;
        if (ShowMeter && right is >= 50 and < 125 && y is >= 7 and <= 31) return "Visual";
        if (right is >= 129 and <= 222 && y is >= 7 and < 18) return "Queue";
        if (right is >= 188 and <= 221 && y is >= 22 and < 30) return "Time";
        if (right is >= 258 and <= 270 && y < 13) return y < 7 ? "Up" : "Down";
        if (y is >= 8 and < 26)
            for (int i = 0; i < Actions.Length; i++)
                if (x - ButtonX(i) is >= 0 and < 22) return Actions[i];
        if (y is >= 22 and < 32 && right is >= 128 and < 188) return Transport[(right - 128) / 10];
        return null;
    }

    private int RowAt(int y) => _first + (y - RowTop) / RowHeight;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var p = Logical(e.Location);
        var hit = Hit(p);
        if (hit == "Row")
        {
            ActiveControl = null;
            SelectRow(RowAt(p.Y));
        }
        if (e.Button == MouseButtons.Right)
        {
            ShowOptions(e.Location);
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        switch (hit)
        {
            case "Move":
                if (e.Clicks == 2) ToggleShade();
                else StartDragging();
                return;
            case "Row":
                if (e.Clicks == 2) OpenSelection();
                return;
            default:
                _pressed = _hover = hit;
                if (hit == "Scroll")
                {
                    _thumbOffset = p.Y - ThumbTop;
                    if (_thumbOffset is < 0 or >= 18)
                    {
                        _thumbOffset = 9;
                        DragThumb(p.Y);
                    }
                }
                if (Resizing) _grab = new Point(_width - p.X, _footer + 38 - p.Y);
                Pointer(hit);
                Invalidate();
                break;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var pressed = _pressed;
        if (Resizing) _player.RememberLibrarySize(_width, _footer + 38);
        _pressed = null;
        Pointer(Hit(Logical(e.Location)));
        Invalidate();
        if (e.Button != MouseButtons.Left || pressed != Hit(Logical(e.Location))) return;
        switch (pressed)
        {
            case "Close": Close(); break;
            case "Shade": ToggleShade(); break;
            case "Find": FocusSearch(); break;
            case "Back": Back(); break;
            case "Options": ListMenu(); break;
            case "Settings": MiscMenu(); break;
            case "Add": AddMenu(); break;
            case "Remove": RemoveMenu(); break;
            case "Select": SelectMenu(); break;
            case "Queue": ToggleQueue(); break;
            case "Eject": FocusSearch(); break;
            case "Up": ScrollTo(_first - 1); break;
            case "Down": ScrollTo(_first + 1); break;
            case "Time" or "Visual" or "Choose" or "Previous" or "Play" or "Pause" or "Stop" or "Next": _player.RunAction(pressed); break;
        }
    }

    private bool Resizing => _pressed is "Resize" or "Width" or "Height";

    private void DragThumb(int y) =>
        ScrollTo((int)Math.Round((y - 20 - _thumbOffset) * (double)LastScroll / (_footer - 38)));

    private void Pointer(string? hit) => UsePointer(hit switch
    {
        "Resize" => "psize", "Height" => "eqslid", "Width" => "volbal",
        "Scroll" when LastScroll > 0 => "eqslid", "Close" => "close", "Move" => "titlebar",
        "Find" or "Choose" or "Back" => "link", _ => ""
    });

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
        {
            _pressed = null;
            Pointer(Hit(Logical(PointToClient(MousePosition))));
            Invalidate();
        }
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = Logical(e.Location);
        if (Capture && Resizing)
        {
            var area = Screen.FromControl(this).WorkingArea;
            ResizeList(_pressed == "Height" ? _width : p.X + _grab.X,
                _pressed == "Width" ? _footer + 38 : p.Y + _grab.Y,
                Math.Max(Width, area.Right - Left), Math.Max(Height, area.Bottom - Top));
        }
        if (Capture && _pressed == "Scroll") DragThumb(p.Y);
        var hit = Resizing || _pressed == "Scroll" ? _pressed : Hit(p);
        Pointer(hit);
        if (hit == "Row")
        {
            var row = _rows[RowAt(p.Y)];
            if (_hover != hit || _hintRow != row)
            {
                _hintRow = row;
                Hint(row.Recommended ? row.Title + " (Autoplay)" : row.Title);
                _hover = hit;
                Invalidate();
            }
            return;
        }
        if (hit == _hover) return;
        _hover = hit;
        Hint(hit switch
        {
            "Find" => "Find music (Ctrl+F)",
            "Choose" => "Choose player",
            "Back" => _query.Visible ? "Clear search" : "Back (Backspace)",
            "Add" => "Add music",
            "Remove" => "Remove or go back",
            "Select" => "Selection options",
            "Eject" => "Find music",
            "Queue" => _page?.QueueId == null ? "Show playing queue (Ctrl+Q)" : "Return to library (Ctrl+Q)",
            "Time" => "Elapsed / remaining",
            "Visual" => _player.VisualizerStatus,
            "Settings" => "Miscellaneous",
            "Options" => "List options",
            "Shade" => "WindowShade",
            "Resize" or "Width" or "Height" => "Resize music library",
            null or "Move" or "Scroll" or "Row" => "",
            _ => hit
        });
        if (_pressed is not null) Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!_shade) ScrollTo(_first - 3 * e.Delta / SystemInformation.MouseWheelScrollDelta);
        base.OnMouseWheel(e);
    }
}
