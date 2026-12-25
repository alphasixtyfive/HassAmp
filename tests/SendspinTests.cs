using System.Buffers.Binary;
using System.Text.Json;
using HassAmp.Classic;
using HassAmp.HomeAssistant;

namespace HassAmp.Tests;

public sealed class SendspinTests
{
    private static byte[] Spectrum(long time, int bin, ushort peak)
    {
        var packet = new byte[159];
        packet[0] = 19;
        BinaryPrimitives.WriteInt64BigEndian(packet.AsSpan(1), time);
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(9 + 2 * bin), peak);
        return packet;
    }

    [Fact]
    public void FollowsTheSpeakerClockInsteadOfDrawingAnEarlyBurst()
    {
        var buffer = new WaveformBuffer();
        buffer.PushSpectrum(Spectrum(14_000_000, 0, 65535));
        buffer.PushSpectrum(Spectrum(14_030_000, 1, 32768));
        Assert.Null(buffer.Read(5_000_000));
        var ping = JsonSerializer.SerializeToElement(new
        {
            type = "server/time",
            payload = new { client_transmitted = 1_000_000, server_received = 10_000_500, server_transmitted = 10_002_500 }
        });
        HaClient.HandleSendspinMessage(ping, buffer, 1_003_000);
        Assert.Null(buffer.Read(4_999_999));
        Assert.Equal(255, buffer.Read(5_000_000)![0]);
        Assert.Equal(128, buffer.Read(5_030_000)![2]);
        Assert.Null(buffer.Read(5_210_000));
    }

    [Fact]
    public void FlushDiscardsOnlyTheScheduledFramesItReplaces()
    {
        var buffer = new WaveformBuffer();
        buffer.Synchronize(0, 0, 0);
        buffer.PushSpectrum(Spectrum(300_000, 0, 65535));
        buffer.PushSpectrum(Spectrum(400_000, 1, 65535));
        var clear = JsonSerializer.SerializeToElement(new { type = "stream/clear", payload = new { from_timestamp = 400_000 } });
        HaClient.HandleSendspinMessage(clear, buffer, 0);
        buffer.PushSpectrum(Spectrum(410_000, 2, 65535));
        Assert.Equal(255, buffer.Read(400_000)![0]);
        Assert.Equal(255, buffer.Read(410_000)![4]);
        HaClient.HandleSendspinMessage(JsonSerializer.SerializeToElement(new { type = "stream/end" }), buffer, 420_000);
        Assert.Null(buffer.Read(420_000));
    }

    [Fact]
    public void RejectsAudioAndIncompleteSpectrumPackets()
    {
        var buffer = new WaveformBuffer();
        buffer.Synchronize(0, 0, 0);
        var packet = Spectrum(0, 0, 65535);
        buffer.PushSpectrum(packet.AsSpan(0, 158));
        packet[0] = 4;
        buffer.PushSpectrum(packet);
        Assert.Null(buffer.Read(0));
    }

    [Fact]
    public void ThinAndThickBarsUseTheSameSpectrumAndNeverInventAnOscilloscope()
    {
        var analyzer = new SpectrumAnalyzer();
        analyzer.UpdateSpectrum(Spectrum(0, 74, ushort.MaxValue)[9..]);
        Assert.Equal(15, analyzer.Levels[^1]);
        Assert.All(analyzer.Levels[..^1], level => Assert.Equal(0, level));
        analyzer.Configure(true, true, 2, 2);
        Assert.Equal(75, analyzer.Levels.Length);
        Assert.Equal(15, analyzer.Levels[74]);
        Assert.All(analyzer.Wave, sample => Assert.Equal(0, sample));
        analyzer.UpdateSpectrum(null);
        Assert.False(analyzer.HasFrame);
        Assert.All(analyzer.Peaks, peak => Assert.Equal(0, peak));
    }

    [Theory]
    [InlineData("sendspin", "study", null, true)]
    [InlineData("sendspin", "other", null, false)]
    [InlineData("sendspin", "study", "bedroom", false)]
    [InlineData("other", "study", null, false)]
    public void OnlyTheSelectedSoloSendspinPlayerCanBeFollowed(string provider, string source, string? member, bool allowed)
    {
        var player = JsonSerializer.SerializeToElement(new
        {
            player_id = "study", type = "player", provider, available = true, active_source = source,
            group_members = member == null ? Array.Empty<string>() : new[] { member }
        });
        Assert.Equal(allowed, HaClient.CanFollow(player, "study"));
        Assert.False(HaClient.CanFollow(player, "other"));
    }
}
