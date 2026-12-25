using System.Drawing;
using System.Security.Cryptography;
using System.Text.Json;
using HassAmp.HomeAssistant;

namespace HassAmp.Services;

internal enum PlayerView { Classic = 2, Custom = 3 }

internal sealed record PlaylistPosition(bool Queue, int First, int Selection, string? Playing, MediaBrowseItem? Folder = null);
internal sealed record PanelLayout(Point? Detached, bool Shaded, bool Right = false);
internal sealed record WindowLayout(Point Main, bool Shaded, PanelLayout? Audio, PanelLayout? Library);

internal sealed record Profile(Uri Server, string Token, string EntityId, PlayerView View = PlayerView.Classic, int Zoom = 2)
{
    public bool AvailableOnly { get; init; }
    public bool AlwaysOnTop { get; init; }
    public bool Remaining { get; init; }
    public bool ScrollTitle { get; init; } = true;
    public bool TrayIcon { get; init; }
    public bool ThinBands { get; init; }
    public bool ShowPeaks { get; init; } = true;
    public int AnalyzerSpeed { get; init; } = 2;
    public int PeakSpeed { get; init; } = 2;
    public bool SendspinBars { get; init; } = true;
    public PlaylistPosition? Playlist { get; init; }
    public int Visualization { get; init; }
    public WindowLayout? Layout { get; init; }
    public bool ShowLibrary { get; init; }
    public string? SkinName { get; init; } // Label for the original classic.wsz import
    public string? SkinFile { get; init; }
    public int LibraryWidth { get; init; } = 275;
    public int LibraryHeight { get; init; } = 203;

    public override string ToString() => EntityId;
}

internal sealed class ProfileStore(string directory)
{
    private readonly string _path = Path.Combine(directory, "connection.dat");
    private readonly string _skins = Path.Combine(directory, "Skins");
    private readonly string _legacySkin = Path.Combine(directory, "classic.wsz");

    public Profile? Load()
    {
        if (!File.Exists(_path)) return null;
        var plain = ProtectedData.Unprotect(File.ReadAllBytes(_path), null, DataProtectionScope.CurrentUser);
        try
        {
            var profile = JsonSerializer.Deserialize<Profile>(plain);
            if (profile is not { Server.IsAbsoluteUri: true, Token.Length: > 0, EntityId.Length: > 0 })
                throw new InvalidDataException();
            ServerAddress.Parse(profile.Server.AbsoluteUri);
            return profile with
            {
                View = profile.View == PlayerView.Custom ? PlayerView.Custom : PlayerView.Classic,
                Zoom = Math.Clamp(profile.Zoom, 1, 3),
                Visualization = Math.Clamp(profile.Visualization, 0, 2),
                AnalyzerSpeed = Math.Clamp(profile.AnalyzerSpeed, 0, 4),
                PeakSpeed = Math.Clamp(profile.PeakSpeed, 0, 4)
            };
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    public void Save(Profile profile)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(profile);
        try
        {
            var protectedData = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
            ReplaceFile(_path, protectedData);
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    public string SkinPath(string? name)
    {
        if (name == null) return _legacySkin;
        if (name != Path.GetFileName(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            Path.GetExtension(name).ToLowerInvariant() is not (".wsz" or ".zip"))
            throw new InvalidDataException("Invalid skin name.");
        return Path.Combine(_skins, name);
    }

    public IEnumerable<string?> SkinFiles()
    {
        if (File.Exists(_legacySkin)) yield return null;
        if (!Directory.Exists(_skins)) yield break;
        foreach (var path in Directory.EnumerateFiles(_skins).Order(StringComparer.OrdinalIgnoreCase))
            if (Path.GetExtension(path).ToLowerInvariant() is ".wsz" or ".zip")
                yield return Path.GetFileName(path);
    }

    public string SaveSkin(string name, byte[] archive)
    {
        var candidate = name;
        for (int i = 2; ; i++)
        {
            var path = SkinPath(candidate);
            if (!File.Exists(path))
            {
                ReplaceFile(path, archive);
                return candidate;
            }
            if (new FileInfo(path).Length == archive.Length && archive.AsSpan().SequenceEqual(File.ReadAllBytes(path)))
                return candidate;
            candidate = $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}";
        }
    }

    private static void ReplaceFile(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, overwrite: true);
    }

    public void Forget() => File.Delete(_path);
}
