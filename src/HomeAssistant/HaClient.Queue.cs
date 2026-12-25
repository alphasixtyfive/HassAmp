using System.Text.Json;

namespace HassAmp.HomeAssistant;

public sealed partial class HaClient
{
    public async Task<IReadOnlyList<MediaBrowseItem>> GetQueueItemsAsync(QueueInfo queue, CancellationToken ct)
    {
        const int pageSize = 150;
        var items = new List<MediaBrowseItem>();
        var offset = 0;
        do
        {
            using var result = await MusicAssistantAsync("player_queues/items",
                new { queue_id = queue.Id, limit = pageSize, offset }, ct);
            var page = result.RootElement;
            if (page.ValueKind != JsonValueKind.Array) throw new InvalidDataException();
            items.AddRange(ReadQueueItems(page));
            if (page.GetArrayLength() < pageSize) break;
            offset += page.GetArrayLength();
        } while (offset < queue.Count);
        return items;
    }

    internal static IEnumerable<MediaBrowseItem> ReadQueueItems(JsonElement page)
    {
        foreach (var row in page.EnumerateArray())
        {
            // Duplicate tracks have distinct queue IDs. Never act on a filtered list index.
            var id = StringProperty(row, "queue_item_id");
            var name = StringProperty(row, "name");
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name)) continue;
            row.TryGetProperty("media_item", out var media);
            var seconds = MediaNumber(row, "duration");
            yield return new MediaBrowseItem(name, StringProperty(media, "uri"), "music", "track", false,
                BooleanProperty(row, "available") != false)
            {
                QueueItemId = id,
                Duration = seconds is > 0 and < int.MaxValue ? seconds : null,
                Recommended = BooleanProperty(row, "added_by_autoplay") == true
            };
        }
    }

    public async Task PlayQueueItemAsync(string queueId, string itemId, CancellationToken ct)
    {
        using var result = await MusicAssistantAsync("player_queues/play_index",
            new { queue_id = queueId, index = itemId, seek_position = 0 }, ct);
    }

    public async Task RemoveQueueItemAsync(string queueId, string itemId, CancellationToken ct)
    {
        using var result = await MusicAssistantAsync("player_queues/delete_item",
            new { queue_id = queueId, item_id_or_index = itemId }, ct);
    }

    public Task EnqueueAsync(string entityId, MediaBrowseItem item, bool next, CancellationToken ct)
    {
        ValidateMediaPlayerId(entityId);
        if (!item.CanPlay || string.IsNullOrWhiteSpace(item.ContentId) || string.IsNullOrWhiteSpace(item.ContentType))
            throw new ArgumentException("Choose a playable item.", nameof(item));
        return InvokeServiceAsync("media_player", "play_media", new
        {
            entity_id = entityId, media_content_id = item.ContentId,
            media_content_type = item.ContentType, enqueue = next ? "next" : "add"
        }, ct);
    }
}
