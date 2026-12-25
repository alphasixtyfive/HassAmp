using System.Globalization;
using HassAmp.Classic;
using HassAmp.HomeAssistant;

namespace HassAmp;

internal sealed partial class LibraryForm : ClassicWindow
{
    private sealed record Page(MediaBrowseItem? Entry, MediaBrowseFolder Folder, string? Query = null)
    {
        public string? QueueId { get; init; }
        public bool SearchUnavailable { get; set; }
        public int Selection { get; set; }
        public int First { get; set; }
        public string Filter { get; set; } = "";
    }

    private readonly PlayerForm _player;
    private ClassicSkin _skin;
    private readonly Stack<Page> _history = new();
    private readonly TextBox _query;
    private readonly Font _font = new("Tahoma", 10, GraphicsUnit.Pixel);
    private Font _queryFont;
    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 1000 };
    private Color _normal, _current, _background, _selection;
    private Page? _page;
    private Services.PlaylistPosition? _restore;

    public IReadOnlyList<MediaBrowseItem> PlayableItems =>
        _rows.Where(item => _canPlay && item.CanPlay && !item.CanExpand && item.QueueItemId == null).ToArray();

    public Services.PlaylistPosition? Position => _page == null ? _restore :
        new(_page.QueueId != null, _query.Visible ? 0 : _first, _query.Visible ? 0 : _selected,
            _playingId, _page.Entry is { } folder ? folder with { Thumbnail = null, TrackDetails = null } : null);
    private MediaBrowseItem[] _rows = [];
    private CancellationTokenSource? _request;
    private string? _message;
    private bool _canBrowse, _canPlay, _speaker;
    private int _selected, _first;

    public LibraryForm(PlayerForm player, ClassicSkin skin, int zoom) : base(zoom, DefaultHeight)
    {
        _player = player;
        _restore = player.Settings.Playlist;
        _skin = skin;
        Text = "HassAmp Playlist";
        ShowInTaskbar = false;
        _queryFont = new Font("Tahoma", 10 * Zoom, GraphicsUnit.Pixel);
        _query = new TextBox
        {
            AccessibleName = "Search music library", BorderStyle = BorderStyle.None, Visible = false,
            Font = _queryFont, MaxLength = 256,
            Cursor = Cursors.IBeam, Bounds = Box(50, 20, 162, 13)
        };
        _query.TextChanged += (_, _) => Filter();
        Controls.Add(_query);
        ApplyAppearance(skin, zoom);
        _clock.Tick += (_, _) => Invalidate(_shade ? Box(_width - 65, 1, 33, RowHeight) : Box(_width - 87, _footer + 21, 34, 10));
        Shown += (_, _) => SyncPlayback();
    }

    public void ApplyAppearance(ClassicSkin skin, int zoom)
    {
        _skin = skin;
        _normal = skin.PlaylistColor("Normal", Color.Lime);
        _current = skin.PlaylistColor("Current", Color.White);
        _background = skin.PlaylistColor("NormalBG", Color.Black);
        _selection = skin.PlaylistColor("SelectedBG", Color.FromArgb(0, 0, 198));
        _query.BackColor = _background;
        _query.ForeColor = _normal;
        if (zoom != Zoom)
        {
            SetSize(zoom, _shade ? 14 : _footer + 38, _width);
            var old = _queryFont;
            _query.Font = _queryFont = new Font("Tahoma", 10 * zoom, GraphicsUnit.Pixel);
            old.Dispose();
            _query.Bounds = Box(50, 20, 162 + Extra, 13);
        }
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _request?.Cancel();
            _clock.Dispose();
            _surface.Dispose();
            _meter.Dispose();
            _font.Dispose();
            _queryFont.Dispose();
        }
        base.Dispose(disposing);
    }

    public void SyncPlayback()
    {
        var state = _player.Playback;
        _clock.Enabled = state?.State is "playing" or "paused" && state.Position.HasValue;
        _clock.Interval = state?.State == "paused" ? 250 : 1000;
        var browse = state?.Supports(MediaPlayerFeatures.BrowseMedia) == true;
        var play = state?.Supports(MediaPlayerFeatures.PlayMedia) == true;
        var speaker = state?.DeviceClass == "speaker";
        var changed = _canPlay != play || _speaker != speaker;
        _canPlay = play;
        _speaker = speaker;
        if (browse != _canBrowse)
        {
            _canBrowse = browse;
            if (browse && _page is null) Browse(_restore?.Folder);
        }
        if (changed) Filter();
        if (_page?.QueueId == null) FollowTrack();
        Invalidate();
    }

    private bool CanSearch => _page is { SearchUnavailable: false, QueueId: null } page &&
        (page.Entry?.IsMediaSource == true ? page.Folder.CanSearch == true
            : (page.Entry is null || page.Folder.CanSearch != false) &&
                _player.Playback?.Supports(MediaPlayerFeatures.SearchMedia) == true);

    private MediaBrowseItem? Selected => _rows.ElementAtOrDefault(_selected);

    private void Filter()
    {
        var query = _query.Text.Trim();
        var compare = CultureInfo.CurrentCulture.CompareInfo;
        var current = Selected;
        _rows = (_page?.Folder.Items ?? [])
            .Select(item => _speaker ? item.ForSpeaker() : item)
            .Where(item => (item.CanExpand || item.QueueItemId != null || _canPlay && item.CanPlay) &&
                compare.IndexOf(item.Title, query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)
            .ToArray();
        var kept = current is null ? -1 : Array.FindIndex(_rows, item =>
            item.QueueItemId == current.QueueItemId && item.ContentId == current.ContentId && item.ContentType == current.ContentType);
        if (kept < 0) _first = 0;
        SelectRow(Math.Max(0, kept));
    }

    private void ShowPage(Page page)
    {
        // Ctrl+F can open the search box before the first folder arrives.
        if (_page is not null || !_query.Visible)
        {
            _query.Visible = !_shade && page.Filter.Length > 0;
            _query.Text = page.Filter;
            ActiveControl = null;
        }
        _page = page;
        Filter();
        _first = Math.Min(page.First, LastScroll);
        SelectRow(page.Selection);
        FollowTrack(force: !_query.Visible && page.Query == null);
        if (_restore is not { } saved || saved.Queue != (page.QueueId != null)) return;
        _restore = null;
        if (_query.Visible || saved.Playing != _playingId) return;
        SelectRow(saved.Selection);
        ScrollTo(saved.First);
    }

    private void Visit(Page next, bool refresh)
    {
        if (refresh)
        {
            _page = next;
            Filter();
            return;
        }
        if (next.Entry is null && next.Query is null && next.QueueId is null) _history.Clear();
        else if (_page is { } page)
            _history.Push(page with { Selection = _selected, First = _first, Filter = _query.Text });
        ShowPage(next);
    }

    private void Back()
    {
        if (_request is not null) return;
        if (_query.Visible)
        {
            _query.Clear();
            _query.Hide();
            ScrollTo(_first);
            ActiveControl = null;
            Invalidate();
        }
        else if (_history.TryPop(out var page)) ShowPage(page);
        else if (_canBrowse) Browse(null);
    }

    private void Browse(MediaBrowseItem? entry, bool refresh = false)
    {
        if (_page != null) _restore = null;
        _ = RunAsync("Loading folder", "Cannot load folder. Press F5", async token =>
        {
            MediaBrowseFolder folder;
            try { folder = await _player.Client.BrowseMediaAsync(_player.EntityId, entry, token); }
            catch (Exception) when (!token.IsCancellationRequested && _restore?.Folder != null)
            {
                _restore = null;
                entry = null;
                folder = await _player.Client.BrowseMediaAsync(_player.EntityId, null, token);
            }
            token.ThrowIfCancellationRequested();
            Visit(new(entry, folder), refresh);
        });
    }

    public void FocusSearch()
    {
        if (_player.Playback?.Supports(MediaPlayerFeatures.BrowseMedia) == false)
        {
            _player.ShowStatus("No library for this player");
            return;
        }
        if (_shade) ToggleShade();
        Activate();
        _restore = null;
        _query.Show();
        _query.Focus();
        _query.SelectAll();
        Invalidate();
    }

    private void RefreshPage()
    {
        if (_page?.QueueId != null) OpenQueue(refresh: true);
        else if (_page?.Query is not null) Search(refresh: true);
        else Browse(_page?.Entry, refresh: true);
    }

    private void Search(bool refresh = false)
    {
        if (_page is not { } page) return;
        var query = refresh ? page.Query : _query.Text.Trim();
        if (string.IsNullOrEmpty(query)) return;
        if (!CanSearch)
        {
            ActiveControl = null;
            SelectRow(_selected);
            return;
        }
        _ = RunAsync("Searching", "Search failed", async token =>
        {
            try
            {
                var matches = await _player.Client.SearchMediaAsync(_player.EntityId, page.Entry, query, token);
                token.ThrowIfCancellationRequested();
                Visit(new(page.Entry, new($"Results for {query}", matches, 0, page.Folder.CanSearch), query), refresh);
            }
            catch (NotSupportedException)
            {
                token.ThrowIfCancellationRequested();
                page.SearchUnavailable = true;
                _player.ShowStatus("Filtering this folder only");
            }
        });
    }

    private void OpenSelection(bool play = false)
    {
        if (Selected is not { } item) return;
        SelectRow(_selected);
        if (item.CanExpand && !(play && item.CanPlay && _canPlay)) Browse(item);
        else if (item.CanPlay && _canPlay)
            _ = RunAsync("Starting playback", "Cannot play this item", async token =>
            {
                if (item.QueueItemId != null)
                {
                    if (_page?.QueueId == null || _page.QueueId != _player.Playback?.MusicAssistantQueueId) return;
                    await _player.Client.PlayQueueItemAsync(_page.QueueId, item.QueueItemId, token);
                    token.ThrowIfCancellationRequested();
                    _player.RefreshQueue(force: true);
                }
                else await _player.Client.PlayMediaAsync(_player.EntityId, item, token, _player.Playback);
                token.ThrowIfCancellationRequested();
                _player.RefreshPlayer();
            });
    }

    private async Task RunAsync(string progress, string failure, Func<CancellationToken, Task> action)
    {
        if (!_canBrowse || _request is not null) return;
        using var request = new CancellationTokenSource();
        _request = request;
        _query.ReadOnly = _page is not null;
        _message = progress;
        Invalidate();
        try
        {
            await action(request.Token);
            _message = null;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception)
        {
            if (request.IsCancellationRequested) return;
            _restore = null;
            _message = _page is null ? failure : null;
            _player.ShowStatus(failure);
        }
        finally
        {
            _request = null;
            if (!IsDisposed)
            {
                _query.ReadOnly = false;
                if (_queueChanged || _restore?.Queue == true && _page != null)
                {
                    _queueChanged = false;
                    QueueChanged();
                }
                Invalidate();
            }
        }
    }

    private void SelectRow(int index)
    {
        _selected = Math.Clamp(index, 0, Math.Max(0, _rows.Length - 1));
        ScrollTo(Math.Clamp(_first, _selected - VisibleRows + 1, _selected));
    }

    private void ScrollTo(int first)
    {
        _first = Math.Clamp(first, 0, LastScroll);
        Invalidate();
    }

    private void ShowOptions(Point at)
    {
        var menu = new ClassicMenu(Zoom);
        if (_canBrowse && Selected is { } item)
        {
            if (item.CanExpand) menu.Add("Open folder", () => OpenSelection());
            if (item.CanPlay && _canPlay) menu.Add("Play selection\tCtrl+Enter", () => OpenSelection(true));
            var index = Array.FindIndex(_rows, IsCurrent);
            if (index >= 0) menu.Add("Select playing track", () => SelectRow(index));
            menu.Items.Add(new ToolStripSeparator());
        }
        if (_player.ActiveQueue != null || _page?.QueueId != null)
            menu.Add(_page?.QueueId == null ? "Playing queue\tCtrl+Q" : "Return to library\tCtrl+Q", ToggleQueue);
        _player.AddAutoplayOption(menu);
        menu.Add("Reset window size", ResetSize);
        menu.Add("Music library", () => Browse(null), enabled: _canBrowse);
        menu.Add("Choose player...", () => _player.RunAction("Choose"));
        menu.Add("Back\tBackspace", Back, enabled: _history.Count > 0 || _page?.Entry != null || _query.Visible);
        menu.Add("Find...\tCtrl+F", FocusSearch, enabled: _canBrowse);
        menu.Add(_page?.Query == null ? "Refresh folder\tF5" : "Refresh results\tF5", RefreshPage, enabled: _canBrowse);
        menu.Show(this, at);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.Q: ToggleQueue(); break;
            case Keys.Control | Keys.F: FocusSearch(); break;
            case Keys.Control | Keys.W: ToggleShade(); break;
            case Keys.F5: RefreshPage(); break;
            case Keys.Escape when !_query.Visible && _history.Count == 0 && _page?.Entry == null: Close(); break;
            case Keys.Escape:
            case Keys.Back when !_query.Focused: Back(); break;
            case Keys.Enter when _query.Visible && msg.HWnd == _query.Handle: Search(); break;
            case Keys.Enter: OpenSelection(); break;
            case Keys.Control | Keys.Enter: OpenSelection(true); break;
            case Keys.Home when !_query.Focused: SelectRow(0); break;
            case Keys.End when !_query.Focused: SelectRow(_rows.Length - 1); break;
            case Keys.PageDown: SelectRow(_selected + VisibleRows); break;
            case Keys.PageUp: SelectRow(_selected - VisibleRows); break;
            case Keys.Up: SelectRow(_selected - 1); ActiveControl = null; break;
            case Keys.Down: SelectRow(_selected + (_query.Focused ? 0 : 1)); ActiveControl = null; break;
            default: return (!_query.Focused && _player.HandleShortcut(keyData)) || base.ProcessCmdKey(ref msg, keyData);
        }
        return true;
    }
}
