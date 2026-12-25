using System.Runtime.InteropServices;
using HassAmp.HomeAssistant;

namespace HassAmp.Classic;

// The same geometry is used for drawing, dragging and clicking the rail.
internal readonly record struct SliderTrack(int Start, int Travel, int ThumbSize)
{
    public int ThumbAt(double value) => Start + (int)Math.Round(Travel * value);

    public int? GrabOffset(int pointer, double? value)
    {
        if (value == null) return null;
        var offset = pointer - ThumbAt(value.Value);
        return offset >= 0 && offset < ThumbSize ? offset : null;
    }

    public double ValueAt(int pointer, int? grab) =>
        Math.Clamp((pointer - Start - (grab ?? ThumbSize / 2)) / (double)Travel, 0, 1);
}

// Winamp 2 places every component on a fixed 275 by 116 pixel canvas.
internal sealed class ClassicDisplay(ClassicSkin skin, byte[] frame)
{
    public static readonly SliderTrack Volume = new(107, 51, 14);
    public static readonly SliderTrack Position = new(16, 219, 29);
    public static readonly SliderTrack ShadePosition = new(226, 14, 3);

    private const int Width = 275;

    private void TitleButtons(string? pressed, bool shade)
    {
        switch (pressed)
        {
            case "Menu": skin.Draw(frame, "titlebar", 6, 3, 9, 9, 0, 9); break;
            case "Minimize": skin.Draw(frame, "titlebar", 244, 3, 9, 9, 9, 9); break;
            case "Shade": skin.Draw(frame, "titlebar", 254, 3, 9, 9, 9, shade ? 27 : 18); break;
            case "Close": skin.Draw(frame, "titlebar", 264, 3, 9, 9, 18, 9); break;
        }
    }

    public void DrawShade(bool active, string? pressed, double? seconds, double? progress, SpectrumAnalyzer audio, bool waveform)
    {
        skin.Draw(frame, "titlebar", 0, 0, 275, 14, 27, active ? 29 : 42);
        TitleButtons(pressed, true);
        if (seconds.HasValue)
        {
            var time = (int)Math.Abs(seconds.Value);
            var minutes = (seconds < 0 ? "-" : "") + (time / 60).ToString("00");
            if (minutes.Length <= 3) skin.DrawText(frame, minutes, 143 - 5 * minutes.Length, 5, minutes.Length);
            skin.DrawText(frame, (time % 60).ToString("00"), 147, 5, 2);
        }
        if (progress.HasValue)
            skin.Draw(frame, "titlebar", ShadePosition.ThumbAt(progress.Value), 4, 3, 7,
                progress <= 0.33 ? 17 : progress >= 0.66 ? 23 : 20, 36);
        if (!audio.HasFrame) return;
        if (waveform) DrawWave(frame, Width, audio, 79, 5, 37, 2);
        else DrawBars(frame, Width, audio, 79, 5, 38, shade: true);
    }

    public void DrawControls(string state, string? pressed, bool shuffle, bool repeat, bool active, bool eq, bool pl, int hover)
    {
        skin.Draw(frame, "main", 0, 0, Width, 116);
        skin.Draw(frame, "titlebar", 0, 0, 275, 14, 27, !active && skin.Fits("titlebar", 302, 29) ? 15 : 0);
        skin.Draw(frame, "titlebar", 10, 22, 8, 43, 304);
        if (hover >= 0) skin.Draw(frame, "titlebar", 10, 22, 8, 43, 304 + hover * 8, 44);
        TitleButtons(pressed, false);
        skin.Draw(frame, "monoster", 212, 41, 27, 12, 29, 12);
        skin.Draw(frame, "monoster", 239, 41, 29, 12, 0, 12);
        if (state != "buffering")
            skin.Draw(frame, "playpaus", 26, 28, 9, 9, state switch { "playing" => 0, "paused" => 9, _ => 18 });
        if (state is "playing" or "buffering") skin.Draw(frame, "playpaus", 24, 28, 3, 9, state == "playing" ? 36 : 39);
        skin.Draw(frame, "balance", 177, 57, 38, 13, 9);
        skin.Draw(frame, "balance", 189, 58, 14, 11, pressed == "Mute" ? 0 : 15, 422);

        Transport("Previous", 0);
        Transport("Play", 23);
        Transport("Pause", 46);
        Transport("Stop", 69);
        Transport("Next", 92);
        skin.Draw(frame, "cbuttons", 136, 89, 22, 16, 114, pressed == "Browse" ? 16 : 0);
        skin.Draw(frame, "shufrep", 164, 89, 47, 15, 28, (shuffle ? 30 : 0) + (pressed == "Shuffle" ? 15 : 0));
        skin.Draw(frame, "shufrep", 210, 89, 28, 15, 0, (repeat ? 30 : 0) + (pressed == "Repeat" ? 15 : 0));
        skin.Draw(frame, "shufrep", 219, 58, 23, 12, pressed == "Options" ? 46 : 0, eq ? 73 : 61);
        skin.Draw(frame, "shufrep", 242, 58, 23, 12, pressed == "Library" ? 69 : 23, pl ? 73 : 61);

        void Transport(string action, int offset) =>
            skin.Draw(frame, "cbuttons", 16 + offset, 88, offset == 92 ? 22 : 23, 18, offset, pressed == action ? 18 : 0);
    }

