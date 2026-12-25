using HassAmp.Classic;
using HassAmp.HomeAssistant;

namespace HassAmp;

internal sealed partial class AudioForm : ClassicWindow
{
    private const int Gold = 0xd4a80c;
    private const int White = 0xd4d4d9;
    private static readonly SliderTrack VolumeSlider = new(38, 53, 11);
    private static readonly SliderTrack ShadeSlider = new(62, 92, 3);
    private static readonly Rectangle PlayerField = new(81, 17, 127, 14);
    private static readonly Rectangle InputField = new(81, 50, 179, 16);
    private static readonly Rectangle ModeField = new(81, 82, 179, 16);
    private readonly PlayerForm _player;
    private ClassicSkin _skin;
    private readonly PixelSurface _surface = new(116);
    private readonly Font _fieldFont;
    private bool _shade;
    private int? _volumeGrab;
    private int _lastVolumePosition;
    private string? _pressed, _hover;
    private int? _hoverBand;

    public AudioForm(PlayerForm player, ClassicSkin skin, int zoom) : base(zoom, 116)
    {
        _player = player;
        _fieldFont = new Font("Tahoma", 10, FontStyle.Regular, GraphicsUnit.Pixel);
        _skin = skin;
        ApplyWindowShape();
        Text = "HassAmp Sound Controls";
        Shown += (_, _) => SyncPlayback();
    }

    public bool Shaded => _shade;

    public void ApplyAppearance(ClassicSkin skin, int zoom)
    {
        _skin = skin;
        SetSize(zoom, _shade ? 14 : 116);
        ApplyWindowShape();
        Invalidate();
    }

    private void ApplyWindowShape()
    {
        var shape = _skin.CreateRegion(Zoom, _shade, equalizer: true);
        if (!_shade && !Graphic) shape?.Union(new Rectangle(0, 14 * Zoom, Width, 102 * Zoom));
        Region = shape;
    }

    private bool CanAdjustVolume => _player.Playback?.Supports(MediaPlayerFeatures.VolumeSet) == true;
    private bool CanMute => _player.Playback?.Supports(MediaPlayerFeatures.VolumeMute) == true;
    private bool HasSources => _player.Playback is { Sources.Count: > 0 } state && state.Supports(MediaPlayerFeatures.SelectSource);
    private bool HasModes => _player.Playback is { SoundModes.Count: > 0 } state && state.Supports(MediaPlayerFeatures.SelectSoundMode);

