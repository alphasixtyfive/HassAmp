using HassAmp.HomeAssistant;

namespace HassAmp;

internal sealed partial class PlayerForm
{
    private double? _queuedVolume;
    private bool _sendingVolume;

    public void RunAction(string action)
    {
        switch (action)
        {
            case "Close": Close(); break;
            case "Minimize": WindowState = FormWindowState.Minimized; break;
            case "Shade":
                _shade = !_shade;
                SetSize(Zoom, _shade ? 14 : 116);
                Region = _skin.CreateRegion(Zoom, _shade);
                FitWindows();
                break;
            case "Menu": ShowMenu(new Point(6 * Zoom, 13 * Zoom)); break;
            case "About": ShowAbout(); break;
            case "Settings": Preferences(false); break;
            case "Queue": ToggleQueue(); break;
            case "Skins": Preferences(false, true); break;
            case "Title":
            case "Choose": Preferences(true); break;
            case "Options":
                if (_audio != null) _audio.Close();
                else OpenAudio();
                break;
            case "Library":
                if (_library != null) _library.Close();
                else OpenLibrary();
                break;
            case "Jump": JumpToTrack(); break;
            case "Browse": OpenLibrary(); break;
            case "Search": OpenLibrary(); _library?.FocusSearch(); break;
            case "Top": Save(_profile with { AlwaysOnTop = !TopMost }); break;
            case "Double": ChangeZoom(Zoom == 2 ? 1 : 2); break;
            case "Time": Save(_profile with { Remaining = !_profile.Remaining }); break;
            case "Visual": Save(_profile with { Visualization = (_profile.Visualization + 1) % 3 }); break;
            case "Play" when Playback?.State is "off" or "standby": RunAction("Power"); break;
            case "Play": Send(MediaPlayerFeatures.Play, new(MediaPlayerAction.Play)); break;
            case "Pause" when Playback?.State == "paused": RunAction("Play"); break;
            case "Pause": Send(MediaPlayerFeatures.Pause, new(MediaPlayerAction.Pause)); break;
            case "Stop": Send(MediaPlayerFeatures.Stop, new(MediaPlayerAction.Stop)); break;
            case "Previous": Send(MediaPlayerFeatures.PreviousTrack, new(MediaPlayerAction.Previous)); break;
            case "Next": Send(MediaPlayerFeatures.NextTrack, new(MediaPlayerAction.Next)); break;
            case "Power":
                if (Playback?.State is "off" or "standby") Send(MediaPlayerFeatures.TurnOn, new(MediaPlayerAction.TurnOn));
                else Send(MediaPlayerFeatures.TurnOff, new(MediaPlayerAction.TurnOff));
                break;
            case "Mute": Send(MediaPlayerFeatures.VolumeMute, new(MediaPlayerAction.Mute, Enabled: Playback?.IsMuted != true)); break;
            case "Shuffle": Send(MediaPlayerFeatures.ShuffleSet, new(MediaPlayerAction.Shuffle, Enabled: Playback?.Shuffle != true)); break;
            case "Repeat":
                var repeat = Playback?.Repeat switch { "all" => "one", "one" => "off", _ => "all" };
                Send(MediaPlayerFeatures.RepeatSet, new(MediaPlayerAction.Repeat, Text: repeat));
                break;
        }
    }

    public void Send(MediaPlayerFeatures feature, MediaPlayerCommand command)
    {
        if (Playback?.Supports(feature) != true)
        {
            ShowStatus("Not available on this player");
            return;
        }
        if (!Playback.CanUseQueueControls && feature is MediaPlayerFeatures.NextTrack or MediaPlayerFeatures.PreviousTrack
            or MediaPlayerFeatures.RepeatSet or MediaPlayerFeatures.ShuffleSet)
        {
            ShowStatus("No queue for live radio");
            return;
        }
        if (command.Action == MediaPlayerAction.Repeat) ShowStatus("Repeat " + command.Text);
        _ = SendAsync(command, _connection.Token);
    }

    private async Task SendAsync(MediaPlayerCommand command, CancellationToken ct)
    {
        try
        {
            await Client.InvokeMediaPlayerAsync(EntityId, command, ct);
            if (!ct.IsCancellationRequested && !_queuedVolume.HasValue) RefreshPlayer();
        }
        catch (Exception)
        {
            if (!ct.IsCancellationRequested) ShowStatus("Command failed");
        }
    }

    public void StepVolume(int step)
    {
        if (Playback?.Supports(MediaPlayerFeatures.VolumeSet) == true && Playback.Volume.HasValue)
            SetVolume(Math.Clamp((_queuedVolume ?? _volume ?? Playback.Volume.Value) + step * 0.05, 0, 1));
        else Send(MediaPlayerFeatures.VolumeStep, new(step > 0 ? MediaPlayerAction.VolumeUp : MediaPlayerAction.VolumeDown));
    }

    // Keep just the latest thumb position while a volume request is in flight.
    public async void SetVolume(double volume)
    {
        if (Playback?.Supports(MediaPlayerFeatures.VolumeSet) != true)
        {
            ShowStatus("Volume control unavailable");
            return;
        }
        _queuedVolume = volume;
        _volume = volume;
        _audio?.Invalidate();
        Invalidate();
        if (_sendingVolume) return;
        var ct = _connection.Token;
        _sendingVolume = true;
        while (_queuedVolume is double next && !ct.IsCancellationRequested)
        {
            _queuedVolume = null;
            await Task.WhenAll(SendAsync(new(MediaPlayerAction.SetVolume, next), ct), Task.Delay(100));
        }
        if (ct.IsCancellationRequested) return;
        _sendingVolume = false;
        if (_pressed != "Volume") _volume = null;
        _audio?.Invalidate();
        Invalidate();
    }
}
