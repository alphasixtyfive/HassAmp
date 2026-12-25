using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace HassAmp.Classic;

internal sealed class ClassicSkin
{
    private sealed record Sheet(int Width, int Height, byte[] Pixels);
    private readonly Dictionary<string, Sheet> _sheets = new(StringComparer.OrdinalIgnoreCase);

    private Dictionary<string, int> _colors = [];
    private Dictionary<string, List<Point[]>> _regions = [];
    private readonly uint[] _visualizer = new uint[24];
    public ReadOnlySpan<uint> VisualizerColors => _visualizer;

    internal static byte[] BaseSkin { get; } = ReadBaseSkin();

    private static byte[] ReadBaseSkin()
    {
        using var stream = typeof(ClassicSkin).Assembly.GetManifestResourceStream("base-2.91.wsz")
            ?? throw new InvalidDataException("Missing classic skin.");
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        return data;
    }

    public static ClassicSkin Load(byte[]? custom = null)
    {
        var skin = new ClassicSkin();
        skin.LoadSheets(BaseSkin);
        var playlist = skin._sheets["pledit"];
        skin.SetCaptions();
        // Custom TEXT.BMP may include gradients or artwork behind the letters.
        // Keep the plain glyph mask for labels drawn directly onto controls.
        skin._sheets["labels"] = skin._sheets["text"];
        skin._sheets["eqpanel"] = skin._sheets["eqmain"];
        if (custom != null) skin.LoadSheets(custom);
        if (skin._sheets["pledit"] != playlist) skin._sheets.Remove("playlistTitle");
        return skin;
    }

    // The bundled WINAMP wordmark is 39 pixels wide. HASSAMP needs eight more.
    // Prepare each strip once, before an imported skin replaces any of the artwork.
    private void SetCaptions()
    {
        var main = _sheets["titlebar"];
        var eq = _sheets["eqmain"];
        var playlist = new Sheet(108, 41, new byte[108 * 41 * 4]);
        _sheets["playlistTitle"] = playlist;
        foreach (var active in new[] { true, false })
        {
            // Shorten each gold rule by four pixels, retaining its end cap.
            var y = active ? 0 : 15;
            Draw(main.Pixels, "titlebar", 135, y + 4, 6, 7, 139, y + 4, main.Width);
            Draw(main.Pixels, "titlebar", 188, y + 4, 6, 7, 184, y + 4, main.Width);
            DrawBrand(main, 141, y, 163, active);

            // WindowShade keeps the name to the left of the spectrum.
            y = active ? 29 : 42;
            Draw(main.Pixels, "titlebar", 94, y + 4, 6, 7, 86, y + 4, main.Width);
            DrawBrand(main, 47, y, 65, active);

            // Keep the original EQUALIZER and PLAYLIST lettering intact.
            y = active ? 134 : 149;
            Draw(eq.Pixels, "eqmain", 85, y + 4, 6, 7, 89, y + 4, eq.Width);
            Draw(eq.Pixels, "eqmain", 138, y + 4, 60, 8, 134, y + 4, eq.Width);
            DrawBrand(eq, 91, y, 113, active);

            y = active ? 0 : 21;
            Draw(playlist.Pixels, "pledit", 0, y, 54, 20, 26, y, playlist.Width);
            Draw(playlist.Pixels, "pledit", 54, y, 54, 20, 72, y, playlist.Width);
            DrawBrand(playlist, 7, y, 25, active);
        }
    }

    // Both As use the window's original AMP. Repeat the same S so the
    // edges and spacing match, even at double and triple size.
    private void DrawBrand(Sheet sheet, int left, int top, int amp, bool active)
    {
        var pixels = MemoryMarshal.Cast<byte, int>(sheet.Pixels.AsSpan());
        var background = pixels.Slice((top + 3) * sheet.Width + left, 47);
        background.CopyTo(pixels.Slice((top + 4) * sheet.Width + left));
        for (var y = 5; y <= 10; y++)
        {
            var row = pixels.Slice((top + y) * sheet.Width, sheet.Width);
            row.Slice(amp, 21).CopyTo(row[(left + 26)..]);
            background[..26].CopyTo(row[left..]);
            row.Slice(left + 26, 6).CopyTo(row[(left + 7)..]);
        }

        var sourceY = active ? 62 : 77;
        Draw(sheet.Pixels, "titlebar", left, top + 5, 6, 6, 167, sourceY, sheet.Width);
        Draw(sheet.Pixels, "titlebar", left + 14, top + 5, 5, 6, 233, sourceY, sheet.Width);
        Draw(sheet.Pixels, "titlebar", left + 20, top + 5, 5, 6, 233, sourceY, sheet.Width);
    }

    public void DrawPlaylistTitle(byte[] frame, int width, int row)
    {
        if (_sheets.TryGetValue("playlistTitle", out var title))
            Draw(frame, "playlistTitle", (width - title.Width) / 2, 0, title.Width, 20, 0, row, width);
        else
            Draw(frame, "pledit", (width - 100) / 2, 0, 100, 20, 26, row, width);
    }