    public void DrawFormat(QueueInfo? track)
    {
        if (track == null) return;
        if (track.BitRate is > 0 and < 10000) DrawNumber(track.BitRate.Value, 109, 18);
        else if (track.VariableBitRate) skin.DrawText(frame, "VBR", 111, 43, 3);
        if (track.SampleRate is >= 1000 and < 1000000) DrawNumber(track.SampleRate.Value / 1000, 154, 13);
        if (track.Channels == 1) skin.Draw(frame, "monoster", 212, 41, 27, 12, 29, 0);
        if (track.Channels >= 2) skin.Draw(frame, "monoster", 239, 41, 29, 12);

        void DrawNumber(int value, int left, int width)
        {
            var digits = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var step = digits.Length * 5 > width ? 4 : 5;
            var x = left + (width - step * digits.Length + 1) / 2;
            foreach (var digit in digits)
            {
                skin.Draw(frame, "text", x, 43, 4, 6, (digit - '0') * 5, 6);
                x += step;
            }
        }
    }

    public void DrawLevels(double? seconds, double? progress, double volume, bool seeking, bool adjusting)
    {
        if (seconds is > -6000 and < 6000)
        {
            var total = (int)Math.Abs(seconds.Value);
            var sheet = skin.Fits("nums_ex", 90, 13) ? "nums_ex" : "numbers";
            if (seconds < 0)
            {
                if (sheet == "nums_ex") skin.Draw(frame, sheet, 36, 26, 9, 13, 99);
                else skin.Draw(frame, sheet, 38, 32, 5, 1, 20, 6);
            }
            Digit(48, total / 600);
            Digit(60, total / 60 % 10);
            Digit(78, total % 60 / 10);
            Digit(90, total % 10);

            void Digit(int x, int value) => skin.Draw(frame, sheet, x, 26, 9, 13, value * 9);
        }

        skin.Draw(frame, "posbar", 16, 72, 248, 10);
        if (progress.HasValue)
            skin.Draw(frame, "posbar", Position.ThumbAt(progress.Value), 72, 29, 10,
                seeking && skin.Fits("posbar", 307, 10) ? 278 : 248);
        skin.Draw(frame, "volume", 107, 57, 68, 13, 0, (int)Math.Round(27 * volume) * 15);
        skin.Draw(frame, "volume", Volume.ThumbAt(volume), 58, 14, 11, adjusting ? 0 : 15, 422);
    }

    private static ReadOnlySpan<uint> BarColors =>
    [
        0xff188408, 0xff299400, 0xff319c08, 0xff39b510, 0xff32be10, 0xff29ce10, 0xff94de21, 0xffbdde29,
        0xffd6b521, 0xffdea518, 0xffc67b08, 0xffd67300, 0xffd66600, 0xffd65a00, 0xffce2910, 0xffef3110
    ];

    private static void DrawWave(byte[] frame, int stride, SpectrumAnalyzer audio, int left, int top, int width, int amplitude)
    {
        // VISCOLOR.TXT entries 18 through 22, from the center out.
        ReadOnlySpan<uint> colors = [0xffffffff, 0xffd6d6de, 0xffb5bdbd, 0xffa0aaaf, 0xff949ca5];
        var pixels = MemoryMarshal.Cast<byte, uint>(frame.AsSpan());
        var previous = 0;
        for (var x = 0; x < width; x++)
        {
            var current = (int)Math.Round(audio.Wave[x * audio.Wave.Length / width] * amplitude);
            // Join steep segments without doubling the line at each change of direction.
            var start = x == 0 ? current : previous + Math.Sign(current - previous);
            for (var y = Math.Min(start, current); y <= Math.Max(start, current); y++)
                pixels[(top + amplitude + y) * stride + left + x] = colors[Math.Abs(y) * 4 / amplitude];
            previous = current;
        }
    }

    public static void DrawMeter(byte[] frame, int stride, int left, int top, int width,
        SpectrumAnalyzer audio, bool waveform)
    {
        if (!audio.HasFrame) return;
        if (waveform) DrawWave(frame, stride, audio, left, top + 1, width, 7);
        else DrawBars(frame, stride, audio, left, top, width, shade: false);
    }

    private static void DrawBars(byte[] frame, int stride, SpectrumAnalyzer audio, int left, int top, int width, bool shade)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(frame.AsSpan());
        var pitch = audio.ThinBands ? 1 : shade ? 3 : 4;
        var barWidth = audio.ThinBands ? 1 : pitch - 1;
        var count = (width + pitch - 1) / pitch;
        var bottom = shade ? 4 : 15;
        var scale = shade ? 3 : 1;
        for (var column = 0; column < count; column++)
        {
            var x = column * pitch;
            var size = Math.Min(barWidth, width - x);
            var (level, peak) = audio.Band(column, count);
            var height = (int)Math.Round(level / scale);
            var basePixel = (top + bottom) * stride + left + x;
            for (var i = 0; i < height; i++)
                pixels.Slice(basePixel - i * stride, size).Fill(BarColors[i * scale]);

            var marker = (int)Math.Round(peak / scale);
            if (marker > 0 && marker <= bottom)
                pixels.Slice(basePixel - marker * stride, size).Fill(0xff969696);
        }
    }
}
