using HassAmp.Classic;
using HassAmp.HomeAssistant;

namespace HassAmp;

internal sealed partial class PlayerForm
{
    private static readonly string[] SideButtons = ["Settings", "Top", "Choose", "Double", "Visual"];
    private static readonly string[] Transport = ["Previous", "Play", "Pause", "Stop", "Next", "Browse"];
    private string? _pointed;
    private string? _pressed;
    private Point? _drag;
    private int _hover = -1;
    private double? _seek;
    private double? _volume;
    private int? _thumbOffset;
    private int _lastSliderX;
    private int? _titleGrab;
    private bool _titleDragged;

    private string? Hit(Point p)
    {
        var x = p.X;
        var y = p.Y;
        if (x is < 0 or >= 275 || y < 0) return null;
        if (y < 14)
        {
            if (x is >= 4 and < 17) return "Menu";
            if (x >= 243) return x < 253 ? "Minimize" : x < 263 ? "Shade" : "Close";
            if (!_shade) return null;
            if (x is >= 169 and < 225) return x switch
            {
                < 176 => "Previous", < 186 => "Play", < 195 => "Pause",
                < 204 => "Stop", < 214 => "Next", _ => "Browse"
            };
            if (x >= 225) return "Seek";
            if (x is >= 125 and <= 157) return "Time";
            if (x is >= 78 and <= 117) return "Visual";
        }
        if (_shade) return null;
        if (y is >= 88 and < 106 && x is >= 16 and < 130) return Transport[(x - 16) / 23];
        if (y is >= 89 and < 105)
        {
            if (x is >= 136 and < 158) return "Browse";
            if (x is >= 164 and < 210) return "Shuffle";
            if (x is >= 210 and < 238) return "Repeat";
            if (x >= 247) return "Choose";
        }
        if (y is >= 72 and < 82 && x is >= 16 and < 264) return "Seek";
        if (y is >= 57 and <= 70)
        {
            if (x is >= 107 and < 175) return "Volume";
            if (x is >= 177 and < 215) return "Mute";
            if (x is >= 219 and < 242) return "Options";
            if (x is >= 242 and < 265) return "Library";
        }
        if (x is >= 10 and < 18 && y is >= 25 and < 62)
            return SideButtons[y switch { < 33 => 0, < 40 => 1, < 47 => 2, < 55 => 3, _ => 4 }];
        if (x is >= 108 and <= 265 && y is >= 23 and <= 36) return "Title";
        if (x is >= 109 and <= 266 && y is >= 41 and <= 51) return "Format";
        if (x is >= 24 and < 100 && y is >= 26 and <= 39) return "Time";
        if (x is >= 24 and < 100 && y is >= 42 and < 61)
            return Playback?.State is "off" or "standby" ? "Power" : "Visual";
        return null;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        var p = Logical(e.Location);
        _pressed = _pointed = Hit(p);
        if (_pressed == null && p.Y < 14 && e.Clicks == 2) RunAction("Shade");
        else if (_pressed == null) _drag = e.Location;
        else if (_pressed == "Title" && Marquee)
        {
            _titleShift = TitleOffset(Environment.TickCount64);
            _titleGrab = p.X;
            _titleDragged = false;
        }
        else Adjust(p.X, grabbing: true);
        Invalidate();
    }

