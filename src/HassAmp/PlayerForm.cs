using HassAmp.Classic;
using HassAmp.HomeAssistant;
using HassAmp.Services;
using Timer = System.Windows.Forms.Timer;

namespace HassAmp;

internal sealed partial class PlayerForm : ClassicWindow
{
    private readonly ProfileStore _store;
    private Profile _profile;
    private ClassicSkin _skin;
    private ClassicDisplay _display;
    private readonly PixelSurface _surface = new(116);
    private readonly Timer _fallback = new() { Interval = 3000 };
    private readonly Timer _animation = new() { Interval = 45 };
    private CancellationTokenSource _connection = new();
    private readonly SpectrumAnalyzer _analyzer = new();
    private PlaybackWaveform? _waveform;
    private LibraryForm? _library;
    private AudioForm? _audio;
    private bool _shade;
    private bool _refreshing;
    private long _positionAt;
    private long _titleAt;
    private int _titleShift;
    private string _title = "Connecting...";
    private string _status = "";
    private long _statusUntil;
    private readonly Font _titleFont = new("Tahoma", 9, FontStyle.Regular, GraphicsUnit.Pixel);

    public HaClient Client { get; private set; }
    public string EntityId => _profile.EntityId;
    public MediaPlayerState? Playback { get; private set; }
    public double Volume => _volume ?? Playback?.Volume ?? 0;
    public bool SignedOut { get; private set; }

