using System.Text.Json;
using System.Text.Json.Nodes;

namespace HassAmp.HomeAssistant;

public sealed record EqualizerSettings(bool Enabled, double Preamp, double[] Bands)
{
    public static readonly int[] Frequencies = [60, 170, 310, 600, 1000, 3000, 6000, 12000, 14000, 16000];

    internal bool Matches(EqualizerSettings other) =>
        Enabled == other.Enabled && Preamp == other.Preamp && Bands.SequenceEqual(other.Bands);

    private static bool InRange(double gain) => gain is >= -12 and <= 12;

    // Only take over a flat default chain or a curve with our exact band layout.
    internal static EqualizerSettings? Read(JsonObject config)
    {
        if (config["preset_id"] != null || config["enabled"] == null ||
            (double?)config["input_gain"] is not (null or 0) || (double?)config["output_gain"] is not (null or 0) ||
            config["filters"] is not JsonArray filters) return null;
        var gains = new double[Frequencies.Length];
        double preamp = 0;
        bool curve = false;
        for (int i = 0; i < filters.Count; i++)
        {
            var filter = filters[i];
            if (filter == null || (bool?)filter["enabled"] != true) return null;
            switch ((string?)filter["type"])
            {
                case "gain" when i == 0:
                    if ((double?)filter["gain"] is not double gain || !InRange(gain)) return null;
                    preamp = gain;
                    break;
                case "safety_limiter" when i == filters.Count - 1:
                    break;
                case "parametric_eq" when !curve:
                    if (filter["bands"] is not JsonArray bands || bands.Count != gains.Length) return null;
                    for (int j = 0; j < bands.Count; j++)
                    {
                        var band = bands[j];
                        if (band == null || (double?)band["frequency"] != Frequencies[j] ||
                            (double?)band["q"] != 1.4 || (string?)band["type"] != "peak" ||
                            (bool?)band["enabled"] != true || (string?)band["channel"] != "ALL" ||
                            (double?)band["gain"] is not double value || !InRange(value)) return null;
                        gains[j] = value;
                    }
                    curve = true;
                    break;
                default: return null;
            }
        }
        if (!curve && preamp != 0) return null;
        return new((bool)config["enabled"]!, preamp, gains);
    }

    internal void Apply(JsonObject config, EqualizerSettings previous)
    {
        if (!previous.Matches(Read(config) ?? throw new InvalidOperationException("Unsupported DSP settings.")))
            throw new InvalidOperationException("Equalizer changed in Music Assistant.");
        if (!InRange(Preamp) || Bands.Length != Frequencies.Length || !Bands.All(InRange))
            throw new ArgumentException("Invalid equalizer gain.");
        config["enabled"] = Enabled;
        var filters = config["filters"]!.AsArray();
        if (filters.Count == 0 || (string?)filters[0]!["type"] != "gain")
            filters.Insert(0, new JsonObject { ["type"] = "gain", ["enabled"] = true });
        filters[0]!["gain"] = Preamp;
        if (filters.Count == 1 || (string?)filters[1]!["type"] != "parametric_eq")
        {
            var bands = new JsonArray();
            foreach (var frequency in Frequencies)
                bands.Add(new JsonObject { ["frequency"] = (double)frequency, ["q"] = 1.4, ["type"] = "peak",
                    ["enabled"] = true, ["channel"] = "ALL" });
            filters.Insert(1, new JsonObject { ["type"] = "parametric_eq", ["enabled"] = true, ["bands"] = bands });
        }
        for (int i = 0; i < Bands.Length; i++) filters[1]!["bands"]![i]!["gain"] = Bands[i];
    }
}

public sealed partial class HaClient
{
    private async Task<JsonObject?> ReadDspAsync(string playerId, CancellationToken ct)
    {
        var args = new { player_id = playerId };
        using var result = await MusicAssistantAsync("players/get", args, ct);
        var player = result.RootElement;
        if (StringProperty(player, "player_id") != playerId || StringProperty(player, "type") != "player" ||
            BooleanProperty(player, "enabled") != true || BooleanProperty(player, "available") != true ||
            StringProperty(player, "active_group") != null || StringProperty(player, "synced_to") != null ||
            StringProperty(player, "active_source") is string source && source != playerId ||
            player.TryGetProperty("group_members", out var group) && group.ValueKind == JsonValueKind.Array &&
            group.EnumerateArray().Any(member => member.GetString() != playerId && member.GetString() != _displayId)) return null;

        using var dsp = await MusicAssistantAsync("config/players/dsp/get", args, ct);
        return JsonNode.Parse(dsp.RootElement.GetRawText()) as JsonObject;
    }

    public async Task<EqualizerSettings?> GetEqualizerAsync(string playerId, CancellationToken ct)
    {
        var config = await ReadDspAsync(playerId, ct);
        return config == null ? null : EqualizerSettings.Read(config);
    }

    public async Task<EqualizerSettings> SetEqualizerAsync(string playerId, EqualizerSettings previous,
        EqualizerSettings next, CancellationToken ct)
    {
        var config = await ReadDspAsync(playerId, ct) ?? throw new InvalidOperationException("Player changed.");
        next.Apply(config, previous);
        using var result = await MusicAssistantAsync("config/players/dsp/save", new { player_id = playerId, config }, ct);
        if (JsonNode.Parse(result.RootElement.GetRawText()) is JsonObject saved &&
            EqualizerSettings.Read(saved) is { } actual && next.Matches(actual)) return actual;
        throw new InvalidDataException("Music Assistant did not confirm the equalizer settings.");
    }
}
