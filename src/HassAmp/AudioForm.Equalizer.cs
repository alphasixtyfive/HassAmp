using HassAmp.Classic;
using HassAmp.HomeAssistant;

namespace HassAmp;

internal sealed partial class AudioForm
{
    private static readonly SliderTrack GainSlider = new(38, 52, 11);
    private static readonly (string Name, double[] Bands)[] Presets =
    [
        ("Flat", new double[10]),
        ("Rock", [4, 3, 1, -1, -2, -1, 1, 3, 4, 4]),
        ("Pop", [-1, 1, 3, 4, 3, 1, 0, 0, 1, 2]),
        ("Voice", [-5, -3, -1, 2, 4, 4, 2, 0, -2, -4]),
        ("Dance", [6, 4, 1, 0, 0, -3, -4, -4, 0, 0]),
        ("Techno", [5, 4, 0, -4, -3, 0, 5, 6, 6, 5]),
        ("Classical", [0, 0, 0, 0, 0, 0, -4, -4, -4, -5]),
        ("Full Bass", [6, 6, 6, 3, 0, -3, -5, -6, -6, -6])
    ];

    private string? _equalizerPlayer;
    private CancellationTokenSource? _equalizerRequests;
    private EqualizerSettings? _equalizer, _preview;
    private bool _soundControls, _saving, _auto;
    private int _band, _lastGainY;
    private int? _gainGrab;
    private bool Graphic => _equalizer != null && !_soundControls;

    public async void SyncPlayback()
    {
        if (IsDisposed || Disposing) return;
        Invalidate();
        var id = _player.Playback?.MusicAssistantQueueId;
        if (_equalizerPlayer == id) return;
        StopEqualizer();
        ApplyWindowShape();
        _equalizerPlayer = id;
        if (string.IsNullOrEmpty(id)) return;

        _equalizerRequests = new();
        var token = _equalizerRequests.Token;
        try
        {
            var settings = await _player.Client.GetEqualizerAsync(id, token);
            if (token.IsCancellationRequested || settings?.Bands.Length != EqualizerSettings.Frequencies.Length) return;
            _equalizer = settings;
            ApplyWindowShape();
            _pressed = _hover = null;
            Invalidate();
        }
        catch (Exception) { /* The speaker controls remain available without Music Assistant DSP. */ }
    }

    private void StopEqualizer()
    {
        _equalizerRequests?.Cancel();
        _equalizerRequests?.Dispose();
        _equalizerRequests = null;
        _equalizer = _preview = null;
        _saving = _auto = _soundControls = false;
        _pressed = _hover = null;
    }

    private void ShowAudioMenu(Point at)
    {
        var menu = new ClassicMenu(Zoom);
        menu.Add("Graphic equalizer", () => SwitchView(false), Graphic, _equalizer != null);
        menu.Add("Sound controls", () => SwitchView(true), !Graphic);
        menu.Items.Add(new ToolStripSeparator());
        menu.Add("Choose player...", () => _player.RunAction("Choose"));
        menu.Show(this, at);

        void SwitchView(bool controls)
        {
            _soundControls = controls;
            if (_shade) ToggleShade();
            else ApplyWindowShape();
            Invalidate();
        }
    }

    private void ShowPresets(EqualizerSettings settings)
    {
        var menu = new ClassicMenu(Zoom);
        foreach (var (name, bands) in Presets)
        {
            var preset = settings with { Bands = bands.ToArray(), Preamp = Headroom(bands) };
            menu.Add(name, () =>
            {
                if (_equalizer == settings) SaveEqualizer(preset, _auto);
            }, settings.Preamp == preset.Preamp && settings.Bands.SequenceEqual(bands));
        }
        menu.Show(this, new Point(261 * Zoom, 30 * Zoom), ToolStripDropDownDirection.BelowLeft);
    }

    // AUTO reserves as much headroom as the largest positive boost.
    private static double Headroom(double[] bands) => -Math.Max(0, bands.Max());