    public PlayerForm(Profile profile, ProfileStore store, ClassicSkin skin, bool firstRun) : base(profile.Zoom, 116)
    {
        _profile = profile;
        ConfigureVisualizer();
        UpdateTray();
        _store = store;
        _skin = skin;
        _display = new(skin, _surface.Pixels);
        Client = new(profile.Server, profile.Token);
        ShowInTaskbar = true;
        if (profile.Layout is { } layout)
        {
            StartPosition = FormStartPosition.Manual;
            _shade = layout.Shaded;
            SetSize(Zoom, _shade ? 14 : 116);
            Location = layout.Main;
        }
        Region = _skin.CreateRegion(Zoom, _shade);
        if (TopMost != profile.AlwaysOnTop) TopMost = profile.AlwaysOnTop;
        Shown += (_, _) =>
        {
            if (firstRun) Save(_profile);
            _ = WatchPlaybackAsync(_connection.Token);
            if (_profile.Layout?.Audio is { } audio) OpenAudio(audio);
            if (_profile.ShowLibrary) OpenLibrary(_profile.Layout?.Library);
            FitWindows();
            _animation.Start();
        };
        _fallback.Tick += (_, _) => RefreshPlayer();
        _animation.Tick += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized) return;
            _animation.Interval = _waveform != null ? 30 : Marquee ? 45 : 200;
            if (_waveform != null)
            {
                ReadVisualizerFrame();
                _library?.UpdateMeter();
            }
            if (_statusUntil > 0 && Environment.TickCount64 >= _statusUntil) _statusUntil = 0;
            else if (Playback?.State is not ("playing" or "paused") && !Marquee) return;
            Invalidate();
        };
        LocationChanged += (_, _) => DockWindows();
        Resize += (_, _) => UpdateVisualizer();
    }

    // Three skin pixels of padding inside the black title well, including during scrolling.
    private const int TitleLeft = 112, TitleLength = 30;
    private bool Marquee => !_shade && _profile.ScrollTitle && _title.Length > TitleLength;

    public string VisualizerStatus => _profile.Visualization == 2 ? "Visualization is off." :
        Playback?.MusicAssistantQueueId == null ? "Live visualization needs a Music Assistant queue." :
        _waveform == null ? "Play music in the selected room to see the live spectrum or waveform." :
        _radio != null ? _radio.Error ?? (_analyzer.HasFrame ? "Radio spectrum synced to Sendspin." : "Waiting for the Sendspin playback clock.") :
        Playback?.IsLiveRadio == true && !_analyzer.HasFrame && _profile.Visualization == 1
            ? "No radio waveform. Try the spectrum analyzer." :
        _waveform.Error ?? (_analyzer.HasFrame ? "Live audio from Music Assistant." :
            "Waiting for audio. Enable MilkDrop Visualizer in Music Assistant if needed.");

    private void UpdateVisualizer()
    {
        var queue = WindowState != FormWindowState.Minimized && _profile.Visualization != 2 && Playback is { State: "playing", IsMuted: not true }
            ? Playback.MusicAssistantQueueId : null;
        if (string.IsNullOrWhiteSpace(queue)) queue = null;
        if (_waveform?.QueueId == queue)
        {
            if (_radio != null && !UseSendspin)
            {
                StopRadio();
                _analyzer.Update(null);
                _library?.UpdateMeter();
            }
            return;
        }
        StopRadio();
        _analyzer.Update(null);
        _waveform?.Dispose();
        _waveform = queue == null ? null : new PlaybackWaveform(Client, queue);
        _library?.UpdateMeter();
    }

    public void DrawPlaylistMeter(byte[] frame) =>
        _display.DrawMeter(frame, 75, 3, 12, 71, _analyzer, _profile.Visualization == 1);

    public double? Elapsed
    {
        get
        {
            if (Playback is not { Position: double position, State: "playing" or "paused" or "buffering" }) return null;
            if (Playback.State == "playing") position += (Environment.TickCount64 - _positionAt) / 1000d;
            return Math.Min(position, Playback.Duration ?? double.MaxValue);
        }
    }

    private async Task WatchPlaybackAsync(CancellationToken ct)
    {
        _fallback.Start();
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await foreach (var state in Client.WatchPlayerAsync(EntityId, ct))
                {
                    if (ct.IsCancellationRequested) return;
                    _fallback.Stop();
                    ApplyPlayback(state);
                }
            }
            catch (Exception) when (ct.IsCancellationRequested) { return; }
            catch (Exception)
            {
                // Keep the controls usable on older servers or during a connection drop.
                _fallback.Start();
                RefreshPlayer();
                try { await Task.Delay(TimeSpan.FromSeconds(10), ct); }
                catch (OperationCanceledException) { return; }
            }
        }
    }

    public async void RefreshPlayer()
    {
        if (!_fallback.Enabled || _refreshing) return;
        _refreshing = true;
        var ct = _connection.Token;
        try
        {
            var state = await Client.GetPlaybackStateAsync(EntityId, Playback, ct);
            if (!ct.IsCancellationRequested && _fallback.Enabled) ApplyPlayback(state);
        }
        catch (Exception ex)
        {
            if (ct.IsCancellationRequested || !_fallback.Enabled) return;
            ApplyPlayback(null, ex is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized }
                ? "Check token in preferences" : "Home Assistant offline");
        }
        finally
        {
            if (!ct.IsCancellationRequested) _refreshing = false;
        }
    }

    private void ApplyPlayback(MediaPlayerState? state, string missing = "Player missing - choose player")
    {
        // Consecutive copies of one song have the same URI but a new playhead.
        var restarted = state?.Position is >= 0 and < 3 && Elapsed > 5 &&
            state.PositionUpdatedAt != Playback?.PositionUpdatedAt;
        if (state?.PositionUpdatedAt is DateTimeOffset stamp)
        {
            var age = Math.Clamp((DateTimeOffset.UtcNow - stamp).TotalMilliseconds, 0, int.MaxValue);
            _positionAt = Environment.TickCount64 - (long)age;
        }
        else if (Playback?.Position != state?.Position || Playback?.State != state?.State ||
                 Playback?.ContentId != state?.ContentId || Playback?.Title != state?.Title)
            _positionAt = Environment.TickCount64;

        var newTrack = Playback?.ContentId != state?.ContentId || restarted;
        Playback = state;
        RefreshQueue(force: newTrack);
        SetTitle(state == null ? missing : TrackTitle(state));
        UpdateVisualizer();
        _library?.SyncPlayback();
        _audio?.SyncPlayback();
        Invalidate();
    }

    private string TrackTitle(MediaPlayerState state)
    {
        if (state.State is "off" or "standby" or "unknown" or "unavailable" or "idle" || state.DisplayTitle is null)
            return state.Name + " - " + state.State;
        var title = state.DisplayTitle.Trim();
        if (!string.IsNullOrWhiteSpace(state.Artist) &&
            !title.StartsWith(state.Artist.Trim() + " - ", StringComparison.OrdinalIgnoreCase))
            title = state.Artist.Trim() + " - " + title;
        if (state.Duration is double duration) title += $" ({TimeText(duration)})";
        return ActiveQueue?.Number is > 0 && !state.IsLiveRadio ? $"{ActiveQueue.Number}. {title}" : title;
    }

    private static string TimeText(double seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";

    private int TitleOffset(long now) => _titleGrab.HasValue ? _titleShift :
        _titleShift + (int)(Math.Max(0, now - _titleAt - 800) / 45 % int.MaxValue);

    private void SetTitle(string title)
    {
        if (_title == title) return;
        if (_titleDragged) _pressed = null;
        ReleaseTitle();
        _titleShift = 0;
        _title = title;
        _titleAt = Environment.TickCount64;
        Text = $"{title} - HassAmp";
        UpdateTray();
    }

    public void ShowStatus(string message)
    {
        _status = message;
        _statusUntil = Environment.TickCount64 + 2400;
        Invalidate();
    }

    public double? DisplayTime
    {
        get
        {
            if (_seek == null && Playback?.State == "paused" && Environment.TickCount64 / 1000 % 2 == 1)
                return null;
            var time = _seek ?? Elapsed;
            return _profile.Remaining && Playback?.Duration is double duration ? time - duration : time;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var now = Environment.TickCount64;
        var state = Playback;
        var elapsed = _seek ?? Elapsed;
        var duration = state?.Duration;
        var time = DisplayTime;
        var progress = elapsed / duration;
        var down = _pressed == _pointed ? _pressed : null;
        if (_shade)
        {
            _display.DrawShade(ActiveWindow, down, time, progress, _analyzer, _profile.Visualization == 1);
            _surface.Paint(e.Graphics, Zoom);
            return;
        }

        _display.DrawControls(state?.State ?? "", down, state?.Shuffle == true, state?.Repeat is "one" or "all",
            ActiveWindow, _audio != null, _library != null, _hover);
        _display.DrawFormat(ActiveQueue);
        _display.DrawLevels(time, progress, Volume, _pressed == "Seek" || _seek.HasValue, _pressed == "Volume" || _volume.HasValue);
        var title = _volume.HasValue ? $"Volume: {_volume * 100:0}%" :
            _seek.HasValue ? $"Seek to: {TimeText(_seek.Value)} / {TimeText(duration ?? 0)}" :
            now < _statusUntil ? _status : _title;
        var scroll = Marquee && title == _title;
        var offset = scroll ? TitleOffset(now) : 0;
        var drawn = _skin.DrawText(_surface.Pixels, title, TitleLeft, 27, TitleLength, offset);
        if (_analyzer.HasFrame)
            _display.DrawMeter(_surface.Pixels, 275, 24, 43, 75, _analyzer, _profile.Visualization == 1);
        else if (state?.IsMuted == true) _skin.DrawText(_surface.Pixels, "Muted", 49, 48, 5);
        else if (state is { State: "off" or "standby" } && state.Supports(MediaPlayerFeatures.TurnOn))
            _skin.DrawText(_surface.Pixels, "Power on", 42, 48, 8);
        if (drawn && time is not (>= 6000 or <= -6000)) _surface.Paint(e.Graphics, Zoom);
        else _surface.Paint(e.Graphics, Zoom, DrawFallback);

        void DrawFallback(Graphics canvas)
        {
            var color = _skin.PlaylistColor("Normal", Color.Lime);
            if (!drawn)
            {
                var strip = new Rectangle(TitleLeft, 24, TitleLength * 5, 12);
                if (scroll)
                {
                    // Move the complete string so surrogate pairs and combining marks stay together.
                    var state = canvas.Save();
                    canvas.SetClip(strip);
                    using var format = StringFormat.GenericTypographic;
                    var width = (int)Math.Ceiling(canvas.MeasureString(title, _titleFont, PointF.Empty, format).Width);
                    strip.Width = width + 2;
                    var cycle = width + 24;
                    strip.X -= (offset % cycle + cycle) % cycle;
                    PixelSurface.Line(canvas, title, _titleFont, strip, color);
                    strip.X += width + 24;
                    PixelSurface.Line(canvas, title, _titleFont, strip, color);
                    canvas.Restore(state);
                }
                else PixelSurface.Line(canvas, title, _titleFont, strip, color);
            }
            if (time is >= 6000 or <= -6000)
                PixelSurface.Line(canvas, (time < 0 ? "-" : "") + TimeText(Math.Abs(time.Value)), _titleFont,
                    new Rectangle(44, 26, 55, 13), color);
        }
    }

    private void Save(Profile profile)
    {
        if (profile.Visualization != _profile.Visualization) _library?.UpdateMeter();
        _profile = profile;
        ConfigureVisualizer();
        UpdateTray();
        UpdateVisualizer();
        _library?.Invalidate();
        TopMost = profile.AlwaysOnTop;
        try { _store.Save(profile); }
        catch (Exception) { ShowStatus("Could not save preferences"); }
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        var release = disposing && !IsDisposed;
        if (release)
        {
            DisconnectRadio();
            _tray?.Dispose();
            _fallback.Dispose();
            _animation.Dispose();
            _waveform?.Dispose();
            _connection.Cancel();
            _connection.Dispose();
            Client.Dispose();
        }

        // Closing an owned playlist can repaint the player until its handle is gone.
        base.Dispose(disposing);
        if (release)
        {
            _surface.Dispose();
            _titleFont.Dispose();
        }
    }
}
