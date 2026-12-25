using HassAmp.Classic;
using HassAmp.Services;

namespace HassAmp;

internal sealed class PreferencesForm : PreferencesWindow
{
    private readonly PlayerForm _player;
    private readonly ProfileStore _store;
    private readonly TreeView _tree;
    private readonly Panel _page;
    private readonly Font _bold;
    private Profile Settings => _player.Settings;

    public PreferencesForm(PlayerForm player, ProfileStore store, bool skins)
    {
        _player = player;
        _store = store;
        _bold = new Font(Font, FontStyle.Bold);
        _tree = new TreeView
        {
            Name = "Categories", AccessibleName = "Categories", Bounds = Box(10, 29, 145, 253),
            BorderStyle = BorderStyle.Fixed3D, HideSelection = false, ShowRootLines = true,
            ItemHeight = Px(16), Indent = Px(13), TabIndex = 0
        };
        _page = new Panel { Bounds = Box(164, 29, 296, 283), TabIndex = 1 };
        Controls.AddRange([_tree, _page]);
        var close = Button(this, "Close", "&Close", 10, 289, 145, Close);
        CancelButton = close;
        var general = _tree.Nodes.Add("General Preferences");
        general.Nodes.Add("Playback");
        general.Nodes.Add("Playlist");
        var skinPage = _tree.Nodes.Add("Skins");
        _tree.Nodes.Add("Home Assistant");
        _tree.ExpandAll();
        _tree.AfterSelect += (_, _) => ShowPage();
        _tree.SelectedNode = skins ? skinPage : general;
        ActiveControl = _tree;
    }

    private void ShowPage()
    {
        _page.SuspendLayout();
        while (_page.Controls.Count > 0) _page.Controls[0].Dispose();
        var name = _tree.SelectedNode!.Text;
        var title = Label(_page, name, 1, 0, 290, 17);
        title.Font = _bold;
        _page.Controls.Add(new Label { BorderStyle = BorderStyle.Fixed3D, Bounds = Box(0, 20, 296, 2) });
        switch (name)
        {
            case "General Preferences": General(); break;
            case "Playback": Playback(); break;
            case "Playlist": Playlist(); break;
            case "Skins": Skins(); break;
            case "Home Assistant": Connection(); break;
        }
        _page.ResumeLayout();
    }

    private void General()
    {
        var current = Group("Media player", 31, 62);
        var playerName = Label(current, "", 11, 17, 186, 17);
        RefreshName(this, EventArgs.Empty);
        _player.TextChanged += RefreshName;
        playerName.Disposed += (_, _) => _player.TextChanged -= RefreshName;
        Label(current, Settings.EntityId, 11, 34, 186, 17);
        Button(current, "ChoosePlayer", "C&hange...", 202, 22, 83, () => PickPlayer(false));

        var size = Group("Window size", 102, 54);
        Radio(size, "Zoom1", "&Normal", 12, 21, 80, Settings.Zoom == 1, () => SetZoom(1));
        Radio(size, "Zoom2", "&Double", 104, 21, 80, Settings.Zoom == 2, () => SetZoom(2));
        Radio(size, "Zoom3", "&Triple", 197, 21, 84, Settings.Zoom == 3, () => SetZoom(3));

        var options = Group("Window options", 165, 92);
        Check(options, "AlwaysOnTop", "&Always on top", 17, Settings.AlwaysOnTop,
            value => _player.Configure(Settings with { AlwaysOnTop = value }));
        Check(options, "ScrollTitle", "Scroll &song titles", 39, Settings.ScrollTitle,
            value => _player.Configure(Settings with { ScrollTitle = value }));
        Check(options, "TrayIcon", "Show an icon in the system &tray", 61, Settings.TrayIcon,
            value => _player.Configure(Settings with { TrayIcon = value }));

        void SetZoom(int zoom) => _player.Configure(Settings with { Zoom = zoom });

        // After a switch the first player state arrives while Preferences is still open.
        void RefreshName(object? sender, EventArgs e)
        {
            var name = _player.Playback?.Name;
            playerName.Text = string.IsNullOrWhiteSpace(name) || name == Settings.EntityId ? "Selected player" : name;
        }
    }

