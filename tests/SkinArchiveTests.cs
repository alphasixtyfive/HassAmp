using System.Drawing;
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
        Assert.Empty(SkinArchive.ReadRegions(archive));
        var colors = new uint[24];
        SkinArchive.ReadVisualizerColors(archive, colors);
        Assert.Equal(0xffef3110u, colors[2]);
        Assert.Equal(0xff188408u, colors[17]);
        Assert.Equal(0xffffffffu, colors[18]);
        Assert.Equal(0xff949ca5u, colors[22]);
        Assert.Equal(0xff969696u, colors[23]);
    }

    [Fact]
    public void VisualizerColorsPreserveMissingOrMalformedSlots()
    {
        var archive = TextArchive("Theme/VisColor.TXT", """
            // two background colors, then the spectrum
            0, 1, 2, // trailing comma
            20, 12, 45 // without a comma
            256, 0, 0
            7,8,9,, // doubled comma
            """);
        uint[] colors = [1, 2, 3, 4, 5];
        SkinArchive.ReadVisualizerColors(archive, colors);
        Assert.Equal(new uint[] { 0xff000102, 0xff140c2d, 3, 0xff070809, 5 }, colors);
    }

    [Fact]
    public void RegionsKeepMultiplePolygonsAndSeparateShadeMasks()
    {
        var archive = TextArchive("Theme/REGION.TXT", """
            ; [ignored]
            [Normal]
            NumPoints = 4, 3 ; rectangles and triangles
            PointList = 1,0 275,0 275,116 1,116, 0,10 2,10 2,20
            [WindowShade]
            PointList=10,0,275,0,275,14,10,14
            NumPoints=4
            [Equalizer]
            NumPoints=4
            PointList=0,0 275,0 275,315 0,315
            [EqualizerWS]
            NumPoints=3
            PointList=1,1 5,1 5,14
            """);
        var masks = SkinArchive.ReadRegions(archive);
        Assert.Equal(4, masks.Count);
        Assert.Equal(2, masks["Normal"].Count);
        Assert.Equal(new Point(2, 20), masks["Normal"][1][2]);
        Assert.Equal(new Point(10, 14), masks["WindowShade"][0][3]);
        Assert.Equal(new Point(275, 315), masks["Equalizer"][0][2]);
        Assert.Equal(new Point(5, 14), masks["EqualizerWS"][0][2]);
    }

    [Theory]
    [InlineData("2147483647", "0,0 1,0 1,1")]
    [InlineData("2", "0,0 1,1")]
    [InlineData("3,3", "0,0 1,0 1,1")]
    [InlineData("3", "0,0 276,1 1,1")]
    [InlineData("3", "0,0 1,0 1,1 2")]
    public void InvalidRegionsFallBackToRectangle(string counts, string points)
    {
        var archive = TextArchive("region.txt", $"[Normal]\nNumPoints={counts}\nPointList={points}");
        Assert.Empty(SkinArchive.ReadRegions(archive));
    }

    private static byte[] TextArchive(string name, string text)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        using (var file = zip.CreateEntry(name).Open())
            file.Write(System.Text.Encoding.ASCII.GetBytes(text));
        return stream.ToArray();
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
