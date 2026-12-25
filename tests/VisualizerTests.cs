using System.Buffers.Binary;
using System.Text.Json;
using HassAmp.Classic;
using HassAmp.HomeAssistant;

namespace HassAmp.Tests;

public sealed class VisualizerTests
{
    [Theory]
    [InlineData("d5369777_music_assistant", true)]
    [InlineData("d5369777_music_assistant_beta", true)]
    [InlineData("other_app", false)]
    [InlineData("xyz_music_assistant/other", false)]
    public void FindsOnlyMusicAssistantPanels(string addon, bool found)
    {
        var panels = JsonSerializer.SerializeToElement(new { app = new { config = new { addon } } });
        Assert.Equal(found ? addon : null, HaClient.FindMusicAssistant(panels));
    }

    [Theory]
    [InlineData("radio", "https://fm.example.org/stream", true)]
    [InlineData("track", "https://fm.example.org/stream", false)]
    [InlineData("radio", "https://fm.example.org/stream?key=123", false)]
    [InlineData("radio", "file:///music.mp3", false)]
    [InlineData("radio", "http://127.0.0.1/music", false)]
    [InlineData("radio", "http://music.local/music", false)]
    [InlineData("radio", "https://user@fm.example.org/music", false)]
    public void OnlyUsesDirectRadioStreams(string type, string url, bool allowed)
    {
        var media = new { media_type = type, provider_mappings = new[] { new { provider_domain = "builtin", item_id = url } } };
        var queue = JsonSerializer.SerializeToElement(new { queue_id = "test", active = true, current_item = new { media_item = media } });
        Assert.Equal(allowed ? url : null, HaClient.ReadQueueInfo(queue, "test")!.RadioStream?.AbsoluteUri);
    }

    [Fact]
    public void ReadsTheSelectedQueueFormatAndRecommendation()
    {
        using var doc = JsonDocument.Parse("""
            {"queue_id":"study","active":true,"items":17,"current_index":3,"autoplay_enabled":true,
             "current_item":{"added_by_autoplay":true,"media_item":{"uri":"library://track/8"},
               "streamdetails":{"audio_format":{"channels":2,"sample_rate":44100,"bit_rate":199}}}}
            """);
        Assert.Null(HaClient.ReadQueueInfo(doc.RootElement, "elsewhere"));
        Assert.Equal(new QueueInfo("study", "library://track/8", true, true, 4, 17, 199, 44100, 2),
            HaClient.ReadQueueInfo(doc.RootElement, "study"));
    }

    [Theory]
    [InlineData("flac", 0, null, 307.8, null, true)]
    [InlineData("flac", 0, 24000000, 240, 800, false)]
    [InlineData("mp3", 199, 24000000, 240, 199, false)]
    [InlineData("aac", 0, 24000000, 0, null, false)]
    [InlineData("?", 0, null, 0, null, false)]
    public void UsesSourceRateOrFileAverageWithoutGuessingFromPcm(string codec, int rate, int? size,
        double duration, int? expected, bool variable)
    {
        var stream = new { size, duration, audio_format = new { content_type = codec, bit_rate = rate, sample_rate = 44100, channels = 2 } };
        var data = JsonSerializer.SerializeToElement(new { queue_id = "study", active = true, current_item = new { streamdetails = stream } });
        var track = HaClient.ReadQueueInfo(data, "study");
        Assert.NotNull(track);
        Assert.Equal(expected, track.BitRate);
        Assert.Equal(variable, track.VariableBitRate);
        Assert.Equal(44100, track.SampleRate);
    }

    [Fact]
    public void QueueEntriesKeepTheirOwnIdsWhenTheSameTrackAppearsTwice()
    {
        using var doc = JsonDocument.Parse("""
            [{"name":"Song","queue_item_id":"one","media_item":{"uri":"library://track/8"},"duration":180.5},
             {"name":"Song","queue_item_id":"two","media_item":{"uri":"library://track/8"},"added_by_autoplay":true}]
            """);
        var items = HaClient.ReadQueueItems(doc.RootElement).ToArray();
        Assert.Equal("one", items[0].QueueItemId);
        Assert.Equal("two", items[1].QueueItemId);
        Assert.Equal(items[0].ContentId, items[1].ContentId);
        Assert.Equal(180.5, items[0].Duration);
        Assert.True(items[1].Recommended);
        Assert.Null(items[1].Duration);
    }

    [Fact]
    public void PlaysOnlyFramesDueOnTheServerClock()
    {
        var buffer = new WaveformBuffer();
        buffer.Push(Packet(5_000_000, 12));
        buffer.Push(Packet(5_030_000, 24));
        Assert.Null(buffer.Read(500_000));
        buffer.Synchronize(499_000, 5_000_000, 501_000);
        Assert.Null(buffer.Read(499_999));
        Assert.Equal(12, buffer.Read(500_000)![0]);
        Assert.Equal(12, buffer.Read(529_999)![0]);
        Assert.Equal(24, buffer.Read(530_000)![0]);
        Assert.Null(buffer.Read(710_000));
    }

