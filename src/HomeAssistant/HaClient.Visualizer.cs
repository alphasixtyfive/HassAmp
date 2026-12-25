using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HassAmp.HomeAssistant;

public sealed record QueueInfo(string Id, string? ContentId, bool? Autoplay, bool Recommended,
    int? Number, int? Count, int? BitRate, int? SampleRate, int? Channels, string? ItemId = null)
{
    public string? Codec { get; init; }
    public Uri? RadioStream { get; init; }
    public bool VariableBitRate => BitRate is null && Codec == "FLAC";
}

public sealed partial class HaClient
{
    private sealed record Ingress(string Path, string Session, long Expires);
    private readonly SemaphoreSlim _ingressLock = new(1, 1);
    private Ingress? _ingress;

    private async Task<Ingress> IngressAsync(CancellationToken ct)
    {
        await _ingressLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_ingress is { } saved && saved.Expires > Environment.TickCount64) return saved;
            var (path, session) = await UseMediaWebSocketAsync(GetIngressAsync, ct).ConfigureAwait(false);
            return _ingress = new(path.TrimEnd('/'), session, Environment.TickCount64 + 600_000);
        }
        finally { _ingressLock.Release(); }
    }

    public async Task<QueueInfo?> GetQueueInfoAsync(string queueId, CancellationToken ct)
    {
        using var result = await MusicAssistantAsync("player_queues/get", new { queue_id = queueId }, ct);
        return ReadQueueInfo(result.RootElement, queueId);
    }

    internal static QueueInfo? ReadQueueInfo(JsonElement queue, string queueId)
    {
        if (StringProperty(queue, "queue_id") != queueId || BooleanProperty(queue, "active") != true ||
            !queue.TryGetProperty("current_item", out var item) || item.ValueKind != JsonValueKind.Object)
            return null;
        item.TryGetProperty("media_item", out var track);
        var format = item.TryGetProperty("streamdetails", out var stream) && stream.ValueKind == JsonValueKind.Object &&
            stream.TryGetProperty("audio_format", out var audio) ? audio : default;
        // Music Assistant reports source kbps. Zero means unknown, especially for FLAC.
        var rate = NumberProperty(format, "bit_rate");
        if (rate is null or <= 0)
        {
            var average = MediaNumber(stream, "size") * 8 / MediaNumber(stream, "duration") / 1000;
            rate = average is >= 1 and < 10000 ? (int)Math.Round(average.Value) : null;
        }
        return new(queueId, StringProperty(track, "uri"), BooleanProperty(queue, "autoplay_enabled"),
            BooleanProperty(item, "added_by_autoplay") == true, NumberProperty(queue, "current_index") + 1,
            NumberProperty(queue, "items"), rate, NumberProperty(format, "sample_rate"),
            NumberProperty(format, "channels"), StringProperty(item, "queue_item_id"))
        {
            Codec = StringProperty(format, "content_type")?.ToUpperInvariant(),
            RadioStream = RadioStation(track)
        };
    }

    private static Uri? RadioStation(JsonElement track)
    {
        if (StringProperty(track, "media_type") != "radio" ||
            !track.TryGetProperty("provider_mappings", out var mappings) || mappings.ValueKind != JsonValueKind.Array)
            return null;
        foreach (var source in mappings.EnumerateArray())
        {
            if (StringProperty(source, "provider_domain") == "builtin" &&
                Uri.TryCreate(StringProperty(source, "item_id"), UriKind.Absolute, out var uri) &&
                uri.Scheme is "http" or "https" && uri.HostNameType == UriHostNameType.Dns &&
                uri.Host.Contains('.') && !uri.IsLoopback && uri.UserInfo.Length == 0 &&
                !uri.Host.EndsWith(".local", StringComparison.Ordinal) && !uri.Host.EndsWith(".lan", StringComparison.Ordinal) &&
                !uri.Host.EndsWith(".home.arpa", StringComparison.Ordinal) &&
                uri.Query.Length == 0 && uri.Fragment.Length == 0)
                return uri;
        }
        return null;
    }

    public async Task SetAutoplayAsync(string queueId, bool enabled, CancellationToken ct)
    {
        using var result = await MusicAssistantAsync("player_queues/autoplay",
            new { queue_id = queueId, autoplay_enabled = enabled }, ct);
    }

    private async Task<JsonDocument> MusicAssistantAsync(string command, object args, CancellationToken ct)
    {
        var ingress = await IngressAsync(ct).ConfigureAwait(false);
        using var request = new HttpRequestMessage(HttpMethod.Post, ingress.Path + "/api");
        request.Headers.Add("Cookie", "ingress_session=" + ingress.Session);
        request.Content = JsonContent.Create(new { message_id = "hassamp", command, args });
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        if ((int)response.StatusCode is 401 or 403) Interlocked.CompareExchange(ref _ingress, null, ingress);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        return body.Length == 0 ? JsonDocument.Parse("null") : JsonDocument.Parse(body);
    }

    // Use the same scoped ingress session as the Home Assistant sidebar.
    // The long-lived HA token never goes to the Music Assistant web server.
    internal async Task<ClientWebSocket> ConnectVisualizerAsync(string queueId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queueId);
        var ingress = await IngressAsync(ct).ConfigureAwait(false);
        var server = _http.BaseAddress!;
        var target = new UriBuilder(server)
        {
            Scheme = server.Scheme == "https" ? "wss" : "ws",
            Path = ingress.Path + "/milkdrop_visualizer",
            Query = "player=" + Uri.EscapeDataString(queueId)
        };
        var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Cookie", "ingress_session=" + ingress.Session);
        socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);
        socket.Options.KeepAliveTimeout = TimeSpan.FromSeconds(15);
        try
        {
            await socket.ConnectAsync(target.Uri, _http, ct).ConfigureAwait(false);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static async Task<(string Path, string Session)> GetIngressAsync(HaWebSocket socket, CancellationToken ct)
    {
        await socket.SendAsync(new { id = 1, type = "get_panels" }, ct).ConfigureAwait(false);
        var panels = await socket.ReadResultAsync(1, ct, MaximumBrowseMessageBytes).ConfigureAwait(false);
        var slug = FindMusicAssistant(panels) ?? throw new NotSupportedException();

        await socket.SendAsync(new { id = 2, type = "supervisor/ingress/info", slug }, ct).ConfigureAwait(false);
        var info = await socket.ReadResultAsync(2, ct, allowUnsupported: true).ConfigureAwait(false);
        var path = StringProperty(info, "ingress_url");
        if (path == null || !IngressPath().IsMatch(path)) throw new InvalidDataException();

        await socket.SendAsync(new { id = 3, type = "supervisor/ingress/session", slug }, ct).ConfigureAwait(false);
        var result = await socket.ReadResultAsync(3, ct, allowUnsupported: true).ConfigureAwait(false);
        var session = StringProperty(result, "session");
        if (string.IsNullOrWhiteSpace(session) || session.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '=')))
            throw new InvalidDataException();
        return (path, session);
    }

    internal static string? FindMusicAssistant(JsonElement panels)
    {
        if (panels.ValueKind != JsonValueKind.Object) return null;
        foreach (var panel in panels.EnumerateObject())
        {
            if (panel.Value.ValueKind != JsonValueKind.Object || !panel.Value.TryGetProperty("config", out var config))
                continue;
            var slug = StringProperty(config, "addon");
            if (slug != null && MusicAssistantSlug().IsMatch(slug)) return slug;
        }
        return null;
    }

    [GeneratedRegex(@"\A[a-z0-9]+_music_assistant(?:_beta|_dev|_nightly)?\z")]
    private static partial Regex MusicAssistantSlug();

    [GeneratedRegex(@"\A/api/hassio_ingress/[a-zA-Z0-9_-]+/?\z")]
    private static partial Regex IngressPath();
}
