using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace HassAmp.Services;

internal sealed record AppUpdate(Version Version, string FileName, string Digest)
{
    private const string Repository = "alphasixtyfive/HassAmp";
    private static readonly HttpClient GitHub = new()
    {
        DefaultRequestHeaders = { { "User-Agent", "HassAmp" } },
        MaxResponseContentBufferSize = 80 * 1024 * 1024
    };

    public static Version Current { get; } = typeof(AppUpdate).Assembly.GetName().Version!;

    public static async Task<AppUpdate?> CheckAsync(CancellationToken ct)
    {
#if STANDALONE
        const string edition = "standalone";
#else
        const string edition = "compact";
#endif
        var json = await GitHub.GetStringAsync($"https://api.github.com/repos/{Repository}/releases/latest", ct);
        return FindRelease(json, Current, edition);
    }

    internal static AppUpdate? FindRelease(string json, Version current, string edition)
    {
        using var doc = JsonDocument.Parse(json);
        var release = doc.RootElement;
        var tag = release.GetProperty("tag_name").GetString();
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()) return null;
        if (tag is not ['v', ..] || !Version.TryParse(tag.AsSpan(1), out var version) ||
            version.Build < 0 || version.Revision >= 0 || tag != $"v{version}")
            throw new InvalidDataException();
        if (version <= current) return null;

        var name = $"HassAmp-{version}-{edition}-win-x64.zip";
        var asset = release.GetProperty("assets").EnumerateArray().Single(a => a.GetProperty("name").GetString() == name);
        var digest = asset.GetProperty("digest").GetString();
        if (digest is not { Length: 71 } || !digest.StartsWith("sha256:", StringComparison.Ordinal))
            throw new InvalidDataException();
        return new(version, name, digest[7..]);
    }

    public async Task InstallAsync(CancellationToken ct)
    {
        var exe = Environment.ProcessPath!;
        var url = $"https://github.com/{Repository}/releases/download/v{Version}/{FileName}";
        var bytes = await GitHub.GetByteArrayAsync(url, ct);
        var staged = $"{exe}.{Guid.NewGuid():N}.tmp";
        try
        {
            await Task.Run(() => Extract(bytes, staged), ct);
            ct.ThrowIfCancellationRequested();
            var running = FileVersionInfo.GetVersionInfo(exe);
            if (running.ProductName != "HassAmp" || running.FileVersion != Current.ToString())
                throw new IOException("The running copy has changed.");

            // Windows can rename a running image. Keep it until the new process starts.
            var backup = $"{exe}.{Environment.ProcessId}.old";
            if (File.Exists(backup)) throw new IOException("Backup already exists.");
            try
            {
                File.Replace(staged, exe, backup);
                using var next = Process.Start(new ProcessStartInfo(exe)
                {
                    ArgumentList = { "--updated", Environment.ProcessId.ToString() }
                }) ?? throw new IOException("Could not restart HassAmp.");
            }
            catch
            {
                if (File.Exists(backup)) File.Move(backup, exe, overwrite: true);
                throw;
            }
        }
        finally { File.Delete(staged); }
    }

    internal void Extract(byte[] bytes, string staged)
    {
        if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(Digest, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        using var archive = new ZipArchive(new MemoryStream(bytes));
        var player = archive.Entries.Single(entry => entry.FullName == "HassAmp.exe");
        if (player.Length is <= 0 or > 128 * 1024 * 1024) throw new InvalidDataException();
        player.ExtractToFile(staged);
        var info = FileVersionInfo.GetVersionInfo(staged);
        if (info.ProductName != "HassAmp" || info.FileVersion != $"{Version}.0")
            throw new InvalidDataException();
    }

    public static void FinishRestart(int pid)
    {
        // The old player saves its layout on close. Let it finish before reading the profile.
        var backup = $"{Environment.ProcessPath}.{pid}.old";
        if (!File.Exists(backup)) return;
        try
        {
            try
            {
                using var previous = Process.GetProcessById(pid);
                if (!previous.WaitForExit(10000)) return;
            }
            catch (ArgumentException) { } // Already closed.
            if (FileVersionInfo.GetVersionInfo(backup).ProductName == "HassAmp") File.Delete(backup);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
    }
}
