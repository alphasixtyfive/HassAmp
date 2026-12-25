using HassAmp.Classic;
using HassAmp.HomeAssistant;
using HassAmp.Services;

namespace HassAmp;

internal sealed partial class PlayerForm
{
    private void ShowMenu(Point at)
    {
        var menu = new ClassicMenu(Zoom);
        menu.Add("Choose player...", () => Preferences(true));
        menu.Add("Preferences...\tCtrl+P", () => Preferences(false));
        menu.Items.Add(new ToolStripSeparator());
        menu.Add("Music library\tAlt+E", () => RunAction("Library"), _library != null);
        menu.Add("Sound controls\tAlt+G", () => RunAction("Options"), _audio != null);
        AddAutoplayOption(menu);
        menu.Add("WindowShade\tCtrl+W", () => RunAction("Shade"), _shade);
        menu.Add("Always on top\tCtrl+T", () => RunAction("Top"), TopMost);
        menu.Items.Add(new ToolStripSeparator());
        menu.Add("Normal size", () => ChangeZoom(1), Zoom == 1);
        menu.Add("Double size\tCtrl+D", () => ChangeZoom(2), Zoom == 2);
        menu.Add("Triple size", () => ChangeZoom(3), Zoom == 3);
        menu.Items.Add(new ToolStripSeparator());
        var off = Playback?.State is "off" or "standby";
        menu.Add(off ? "Power on" : "Power off", () => RunAction("Power"), false,
            Playback?.Supports(off ? MediaPlayerFeatures.TurnOn : MediaPlayerFeatures.TurnOff) == true);
        menu.Add("Mute\tM", () => RunAction("Mute"), Playback?.IsMuted == true,
            Playback?.Supports(MediaPlayerFeatures.VolumeMute) == true);
        menu.Items.Add(new ToolStripSeparator());
        menu.Add("Minimize", () => RunAction("Minimize"));
        menu.Add("Exit\tAlt+F4", Close);
        menu.Show(this, at);
    }

    private void Preferences(bool pickPlayer)
    {
        if (pickPlayer)
        {
            ChoosePlayer(this);
            return;
        }
        using var dialog = new PreferencesForm(this, _store);
        if (dialog.ShowDialog(this) == DialogResult.Abort)
        {
            try { _store.Forget(); }
            catch (Exception) { ShowStatus("Could not remove connection"); return; }
            SignedOut = true;
            Close();
        }
    }

    public Profile Settings => _profile;

    public void ChoosePlayer(Form parent, bool changeServer = false)
    {
        using var picker = new PlayerPicker(_skin, _profile, changeServer);
        if (picker.ShowDialog(parent) == DialogResult.OK && picker.Result != null)
            Configure(picker.Result);
    }

    public void Configure(Profile result, bool reloadSkin = false)
    {
        var reconnect = _profile.Server != result.Server || _profile.Token != result.Token || EntityId != result.EntityId;
        if (!reconnect && result.Zoom == Zoom && !reloadSkin && _profile.View == result.View)
        {
            Save(result);
            if (!result.ShowLibrary) _library?.Close();
            else if (_library == null) OpenLibrary();
            return;
        }
        if (result.View != _profile.View || reloadSkin)
        {
            try
            {
                _skin = ClassicSkin.Load(result.View == PlayerView.Custom ? SkinArchive.ReadFile(_store.SkinPath) : null);
                _display = new(_skin, _surface.Pixels);
            }
            catch (Exception)
            {
                ShowStatus("Could not load skin");
                return;
            }
        }

        if (reconnect)
        {
            _connection.Cancel();
            _connection.Dispose();
            _connection = new();
            Client.Dispose();
            Client = new(result.Server, result.Token);
            Playback = null;
            RefreshQueue();
            _refreshing = _sendingVolume = false;
            _queuedVolume = _volume = _seek = null;
            SetTitle("Connecting...");
        }
        ApplyLayout(result, reconnect);
        if (reconnect) _ = WatchPlaybackAsync(_connection.Token);
    }

    private void ChangeZoom(int size)
    {
        if (size != Zoom) ApplyLayout(_profile with { Zoom = size });
    }

    private void ApplyLayout(Profile profile, bool reconnect = false)
    {
        var layout = CurrentLayout();
        if (reconnect || !profile.ShowLibrary)
        {
            _library?.Dispose();
            _library = null;
        }
        _audio?.Close();
        Save(profile);
        SetSize(profile.Zoom, _shade ? 14 : 116);
        _library?.ApplyAppearance(_skin, profile.Zoom);
        if (layout.Audio != null) OpenAudio(layout.Audio);
        if (profile.ShowLibrary && _library == null) OpenLibrary(layout.Library);
        FitWindows();
        if (OwnedForms.OfType<PreferencesForm>().FirstOrDefault() is { } dialog) dialog.Activate();
        else if (Enabled) Activate();
    }

