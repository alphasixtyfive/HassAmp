using System.IO.Compression;
using HassAmp.Classic;

namespace HassAmp.Tests;

public sealed class SkinArchiveTests
{
    [Fact]
    public void OriginalSkinProvidesTheMainWindowWithoutAnInternetConnection()
    {
        var archive = SkinArchive.ReadFile(Path.Combine(AppContext.BaseDirectory, "base-2.91.wsz"));
        var sheets = SkinArchive.ReadImages(archive);
        Assert.Equal(275, BitConverter.ToInt32(sheets["main"], 18));
        Assert.Equal(116, BitConverter.ToInt32(sheets["main"], 22));
        Assert.Contains("text", sheets.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("pledit", sheets.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(0x00ff00, SkinArchive.ReadColors(archive)["Normal"]);
    }

    [Fact]
    public void ReadsOnlyTheExpectedNamesRegardlessOfCaseAndFolder()
    {
        var bytes = Archive("Theme/Main.BMP", "Theme/CButtons.bmp", "../unrelated.bmp", "plugin.dll");
        Assert.Equal(2, SkinArchive.ReadImages(bytes).Count);
    }

    [Theory]
    [InlineData("main.bmp")]
    [InlineData("cbuttons.bmp")]
    [InlineData("main.bmp", "MAIN.BMP", "cbuttons.bmp")]
    [InlineData("main.bmp", "cbuttons.bmp", "oversized/text.bmp")]
    public void RejectsIncompleteAmbiguousOrOversizedSkins(params string[] entries) =>
        Assert.Throws<InvalidDataException>(() => SkinArchive.ReadImages(Archive(entries)));

    private static byte[] Archive(params string[] entries)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in entries)
            {
                using var file = zip.CreateEntry(name).Open();
                file.Write("BM"u8);
                file.Write(new byte[name.StartsWith("oversized/") ? 1024 * 1024 : 32]);
            }
        }
        return stream.ToArray();
    }
}