    private void LoadSheets(byte[] archive)
    {
        var images = SkinArchive.ReadImages(archive);
        _colors = SkinArchive.ReadColors(archive);
        _regions = SkinArchive.ReadRegions(archive);
        SkinArchive.ReadVisualizerColors(archive, _visualizer);
        if (!images.ContainsKey("nums_ex") && images.ContainsKey("numbers")) _sheets.Remove("nums_ex");
        foreach (var (name, bytes) in images)
        {
            if (bytes.Length < 54 || BitConverter.ToInt32(bytes, 14) < 40)
                throw new InvalidDataException("Invalid bitmap header.");
            var width = BitConverter.ToInt32(bytes, 18);
            var height = Math.Abs((long)BitConverter.ToInt32(bytes, 22));
            if (width is < 1 or > 1024 || height is < 1 or > 1024 || width * height > 262144)
                throw new InvalidDataException("Bitmap dimensions are too large.");

            if (name.Equals("text", StringComparison.OrdinalIgnoreCase) && (width < 155 || height < 12)) continue;
            using var source = new MemoryStream(bytes, writable: false);
            using var bitmap = new Bitmap(source);
            var data = new byte[bitmap.Width * bitmap.Height * 4];
            var bounds = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            var bits = bitmap.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                for (var y = 0; y < bitmap.Height; y++)
                    Marshal.Copy(bits.Scan0 + y * bits.Stride, data, y * bitmap.Width * 4, bitmap.Width * 4);
            }
            finally { bitmap.UnlockBits(bits); }
            _sheets[name] = new(bitmap.Width, bitmap.Height, data);
        }

        if (!Fits("main", 275, 116) || !Fits("cbuttons", 136, 36))
            throw new InvalidDataException("The skin has an incomplete main window or playback buttons.");
    }

    public Region? CreateRegion(int zoom, bool shade, bool equalizer = false)
    {
        var section = equalizer ? (shade ? "EqualizerWS" : "Equalizer") : (shade ? "WindowShade" : "Normal");
        if (!_regions.TryGetValue(section, out var polygons)) return null;

        using var path = new GraphicsPath(FillMode.Winding);
        foreach (var polygon in polygons) path.AddPolygon(polygon);
        using var scale = new Matrix();
        scale.Scale(zoom, zoom);
        path.Transform(scale);

        // Some generators include the EQ sprite sheet below the visible window.
        var bounds = new Rectangle(0, 0, 275 * zoom, (shade ? 14 : 116) * zoom);
        var region = new Region(path);
        region.Intersect(bounds);
        if (region.IsVisible(bounds)) return region;
        region.Dispose();
        return null;
    }

    public Color PlaylistColor(string key, Color fallback) =>
        _colors.TryGetValue(key, out var rgb) ? Color.FromArgb(rgb | unchecked((int)0xff000000)) : fallback;

    private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ\"@";
    private const string Symbols = "0123456789….:()-'!_+\\/[]^&%,=$#";

    public bool DrawText(byte[] frame, string text, int x, int y, int length, int scrollPixels = 0, int? ink = null, int stride = 275)
    {
        if (!Fits("text", 155, 12)) return false;
        var line = text.ToUpperInvariant();
        if (line.Any(c => c is not (' ' or '*' or '?') && !Letters.Contains(c) && !Symbols.Contains(c))) return false;
        line = line.Length > length ? line + "  ***  " : line.PadRight(length);
        // Clip the first and last glyph so the marquee advances by single skin pixels.
        var end = x + length * 5;
        scrollPixels %= line.Length * 5;
        if (scrollPixels < 0) scrollPixels += line.Length * 5;
        var index = scrollPixels / 5;
        for (var pen = x - scrollPixels % 5; pen < end; pen += 5)
        {
            var c = line[index++ % line.Length];
            var column = c is ' ' or '*' or '?' ? 30 : Letters.IndexOf(c);
            var row = 0;
            if (c is '*' or '?' && Fits("text", 25, 18))
            {
                column = c == '*' ? 4 : 3;
                row = 12;
            }
            else if (column < 0)
            {
                column = Symbols.IndexOf(c);
                row = 6;
            }
            var skip = Math.Max(0, x - pen);
            var width = Math.Min(5, end - pen) - skip;
            if (ink.HasValue)
                DrawGlyph(frame, pen, y, column * 5, row, ink.Value, stride);
            else Draw(frame, "text", pen + skip, y, width, 6, column * 5 + skip, row, stride);
        }
        return true;
    }

    // Reuse the bitmap alphabet on controls without painting a black rectangle behind it.
    private void DrawGlyph(byte[] frame, int x, int y, int left, int top, int ink, int stride)
    {
        var sheet = _sheets["labels"];
        if (left + 5 > sheet.Width) return;
        var source = MemoryMarshal.Cast<byte, int>(sheet.Pixels.AsSpan());
        var target = MemoryMarshal.Cast<byte, int>(frame.AsSpan());
        for (var row = 0; row < 6; row++)
        for (var column = 0; column < 5; column++)
        {
            if (source[(top + row) * sheet.Width + left + column] != source[150])
                target[(row + y) * stride + x + column] = ink;
        }
    }

    public int Height(string name) => _sheets.TryGetValue(name, out var sheet) ? sheet.Height : 0;

    public bool Fits(string name, int width, int height) =>
        _sheets.TryGetValue(name, out var sheet) && sheet.Width >= width && sheet.Height >= height;

    public void Draw(byte[] frame, string name, int x, int y, int width, int height, int left = 0, int top = 0, int stride = 275)
    {
        if (!Fits(name, left + width, top + height)) return;
        var source = _sheets[name];
        for (var row = 0; row < height; row++)
            Buffer.BlockCopy(source.Pixels, ((row + top) * source.Width + left) * 4,
                frame, ((row + y) * stride + x) * 4, width * 4);
    }
}