    [Fact]
    public void SeekClearsCurrentAndFutureAudioAndIgnoresMalformedFrames()
    {
        var buffer = new WaveformBuffer();
        buffer.Synchronize(0, 0, 0);
        buffer.Push(Packet(1, 12));
        buffer.Push(Packet(500, 15));
        Assert.NotNull(buffer.Read(1));
        buffer.Clear();
        buffer.Push([22, 0, 1]);
        var other = Packet(2, 12);
        other[0] = 17;
        buffer.Push(other);
        Assert.Null(buffer.Read(500));
        buffer.Push(Packet(550, 42));
        Assert.Equal(42, buffer.Read(550)![0]);
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(20, 8)]
    [InlineData(310, 17)]
    public void ToneLightsItsOwnFrequencyBand(int bin, int band)
    {
        var analyzer = new SpectrumAnalyzer();
        analyzer.Update(Tone(bin, 80));
        Assert.Equal(band, Array.IndexOf(analyzer.Levels, analyzer.Levels.Max()));
        Assert.True(analyzer.Levels[band] >= 14);
        Assert.True(analyzer.Wave.Max() > analyzer.Wave.Min());
    }

    [Fact]
    public void SilenceLetsThePeaksFallAndDisconnectClearsImmediately()
    {
        var analyzer = new SpectrumAnalyzer();
        analyzer.Update(Tone(8, 60));
        analyzer.Update(Tone(8, 0));
        Assert.True(analyzer.Peaks[5] > analyzer.Levels[5]);
        for (var i = 0; i < 40; i++) analyzer.Update(Tone(8, 0));
        Assert.All(analyzer.Levels.Concat(analyzer.Wave).Concat(analyzer.Peaks), n => Assert.Equal(0, n));
        analyzer.Update(Tone(8, 60));
        analyzer.Update(null);
        Assert.False(analyzer.HasFrame);
        Assert.All(analyzer.Levels.Concat(analyzer.Wave).Concat(analyzer.Peaks), n => Assert.Equal(0, n));
    }

    [Fact]
    public void ThinBandsResolveTonesWithinOneThickBandWithoutChangingTheWave()
    {
        var lower = new SpectrumAnalyzer();
        var upper = new SpectrumAnalyzer();
        lower.Update(Tone(290, 80));
        upper.Update(Tone(370, 80));
        Assert.Equal(17, Array.IndexOf(lower.Levels, lower.Levels.Max()));
        Assert.Equal(17, Array.IndexOf(upper.Levels, upper.Levels.Max()));
        var wave = lower.Wave.ToArray();

        lower.Configure(true, true, 2, 2);
        upper.Configure(true, true, 2, 2);
        Assert.Equal(75, lower.Levels.Length);
        Assert.True(Array.IndexOf(lower.Levels, lower.Levels.Max()) < Array.IndexOf(upper.Levels, upper.Levels.Max()));
        Assert.Equal(wave, lower.Wave);
        lower.Configure(false, true, 2, 2);
        Assert.Equal(19, lower.Levels.Length);
        Assert.Equal(17, Array.IndexOf(lower.Levels, lower.Levels.Max()));
    }

    [Theory]
    [InlineData(false, 19)]
    [InlineData(false, 18)]
    [InlineData(false, 13)]
    [InlineData(true, 75)]
    [InlineData(true, 71)]
    [InlineData(true, 38)]
    public void EachDisplayIncludesTheTopFrequencyBand(bool thin, int columns)
    {
        var analyzer = new SpectrumAnalyzer();
        analyzer.Configure(thin, true, 2, 2);
        analyzer.Update(Tone(510, 80));
        var last = analyzer.Band(columns - 1, columns);
        Assert.True(last.Level >= 14);
        Assert.Equal(last.Level, last.Peak);
        Assert.Equal(0, analyzer.Band(0, columns).Level);
    }

    [Fact]
    public void EachSpeedChangesOnlyItsOwnFalloff()
    {
        static (double Level, double Peak) Falling(int bars, int peaks)
        {
            var analyzer = new SpectrumAnalyzer();
            analyzer.Configure(false, true, bars, peaks);
            analyzer.Update(Tone(8, 80));
            analyzer.Update(Tone(8, 0));
            analyzer.Update(Tone(8, 0));
            return analyzer.Band(5, 19);
        }

        for (var speed = 1; speed <= 4; speed++)
        {
            var a = Falling(speed - 1, 2);
            var b = Falling(speed, 2);
            Assert.True(a.Level > b.Level);
            Assert.Equal(a.Peak, b.Peak);
            var c = Falling(2, speed - 1);
            var d = Falling(2, speed);
            Assert.Equal(c.Level, d.Level);
            Assert.True(c.Peak > d.Peak);
        }
    }

    [Fact]
    public void PeakFallAcceleratesOncePerNewFrameAndTogglingClearsOldPeaks()
    {
        var analyzer = new SpectrumAnalyzer();
        analyzer.Update(Tone(8, 80));
        var start = analyzer.Peaks[5];
        var silence = Tone(8, 0);
        analyzer.Update(silence);
        var first = analyzer.Peaks[5];
        analyzer.Update(silence);
        Assert.Equal(first, analyzer.Peaks[5]);
        analyzer.Update(Tone(8, 0));
        Assert.True(first - analyzer.Peaks[5] > start - first);

        analyzer.Configure(false, false, 2, 2);
        analyzer.Update(Tone(8, 0));
        Assert.All(analyzer.Peaks, peak => Assert.Equal(0, peak));
        analyzer.Configure(false, true, 2, 2);
        Assert.Equal(analyzer.Levels, analyzer.Peaks);
        Assert.True(analyzer.Peaks[5] < first);
    }

    private static byte[] Tone(int bin, int amplitude) => Enumerable.Range(0, 1024)
        .Select(i => (byte)Math.Round(128 + amplitude * Math.Sin(i * Math.Tau * bin / 1024))).ToArray();

    private static byte[] Packet(long timestamp, byte first)
    {
        var data = new byte[1033];
        data[0] = 22;
        BinaryPrimitives.WriteInt64BigEndian(data.AsSpan(1), timestamp);
        data[9] = first;
        return data;
    }
}
