using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace HassAmp.Classic;

internal class PreferencesWindow : Form
{
    private readonly Font _body = new("Tahoma", 8.25f);
    private readonly Font _caption = new("Tahoma", 8.25f, FontStyle.Bold);
    private readonly Icon _icon;
    private readonly int _width;
    private readonly int _height;
    private bool _pressingClose;
    private bool _active;

    protected PreferencesWindow(int width = 470, int height = 322)
    {
        _width = width;
        _height = height;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(212, 208, 200);
        ForeColor = Color.Black;
        Font = _body;
        Text = "HassAmp Preferences";
        _icon = Icon.ExtractIcon(Application.ExecutablePath, 0, Px(16)) ?? new Icon(SystemIcons.Application, Px(16), Px(16));
        Icon = _icon;
        ClientSize = new Size(Px(width), Px(height));
        Activated += (_, _) => { _active = true; Invalidate(); };
        Deactivate += (_, _) => { _active = false; Invalidate(); };
        TextChanged += (_, _) => Invalidate();
    }

    // Windows dialogs follow desktop DPI independently of the player skin's zoom.
    protected int Px(int logical) => (int)Math.Round(logical * DeviceDpi / 96d);
    protected Rectangle Box(int x, int y, int w, int h) =>
        Rectangle.FromLTRB(Px(x), Px(y), Px(x + w), Px(y + h));

    private Rectangle TitleBar => Box(3, 3, _width - 6, 18);
    private Rectangle CloseBox => Box(_width - 21, 5, 16, 14);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        var title = TitleBar;
        var start = _active ? Color.FromArgb(10, 36, 106) : Color.FromArgb(128, 128, 128);
        var end = _active ? Color.FromArgb(166, 202, 240) : Color.FromArgb(181, 181, 181);
        using var gradient = new LinearGradientBrush(title, start, end, LinearGradientMode.Horizontal);
        g.FillRectangle(gradient, title);
        if (ShowIcon) g.DrawIcon(_icon, Box(5, 4, 16, 16));
        int left = ShowIcon ? 24 : 6;
        TextRenderer.DrawText(g, Text, _caption, Box(left, 3, _width - left - 25, 18), _active ? Color.White : BackColor,
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        var down = _pressingClose && CloseBox.Contains(PointToClient(MousePosition));
        using var face = new SolidBrush(BackColor);
        using var dark = new SolidBrush(Color.FromArgb(64, 64, 64));
        Edge(ClientRectangle, face, dark);
        Edge(Box(1, 1, _width - 2, _height - 2), Brushes.White, Brushes.Gray);
        g.FillRectangle(face, CloseBox);
        Edge(CloseBox, down ? Brushes.Gray : Brushes.White, down ? Brushes.White : dark);
        Edge(Box(_width - 20, 6, 14, 12), down ? dark : face, down ? face : Brushes.Gray);
        // Center the X in device pixels. Rounding each diagonal step at
        // fractional desktop scales gives the two arms different weights.
        var stroke = Px(2);
        var height = Px(7);
        var x = CloseBox.Left + (CloseBox.Width - height - stroke + 1) / 2 + (down ? Px(1) : 0);
        var y = CloseBox.Top + (CloseBox.Height - height) / 2 + (down ? Px(1) : 0);
        for (var i = 0; i < height; i++)
        {
            g.FillRectangle(Brushes.Black, x + i, y + i, stroke, 1);
            g.FillRectangle(Brushes.Black, x + height - 1 - i, y + i, stroke, 1);
        }

        void Edge(Rectangle rect, Brush light, Brush shadow)
        {
            var line = Px(1);
            g.FillRectangle(light, rect.X, rect.Y, rect.Width, line);
            g.FillRectangle(light, rect.X, rect.Y, line, rect.Height);
            g.FillRectangle(shadow, rect.Right - line, rect.Y, line, rect.Height);
            g.FillRectangle(shadow, rect.X, rect.Bottom - line, rect.Width, line);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !TitleBar.Contains(e.Location)) return;
        if (CloseBox.Contains(e.Location))
        {
            _pressingClose = true;
            Invalidate(CloseBox);
            return;
        }
        Capture = false;
        SendMessage(Handle, 0xA1, 2, 0); // WM_NCLBUTTONDOWN, HTCAPTION
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_pressingClose) Invalidate(CloseBox);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_pressingClose || e.Button != MouseButtons.Left) return;
        _pressingClose = false;
        Invalidate(CloseBox);
        if (CloseBox.Contains(e.Location)) Close();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (Capture || !_pressingClose) return;
        _pressingClose = false;
        Invalidate(CloseBox);
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData != Keys.Escape || CancelButton != null) return base.ProcessDialogKey(keyData);
        Close();
        return true;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
        int square = 1, borderless = -2;
        DwmSetWindowAttribute(Handle, 33, ref square, sizeof(int));
        DwmSetWindowAttribute(Handle, 34, ref borderless, sizeof(int));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _caption.Dispose();
            _body.Dispose();
            _icon.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
