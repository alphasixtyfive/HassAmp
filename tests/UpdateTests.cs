using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using HassAmp.Services;

namespace HassAmp.Tests;

public sealed class UpdateTests
{
    private static readonly Version Installed = new(0, 3, 2, 0);
    private static readonly string Hash = new('a', 64);

    private static string Release(string tag, bool draft = false, bool preview = false) =>
        JsonSerializer.Serialize(new
        {
            tag_name = tag, draft, prerelease = preview,
            assets = new[]
            {
                new { name = "HassAmp-0.3.3-standalone-win-x64.zip", digest = "sha256:" + Hash },
                new { name = "HassAmp-0.3.3-compact-win-x64.zip", digest = "sha256:" + Hash }
            }
        });

    [Theory]
    [InlineData("standalone")]
    [InlineData("compact")]
    public void PicksOnlyTheInstalledEdition(string edition)
    {
        var update = AppUpdate.FindRelease(Release("v0.3.3"), Installed, edition);
        Assert.NotNull(update);
        Assert.Equal(new Version(0, 3, 3), update.Version);
        Assert.Equal($"HassAmp-0.3.3-{edition}-win-x64.zip", update.FileName);
        Assert.Equal(Hash, update.Digest);
    }

    [Fact]
    public void IgnoresDraftsPreviewsAndOlderVersions()
    {
        Assert.Null(AppUpdate.FindRelease(Release("v0.3.3", draft: true), Installed, "compact"));
        Assert.Null(AppUpdate.FindRelease(Release("v0.3.3", preview: true), Installed, "compact"));
        Assert.Null(AppUpdate.FindRelease(Release("v0.3.2"), Installed, "compact"));
        Assert.Null(AppUpdate.FindRelease(Release("v0.2.10"), Installed, "compact"));
    }

    [Fact]
    public void RequiresTheExactTagPackageAndChecksum()
    {
        Assert.Throws<InvalidDataException>(() => AppUpdate.FindRelease(Release("v0.3.3-beta"), Installed, "compact"));
        Assert.Throws<InvalidOperationException>(() => AppUpdate.FindRelease(Release("v0.3.4"), Installed, "compact"));
        var missing = Release("v0.3.3").Replace(Hash, "");
        Assert.Throws<InvalidDataException>(() => AppUpdate.FindRelease(missing, Installed, "compact"));
    }

    [Fact]
    public void RejectsUnverifiedBytesBeforeWritingToDisk()
    {
        var file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var update = new AppUpdate(new Version(0, 3, 3), "test.zip", Hash);
        Assert.Throws<InvalidDataException>(() => update.Extract([1, 2, 3], file));
        Assert.False(File.Exists(file));
    }

    [Theory]
    [InlineData("../HassAmp.exe")]
    [InlineData("Other.exe")]
    public void NeverExtractsOtherPaths(string name)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true)) zip.CreateEntry(name);
        var bytes = stream.ToArray();
        var update = new AppUpdate(new Version(0, 3, 3), "test.zip", Convert.ToHexString(SHA256.HashData(bytes)));
        var file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Assert.Throws<InvalidOperationException>(() => update.Extract(bytes, file));
        Assert.False(File.Exists(file));
    }
}
