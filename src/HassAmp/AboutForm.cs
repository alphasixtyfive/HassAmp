using System.Diagnostics;
using HassAmp.Classic;

namespace HassAmp;

internal sealed class AboutForm : PreferencesWindow
{
    private readonly Font _bold;
    private readonly Button[] _tabs = new Button[4];
    private readonly AboutLogo _logo = new();
    private readonly Label _page = new() { BackColor = Color.Black, ForeColor = Color.White };
    private readonly Label _keys = new() { BackColor = Color.Black, ForeColor = Color.Gold, TextAlign = ContentAlignment.MiddleLeft };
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

        var version = typeof(AboutForm).Assembly.GetName().Version!.ToString(3);
        Footer(new Label { Text = "Copyright © 2026 alphasixtyfive" }, 340);
        Footer(new Label { Text = $"v{version} (x64)" }, 354);
        const string site = "github.com/alphasixtyfive/HassAmp";
        var link = new LinkLabel
        {
            Text = $"Visit {site} for updates.", LinkArea = new LinkArea(6, site.Length),
            LinkColor = Color.Navy, UseCompatibleTextRendering = true
        };
        link.LinkClicked += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo($"https://{site}/releases/latest") { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { link.Text = site; link.LinkArea = new LinkArea(0, site.Length); }
        };
        Footer(link, 369);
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
        if (disposing) _bold.Dispose();
        base.Dispose(disposing);
    }

    private const string Credits = """
        HassAmp

        A Home Assistant player by alphasixtyfive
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
        ("", ""),
        ("Alt+E", "Show or hide the playlist"),
        ("Alt+G", "Show or hide the equalizer"),
        ("Ctrl+Q", "Switch between library and queue in the playlist"),
        ("J", "Jump to a track"),
        ("", ""),
        ("Ctrl+P", "Preferences"),
        ("Ctrl+D", "Double size"),
        ("Ctrl+W", "WindowShade"),
        ("Ctrl+T", "Always on top"),
        ("Ctrl+F1", "About HassAmp")
    ];

    private const string History = """
        0.3.2
        Added this window. Press Ctrl+F1 to see which copy is running.

        0.3.1
        Synced radio bars to Sendspin speakers.
        Improved colors, clock digits and window shapes in classic skins.

        0.3.0
        Added the graphic equalizer and radio visualization.
        The playlist now docks beside the player and moves with it.

        0.2.10
        First public release of HassAmp for Windows.
        """;
}
