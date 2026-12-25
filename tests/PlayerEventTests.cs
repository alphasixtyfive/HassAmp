using System.Text.Json;
using HassAmp.HomeAssistant;

namespace HassAmp.Tests;

public sealed class PlayerEventTests
{
    private readonly HaClient.PlayerSnapshot _player = new("media_player.study");

    private MediaPlayerState? Apply(string json)
    {
        using var message = JsonDocument.Parse(json);
        return _player.Apply(message.RootElement.Clone());
    }

    [Fact]
    public void TrackChangesKeepThePlayerAndDropOldAttributes()
    {
        var first = Apply("""
            {"a":{"media_player.study":{"s":"playing","a":{"media_title":"First","media_artist":"Artist",
              "media_duration":200,"media_position":198,"app_id":"music_assistant","active_queue":"study"}}}}
            """);
        Assert.Equal("First", first!.Title);
        var second = Apply("""
            {"c":{"media_player.study":{"+":{"a":{"media_title":"Next","media_position":0}},
             "-":{"a":["media_artist","media_duration"]}}}}
            """);
        Assert.Equal("Next", second!.Title);
        Assert.Equal("playing", second.State);
        Assert.Equal("study", second.MusicAssistantQueueId);
        Assert.Equal(0, second.Position);
        Assert.Null(second.Artist);
        Assert.Null(second.Duration);
        Assert.Equal(198, first.Position);
    }

    [Fact]
    public void OtherRoomsCannotMoveThePlayhead()
    {
        Apply("""{"a":{"media_player.study":{"s":"playing","a":{"media_position":4}}}}""");
        var room = Apply("""{"c":{"media_player.other":{"+":{"a":{"media_position":99}}}}}""");
        Assert.Equal(4, room!.Position);
        Assert.Equal("paused", Apply("""{"c":{"media_player.study":{"+":{"s":"paused"}}}}""")!.State);
    }

    [Fact]
    public void ReappearingPlayerDoesNotInheritThePreviousSong()
    {
        Apply("""{"a":{"media_player.study":{"s":"playing","a":{"media_title":"Gone"}}}}""");
        Assert.Null(Apply("""{"r":["media_player.study"]}"""));
        var room = Apply("""{"a":{"media_player.study":{"s":"idle","a":{}}}}""");
        Assert.Null(room!.Title);
        Assert.Equal("idle", room.State);
    }
}
