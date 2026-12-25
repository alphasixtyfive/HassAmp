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
        if (ActiveQueue != null || _library?.ShowingQueue == true)
            menu.Add(_library?.ShowingQueue == true ? "Return to library\tCtrl+Q" : "Playing queue\tCtrl+Q", ToggleQueue);
        menu.Add("Sound controls\tAlt+G", () => RunAction("Options"), _audio != null);
        menu.Add("Jump to file...\tJ", JumpToTrack, enabled: ActiveQueue != null || _library?.PlayableItems.Count > 0);
        AddAutoplayOption(menu);
        menu.Add("WindowShade\tCtrl+W", () => RunAction("Shade"), _shade);
        menu.Add("Always on top\tCtrl+A", () => RunAction("Top"), TopMost);
        menu.Items.Add(new ToolStripSeparator());
        menu.AddChoices("Window size", ["Normal", "Double", "Triple"], Zoom - 1, i => ChangeZoom(i + 1));
        menu.Items.Add(new ToolStripSeparator());
        var off = Playback?.State is "off" or "standby";
        menu.Add(off ? "Power on" : "Power off", () => RunAction("Power"), false,
            Playback?.Supports(off ? MediaPlayerFeatures.TurnOn : MediaPlayerFeatures.TurnOff) == true);
        menu.Add("Mute\tM", () => RunAction("Mute"), Playback?.IsMuted == true,
            Playback?.Supports(MediaPlayerFeatures.VolumeMute) == true);
        menu.Items.Add(new ToolStripSeparator());
        menu.Add("Minimize", () => RunAction("Minimize"));
        menu.Add("About HassAmp...\tCtrl+F1", ShowAbout);
        menu.Add("Exit\tAlt+F4", Close);
        menu.Show(this, at);
    }

    private void ShowAbout()
    {
        using var dialog = new AboutForm();
        if (dialog.ShowDialog(this) == DialogResult.OK) Close();
    }

    private void Preferences(bool pickPlayer, bool skins = false)
    {
        if (pickPlayer)
        {
            ChoosePlayer(this);
            return;
        }
        using var dialog = new PreferencesForm(this, _store, skins);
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

    public void Configure(Profile result)
    {
        var reconnect = _profile.Server != result.Server || _profile.Token != result.Token || EntityId != result.EntityId;
        var skinChanged = result.View != _profile.View || result.SkinFile != _profile.SkinFile;
        if (!reconnect && result.Zoom == Zoom && !skinChanged)
        {
            if (!result.ShowLibrary && _library != null) result = result with { Playlist = _library.Position };
            Save(result);
            if (!result.ShowLibrary) _library?.Close();
            else if (_library == null) OpenLibrary();
            return;
        }
        if (skinChanged)
        {
            try
            {
                _skin = ClassicSkin.Load(result.View == PlayerView.Custom ? SkinArchive.ReadFile(_store.SkinPath(result.SkinFile)) : null);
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
            DisconnectRadio();
            _connection.Cancel();
            _connection.Dispose();
            _connection = new();
            Client.Dispose();
            Client = new(result.Server, result.Token);
            result = result with { Playlist = null };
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
        if (!reconnect && !profile.ShowLibrary && _library != null)
            profile = profile with { Playlist = _library.Position };
        if (reconnect || !profile.ShowLibrary)
        {
            _library?.Dispose();
            _library = null;
        }
        if (reconnect) _audio?.Close();
        if (profile.Zoom != Zoom)
        {
            _titleShift = 0;
            _titleAt = Environment.TickCount64;
        }
        Save(profile);
        SetSize(profile.Zoom, _shade ? 14 : 116);
        Region = _skin.CreateRegion(Zoom, _shade);
        _library?.ApplyAppearance(_skin, profile.Zoom);
        if (_audio != null) _audio.ApplyAppearance(_skin, profile.Zoom);
        else if (layout.Audio != null) OpenAudio(layout.Audio);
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
        _library == null ? null : new(_libraryDocked ? null : _library.Location, _library.Shaded, _libraryRight));

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!SignedOut && !e.Cancel) Save(_profile with { Layout = CurrentLayout(), Playlist = _library?.Position ?? _profile.Playlist });
    }

    private void ToggleQueue()
    {
        if (_library == null && ActiveQueue == null) { ShowStatus("No active queue"); return; }
        OpenLibrary();
        _library?.ToggleQueue();
    }

    private void OpenLibrary(PanelLayout? layout = null)
    {
        if (_library != null) { _library.Activate(); return; }
        var library = new LibraryForm(this, _skin, Zoom) { StartPosition = FormStartPosition.Manual };
        _library = library;
        _libraryDocked = layout?.Detached == null;
        if (layout != null) _libraryRight = layout.Right;
        if (layout?.Detached is Point position)
        {
            library.Location = position;
            _libraryRight = Near(position, new Point(Right, Top));
            _libraryDocked = _libraryRight;
        }
        if (layout?.Shaded == true) library.ToggleShade();
        library.ResizeEnd += (_, _) =>
        {
            var dock = LibrarySnap(library.Location);
            _libraryDocked = dock.HasValue;
            _libraryRight = dock?.X == Right;
            if (_libraryDocked) FitWindows();
        };
        library.FormClosed += (_, e) =>
        {
            _library = null;
            if (e.CloseReason == CloseReason.UserClosing && _profile.ShowLibrary)
                Save(_profile with { ShowLibrary = false, Playlist = library.Position });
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
            _audioDocked = Near(audio.Location, new Point(Left, Bottom));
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

    private bool _libraryDocked, _libraryRight, _audioDocked;
    private int StackHeight => Height + (_audioDocked ? _audio?.Height ?? 0 : 0);
    private int DockedWidth => _libraryDocked ? _library?.Width ?? 0 : 0;
    private int DockedHeight => _libraryDocked ? _library?.Height ?? 0 : 0;
    private int GroupWidth => _libraryRight ? Width + DockedWidth : Math.Max(Width, DockedWidth);
    private int GroupHeight => _libraryRight ? Math.Max(StackHeight, DockedHeight) : StackHeight + DockedHeight;

    private bool Near(Point at, Point target) =>
        Math.Abs(at.X - target.X) < 12 * Zoom && Math.Abs(at.Y - target.Y) < 12 * Zoom;

    public Point? LibrarySnap(Point at)
    {
        if (ModifierKeys.HasFlag(Keys.Shift)) return null;
        var right = new Point(Right, Top);
        var below = new Point(Left, Top + StackHeight);
        return Near(at, right) ? right : Near(at, below) ? below : null;
    }

    private void FitWindows()
    {
        var area = Screen.FromControl(this).WorkingArea;
        if (_libraryDocked && _library != null)
        {
            if (_libraryRight && area.Width < 2 * Width) _libraryRight = false;
            _library.FitIn(area.Width - (_libraryRight ? Width : 0), area.Height - (_libraryRight ? 0 : StackHeight));
        }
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
        if (_libraryDocked && _library != null)
            _library.Location = _libraryRight ? new Point(Right, Top) : new Point(Left, Top + StackHeight);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        DockWindows();
    }
}
