using System.IO.Compression;
using System.Runtime.InteropServices;

namespace HassAmp.Classic;

internal class ClassicWindow : Form
{
    private static readonly Icon AppIcon = Icon.ExtractIcon(Application.ExecutablePath, 0, SystemInformation.IconSize.Width)
        ?? SystemIcons.Application;
    private static readonly Dictionary<string, Cursor> CursorsByName = LoadCursors();

    // Use only the bundled Winamp pointers. Imported skins provide bitmap artwork.
    private static Dictionary<string, Cursor> LoadCursors()
    {
        var cursors = new Dictionary<string, Cursor>(StringComparer.OrdinalIgnoreCase);
        using var zip = new ZipArchive(new MemoryStream(ClassicSkin.BaseSkin, writable: false));
        foreach (var entry in zip.Entries.Where(e => e.Name.EndsWith(".cur", StringComparison.OrdinalIgnoreCase)))
        {
            using var stream = entry.Open();
            using var data = new MemoryStream();
            stream.CopyTo(data);
            data.Position = 0;
            cursors[Path.GetFileNameWithoutExtension(entry.Name)] = new Cursor(data);
        }
        return cursors;
    }

    protected void UsePointer(string name) => Cursor = PointerFor(name);

    protected static Cursor PointerFor(string name) => name switch
    {
        "link" => Cursors.Hand,
        "text" => Cursors.IBeam,
        _ => CursorsByName.GetValueOrDefault(name, CursorsByName["mainmenu"])
    };

    private readonly ToolTip _tips = new()
    {
        OwnerDraw = true, ShowAlways = true, UseAnimation = false, UseFading = false
    };

    protected void Hint(string? text) => _tips.SetToolTip(this, text);

    private Size _skinSize;
    protected int Zoom { get; private set; }
    protected bool ActiveWindow { get; private set; }

    protected ClassicWindow(int zoom, int height)
    {
        _tips.Draw += (_, e) =>
        {
            e.Graphics.FillRectangle(Brushes.LightYellow, e.Bounds);
            ControlPaint.DrawBorder(e.Graphics, e.Bounds, Color.Black, ButtonBorderStyle.Solid);
            e.DrawText(TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
        };
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        ShowInTaskbar = false;
        BackColor = Color.Black;
        Text = "HassAmp";
        Icon = AppIcon;
        SetSize(zoom, height);
    }

    protected void SetSize(int zoom, int height, int width = 275)
    {
        Zoom = zoom;
        _skinSize = new Size(width * zoom, height * zoom);
        ClientSize = _skinSize;
        Invalidate();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // Windows applies its normal minimum height when creating a rolled-up window.
        if (ClientSize != _skinSize) ClientSize = _skinSize;
    }

    protected Point Logical(Point p) => new(p.X < 0 ? -1 : p.X / Zoom, p.Y < 0 ? -1 : p.Y / Zoom);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            int square = 1, noBorder = -2;
            DwmSetWindowAttribute(Handle, 33, ref square, sizeof(int));
            DwmSetWindowAttribute(Handle, 34, ref noBorder, sizeof(int));
        }
    }

    protected override void OnActivated(EventArgs e)
    {
        ActiveWindow = true;
        Invalidate();
        base.OnActivated(e);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        ActiveWindow = false;
        Invalidate();
        base.OnDeactivate(e);
    }

    protected void StartDragging()
    {
        Capture = false;
        SendMessage(Handle, 0xA1, 2, 0); // WM_NCLBUTTONDOWN, HTCAPTION
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tips.Dispose();
        base.Dispose(disposing);
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
