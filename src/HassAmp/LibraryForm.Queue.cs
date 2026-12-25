using HassAmp.Classic;
using HassAmp.HomeAssistant;

namespace HassAmp;

internal sealed partial class LibraryForm
{
    private bool IsCurrent(MediaBrowseItem item) => item.QueueItemId is { } id
        ? id == _player.ActiveQueue?.ItemId
        : item.ContentId != null && item.ContentId == _player.Playback?.ContentId;

    private string? _playingId;
    private bool _queueChanged;

    private void FollowTrack(bool force = false)
    {
        var queue = _page?.QueueId != null;
        var playing = queue ? _player.ActiveQueue?.ItemId : _player.Playback?.ContentId;
        if (playing == null || (!force && playing == _playingId)) return;

        // Follow playback unless the user is filtering or has picked another row.
        var selection = queue ? Selected?.QueueItemId : Selected?.ContentId;
        var follow = force || (selection == _playingId && !_query.Visible);
        _playingId = playing;
        if (!follow) return;
        var index = Array.FindIndex(_rows, IsCurrent);
        if (index >= 0) SelectRow(index);
    }

    public void QueueChanged()
    {
        if (_page?.QueueId == null || _player.ActiveQueue is not { } queue) return;
        if (_request != null) { _queueChanged = true; return; }

        // Advancing in an unchanged queue only needs a new highlight and scroll position.
        var songs = _page.Folder.Items;
        if (_page.QueueId == queue.Id && songs.Count == queue.Count && queue.Number is > 0 &&
            queue.Number <= songs.Count && songs[queue.Number.Value - 1].QueueItemId == queue.ItemId)
            FollowTrack();
        else OpenQueue(refresh: true);
    }

    private void ToggleQueue()
    {
        if (_page?.QueueId == null) OpenQueue();
        else
        {
            if (_query.Visible) Back();
            Back();
        }
    }

    private void OpenQueue(bool refresh = false, string? remove = null)
    {
        if (_player.ActiveQueue is not { } queue)
        {
            _player.ShowStatus("No active queue");
            return;
        }
        _ = RunAsync("Loading queue", "Cannot update queue", async token =>
        {
            if (remove != null)
            {
                if (_page?.QueueId != queue.Id || queue.Id != _player.Playback?.MusicAssistantQueueId) return;
                await _player.Client.RemoveQueueItemAsync(queue.Id, remove, token);
            }
            var songs = await _player.Client.GetQueueItemsAsync(queue, token);
            token.ThrowIfCancellationRequested();
            if (_player.Playback?.MusicAssistantQueueId != queue.Id) return;
            var next = new Page(null, new("Playing queue", songs, 0)) { QueueId = queue.Id };
            var following = Selected?.QueueItemId == _playingId && !_query.Visible;
            Visit(next, refresh);
            if (refresh) FollowTrack(force: following && queue.ItemId != _playingId);
            if (remove != null) _player.RefreshQueue(force: true);
        });
    }

    private void AddMenu()
    {
        var menu = new ClassicMenu(Zoom);
        if (_page?.QueueId == null && Selected is { CanPlay: true } item &&
            _player.Playback?.Supports(MediaPlayerFeatures.MediaEnqueue) == true)
        {
            menu.Add("Add to queue", () => Enqueue(item, false));
            menu.Add("Play next", () => Enqueue(item, true));
            menu.Items.Add(new ToolStripSeparator());
        }
        menu.Add("Find music...\tCtrl+F", FocusSearch, enabled: _canBrowse);
        menu.Add("Music library", () => Browse(null), enabled: _canBrowse);
        ShowFooterMenu(menu, 0);
    }

    private void Enqueue(MediaBrowseItem item, bool next) =>
        _ = RunAsync("Adding to queue", "Cannot add to queue", async token =>
        {
            await _player.Client.EnqueueAsync(_player.EntityId, item, next, token);
            token.ThrowIfCancellationRequested();
            _player.RefreshQueue(force: true);
            _player.ShowStatus(next ? "Playing next" : "Added to queue");
        });

    private void RemoveMenu()
    {
        var menu = new ClassicMenu(Zoom);
        if (_page?.QueueId != null && Selected is { QueueItemId: { } id } selected)
            menu.Add("Remove from queue", () => OpenQueue(refresh: true, remove: id), enabled: !IsCurrent(selected));
        else if (_player.ActiveQueue != null)
            menu.Add("View queue...\tCtrl+Q", ToggleQueue);
        menu.Add("Clear search", Back, enabled: _query.Visible);
        menu.Add("Back\tBackspace", Back, enabled: _history.Count > 0 && !_query.Visible);
        ShowFooterMenu(menu, 1);
    }

    private void SelectMenu()
    {
        var menu = new ClassicMenu(Zoom);
        var playing = Array.FindIndex(_rows, IsCurrent);
        menu.Add("Select playing track", () => SelectRow(playing), enabled: playing >= 0);
        if (Selected?.CanExpand == true) menu.Add("Open folder\tEnter", () => OpenSelection());
        menu.Add("Play selection\tCtrl+Enter", () => OpenSelection(true), enabled: Selected?.CanPlay == true && _canPlay);
        ShowFooterMenu(menu, 2);
    }

    private void ShowFooterMenu(ClassicMenu menu, int index) =>
        menu.Show(this, new Point(ButtonX(index) * Zoom, (_footer + 8) * Zoom), ToolStripDropDownDirection.AboveRight);
}