    private void Playback()
    {
        var time = Group("Time display", 31, 77);
        Radio(time, "Elapsed", "&Elapsed time", 12, 18, 260, !Settings.Remaining,
            () => _player.Configure(Settings with { Remaining = false }));
        Radio(time, "Remaining", "&Remaining time", 12, 41, 260, Settings.Remaining,
            () => _player.Configure(Settings with { Remaining = true }));

        var mode = Group("Visualization", 118, 99);
        Radio(mode, "Bars", "&Spectrum analyzer", 12, 18, 260, Settings.Visualization == 0, () => Visual(0));
        Radio(mode, "Wave", "&Oscilloscope", 12, 41, 260, Settings.Visualization == 1, () => Visual(1));
        Radio(mode, "Off", "O&ff", 12, 64, 260, Settings.Visualization == 2, () => Visual(2));
        Check(_page, "SendspinBars", "Sync &radio bars with Sendspin", 222, Settings.SendspinBars,
            value => _player.Configure(Settings with { SendspinBars = value }));
        var status = Label(_page, _player.VisualizerStatus, 4, 245, 288, 38);
        var refresh = new System.Windows.Forms.Timer { Interval = 500 };
        refresh.Tick += (_, _) => status.Text = _player.VisualizerStatus;
        status.Disposed += (_, _) => refresh.Dispose();
        refresh.Start();
        void Visual(int mode) => _player.Configure(Settings with { Visualization = mode });
    }

    private void Playlist()
    {
        var list = Group("Music library", 31, 122);
        Check(list, "ShowLibrary", "Show &playlist window", 17, Settings.ShowLibrary,
            value => _player.Configure(Settings with { ShowLibrary = value }));
        Label(list, "Drag the right or bottom edge to resize the library. Drag the corner to change both dimensions.", 12, 39, 272, 40);
        Button(list, "ResetSize", "&Reset window size", 12, 85, 126, _player.ResetLibrarySize);

        var keys = Group("Playlist shortcuts", 163, 117);
        Label(keys, "Find music\r\nOpen folder or play track\r\nBack\r\nRefresh folder\r\nLibrary or queue", 12, 18, 170, 88);
        Label(keys, "Ctrl+F\r\nEnter\r\nBackspace\r\nF5\r\nCtrl+Q", 199, 18, 84, 88);
    }

    private void Skins()
    {
        var list = new ListBox
        {
            Name = "Skins", AccessibleName = "Classic skins", IntegralHeight = false,
            Bounds = Box(0, 34, 296, 143), BorderStyle = BorderStyle.Fixed3D
        };
        _page.Controls.Add(list);
        list.Items.Add("Winamp Classic");
        var files = _store.SkinFiles().ToList();
        foreach (var file in files) list.Items.Add(file ?? Settings.SkinName ?? "Imported skin");
        int SelectedSkin() => Settings.View == PlayerView.Classic ? 0 :
            files.FindIndex(file => string.Equals(file, Settings.SkinFile, StringComparison.OrdinalIgnoreCase)) + 1;
        list.SelectedIndex = SelectedSkin();
        const string hint = "Select a skin to use it immediately.";
        var status = Label(_page, hint, 2, 187, 292, 34);
        list.SelectedIndexChanged += (_, _) =>
        {
            int index = list.SelectedIndex;
            if (index < 0 || index == SelectedSkin()) return;
            _player.Configure(index == 0
                ? Settings with { View = PlayerView.Classic, SkinFile = null }
                : Settings with { View = PlayerView.Custom, SkinFile = files[index - 1] });
            status.Text = index == SelectedSkin() ? hint : "Could not open the selected skin.";
            list.SelectedIndex = SelectedSkin();
        };
        Button(_page, "Browse", "&Load skin...", 0, 225, 101, () =>
        {
            using var dialog = new OpenFileDialog
            {
                AutoUpgradeEnabled = false, RestoreDirectory = true,
                Title = "Choose a classic skin", Filter = "Winamp classic skin|*.wsz;*.zip"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                var bytes = SkinArchive.ReadFile(dialog.FileName);
                ClassicSkin.Load(bytes);
                var file = _store.SaveSkin(Path.GetFileName(dialog.FileName), bytes);
                _player.Configure(Settings with { View = PlayerView.Custom, SkinFile = file });
                ShowPage();
            }
            catch (Exception) { status.Text = "Could not open that skin. Choose a classic .wsz or .zip file."; }
        });
    }

