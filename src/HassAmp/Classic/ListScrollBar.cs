namespace HassAmp.Classic;

// Keep the native list's keyboard navigation and accessibility, but use PLEDIT for scrolling.
internal sealed class ClassicListBox : ListBox
{
    protected override CreateParams CreateParams
    {
        get
        {
            const int verticalScroll = 0x00200000;
            var parameters = base.CreateParams;
            parameters.Style &= ~verticalScroll;
            return parameters;
        }
    }
}

internal sealed class ListScrollBar : Control
{
    private const int ThumbHeight = 18;
    private const int RailWidth = 12;
    private readonly ListBox _list;
    private readonly ClassicSkin _skin;
    private readonly PixelSurface _surface;
    private readonly int _zoom;
    private int? _grab;
    private int _wheel;

    private int PageSize => _list.Height / _list.ItemHeight;
    private int Last => Math.Max(0, _list.Items.Count - PageSize);
    private int Travel => Height / _zoom - ThumbHeight;
    private int ThumbTop => (int)Math.Round((double)Math.Clamp(_list.TopIndex, 0, Last) * Travel / Math.Max(1, Last));

    public ListScrollBar(ListBox list, ClassicSkin skin, int zoom)
    {
        _list = list;
        _skin = skin;
        _zoom = zoom;
        Bounds = new Rectangle(list.Right - RailWidth * zoom, list.Top, RailWidth * zoom, list.Height);
        _surface = new PixelSurface(Height / zoom, RailWidth);
        DoubleBuffered = true;
        TabStop = false;
        Visible = false;
        list.SelectedIndexChanged += (_, _) => Invalidate();
        list.MouseWheel += (_, e) => OnMouseWheel(e);
    }

    public void RefreshRange()
    {
        Visible = Last > 0;
        _list.Width = (Last > 0 ? Left : Right) - _list.Left;
        ScrollTo(_list.SelectedIndex - PageSize / 2);
    }

    private void ScrollTo(int index)
    {
        _list.TopIndex = Math.Clamp(index, 0, Last);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var height = Height / _zoom;
        for (var y = 0; y < height; y += 29)
            _skin.Draw(_surface.Pixels, "pledit", 0, y, RailWidth, Math.Min(29, height - y), 34, 42, RailWidth);
        _skin.Draw(_surface.Pixels, "pledit", 2, ThumbTop, 8, ThumbHeight, _grab.HasValue ? 61 : 52, 53, RailWidth);
        _surface.Paint(e.Graphics, _zoom);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
        _wheel += e.Delta;
        var steps = _wheel / SystemInformation.MouseWheelScrollDelta;
        _wheel %= SystemInformation.MouseWheelScrollDelta;
        var lines = SystemInformation.MouseWheelScrollLines;
        if (steps != 0) ScrollTo(_list.TopIndex - steps * (lines < 0 ? PageSize : lines));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        var offset = e.Y / _zoom - ThumbTop;
        if (offset >= 0 && offset < ThumbHeight) _grab = offset;
        else ScrollTo(_list.TopIndex + (offset < 0 ? -PageSize : PageSize));
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_grab is int grab && Capture)
            ScrollTo((int)Math.Round((e.Y / (double)_zoom - grab) * Last / Travel));
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture) { _grab = null; Invalidate(); }
        base.OnMouseCaptureChanged(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _surface.Dispose();
        base.Dispose(disposing);
    }
}
