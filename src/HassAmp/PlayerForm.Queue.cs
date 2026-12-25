using HassAmp.Classic;
using HassAmp.HomeAssistant;

namespace HassAmp;

internal sealed partial class PlayerForm
{
    public QueueInfo? ActiveQueue { get; private set; }
    private long _nextQueueCheck;
    private int _queueRequest;

    // Format details are optional. A slow Music Assistant connection must not
    // hold up the Home Assistant transport or the player clock.
    public async void RefreshQueue(bool force = false)
    {
        var state = Playback;
        if (state?.State is not ("playing" or "paused") ||
            string.IsNullOrWhiteSpace(state.MusicAssistantQueueId))
        {
            ActiveQueue = null;
            _nextQueueCheck = 0;
            _queueRequest++;
            return;
        }
        if (ActiveQueue?.Id != state.MusicAssistantQueueId || ActiveQueue?.ContentId != state.ContentId)
        {
            if (ActiveQueue != null) _nextQueueCheck = 0;
            ActiveQueue = null;
        }
        if (!force && Environment.TickCount64 < _nextQueueCheck) return;
        var request = ++_queueRequest;
        _nextQueueCheck = Environment.TickCount64 + 12_000;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_connection.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            // The HA event can arrive just before Music Assistant publishes its new stream details.
            QueueInfo? info = null;
            for (var attempt = 0; attempt < 4; attempt++)
            {
                if (attempt > 0) await Task.Delay(120 * attempt, timeout.Token);
                if (request != _queueRequest) return;
                info = await Client.GetQueueInfoAsync(state.MusicAssistantQueueId, timeout.Token);
                if (request != _queueRequest || timeout.IsCancellationRequested) return;
                if (info != null && info.ContentId == Playback?.ContentId && info.SampleRate > 0) break;
            }
            if (info == null || info.ContentId != Playback?.ContentId)
            {
                _nextQueueCheck = 0;
                return;
            }
            var changed = ActiveQueue?.ItemId != info.ItemId || ActiveQueue?.Count != info.Count ||
                ActiveQueue?.Number != info.Number;
            ActiveQueue = info;
            UpdateVisualizer();
            if (changed) _library?.QueueChanged();
            if (_pointed == "Format") Hint(FormatHint());
            if (Playback != null) SetTitle(TrackTitle(Playback));
            _library?.Invalidate();
            Invalidate();
        }
        catch (Exception) { /* The HA player still works without the Music Assistant app. */ }
    }

    public void AddAutoplayOption(ClassicMenu menu)
    {
        if (ActiveQueue is not { Autoplay: bool enabled } queue) return;
        menu.Add("Autoplay recommendations", () => ChangeAutoplay(queue.Id, !enabled),
            enabled, enabled || Playback?.Repeat is not ("one" or "all"));
    }

    private async void ChangeAutoplay(string queueId, bool enabled)
    {
        if (Playback?.MusicAssistantQueueId != queueId) return;
        var ct = _connection.Token;
        try
        {
            await Client.SetAutoplayAsync(queueId, enabled, ct);
            if (ct.IsCancellationRequested || Playback?.MusicAssistantQueueId != queueId) return;
            RefreshQueue(force: true);
            ShowStatus(enabled ? "Autoplay on" : "Autoplay off");
        }
        catch (Exception)
        {
            if (!ct.IsCancellationRequested) ShowStatus("Cannot change Autoplay");
        }
    }

    private string FormatHint()
    {
        var parts = new List<string>();
        if (ActiveQueue?.Codec is { Length: > 0 } codec && codec != "?") parts.Add(codec);
        if (ActiveQueue?.BitRate is > 0) parts.Add($"{ActiveQueue.BitRate} kbps");
        else if (ActiveQueue?.VariableBitRate == true) parts.Add("Variable bitrate");
        if (ActiveQueue?.SampleRate is > 0) parts.Add($"{ActiveQueue.SampleRate / 1000d:0.###} kHz");
        if (ActiveQueue?.Channels is > 0) parts.Add(ActiveQueue.Channels == 1 ? "Mono" :
            ActiveQueue.Channels == 2 ? "Stereo" : $"{ActiveQueue.Channels} channels");
        return parts.Count == 0 ? "Audio format unavailable" : string.Join(", ", parts);
    }
}