    private async void SaveEqualizer(EqualizerSettings next, bool auto)
    {
        if (_saving || _equalizer is not { } previous || _equalizerPlayer == null || _equalizerRequests == null) return;
        var wasAuto = _auto;
        _auto = auto;
        Invalidate();
        if (previous.Enabled == next.Enabled && previous.Preamp == next.Preamp && previous.Bands.SequenceEqual(next.Bands))
            return;

        var token = _equalizerRequests.Token;
        _saving = true;
        _equalizer = next;
        try
        {
            var saved = await _player.Client.SetEqualizerAsync(_equalizerPlayer, previous, next, token);
            if (!token.IsCancellationRequested) _equalizer = saved;
        }
        catch (Exception)
        {
            if (token.IsCancellationRequested) return;
            _equalizer = previous;
            _auto = wasAuto;
            _player.ShowStatus("Equalizer change failed");
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                _saving = false;
                Invalidate();
            }
        }
    }

    // Band -1 is the preamp. The ten frequency controls are 18 pixels apart.
    private static int? BandAt(Point p)
    {
        if (p.Y is < 38 or > 101) return null;
        if (p.X is >= 21 and < 35) return -1;
        if (p.X is < 78 or >= 254 || (p.X - 78) % 18 >= 14) return null;
        return (p.X - 78) / 18;
    }

    private static double Gain(EqualizerSettings settings, int band) =>
        band < 0 ? settings.Preamp : settings.Bands[band];

    private static string GainLabel(int band, double gain)
    {
        var name = band < 0 ? "Preamp" : $"{EqualizerSettings.Frequencies[band]} Hz";
        return $"{name}: {gain:+0.#;-0.#;0} dB";
    }

    private static double SliderPosition(double gain) => Math.Clamp((12 - gain) / 24, 0, 1);

    private void DragGain(Point p, bool grabbing = false)
    {
        if (_equalizer is not { } settings || (!grabbing && _lastGainY == p.Y)) return;
        _lastGainY = p.Y;
        if (grabbing)
        {
            if (BandAt(p) is not int band) return;
            _band = band;
            var gain = Gain(settings, band);
            _gainGrab = GainSlider.GrabOffset(p.Y, SliderPosition(gain));
            _player.ShowStatus(GainLabel(band, gain));
            if (_gainGrab.HasValue) return;
        }
        var value = Math.Round(12 - 24 * GainSlider.ValueAt(p.Y, _gainGrab));
        if (Gain(_preview ?? settings, _band) == value) return;
        if (_band < 0) _preview = settings with { Preamp = value };
        else
        {
            var bands = settings.Bands.ToArray();
            bands[_band] = value;
            _preview = settings with { Bands = bands, Preamp = _auto ? Headroom(bands) : settings.Preamp };
        }
        _player.ShowStatus(GainLabel(_band, value));
        Invalidate();
    }

    private void DrawEqualizer(EqualizerSettings settings, string? down)
    {
        var frame = _surface.Pixels;
        _skin.Draw(frame, "eqmain", 14, 18, 26, 12, 10 + (settings.Enabled ? 59 : 0) + (down == "On" ? 118 : 0), 119);
        _skin.Draw(frame, "eqmain", 40, 18, 32, 12, 36 + (_auto ? 59 : 0) + (down == "Auto" ? 118 : 0), 119);
        _skin.Draw(frame, "eqmain", 217, 18, 44, 12, 224, down == "EqualizerPresets" ? 176 : 164);

        for (var band = -1; band < settings.Bands.Length; band++)
        {
            var x = band < 0 ? 21 : 78 + 18 * band;
            var position = SliderPosition(Gain(settings, band));
            var index = (int)Math.Round((1 - position) * 27);
            _skin.Draw(frame, "eqmain", x, 38, 14, 63, 13 + 15 * (index % 14), 164 + 65 * (index / 14));
            var pressed = _pressed == "Gain" && _band == band;
            _skin.Draw(frame, "eqmain", x + 1, GainSlider.ThumbAt(position), 11, 11, 0, pressed ? 176 : 164);
        }

        // The grid, preamp line and vertical color ramp all come from EQMAIN.BMP.
        _skin.Draw(frame, "eqmain", 86, 17, 113, 19, 0, 294);
        _skin.Draw(frame, "eqmain", 86, 17 + Row(settings.Preamp), 113, 1, 0, 314);
        var last = Row(settings.Bands[0]);
        for (var x = 0; x < 113; x++)
        {
            var position = Math.Clamp((x - 2) / 12d, 0, 9);
            var band = Math.Min(8, (int)position);
            var t = position - band;
            t = t * t * (3 - 2 * t);
            var y = Row(settings.Bands[band] * (1 - t) + settings.Bands[band + 1] * t);
            var start = last + Math.Sign(y - last);
            var top = Math.Min(start, y);
            _skin.Draw(frame, "eqmain", 86 + x, 17 + top, 1, Math.Abs(y - start) + 1, 115, 294 + top);
            last = y;
        }

        static int Row(double gain) => (int)Math.Round(SliderPosition(gain) * 18);
    }
}
