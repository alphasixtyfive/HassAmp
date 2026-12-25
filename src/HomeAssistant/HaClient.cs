using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HassAmp.HomeAssistant;

public sealed record Player(string EntityId, string Name, string State);

public sealed partial class HaClient : IDisposable
{
    private static readonly SocketsHttpHandler SharedTransport = new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    };
    private readonly HttpClient _http;
    private readonly string _token;

    public HaClient(Uri server, string token, HttpMessageHandler? handler = null)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw new ArgumentException("Paste the complete access token without spaces or line breaks.", nameof(token));
        _token = token;
        _http = new(handler ?? SharedTransport, disposeHandler: handler is not null)
        {
            BaseAddress = ServerAddress.Parse(server.AbsoluteUri),
            Timeout = TimeSpan.FromSeconds(20)
        };
    }

    [GeneratedRegex(@"\Amedia_player\.[a-z0-9_]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlayerId();

    public async Task<IReadOnlyList<Player>> GetPlayersAsync(CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(_http.Timeout);
        var token = deadline.Token;
        using var request = Authorized(HttpMethod.Get, "api/states");
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        var players = new List<Player>();
        await foreach (var item in JsonSerializer.DeserializeAsyncEnumerable<JsonElement>(stream, cancellationToken: token))
        {
            var id = StringProperty(item, "entity_id");
            if (id is null || !PlayerId().IsMatch(id)) continue;
            var name = StringProperty(EntityAttributes(item), "friendly_name")?.Trim();
            players.Add(new(id, string.IsNullOrEmpty(name) ? id : name, StringProperty(item, "state") ?? "unknown"));
        }

        return players.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.EntityId, StringComparer.Ordinal).ToArray();
    }

    private async Task<JsonElement?> ReadEntityAsync(string entityId, CancellationToken ct)
    {
        using var request = Authorized(HttpMethod.Get, $"api/states/{entityId}");
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        var item = await response.Content.ReadFromJsonAsync<JsonElement>(ct).ConfigureAwait(false);
        if (StringProperty(item, "entity_id") != entityId)
            throw new InvalidDataException("The server did not return the requested Home Assistant entity.");
        return item;
    }

    private async Task InvokeServiceAsync(string domain, string service, object data, CancellationToken ct)
    {
        using var request = Authorized(HttpMethod.Post, $"api/services/{domain}/{service}");
        request.Content = JsonContent.Create(data);
        using var response = await _http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }

    private static string? StringProperty(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static JsonElement EntityAttributes(JsonElement item) =>
        item.TryGetProperty("attributes", out var attributes) && attributes.ValueKind == JsonValueKind.Object
            ? attributes : default;

    private static int? NumberProperty(JsonElement item, string property) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;

    private HttpRequestMessage Authorized(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        return request;
    }

    public void Dispose() => _http.Dispose();
}
