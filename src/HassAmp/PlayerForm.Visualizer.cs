using HassAmp.Classic;
using HassAmp.HomeAssistant;

namespace HassAmp;

internal sealed partial class PlayerForm
{
    private RadioSpectrum? _radio;
    private Task _radioClosed = Task.CompletedTask;
    private long _radioAfter;

    private bool UseSendspin => _profile.SendspinBars && _profile.Visualization == 0 &&
        Playback?.IsLiveRadio == true && _waveform != null;

    private void ReadVisualizerFrame()
    {
        // A stray MilkDrop frame must not repeatedly detach and rejoin the display.
        if (_radio?.Read() is { } spectrum)
        {
            _analyzer.UpdateSpectrum(spectrum);
            return;
        }
        var samples = _waveform?.Read();
        if (samples != null) _radioAfter = Environment.TickCount64 + 1200;
        else if (UseSendspin && _radioClosed.IsCompleted && Environment.TickCount64 >= _radioAfter)
            _radio ??= new RadioSpectrum(Client, _waveform!.QueueId);
        _analyzer.Update(samples);
    }

    private void StopRadio()
    {
        if (_radio != null)
        {
            _radioClosed = _radio.Completion;
            _radio.Dispose();
            _radio = null;
        }
        _radioAfter = Environment.TickCount64 + 1200;
    }

    private void DisconnectRadio()
    {
        StopRadio();
        // Give the display time to leave before disposing the shared Home Assistant client.
        _radioClosed.Wait(TimeSpan.FromMilliseconds(1500));
    }

    private void ConfigureVisualizer() =>
        _analyzer.Configure(_profile.ThinBands, _profile.ShowPeaks, _profile.AnalyzerSpeed, _profile.PeakSpeed);

    private void ShowVisualizerMenu(Point location)
    {
        var menu = new ClassicMenu(Zoom);
        menu.Add("Spectrum analyzer", () => Save(_profile with { Visualization = 0 }), _profile.Visualization == 0);
        menu.Add("Oscilloscope", () => Save(_profile with { Visualization = 1 }), _profile.Visualization == 1);
        menu.Add("Off", () => Save(_profile with { Visualization = 2 }), _profile.Visualization == 2);
        menu.Items.Add(new ToolStripSeparator());
        menu.Add("Thick bands", () => Save(_profile with { ThinBands = false }), !_profile.ThinBands);
        menu.Add("Thin bands", () => Save(_profile with { ThinBands = true }), _profile.ThinBands);
        menu.Add("Show peaks", () => Save(_profile with { ShowPeaks = !_profile.ShowPeaks }), _profile.ShowPeaks);
        string[] speeds = ["Slowest", "Slow", "Medium", "Fast", "Fastest"];
        menu.AddChoices("Analyzer falloff", speeds, _profile.AnalyzerSpeed, speed => Save(_profile with { AnalyzerSpeed = speed }));
        menu.AddChoices("Peak falloff", speeds, _profile.PeakSpeed, speed => Save(_profile with { PeakSpeed = speed }));
        menu.Show(this, location);
    }
}
