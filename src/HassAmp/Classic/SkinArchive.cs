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

    public static Dictionary<string, int> ReadColors(byte[] bytes)
    {
        var colors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        using var zip = new ZipArchive(new MemoryStream(bytes, writable: false));
        var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals("pledit.txt", StringComparison.OrdinalIgnoreCase));
        if (entry is not { Length: > 0 and <= 8192 }) return colors;
        using var stream = entry.Open();
        var data = new byte[entry.Length];
        stream.ReadExactly(data);
        foreach (var line in System.Text.Encoding.ASCII.GetString(data).Split('\n'))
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
