using System.Drawing;
using System.IO.Compression;

namespace HassAmp.Classic;

internal static class SkinArchive
{
    private const int MaxFileBytes = 8 * 1024 * 1024;
    private const int MaxImageBytes = 1024 * 1024;
    private static readonly HashSet<string> Sheets = new(StringComparer.OrdinalIgnoreCase)
    {
        "main", "titlebar", "cbuttons", "shufrep", "volume", "balance",
        "monoster", "posbar", "playpaus", "numbers", "nums_ex", "text",
        "pledit", "gen", "genex", "eqmain", "eq_ex"
    };

    public static byte[] ReadFile(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length is 0 or > MaxFileBytes)
            throw new InvalidDataException("Choose a skin smaller than 8 MB.");
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    private static string[] ReadLines(byte[] bytes, string name, int limit = 8192)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes, writable: false));
        var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (entry == null || entry.Length == 0 || entry.Length > limit) return [];
        using var stream = entry.Open();
        var data = new byte[entry.Length];
        stream.ReadExactly(data);
        return System.Text.Encoding.ASCII.GetString(data).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
    }

    public static void ReadVisualizerColors(byte[] bytes, Span<uint> colors)
    {
        // Keep the base color for any missing or malformed slot.
        var slot = 0;
        foreach (var line in ReadLines(bytes, "viscolor.txt"))
        {
            if (slot >= colors.Length) break;
            var rgb = line.Split('/', 2)[0].Trim();
            if (rgb.Length == 0 || rgb.StartsWith(';')) continue;
            var fields = rgb.Split(',', 4);
            if (fields.Length >= 3 && byte.TryParse(fields[0], out var red) &&
                byte.TryParse(fields[1], out var green) && byte.TryParse(fields[2], out var blue))
                colors[slot] = 0xff000000u | (uint)(red << 16 | green << 8 | blue);
            slot++;
        }
    }

    public static Dictionary<string, List<Point[]>> ReadRegions(byte[] bytes)
    {
        var masks = new Dictionary<string, List<Point[]>>(StringComparer.OrdinalIgnoreCase);
        var section = "";
        var counts = "";
        var points = "";
        foreach (var raw in ReadLines(bytes, "region.txt", 65536))
        {
            var line = raw.Split(';', 2)[0].Trim();
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line[1..^1].Trim().ToLowerInvariant();
                counts = points = "";
                continue;
            }
            if (section is not ("normal" or "windowshade" or "equalizer" or "equalizerws")) continue;
            var parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2) continue;
            if (parts[0].Equals("NumPoints", StringComparison.OrdinalIgnoreCase)) counts = parts[1];
            if (parts[0].Equals("PointList", StringComparison.OrdinalIgnoreCase)) points = parts[1];
            if (counts.Length == 0 || points.Length == 0) continue;
            var polygons = ReadPolygons(counts, points);
            if (polygons.Count > 0) masks.TryAdd(section, polygons);
            section = "";
        }
        return masks;
    }

    private static List<Point[]> ReadPolygons(string counts, string points)
    {
        // One count per polygon, followed by all the x,y pairs on a single line.
        char[] separators = [',', ' ', '\t'];
        var coordinates = points.Split(separators, StringSplitOptions.RemoveEmptyEntries);
        if (coordinates.Length > 8192) return [];
        var polygons = new List<Point[]>();
        var i = 0;
        foreach (var size in counts.Split(separators, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(size, out var count) || count < 3 || count > (coordinates.Length - i) / 2) return [];
            var polygon = new Point[count];
            for (var j = 0; j < count; j++)
            {
                if (!int.TryParse(coordinates[i++], out var x) || x is < 0 or > 275 ||
                    !int.TryParse(coordinates[i++], out var y) || y is < 0 or > 1024) return [];
                polygon[j] = new(x, y);
            }
            polygons.Add(polygon);
        }
        return i == coordinates.Length ? polygons : [];
    }

    public static Dictionary<string, int> ReadColors(byte[] bytes)
    {
        var colors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in ReadLines(bytes, "pledit.txt"))
        {
            var parts = line.Split('=', 2);
            if (parts.Length != 2) continue;
            var hex = parts[1].Trim().TrimStart('#');
            if (hex.Length == 6 && int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var rgb))
                colors[parts[0].Trim()] = rgb;
        }
        return colors;
    }

    // Some skins keep the files in a folder. Never extract paths or load executable content.
    public static Dictionary<string, byte[]> ReadImages(byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes, writable: false));
        if (zip.Entries.Count > 256) throw new InvalidDataException("Too many entries in the skin.");
        var images = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            var name = Path.GetFileNameWithoutExtension(entry.Name);
            if (!Sheets.Contains(name) || !entry.Name.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase)) continue;
            if (entry.Length is < 26 or > MaxImageBytes || images.ContainsKey(name))
                throw new InvalidDataException("Invalid or duplicate bitmap in the skin.");

            using var source = entry.Open();
            var image = new byte[entry.Length];
            source.ReadExactly(image);
            if (source.ReadByte() != -1 || !image.AsSpan().StartsWith("BM"u8))
                throw new InvalidDataException("Invalid bitmap in the skin.");
            images.Add(name, image);
        }
        if (!images.ContainsKey("main") || !images.ContainsKey("cbuttons"))
            throw new InvalidDataException("This skin needs MAIN.BMP and CBUTTONS.BMP.");
        return images;
    }
}
