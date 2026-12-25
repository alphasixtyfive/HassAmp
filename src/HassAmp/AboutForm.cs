using HassAmp.Services;
using HassAmp.Classic;

namespace HassAmp;

internal sealed class AboutForm : PreferencesWindow
{
    private readonly Font _bold;
    private readonly Button[] _tabs = new Button[4];
    private readonly AboutLogo _logo = new();
    private readonly Label _page = new() { BackColor = Color.Black, ForeColor = Color.White };
    private readonly Label _keys = new() { BackColor = Color.Black, ForeColor = Color.Gold, TextAlign = ContentAlignment.MiddleLeft };
    private readonly CancellationTokenSource _closing = new();
    private readonly LinkLabel _updates = new() { Text = "Check for updates", LinkColor = Color.Navy };
    private AppUpdate? _update;
    private int _index;

    public AboutForm() : base(474, 395)
    {
        Text = "About HassAmp";
        ShowIcon = false;
        _bold = new Font(Font, FontStyle.Bold);
        string[] names = ["HassAmp", "Credits", "Keyboard shortcuts", "Version history"];
        int[] edges = [11, 111, 210, 349, 463];
        for (int i = 0; i < names.Length; i++)
        {
            int tab = i;
            var button = new Button
            {
                Text = names[i], Bounds = Box(edges[i], 27, edges[i + 1] - edges[i] - 1, 24), FlatStyle = FlatStyle.Flat,
                FlatAppearance = { BorderSize = 0, MouseOverBackColor = BackColor }
            };
            button.Click += (_, _) => SelectPage(tab);
            Controls.Add(button);
            _tabs[i] = button;
            if (i > 0)
                Controls.Add(new Label { BorderStyle = BorderStyle.Fixed3D, Bounds = Box(edges[i] - 1, 28, 2, 23) });
        }

        _page.Bounds = _logo.Bounds = Box(11, 51, 452, 288);
        _keys.Bounds = Box(36, 51, 100, 288);
        _keys.Text = string.Join(Environment.NewLine, Shortcuts.Select(row => row.Key));
        Controls.Add(_keys);
        Controls.Add(_logo);
        Controls.Add(_page);
        SelectPage(0);

        Footer(new Label { Text = $"v{AppUpdate.Current.ToString(3)} (x64)" }, 347);
        _updates.LinkClicked += UpdateClicked;
        Footer(_updates, 366);
    }

    private async void UpdateClicked(object? sender, LinkLabelLinkClickedEventArgs e)
    {
        var ct = _closing.Token;
        _updates.Enabled = false;
        try
        {
            if (_update == null)
            {
                _updates.Text = "Checking for updates...";
                _update = await AppUpdate.CheckAsync(ct);
                if (ct.IsCancellationRequested) return;
                _updates.Text = _update == null ? "HassAmp is up to date" : $"Install v{_update.Version} and restart";
            }
            else
            {
                _updates.Text = $"Downloading v{_update.Version}...";
                await _update.InstallAsync(ct);
                DialogResult = DialogResult.OK;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (ct.IsCancellationRequested) return;
            _updates.Text = ex switch
            {
                UnauthorizedAccessException => "Can't write to this folder. Click to retry.",
                InvalidDataException => "Couldn't verify the update. Click to retry.",
                _ when _update == null => "Couldn't check for updates. Click to retry.",
                _ => "Couldn't install the update. Click to retry."
            };
            _update = null;
        }
        finally
        {
            if (!ct.IsCancellationRequested) _updates.Enabled = true;
        }
    }

    private void Footer(Label label, int y)
    {
        label.Bounds = Box(11, y, 452, 15);
        label.TextAlign = ContentAlignment.MiddleCenter;
        Controls.Add(label);
    }

    private void SelectPage(int index)
    {
        _index = index;
        for (int i = 0; i < _tabs.Length; i++)
            _tabs[i].Font = i == index ? _bold : Font;
        _keys.Visible = index == 2;
        _page.Visible = index != 0;
        _logo.Visible = index == 0;
        _page.TextAlign = index == 1 ? ContentAlignment.MiddleCenter : ContentAlignment.MiddleLeft;
        _page.Padding = index == 1 ? Padding.Empty : new Padding(Px(index == 2 ? 128 : 25), 0, Px(15), 0);
        _page.Text = index switch
        {
            1 => Credits,
            2 => string.Join(Environment.NewLine, Shortcuts.Select(row => row.Action)),
            3 => History,
            _ => ""
        };
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is Keys.Left or (Keys.Control | Keys.Shift | Keys.Tab))
            SelectPage((_index + 3) % 4);
        else if (keyData is Keys.Right or (Keys.Control | Keys.Tab))
            SelectPage((_index + 1) % 4);
        else return base.ProcessCmdKey(ref msg, keyData);
        _tabs[_index].Focus();
        return true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _closing.Cancel();
            _closing.Dispose();
            _bold.Dispose();
        }
        base.Dispose(disposing);
    }

    private const string Credits = """
        HassAmp

        A music player for Home Assistant
        Based on HASS Connect

        Original Winamp Classic skin
        Nullsoft

        Thanks to the Winamp Skin Museum and Webamp,
        and to the people behind Home Assistant,
        Music Assistant and Sendspin.
        """;

    private static readonly (string Key, string Action)[] Shortcuts =
    [
        ("Z, X, C, V, B", "Previous, play, pause, stop, next"),
        ("Space", "Pause or resume"),
        ("Left / Right", "Seek five seconds"),
        ("Up / Down", "Change volume"),
        ("M", "Mute or unmute"),
        ("S / R", "Shuffle or repeat"),
        ("Alt+F", "Main menu"),
        ("Alt+E", "Show or hide the playlist"),
        ("Alt+G", "Show or hide the equalizer"),
        ("Ctrl+Q", "Switch between library and queue"),
        ("J", "Jump to a track"),
        ("Alt+S", "Skins"),
        ("Ctrl+P", "Preferences"),
        ("Ctrl+D", "Double size"),
        ("Ctrl+W", "WindowShade"),
        ("Ctrl+T", "Elapsed or remaining time"),
        ("Ctrl+A", "Always on top"),
        ("Ctrl+F1", "About HassAmp")
    ];

    private const string History = """
        0.4.0
        Drag the song title to scroll. Press Alt+S to switch skins.
        Press Ctrl+Q to see the playing queue.

        0.3.3
        Install updates from this window without changing your shortcuts.

        0.3.2
        Added this window. Press Ctrl+F1 to see which copy is running.

        0.3.1
        Synced radio bars to Sendspin speakers.
        Improved colors, clock digits and window shapes in classic skins.

        0.3.0
        Added the graphic equalizer and radio visualization.
        The playlist now docks beside the player and moves with it.
        """;
}
