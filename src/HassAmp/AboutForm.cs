using HassAmp.Classic;

namespace HassAmp;

internal sealed class AboutForm : PreferencesWindow
{
    private readonly Font _heading;
    private readonly Icon? _logo;

    public AboutForm() : base(268, 122)
    {
        Text = "About HassAmp";
        _heading = new Font(Font, FontStyle.Bold);
        _logo = Icon.ExtractIcon(Application.ExecutablePath, 0, Px(32));
        var version = typeof(AboutForm).Assembly.GetName().Version!.ToString(3);
        Controls.Add(new Label
        {
            Text = $"HassAmp {version}", Font = _heading, Bounds = Box(58, 35, 196, 17)
        });
        Controls.Add(new Label
        {
            Text = "A music player for Home Assistant", Bounds = Box(58, 54, 196, 17)
        });
        Controls.Add(new Label { BorderStyle = BorderStyle.Fixed3D, Bounds = Box(12, 77, 244, 2) });
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Bounds = Box(181, 87, 75, 23) };
        Controls.Add(ok);
        AcceptButton = CancelButton = ok;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_logo != null) e.Graphics.DrawIcon(_logo, Box(16, 35, 32, 32));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _heading.Dispose();
            _logo?.Dispose();
        }
        base.Dispose(disposing);
    }
}