    public Size LibrarySize => new(_profile.LibraryWidth, _profile.LibraryHeight);

    public void ResetLibrarySize()
    {
        if (_library != null) _library.ResetSize();
        else RememberLibrarySize(275, 203);
    }

    public void RememberLibrarySize(int width, int height)
    {
        if (LibrarySize != new Size(width, height))
            Save(_profile with { LibraryWidth = width, LibraryHeight = height });
    }

    private WindowLayout CurrentLayout() => new(
        WindowState == FormWindowState.Normal ? Location : RestoreBounds.Location, _shade,
        _audio == null ? null : new(_audioDocked ? null : _audio.Location, _audio.Shaded),
        _library == null ? null : new(_libraryDocked ? null : _library.Location, _library.Shaded));

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!SignedOut && !e.Cancel) Save(_profile with { Layout = CurrentLayout() });
    }

    private void OpenLibrary(PanelLayout? layout = null)
    {
        if (_library != null) { _library.Activate(); return; }
        var library = new LibraryForm(this, _skin, Zoom) { StartPosition = FormStartPosition.Manual };
        _library = library;
        _libraryDocked = layout?.Detached == null;
        if (layout?.Detached is Point position) library.Location = position;
        if (layout?.Shaded == true) library.ToggleShade();
        library.ResizeEnd += (_, _) =>
        {
            _libraryDocked = NearDock(library, LibraryTop);
            DockWindows();
        };
        library.FormClosed += (_, e) =>
        {
            _library = null;
            if (e.CloseReason == CloseReason.UserClosing && _profile.ShowLibrary)
                Save(_profile with { ShowLibrary = false });
            Invalidate();
        };
        if (!_profile.ShowLibrary) Save(_profile with { ShowLibrary = true });
        FitWindows();
        library.Show(this);
        Invalidate();
    }

    private void OpenAudio(PanelLayout? layout = null)
    {
        var audio = new AudioForm(this, _skin, Zoom) { StartPosition = FormStartPosition.Manual };
        _audio = audio;
        _audioDocked = layout?.Detached == null;
        if (layout?.Detached is Point position) audio.Location = position;
        if (layout?.Shaded == true) audio.ToggleShade();
        audio.ResizeEnd += (_, _) =>
        {
            _audioDocked = NearDock(audio, Bottom);
            DockWindows();
        };
        audio.FormClosed += (_, _) =>
        {
            _audio = null;
            DockWindows();
            Invalidate();
        };
        audio.SizeChanged += (_, _) => FitWindows();
        FitWindows();
        audio.Show(this);
        Invalidate();
    }

    private bool _libraryDocked, _audioDocked;
    private int LibraryTop => Bottom + (_audioDocked ? _audio?.Height ?? 0 : 0);
    private int GroupWidth => _libraryDocked && _library != null ? Math.Max(Width, _library.Width) : Width;
    private int GroupHeight => LibraryTop - Top + (_libraryDocked ? _library?.Height ?? 0 : 0);

    private bool NearDock(Form panel, int top) =>
        Math.Abs(panel.Left - Left) < 12 * Zoom && Math.Abs(panel.Top - top) < 12 * Zoom;

    private void FitWindows()
    {
        var area = Screen.FromControl(this).WorkingArea;
        if (_libraryDocked) _library?.FitIn(area.Width, area.Height - (LibraryTop - Top));
        if (!_libraryDocked && _library != null)
        {
            var screen = Screen.FromRectangle(_library.Bounds).WorkingArea;
            _library.FitIn(screen.Width, screen.Height);
            _library.Location = Fit(_library.Location, screen, _library.Width, _library.Height);
        }
        if (!_audioDocked && _audio != null)
            _audio.Location = Fit(_audio.Location, Screen.FromRectangle(_audio.Bounds).WorkingArea, _audio.Width, _audio.Height);
        Location = Fit(Location, area, GroupWidth, GroupHeight);
        DockWindows();
    }

    private static Point Fit(Point at, Rectangle screen, int width, int height) => new(
        Math.Clamp(at.X, screen.Left, Math.Max(screen.Left, screen.Right - width)),
        Math.Clamp(at.Y, screen.Top, Math.Max(screen.Top, screen.Bottom - height)));

    private void DockWindows()
    {
        if (WindowState == FormWindowState.Minimized) return;
        if (_audioDocked && _audio != null) _audio.Location = new Point(Left, Bottom);
        if (_libraryDocked && _library != null) _library.Location = new Point(Left, LibraryTop);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        DockWindows();
    }
}
