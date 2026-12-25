using System.ComponentModel;
using System.Net;
using HassAmp.Classic;
using HassAmp.HomeAssistant;
using HassAmp.Services;

namespace HassAmp;

internal sealed class PlayerPicker : ClassicWindow
{
    private const int PanelHeight = 192;
    private const int FooterY = 158;
    private static readonly Color Gold = Color.FromArgb(236, 206, 122);
    private static readonly Rectangle CloseBox = new(263, 2, 11, 11);
    private Rectangle PlayerBounds => Box(18, 45, 239, 90);
    private readonly ClassicSkin _skin;
    private readonly PixelSurface _surface = new(PanelHeight);
    private readonly Font _font;
    private readonly Font _body = new("Tahoma", 10, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly List<(string Text, int X, int Y)> _labels = [];
    private CancellationTokenSource? _discovery;
    private readonly Profile? _profile;
    private string _heading = "";
    private bool _closing;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Profile? Result { get; private set; }

    public PlayerPicker(ClassicSkin skin, Profile? profile, bool changeServer = false)
        : base(Math.Max(2, profile?.Zoom ?? 2), PanelHeight)
    {
        _skin = skin;
        _profile = profile;
        _font = new Font("Tahoma", 9 * Zoom, GraphicsUnit.Pixel);
        Font = _font;
        BackColor = DialogChrome.PanelColor;
        ForeColor = Color.White;
        ShowInTaskbar = profile is null;
        if (profile is not null) StartPosition = FormStartPosition.CenterParent;

        if (profile is null || changeServer) ConnectionPage();
        else
        {
            Page("Players", "Choose Player");
            Shown += (_, _) => PlayerPage(profile.Server, profile.Token);
        }
    }

    private void ConnectionPage(Uri? serverHint = null, string? problem = null)
    {
        Page("Connection", "Home Assistant");
        _labels.Add(("Home Assistant address", 18, 29));
        var address = Field("Address", 17, 41, 241);
        address.Text = serverHint?.AbsoluteUri ?? _profile?.Server.AbsoluteUri ?? "http://homeassistant.local:8123";
        _labels.Add(("Long-lived access token", 18, 69));
        var token = Field("AccessToken", 17, 81, 241);
        token.PasswordChar = '*';
        address.TextChanged += (_, _) => token.Clear();

        var hint = Caption(problem ?? "Open Security in your Home Assistant profile", 17, 104, 241);
        var detail = Caption(problem is null ? "and create a long-lived access token." : "", 17, 119, 241);

        CancelButton = Command("Cancel", "Cancel", 95, FooterY, 60, Close);
        AcceptButton = Command("Connect", "Find players", 160, FooterY, 98, Connect);
        address.SelectAll();
        ActiveControl = address;

        void Connect()
        {
            Uri server;
            try { server = ServerAddress.Parse(address.Text); }
            catch (ArgumentException)
            {
                hint.Text = "Check the address, including http or https.";
                detail.Text = "For example, http://homeassistant.local:8123";
                address.Focus();
                return;
            }
            var value = token.Text.Trim();
            if (value.Length == 0 || value.Any(char.IsWhiteSpace))
            {
                hint.Text = "Paste a complete token without spaces.";
                detail.Text = "";
                token.Focus();
                return;
            }
            PlayerPage(server, value);
        }
    }

    private async void PlayerPage(Uri server, string token)
    {
        Page("Players", "Choose Player");
        var request = _discovery = new CancellationTokenSource();
        _labels.Add(("Find", 18, 28));
        var filter = Field("Filter", 46, 24, 212);
        var list = new ClassicListBox
        {
            Name = "Players", AccessibleName = "Media players",
            IntegralHeight = false, BorderStyle = BorderStyle.None,
            BackColor = Color.Black, ForeColor = Color.Lime, DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 15 * Zoom, DisplayMember = nameof(Player.Name), Cursor = PointerFor("mainmenu"),
            Bounds = PlayerBounds
        };
        var scroll = new ListScrollBar(list, _skin, Zoom) { Cursor = PointerFor("eqslid") };
        Controls.AddRange([list, scroll]);
        list.DrawItem += DrawPlayer;
        var status = Caption("Looking for players...", 17, 138, 133);
        var available = new DialogCheckBox(Zoom, _body)
        {
            Name = "AvailableOnly", Text = "Only show available", Cursor = Cursors.Hand,
            Checked = _profile?.AvailableOnly == true, Bounds = Box(153, 138, 105, 15)
        };
        Controls.Add(available);
        Command("ChangeServer", "Connection", 17, FooterY, 78, () => ConnectionPage(server));
        CancelButton = Command("Cancel", "Cancel", 103, FooterY, 61, Close);
        var select = Command("SelectPlayer", "Use player", 172, FooterY, 86, SelectPlayer);
        select.Enabled = false;
        AcceptButton = select;
        ActiveControl = filter;

        try
        {
            using var client = new HaClient(server, token);
            var players = await client.GetPlayersAsync(request.Token);
            if (request.IsCancellationRequested) return;
            string? preferredId = _profile?.Server == server ? _profile.EntityId : null;
            bool filtering = false;
            list.MouseClick += (_, e) =>
            {
                // Clicking the first filtered result can leave SelectedIndex unchanged.
                if (e.Button == MouseButtons.Left && list.IndexFromPoint(e.Location) >= 0 &&
                    list.SelectedItem is Player player) preferredId = player.EntityId;
            };
            list.MouseDoubleClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left && list.IndexFromPoint(e.Location) >= 0) SelectPlayer();
            };
            list.SelectedIndexChanged += (_, _) =>
            {
                select.Enabled = list.SelectedItem is Player;
                if (list.SelectedItem is Player player)
                {
                    if (!filtering) preferredId = player.EntityId;
                    status.Text = player.EntityId;
                }
            };
            filter.TextChanged += (_, _) => FilterList();
            available.CheckedChanged += (_, _) => FilterList();
            filter.KeyDown += (_, e) =>
            {
                var page = list.Height / list.ItemHeight;
                var step = e.KeyCode switch
                {
                    Keys.Up => -1, Keys.Down => 1,
                    Keys.PageUp => -page, Keys.PageDown => page,
                    _ => 0
                };
                if (step == 0 || list.Items.Count == 0) return;
                list.SelectedIndex = Math.Clamp(list.SelectedIndex + step, 0, list.Items.Count - 1);
                e.SuppressKeyPress = true;
            };
            FilterList();

            void FilterList()
            {
                var query = filter.Text.Trim();
                filtering = true;
                list.BeginUpdate();
                list.Items.Clear();
                var selected = 0;
                foreach (var player in players)
                {
                    if (available.Checked && player.State is "unavailable" or "unknown") continue;
                    if (!player.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) &&
                        !player.EntityId.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                    list.Items.Add(player);
                    if (player.EntityId == preferredId) selected = list.Items.Count - 1;
                }
                if (list.Items.Count == 0)
                {
                    select.Enabled = false;
                    status.Text = players.Count == 0 ? "No players on this server." :
                        available.Checked && query.Length == 0 ? "No players available." : "No matching players.";
                }
                else list.SelectedIndex = selected;
                scroll.RefreshRange();
                list.EndUpdate();
                filtering = false;
            }
        }
        catch (Exception ex)
        {
            if (request.IsCancellationRequested) return;
            ConnectionPage(server, ex switch
            {
                ArgumentException => "Paste the complete access token.",
                HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } =>
                    "Token rejected. Check your connection details.",
                _ => "Connection failed. Check the server address."
            });
        }

        void SelectPlayer()
        {
            if (list.SelectedItem is not Player player) return;
            var chosen = _profile is null ? new Profile(server, token, player.EntityId)
                : _profile with { Server = server, Token = token, EntityId = player.EntityId };
            Finish(chosen with { AvailableOnly = available.Checked });
        }
    }

    private void DrawPlayer(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || sender is not ListBox list || list.Items[e.Index] is not Player player) return;
        var selected = e.State.HasFlag(DrawItemState.Selected);
        using var row = new PixelSurface(15);
        var origin = e.Graphics.Save();
        e.Graphics.TranslateTransform(e.Bounds.X, e.Bounds.Y);
        row.Paint(e.Graphics, Zoom, canvas =>
        {
            canvas.Clear(selected ? Color.FromArgb(0, 0, 198) : Color.Black);
            var rect = new Rectangle(2, 0, e.Bounds.Width / Zoom - 4, 15);
            var state = player.State.ToUpperInvariant();
            PixelSurface.Line(canvas, state, _body, rect, selected ? Color.White : Gold, StringAlignment.Far);
            rect.Width -= Math.Min(rect.Width, (int)canvas.MeasureString(state, _body).Width + 3);
            PixelSurface.Line(canvas, player.Name, _body, rect, selected ? Color.White : Color.Lime);
        });
        e.Graphics.Restore(origin);
    }

    private void Finish(Profile? profile)
    {
        Result = profile;
        DialogResult = DialogResult.OK;
    }

    private void Page(string page, string heading)
    {
        CancelDiscovery();
        AcceptButton = CancelButton = null;
        while (Controls.Count > 0) Controls[0].Dispose();
        Text = "HassAmp " + page;
        _heading = heading;
        _labels.Clear();
        Invalidate();
    }

    private void CancelDiscovery()
    {
        _discovery?.Cancel();
        _discovery?.Dispose();
        _discovery = null;
    }

    private Rectangle Box(int x, int y, int width, int height) => new(x * Zoom, y * Zoom, width * Zoom, height * Zoom);

    private Label Caption(string text, int x, int y, int width)
    {
        var label = new DialogLabel(Zoom, _body)
        {
            Text = text, ForeColor = Gold, TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true, UseMnemonic = false, Bounds = Box(x, y, width, 15)
        };
        Controls.Add(label);
        return label;
    }

    private TextBox Field(string name, int x, int y, int width)
    {
        var field = new TextBox
        {
            Name = name, AccessibleName = name, BackColor = Color.Black, ForeColor = Color.Lime,
            BorderStyle = BorderStyle.None, AutoSize = false, Cursor = Cursors.IBeam, Bounds = Box(x + 2, y + 2, width - 4, 11)
        };
        Controls.Add(field);
        return field;
    }

    private DialogButton Command(string name, string text, int x, int y, int width, Action? action = null)
    {
        var button = new DialogButton(_skin, Zoom)
        {
            Name = name, Text = text, AccessibleName = text, Bounds = Box(x, y, width, 15)
        };
        if (action is not null) button.Click += (_, _) => action();
        Controls.Add(button);
        return button;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var pressed = _closing && CloseBox.Contains(Logical(PointToClient(MousePosition)));
        _skin.DrawPanel(_surface.Pixels, PanelHeight, ActiveWindow, _heading, pressed);
        foreach (var (text, x, y) in _labels)
            _skin.DrawText(_surface.Pixels, text, x, y, text.Length, ink: Gold.ToArgb());
        _surface.Paint(e.Graphics, Zoom);
        foreach (Control control in Controls)
        {
            if (control.BackColor != Color.Black) continue;
            var rect = control is ListBox ? PlayerBounds : control.Bounds;
            if (control is TextBox) rect = Box(rect.X / Zoom - 1, rect.Y / Zoom - 1, rect.Width / Zoom + 2, 13);
            DialogChrome.Inset(e.Graphics, rect, Zoom);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = Logical(e.Location);
        UsePointer(CloseBox.Contains(p) ? "close" : p.Y < 15 ? "titlebar" : "");
        if (_closing) Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        var p = Logical(e.Location);
        if (e.Button != MouseButtons.Left || p.Y >= 15) return;
        if (CloseBox.Contains(p)) { _closing = true; Invalidate(); }
        else StartDragging();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!_closing || e.Button != MouseButtons.Left) return;
        _closing = false;
        Invalidate();
        if (CloseBox.Contains(Logical(e.Location))) Close();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (Capture || !_closing) return;
        _closing = false;
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CancelDiscovery();
            _surface.Dispose();
            _font.Dispose();
            _body.Dispose();
        }
        base.Dispose(disposing);
    }
}
