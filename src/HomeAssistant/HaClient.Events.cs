using System.Runtime.CompilerServices;
using System.Text.Json;

namespace HassAmp.HomeAssistant;

public sealed partial class HaClient
{
    public async IAsyncEnumerable<MediaPlayerState?> WatchPlayerAsync(string entityId,
        [EnumeratorCancellation] CancellationToken ct)
    {
        ValidateMediaPlayerId(entityId);
        using var setup = CancellationTokenSource.CreateLinkedTokenSource(ct);
        setup.CancelAfter(TimeSpan.FromSeconds(10));
        await using var socket = await HaWebSocket.ConnectAsync(_http.BaseAddress!, _token, setup.Token).ConfigureAwait(false);
        await socket.SendAsync(new { id = 1, type = "subscribe_entities", entity_ids = new[] { entityId } },
            setup.Token).ConfigureAwait(false);
        await socket.ReadResultAsync(1, setup.Token).ConfigureAwait(false);

        var player = new PlayerSnapshot(entityId);
        MediaPlayerState? previous = null;
        while (true)
        {
            var message = await socket.ReadAsync(setup.Token).ConfigureAwait(false);
            if (HaWebSocket.MessageType(message) != "event" || NumberProperty(message, "id") != 1) continue;
            setup.CancelAfter(Timeout.Infinite);
            var state = player.Apply(message.GetProperty("event"));
            previous = await WithRadioQueueAsync(entityId, state, previous, ct).ConfigureAwait(false);
            yield return previous;
        }
    }

    // subscribe_entities sends one full state, then only the changed and removed attributes.
    internal sealed class PlayerSnapshot(string entityId)
    {
        private readonly Dictionary<string, JsonElement> _attributes = [];
        private string? _state;

        public MediaPlayerState? Apply(JsonElement update)
        {
            if (update.TryGetProperty("a", out var added) && added.TryGetProperty(entityId, out var full))
            {
                _attributes.Clear();
                _state = null;
                Merge(full);
            }
            if (update.TryGetProperty("c", out var changed) && changed.TryGetProperty(entityId, out var diff))
            {
                if (diff.TryGetProperty("+", out var patch)) Merge(patch);
                if (diff.TryGetProperty("-", out var minus) && minus.TryGetProperty("a", out var removed))
                    foreach (var name in removed.EnumerateArray()) _attributes.Remove(name.GetString()!);
            }
            if (update.TryGetProperty("r", out var deleted) && deleted.EnumerateArray().Any(id => id.GetString() == entityId))
            {
                _attributes.Clear();
                _state = null;
            }
            return _state == null ? null : ReadMediaPlayerState(entityId, _state, JsonSerializer.SerializeToElement(_attributes));
        }

        private void Merge(JsonElement patch)
        {
            _state = StringProperty(patch, "s") ?? _state;
            if (patch.TryGetProperty("a", out var attributes))
                foreach (var attribute in attributes.EnumerateObject()) _attributes[attribute.Name] = attribute.Value;
        }
    }
}
