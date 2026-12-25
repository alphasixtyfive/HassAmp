using System.Diagnostics;
using System.Net.WebSockets;
using System.Text.Json;

namespace HassAmp.HomeAssistant;

// A Sendspin display has no speaker, transport controls or audio connection.
public sealed class RadioSpectrum : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly WaveformBuffer _buffer = new();
    private volatile string? _error;

    public string? Error => _error;
    public Task Completion { get; }
    public byte[]? Read() => _buffer.Read(Now);
    internal static long Now => (long)(Stopwatch.GetTimestamp() * (1_000_000d / Stopwatch.Frequency));

    public RadioSpectrum(HaClient client, string playerId)
    {
        var ct = _stop.Token;
        Completion = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    _error = null;
                    await client.FollowRadioAsync(playerId, _buffer, ct);
                }
                catch (Exception) when (ct.IsCancellationRequested) { return; }
                catch (NotSupportedException)
                {
                    _error = "Radio bars need a single compatible Sendspin player.";
                    return;
                }
                catch (Exception) { _error = "Sendspin unavailable. Retrying…"; }
                finally { _buffer.Clear(resetClock: true); }
                try { await Task.Delay(TimeSpan.FromSeconds(30), ct); }
                catch (OperationCanceledException) { return; }
            }
        });
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }
}

public sealed partial class HaClient
{
    private volatile string? _displayId;

    internal static bool CanFollow(JsonElement player, string id) =>
        StringProperty(player, "player_id") == id && StringProperty(player, "type") == "player" &&
        StringProperty(player, "provider") == "sendspin" && BooleanProperty(player, "available") == true &&
        StringProperty(player, "active_source") == id && StringProperty(player, "synced_to") == null &&
        StringProperty(player, "active_group") == null &&
        player.TryGetProperty("group_members", out var members) && members.ValueKind == JsonValueKind.Array &&
        members.EnumerateArray().All(member => member.GetString() == id);

