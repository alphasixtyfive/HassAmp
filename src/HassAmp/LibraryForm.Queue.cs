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
        if (_player.ActiveQueue is not { } queue || _page == null) return;
        if (_page.QueueId == null)
        {
            if (_restore?.Queue == true && _request == null && !_query.Visible) OpenQueue();
            return;
        }
        if (_request != null) { _queueChanged = true; return; }

        // Advancing in an unchanged queue only needs a new highlight and scroll position.
        var songs = _page.Folder.Items;
        if (_page.QueueId == queue.Id && songs.Count == queue.Count && queue.Number is > 0 &&
            queue.Number <= songs.Count && songs[queue.Number.Value - 1].QueueItemId == queue.ItemId)
            FollowTrack();
        else OpenQueue(refresh: true);
    }

    public bool ShowingQueue => _page?.QueueId != null;

    public void ToggleQueue()
    {
        if (_shade) ToggleShade();
        if (_page == null && _player.ActiveQueue != null)
        {
            // Let the library finish loading so Back has somewhere to go.
            if (_restore?.Queue != true) _restore = new(true, 0, 0, null);
            return;
        }
        if (!ShowingQueue) OpenQueue();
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
        if (_page?.QueueId == null && Selected is { CanPlay: true } item &&
            _player.Playback?.Supports(MediaPlayerFeatures.MediaEnqueue) == true)
        {
            ShowFooterMenu(0,
                new("ADD SEL", "Add selection to queue", () => Enqueue(item, false)),
                new("PLAY NEXT", "Play next", () => Enqueue(item, true)),
                FindAction());
        }
        else ShowFooterMenu(0, FindAction(), HomeAction(), PlayerAction());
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
        var remove = QueueAction();
        if (_page?.QueueId is { } queue)
        {
            var id = Selected?.QueueItemId;
            remove = new("REM SEL", "Remove selection from queue",
                id != null && _player.ActiveQueue?.Id == queue && _player.ActiveQueue.ItemId != id ? Remove : null);

            void Remove()
            {
                // The playing item or queue can change while this strip is open.
                if (_player.ActiveQueue?.Id != queue || _player.ActiveQueue.ItemId == id ||
                    Selected?.QueueItemId != id) return;
                OpenQueue(refresh: true, remove: id);
            }
        }
        ShowFooterMenu(1, remove,
            new("CLR FIND", "Clear search", _query.Visible ? Back : null),
            new("BACK", "Go back", (_history.Count > 0 || _page?.Entry != null) && !_query.Visible ? Back : null),
            HomeAction());
    }

    private void SelectMenu()
    {
        ShowFooterMenu(2,
            new("SEL NOW", "Select playing track", Array.Exists(_rows, IsCurrent) ? () => FollowTrack(force: true) : null),
            new("PLAY SEL", "Play selection", Selected?.CanPlay == true && _canPlay ? () => OpenSelection(true) : null),
            Selected?.CanExpand == true ? new("OPEN DIR", "Open folder", () => OpenSelection()) : FindAction());
    }

    private void MiscMenu() => ShowFooterMenu(3,
        new("MISC OPTS", "Preferences", () => _player.RunAction("Settings")),
        PlayerAction(),
        new("JUMP TO", "Jump to track", _player.ActiveQueue != null || PlayableItems.Count > 0 ? _player.JumpToTrack : null));

    private void ListMenu() => ShowFooterMenu(4,
        new("LOAD LIST", "Refresh list", _canBrowse ? RefreshPage : null),
        QueueAction(), HomeAction());

    private PlaylistMenu.Item FindAction() => new("FIND", "Find music", _canBrowse ? FocusSearch : null);
    private PlaylistMenu.Item HomeAction() => new("HOME", "Music library", _canBrowse ? () => Browse(null) : null);
    private PlaylistMenu.Item PlayerAction() => new("PICK ROOM", "Choose player", () => _player.RunAction("Choose"));
    private PlaylistMenu.Item QueueAction() => _page?.QueueId != null
        ? new("BACK LIB", "Return to library", ToggleQueue)
        : new("VIEW Q", "View playing queue", _player.ActiveQueue != null ? ToggleQueue : null);

    private void ShowFooterMenu(int column, params PlaylistMenu.Item[] items)
    {
        Hint(null);
        var menu = new PlaylistMenu(_skin, Zoom, column, items);
        menu.Open(this, ButtonX(column), _footer + 8);
    }
}