    private void Connection()
    {
        var server = Group("Connection", 31, 105);
        Label(server, Settings.Server.AbsoluteUri, 11, 17, 272, 18);
        Label(server, Settings.EntityId, 11, 38, 272, 18);
        Button(server, "ChangeServer", "Change &server...", 11, 67, 132, () => PickPlayer(true));
        Button(server, "ChoosePlayer", "Change &player...", 153, 67, 132, () => PickPlayer(false));
        var forget = Group("Saved connection", 146, 118);
        const string description = "Remove the saved server, token and player from this computer.";
        var text = Label(forget, description, 11, 19, 270, 38);
        var close = CancelButton;
        var remove = Button(forget, "Forget", "&Forget connection...", 11, 76, 141);
        var confirm = Button(forget, "Confirm", "&Remove", 11, 76, 84, () => DialogResult = DialogResult.Abort);
        var cancel = Button(forget, "Cancel", "Cancel", 104, 76, 84);
        confirm.Visible = cancel.Visible = false;
        remove.Click += (_, _) =>
        {
            remove.Hide();
            text.Text = "Forget this Home Assistant connection? You will need a token to sign in again.";
            confirm.Visible = cancel.Visible = true;
            CancelButton = cancel;
            cancel.DialogResult = DialogResult.None;
            cancel.Focus();
        };
        cancel.Click += (_, _) =>
        {
            CancelButton = close;
            text.Text = description;
            confirm.Visible = cancel.Visible = false;
            remove.Show();
            remove.Focus();
        };
        cancel.Disposed += (_, _) => CancelButton = close;
    }

    private void PickPlayer(bool changeServer)
    {
        _player.ChoosePlayer(this, changeServer);
        ShowPage();
    }

    private GroupBox Group(string text, int y, int height)
    {
        var group = new GroupBox { Text = text, Bounds = Box(0, y, 296, height), FlatStyle = FlatStyle.Standard };
        _page.Controls.Add(group);
        return group;
    }

    private Label Label(Control parent, string text, int x, int y, int width, int height)
    {
        var label = new Label
        {
            Text = text, UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft,
            Bounds = Box(x, y, width, height)
        };
        parent.Controls.Add(label);
        return label;
    }

    private Button Button(Control parent, string name, string text, int x, int y, int width, Action? click = null)
    {
        var button = new Button { Name = name, Text = text, Bounds = Box(x, y, width, 23) };
        if (click != null) button.Click += (_, _) => click();
        parent.Controls.Add(button);
        return button;
    }

    private void Check(Control parent, string name, string text, int y, bool value, Action<bool> set)
    {
        var check = new CheckBox { Name = name, Text = text, Checked = value, Bounds = Box(12, y, 272, 18) };
        check.CheckedChanged += (_, _) => set(check.Checked);
        parent.Controls.Add(check);
    }

    private void Radio(Control parent, string name, string text, int x, int y, int w, bool value, Action choose)
    {
        var radio = new RadioButton { Name = name, Text = text, Checked = value, Bounds = Box(x, y, w, 18) };
        radio.CheckedChanged += (_, _) => { if (radio.Checked) choose(); };
        parent.Controls.Add(radio);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _bold.Dispose();
        base.Dispose(disposing);
    }
}