    private void Choose(string control)
    {
        var source = control == "Source";
        if (_player.Playback is not { } state || !(source ? HasSources : HasModes))
        {
            _player.ShowStatus(source ? "No inputs on this player" : "No presets on this player");
            return;
        }
        var menu = new ClassicMenu(Zoom);
        foreach (var entry in source ? state.Sources : state.SoundModes)
        {
            menu.Add(entry, () =>
            {
                if (source) _player.Send(MediaPlayerFeatures.SelectSource, new(MediaPlayerAction.SelectSource, Text: entry));
                else _player.Send(MediaPlayerFeatures.SelectSoundMode, new(MediaPlayerAction.SelectSoundMode, Text: entry));
            }, entry == (source ? state.Source : state.SoundMode));
        }
        if (control == "Presets")
            menu.Show(this, new Point(261 * Zoom, 30 * Zoom), ToolStripDropDownDirection.BelowLeft);
        else
        {
            var field = source ? InputField : ModeField;
            menu.Show(this, new Point(field.Left * Zoom, (field.Bottom + 1) * Zoom));
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var frame = _surface.Pixels;
        var state = _player.Playback;
        var down = _pressed == _hover ? _pressed : null;
        var level = _player.Volume;
        if (_shade)
        {
            _skin.Draw(frame, "eq_ex", 0, 0, 275, 14, 0, ActiveWindow ? 0 : 15);
            var slot = level <= 0.33 ? 1 : level >= 0.66 ? 7 : 4;
            if (CanAdjustVolume) _skin.Draw(frame, "eq_ex", ShadeSlider.ThumbAt(level), 4, 3, 7, slot, 30);
            if (CanMute) _skin.Draw(frame, "eq_ex", state?.IsMuted == true ? 165 : 184, 4, 3, 7, state?.IsMuted == true ? 11 : 14, 30);
            if (down == "Close") _skin.Draw(frame, "eq_ex", 264, 3, 9, 9, 11, 47);
            if (down == "Shade") _skin.Draw(frame, "eq_ex", 254, 3, 9, 9, 1, 38);
            _surface.Paint(e.Graphics, Zoom);
            return;
        }

        _skin.Draw(frame, Graphic ? "eqmain" : "eqpanel", 0, 0, 275, 116);
        _skin.Draw(frame, "eqmain", 0, 0, 275, 14, 0, ActiveWindow ? 134 : 149);
        if (down == "Close") _skin.Draw(frame, "eqmain", 264, 3, 9, 9, 0, 125);
        if (down == "Shade") _skin.Draw(frame, "eq_ex", 254, 3, 9, 9, 1, 47);

        if (Graphic && (_preview ?? _equalizer) is { } settings)
        {
            DrawEqualizer(settings, down);
            _surface.Paint(e.Graphics, Zoom);
            return;
        }

        // The speaker controls have no matching sprites in an imported equalizer.
        for (var y = 16; y < 110; y++) _skin.Draw(frame, "eqpanel", 7, y, 261, 1, 7, 90);

        var powered = state?.State is not ("off" or "standby" or "unavailable" or null);
        _skin.Draw(frame, "eqpanel", 14, 18, 26, 12, 10 + (powered ? 59 : 0) + (down == "Power" ? 118 : 0), 119);
        var mute = 36 + (state?.IsMuted == true ? 59 : 0) + (down == "Mute" ? 118 : 0);
        _skin.Draw(frame, "eqpanel", 40, 18, 32, 12, mute, 119);
        var shift = down == "Mute" ? 1 : 0;
        for (var y = 0; y < 6; y++) _skin.Draw(frame, "eqpanel", 49 + shift, 21 + y + shift, 20, 1, mute + 9, 121 + shift);
        Label("MUTE", 49 + shift, 21 + shift, 0x2f374d);
        _skin.Draw(frame, "eqpanel", 217, 18, 44, 12, 224, down == "Presets" ? 176 : 164);

        // The preamp adjusts the real device volume, expressed in percent.
        var index = (int)Math.Round(level * 27);
        _skin.Draw(frame, "eqpanel", 21, 38, 14, 63, 13 + 15 * (index % 14), 164 + 65 * (index / 14));
        if (CanAdjustVolume || state?.Volume != null)
            _skin.Draw(frame, "eqpanel", 22, VolumeSlider.ThumbAt(1 - level), 11, 11, 0, _pressed == "Volume" ? 176 : 164);
        Label("VOL", 21, 103, CanAdjustVolume ? White : 0x868697);
        ReadOnlySpan<int> ticks = [39, 68, 98];
        foreach (var y in ticks)
        {
            _skin.Draw(frame, "eqpanel", 16, y, 5, 1, 16, y);
            _skin.Draw(frame, "eqpanel", 35, y, 5, 1, 35, y);
        }
        var scaleColor = CanAdjustVolume ? Gold : 0x868697;
        Label("100", 47, 37, scaleColor);
        Label("50", 52, 66, scaleColor);
        Label("0", 57, 96, scaleColor);
        Label("INPUT", 81, 40, Gold);
        Label("SOUND MODE", 81, 72, Gold);
        _surface.Paint(e.Graphics, Zoom, canvas =>
        {
            using var disabled = new SolidBrush(Color.FromArgb(135, DialogChrome.PanelColor));
            if (state?.Supports(powered ? MediaPlayerFeatures.TurnOff : MediaPlayerFeatures.TurnOn) != true)
                canvas.FillRectangle(disabled, 14, 18, 26, 12);
            if (!CanMute) canvas.FillRectangle(disabled, 40, 18, 32, 12);
            if (!HasModes) canvas.FillRectangle(disabled, 217, 18, 44, 12);
            if (!CanAdjustVolume) canvas.FillRectangle(disabled, 21, 38, 14, 64);
            Readout(canvas, PlayerField, state?.Name ?? "Connecting...", true);
            Readout(canvas, InputField, state?.Source, HasSources);
            Readout(canvas, ModeField, state?.SoundMode, HasModes);
        });

        void Label(string value, int x, int y, int color) =>
            _skin.DrawText(frame, value, x, y, value.Length, ink: color);

        void Readout(Graphics canvas, Rectangle rect, string? value, bool available)
        {
            DialogChrome.Inset(canvas, rect, 1);
            rect.Inflate(-2, 0);
            if (available)
            {
                using var brush = new SolidBrush(Color.FromArgb(255, Color.FromArgb(Gold)));
                for (int i = 0; i < 4; i++)
                    canvas.FillRectangle(brush, rect.Right - 8 + i, rect.Top + rect.Height / 2 - 2 + i, 7 - i * 2, 1);
                rect.Width -= 12;
            }
            rect.Y--;
            PixelSurface.Line(canvas, value ?? (available ? "Choose..." : "Unavailable"), _fieldFont, rect,
                available ? _skin.PlaylistColor("Normal", Color.Lime) : Color.Silver);
        }
    }

    private string? Hit(Point p)
    {
        var x = p.X;
        var y = p.Y;
        if (!ClientRectangle.Contains(x * Zoom, y * Zoom)) return null;
        if (y < 14)
        {
            if (x >= 263) return "Close";
            if (x >= 253) return "Shade";
            if (_shade && x is >= 61 and <= 157) return "Volume";
            if (_shade && x is >= 164 and <= 206) return "Mute";
            return "Move";
        }
        if (y is >= 18 and < 30)
        {
            if (x is >= 14 and < 40) return Graphic ? "On" : "Power";
            if (x is >= 40 and < 72) return Graphic ? "Auto" : "Mute";
            if (x is >= 217 and < 261) return Graphic ? "EqualizerPresets" : "Presets";
        }
        if (Graphic)
        {
            if (BandAt(p) != null) return "Gain";
            return PlayerField.Contains(p) ? "Choose" : null;
        }
        if (PlayerField.Contains(p)) return "Choose";
        if (x is >= 16 and <= 40 && y is >= 38 and <= 102) return "Volume";
        if (InputField.Contains(p)) return "Source";
        if (ModeField.Contains(p)) return "Mode";
        return null;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is Keys.Apps or (Keys.Shift | Keys.F10))
        {
            ShowAudioMenu(new Point(16 * Zoom, 14 * Zoom));
            return true;
        }
        if (keyData != (Keys.Control | Keys.W))
            return _player.HandleShortcut(keyData) || base.ProcessCmdKey(ref msg, keyData);
        ToggleShade();
        return true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        var point = Logical(e.Location);
        _pressed = _hover = Hit(point);
        if (_saving && _pressed is "Gain" or "On" or "Auto" or "EqualizerPresets")
        {
            _pressed = null;
            _player.ShowStatus("Saving equalizer...");
            return;
        }
        if (_pressed == "Move")
        {
            _pressed = null;
            if (e.Clicks == 2) ToggleShade();
            else StartDragging();
        }
        else if (_pressed == "Gain") DragGain(point, grabbing: true);
        else if (_pressed == "Volume")
        {
            if (CanAdjustVolume) DragVolume(point, grabbing: true);
            else _player.ShowStatus("Volume control unavailable");
        }
        Invalidate();
    }

