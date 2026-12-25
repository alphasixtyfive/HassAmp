using HassAmp.Classic;

namespace HassAmp;

internal sealed partial class PlayerForm
{
    private NotifyIcon? _tray;
    private bool _jumping;

    private void UpdateTray()
    {
        if (!_profile.TrayIcon)
        {
            _tray?.Dispose();
            _tray = null;
            return;
        }
        if (_tray == null)
        {
            _tray = new NotifyIcon { Icon = Icon, Visible = true };
            _tray.DoubleClick += (_, _) => RestorePlayer();
            _tray.MouseUp += (_, e) =>
            {
                if (!Enabled || e.Button != MouseButtons.Right) return;
                var menu = new ClassicMenu(Zoom);
                menu.Add("HassAmp", RestorePlayer);
                menu.Items.Add(new ToolStripSeparator());
                foreach (var action in new[] { "Previous", "Play", "Pause", "Stop", "Next" })
                    menu.Add(action, () => RunAction(action));
                menu.Add("Mute", () => RunAction("Mute"), Playback?.IsMuted == true);
                menu.Items.Add(new ToolStripSeparator());
                menu.Add("Exit", Close);
                menu.Show(Cursor.Position);
            };
        }
        _tray.Text = _title[..Math.Min(_title.Length, 63)];
    }

    private void RestorePlayer()
    {
        WindowState = FormWindowState.Normal;
        Activate();
    }

    public async void JumpToTrack()
    {
        if (_jumping) return;
        var queue = ActiveQueue;
        var ct = _connection.Token;
        _jumping = true;
        try
        {
            var songs = queue == null ? _library?.PlayableItems : await Client.GetQueueItemsAsync(queue, ct);
            if (ct.IsCancellationRequested) return;
            if (songs is not { Count: > 0 }) { ShowStatus("No tracks to jump to"); return; }
            using var dialog = new JumpForm(songs, queue?.ItemId);
            if (dialog.ShowDialog(this) != DialogResult.OK || dialog.SelectedTrack is not { } item ||
                ct.IsCancellationRequested) return;
            if (queue == null) await Client.PlayMediaAsync(EntityId, item, ct, Playback);
            else if (ActiveQueue?.Id == queue.Id && item.QueueItemId != null)
                await Client.PlayQueueItemAsync(queue.Id, item.QueueItemId, ct);
            else { ShowStatus("Queue changed"); return; }
            if (ct.IsCancellationRequested) return;
            RefreshQueue(force: true);
            RefreshPlayer();
        }
        catch (Exception)
        {
            if (!ct.IsCancellationRequested) ShowStatus("Cannot jump to track");
        }
        finally { _jumping = false; }
    }
}
