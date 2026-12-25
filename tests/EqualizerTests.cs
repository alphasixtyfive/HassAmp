using System.Text.Json.Nodes;
using HassAmp.HomeAssistant;

namespace HassAmp.Tests;

public sealed class EqualizerTests
{
    private static JsonObject DefaultChain() => JsonNode.Parse("""
        {"enabled":false,"preset_id":null,"filters":[
          {"type":"gain","gain":0.0,"enabled":true},
          {"type":"safety_limiter","ceiling":-2.0,"enabled":true}]}
        """)!.AsObject();

    [Fact]
    public void RoundTripsTenBandsAndPreservesTheLimiter()
    {
        var config = DefaultChain();
        var flat = EqualizerSettings.Read(config)!;
        Assert.False(flat.Enabled);
        var next = new EqualizerSettings(true, -3, [-1, 0, 1, 2, 3, 0, -2, 0, 0, 2]);
        next.Apply(config, flat);
        var actual = EqualizerSettings.Read(JsonNode.Parse(config.ToJsonString())!.AsObject())!;
        Assert.True(next.Matches(actual));
        Assert.Equal(-2, (double)config["filters"]![2]!["ceiling"]!);
        Assert.Throws<InvalidOperationException>(() => flat.Apply(config, flat));
        flat.Apply(config, actual);
        Assert.True(flat.Matches(EqualizerSettings.Read(config)!));
        Assert.Equal(3, config["filters"]!.AsArray().Count);
    }

    [Fact]
    public void RefusesCustomCurvesAndPresets()
    {
        var config = DefaultChain();
        var flat = EqualizerSettings.Read(config)!;
        config["preset_id"] = "studio";
        Assert.Null(EqualizerSettings.Read(config));
        config["preset_id"] = null;
        flat.Apply(config, flat);
        config["filters"]![1]!["bands"]![4]!["frequency"] = 999.0;
        Assert.Null(EqualizerSettings.Read(config));
        Assert.Throws<InvalidOperationException>(() => flat.Apply(config, flat));
    }

    [Fact]
    public void RejectsInvalidLevelsBeforeChangingAnything()
    {
        var config = DefaultChain();
        var flat = EqualizerSettings.Read(config)!;
        var hot = flat with { Preamp = 13 };
        Assert.Throws<ArgumentException>(() => hot.Apply(config, flat));
        Assert.True(JsonNode.DeepEquals(DefaultChain(), config));
    }
}