    private void DragVolume(Point point, bool grabbing = false)
    {
        var position = _shade ? point.X : point.Y;
        if (!grabbing && position == _lastVolumePosition) return;
        _lastVolumePosition = position;
        var track = _shade ? ShadeSlider : VolumeSlider;
        if (grabbing)
        {
            _volumeGrab = track.GrabOffset(position, _shade ? _player.Volume : 1 - _player.Volume);
            if (_volumeGrab.HasValue) return;
        }
        var value = track.ValueAt(position, _volumeGrab);
        var volume = _shade ? value : 1 - value;
        if (volume != _player.Volume) _player.SetVolume(volume);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var point = Logical(e.Location);
        var hit = Hit(point);
        if (_pressed == "Gain" && e.Button == MouseButtons.Left)
        {
            DragGain(point);
            return;
        }
        if (_pressed == "Volume" && e.Button == MouseButtons.Left)
        {
            if (CanAdjustVolume) DragVolume(point);
            return;
        }
        var band = hit == "Gain" ? BandAt(point) : null;
        if (_hover == hit && _hoverBand == band) return;
        _hover = hit;
        _hoverBand = band;
        UsePointer(hit switch
        {
            "Close" => "close", "Move" => "eqtitle", "Volume" when CanAdjustVolume => _shade ? "volbal" : "eqslid",
            "Gain" => "eqslid", "Choose" => "link", "Source" when HasSources => "link", "Mode" when HasModes => "link", _ => ""
        });
        Hint(hit switch
        {
            "Choose" => "Choose player", "Shade" => "WindowShade", "Mode" or "Presets" => HasModes ? "Sound mode" : "No sound modes on this player",
            "On" => "Enable or bypass equalizer",
            "Auto" => "Automatically lower preamp to compensate for boosts",
            "EqualizerPresets" => "Equalizer presets",
            "Gain" when band is int i && _equalizer != null => GainLabel(i, Gain(_equalizer, i)),
            "Source" => HasSources ? "Input" : "No inputs on this player",
            "Volume" when !CanAdjustVolume => "Volume control unavailable",
            "Mute" when !CanMute => "Mute unavailable",
            null when Graphic => "Right-click for sound controls",
            null when _equalizer != null => "Right-click for graphic equalizer",
            "Move" => "", "Mute" => "Mute / unmute", _ => hit
        });
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right && _pressed == null) { ShowAudioMenu(e.Location); return; }
        if (e.Button != MouseButtons.Left) return;
        var pressed = _pressed;
        _pressed = null;
        Invalidate();
        if (pressed == "Gain")
        {
            var next = _preview;
            _preview = null;
            _hoverBand = null;
            if (next != null) SaveEqualizer(next, _auto && _band >= 0);
            return;
        }
        if (pressed != Hit(Logical(e.Location))) return;
        switch (pressed)
        {
            case "On" when _equalizer is { } settings:
                SaveEqualizer(settings with { Enabled = !settings.Enabled }, _auto);
                break;
            case "Auto" when _equalizer is { } gain:
                SaveEqualizer(_auto ? gain : gain with { Preamp = Headroom(gain.Bands) }, !_auto);
                break;
            case "EqualizerPresets" when _equalizer != null: ShowPresets(_equalizer); break;
            case "Close": Close(); break;
            case "Shade": ToggleShade(); break;
            case "Source" or "Mode" or "Presets": Choose(pressed); break;
            case "Power" or "Mute" or "Choose": _player.RunAction(pressed); break;
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture && _pressed != null)
        {
            _preview = null;
            _pressed = null;
            Invalidate();
        }
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e) => _player.StepVolume(Math.Sign(e.Delta));

    public void ToggleShade()
    {
        _shade = !_shade;
        SetSize(Zoom, _shade ? 14 : 116);
        ApplyWindowShape();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopEqualizer();
            _fieldFont.Dispose();
            _surface.Dispose();
        }
        base.Dispose(disposing);
    }
}
