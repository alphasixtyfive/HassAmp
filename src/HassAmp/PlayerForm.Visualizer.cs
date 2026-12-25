using HassAmp.Classic;

namespace HassAmp;

internal sealed partial class PlayerForm
{
    private RadioWaveform? _radio;
    private Uri? _station;
    private long _radioAfter;

    private byte[]? ReadVisualizerFrame()
    {
        var samples = _waveform?.Read();
        if (_station == null) return samples;
        if (samples != null)
        {
            StopRadio();
            return samples;
        }
        // Short gaps between Music Assistant frames should never open another stream.
        if (Environment.TickCount64 < _radioAfter) return null;
        _radio ??= new RadioWaveform(_station);
        return _radio.Read();
    }

    private void StopRadio()
    {
        _radio?.Dispose();
        _radio = null;
        _radioAfter = Environment.TickCount64 + 2000;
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