    private void Adjust(int x, bool grabbing = false)
    {
        if (_pressed is not ("Volume" or "Seek") || (!grabbing && x == _lastSliderX)) return;
        _lastSliderX = x;
        var volume = _pressed == "Volume";
        var duration = Playback?.Duration;
        if (volume && Playback?.Supports(MediaPlayerFeatures.VolumeSet) != true)
        {
            if (grabbing) ShowStatus("Volume control unavailable");
            return;
        }
        if (!volume && (duration is not > 0 || Playback?.Supports(MediaPlayerFeatures.Seek) != true))
        {
            if (grabbing) ShowStatus("Seeking unavailable");
            return;
        }

        var track = volume ? ClassicDisplay.Volume : _shade ? ClassicDisplay.ShadePosition : ClassicDisplay.Position;
        if (grabbing)
        {
            var hasThumb = !volume || _skin.Fits("volume", 29, 433);
            _thumbOffset = hasThumb ? track.GrabOffset(x, volume ? Volume : Elapsed / duration) : null;
            if (_thumbOffset.HasValue) return;
        }
        var value = track.ValueAt(x, _thumbOffset);
        if (!volume) _seek = value * duration;
        else if (value != Volume) SetVolume(value);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag is Point origin && Capture)
        {
            var area = Screen.FromPoint(PointToScreen(e.Location)).WorkingArea;
            var left = Math.Clamp(Left + e.X - origin.X, area.Left - Width + 64, area.Right - 64);
            var top = Math.Clamp(Top + e.Y - origin.Y, area.Top, area.Bottom - 14 * Zoom);
            if (!ModifierKeys.HasFlag(Keys.Shift))
            {
                if (Math.Abs(left - area.Left) < 8 * Zoom) left = area.Left;
                if (Math.Abs(left + GroupWidth - area.Right) < 8 * Zoom) left = area.Right - GroupWidth;
                if (Math.Abs(top - area.Top) < 8 * Zoom) top = area.Top;
                if (Math.Abs(top + GroupHeight - area.Bottom) < 8 * Zoom) top = area.Bottom - GroupHeight;
            }
            Location = new Point(left, top);
            return;
        }
        var p = Logical(e.Location);
        if (_pressed != null && Capture)
        {
            _pointed = Hit(p);
            if (_titleGrab is int x && (_titleDragged || Math.Abs(x - p.X) >= 2))
            {
                _titleShift += x - p.X;
                _titleGrab = p.X;
                _titleDragged = true;
            }
            Adjust(p.X);
            Invalidate();
            return;
        }
        var hit = Hit(p);
        var hover = p.X is >= 10 and < 18 && hit != null ? Array.IndexOf(SideButtons, hit) : -1;
        if (_hover != hover) { _hover = hover; Invalidate(); }
        UsePointer(hit switch
        {
            "Menu" => "mainmenu", "Close" => "close", "Seek" => "posbar",
            "Volume" or "Mute" => "volbal", null when p.Y < 14 => "titlebar", _ => ""
        });
        if (_pointed == hit) return;
        _pointed = hit;
        Hint(hit switch
        {
            "Title" when ActiveQueue?.Recommended == true => "Autoplay recommendation",
            "Title" when Marquee => "Drag to scroll, click to choose player",
            "Title" or "Choose" => "Choose player", "Top" => "Always on top", "Double" => "Double size",
            "Format" => FormatHint(),
            "Visual" => VisualizerStatus, "Time" => "Elapsed / remaining", "Shade" => "WindowShade",
            "Options" => "Sound controls", "Library" or "Browse" => "Music library",
            "Settings" => "Preferences", "Power" => "Power on", "Mute" => "Mute / unmute",
            "Pause" => "Pause / Resume", _ => hit
        });
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = -1;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Right)
        {
            if (Hit(Logical(e.Location)) == "Visual") ShowVisualizerMenu(e.Location);
            else ShowMenu(e.Location);
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        var action = _titleDragged ? null : _pressed;
        ReleaseTitle();
        _pressed = null;
        _drag = null;
        if (action == "Seek" && _seek.HasValue)
            Send(MediaPlayerFeatures.Seek, new(MediaPlayerAction.Seek, _seek.Value));
        else if (action != null && action == Hit(Logical(e.Location))) RunAction(action);
        _seek = null;
        if (!_sendingVolume) _volume = null;
        Invalidate();
    }

    private void ReleaseTitle()
    {
        if (_titleGrab == null) return;
        _titleGrab = null;
        _titleDragged = false;
        _titleAt = Environment.TickCount64;
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
        {
            ReleaseTitle();
            _drag = null;
            _pressed = null;
            _seek = null;
            if (!_sendingVolume) _volume = null;
            Invalidate();
        }
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e) => StepVolume(Math.Sign(e.Delta));

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        HandleShortcut(keyData) || base.ProcessCmdKey(ref msg, keyData);

    public bool HandleShortcut(Keys keyData)
    {
        var action = keyData switch
        {
            Keys.Z => "Previous", Keys.X => "Play", Keys.C or Keys.Space => "Pause",
            Keys.V => "Stop", Keys.B => "Next", Keys.L => "Browse", Keys.M => "Mute",
            Keys.J => "Jump", Keys.R => "Repeat", Keys.S => "Shuffle", Keys.Alt | Keys.E => "Library", Keys.Alt | Keys.G => "Options",
            Keys.Control | Keys.F1 => "About",
            Keys.Control | Keys.P => "Settings", Keys.Control | Keys.F => "Search", Keys.Control | Keys.A => "Top",
            Keys.Control | Keys.T => "Time", Keys.Control | Keys.Q => "Queue", Keys.Alt | Keys.S => "Skins",
            Keys.Control | Keys.D => "Double", Keys.Control | Keys.W => "Shade", Keys.Apps or Keys.Alt | Keys.F => "Menu",
            _ => null
        };
        if (action != null) RunAction(action);
        else if (keyData is Keys.Up or Keys.Down) StepVolume(keyData == Keys.Up ? 1 : -1);
        else if (keyData is Keys.Left or Keys.Right && Elapsed is double elapsed && Playback?.Duration is double duration)
            Send(MediaPlayerFeatures.Seek, new(MediaPlayerAction.Seek, Math.Clamp(elapsed + (keyData == Keys.Left ? -5 : 5), 0, duration)));
        else return false;
        return true;
    }
}