    internal async Task FollowRadioAsync(string playerId, WaveformBuffer frames, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var setup = timeout.Token;
        var room = new { player_id = playerId };
        using var original = await MusicAssistantAsync("players/get", room, setup);
        if (!CanFollow(original.RootElement, playerId)) throw new NotSupportedException();

        using var socket = await ConnectIngressAsync("/sendspin", "", setup);
        var id = Guid.NewGuid().ToString();
        var data = new byte[16384];
        var joining = false;
        try
        {
            await Send(new { type = "auth", ingress_client_key = id }, setup);
            await Expect("auth_ok");
            await Send(new
            {
                type = "client/hello",
                payload = new Dictionary<string, object>
                {
                    ["version"] = 1, ["client_id"] = id, ["name"] = "HassAmp Spectrum",
                    ["supported_roles"] = new[] { "visualizer@v1" },
                    ["visualizer@v1_support"] = new { buffer_capacity = 65536 },
                    ["unpaired_access"] = new { enabled = false }
                }
            }, setup);
            var hello = await Expect("server/hello");
            if (!hello.GetProperty("payload").GetProperty("active_roles").EnumerateArray()
                .Any(role => role.GetString() == "visualizer@v1")) throw new NotSupportedException();
            await Send(new
            {
                type = "client/state",
                payload = new
                {
                    available = true,
                    visualizer = new
                    {
                        types = new[] { "spectrum" }, rate_max = 36,
                        spectrum = new { n_disp_bins = 75, scale = "log", f_min = 40, f_max = 16000 }
                    }
                }
            }, setup);

            // Music Assistant registers the session asynchronously. Never join two speakers.
            for (var attempt = 0; ; attempt++)
            {
                await Task.Delay(250, setup);
                using var status = await MusicAssistantAsync("players/get", room, setup);
                var player = status.RootElement;
                if (!CanFollow(player, playerId)) throw new NotSupportedException();
                if (player.TryGetProperty("can_group_with", out var peers) &&
                    peers.EnumerateArray().Any(member => member.GetString() == id)) break;
                if (attempt >= 15) throw new NotSupportedException();
            }
            using var display = await MusicAssistantAsync("players/get", new { player_id = id }, setup);
            if (StringProperty(display.RootElement, "type") != "visualizer" ||
                StringProperty(display.RootElement, "player_id") != id ||
                StringProperty(display.RootElement, "synced_to") != null) throw new NotSupportedException();

            _displayId = id;
            joining = true;
            using var joined = await MusicAssistantAsync("players/cmd/group",
                new { player_id = id, target_player = playerId }, setup);
            long nextSync = 0;
            while (!ct.IsCancellationRequested)
            {
                var now = RadioSpectrum.Now;
                if (now >= nextSync)
                {
                    await Send(new { type = "client/time", payload = new { client_transmitted = now } }, ct);
                    nextSync = now + 10_000_000;
                }
                var size = await Receive(ct);
                if (data[0] == 19) frames.PushSpectrum(data.AsSpan(0, size));
                else if (data[0] == '{')
                {
                    using var json = JsonDocument.Parse(data.AsMemory(0, size));
                    HandleSendspinMessage(json.RootElement, frames, RadioSpectrum.Now);
                }
            }
        }
        finally
        {
            // Detach only this ephemeral display, including on a stop midway through joining.
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            if (joining)
            {
                try
                {
                    using var removed = await MusicAssistantAsync("players/cmd/ungroup", new { player_id = id }, cleanup.Token);
                }
                catch (Exception) { /* Disconnection also removes session-only displays. */ }
                _displayId = null;
            }
            if (socket.State == WebSocketState.Open)
            {
                try
                {
                    await Send(new { type = "client/goodbye", payload = new { reason = "shutdown" } }, cleanup.Token);
                    await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", cleanup.Token);
                }
                catch (Exception) { /* The remote end may already have closed. */ }
            }
        }

        ValueTask Send(object message, CancellationToken token) => socket.SendAsync(
            JsonSerializer.SerializeToUtf8Bytes(message).AsMemory(), WebSocketMessageType.Text, true, token);

        async Task<JsonElement> Expect(string type)
        {
            var length = await Receive(setup);
            var json = JsonSerializer.Deserialize<JsonElement>(data.AsSpan(0, length));
            if (StringProperty(json, "type") != type) throw new NotSupportedException();
            return json;
        }

        async Task<int> Receive(CancellationToken token)
        {
            var size = 0;
            ValueWebSocketReceiveResult part;
            do
            {
                if (size == data.Length) throw new InvalidDataException();
                // Cancelling ReceiveAsync directly aborts the socket before client/goodbye.
                part = await socket.ReceiveAsync(data.AsMemory(size), CancellationToken.None)
                    .AsTask().WaitAsync(TimeSpan.FromSeconds(15), token);
                if (part.MessageType == WebSocketMessageType.Close) throw new WebSocketException();
                size += part.Count;
            } while (!part.EndOfMessage);
            return size;
        }
    }

    internal static void HandleSendspinMessage(JsonElement message, WaveformBuffer frames, long received)
    {
        message.TryGetProperty("payload", out var payload);
        switch (StringProperty(message, "type"))
        {
            case "server/time":
                var sent = payload.GetProperty("client_transmitted").GetInt64();
                var arrived = payload.GetProperty("server_received").GetInt64();
                var left = payload.GetProperty("server_transmitted").GetInt64();
                frames.Synchronize(sent, arrived + (left - arrived) / 2, received);
                break;
            case "stream/clear" when payload.ValueKind == JsonValueKind.Object &&
                payload.TryGetProperty("from_timestamp", out var from) && from.ValueKind == JsonValueKind.Number &&
                from.TryGetInt64(out var stamp):
                frames.ClearFrom(stamp);
                break;
            case "stream/clear":
            case "stream/end":
            case "stream/start":
                frames.Clear();
                break;
            case "server/goodbye":
                throw new WebSocketException();
        }
    }
}
