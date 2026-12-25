using System.Net;
using System.Text;
using HassAmp.HomeAssistant;
using HassAmp.Services;

namespace HassAmp.Tests;

public sealed class ConnectionTests
{
    [Fact]
    public async Task DiscoveryListsOnlyPlayersAndKeepsTheirEntityIds()
    {
        const string states = """
            [
              {"entity_id":"media_player.study","state":"playing","attributes":{"friendly_name":"Study"}},
              {"entity_id":"light.desk","state":"on"},
              {"entity_id":"media_player.lounge","state":"idle","attributes":{"friendly_name":"Living room"}},
              {"entity_id":"media_player.bedroom","state":"off","attributes":{"friendly_name":"Living room"}},
              {"entity_id":"media_player.invalid/../path","state":"off"}
            ]
            """;
        using var client = new HaClient(new Uri("https://home.example/"), "test", new DiscoveryHandler(states));
        var players = await client.GetPlayersAsync(CancellationToken.None);
        Assert.Equal(["media_player.bedroom", "media_player.lounge", "media_player.study"],
            players.Select(p => p.EntityId));
        Assert.Equal("Living room", players[0].Name);
    }

    [Theory]
    [InlineData("file:///C:/settings")]
    [InlineData("https://name:password@home.example")]
    [InlineData("https://home.example/api/states")]
    [InlineData("https://home.example/?token=sample")]
    public void RejectsAnythingExceptAServerAddress(string input) =>
        Assert.Throws<ArgumentException>(() => ServerAddress.Parse(input));

    [Fact]
    public void RemembersThePlayerAndViewUntilSignOut()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var store = new ProfileStore(directory.FullName);
            var profile = new Profile(new Uri("https://ha.example/"), "temporary-secret", "media_player.living_room");
            Assert.Null(store.Load());
            store.Save(profile);
            var saved = Assert.IsType<Profile>(store.Load());
            Assert.Equal(profile, saved);
            Assert.Equal(PlayerView.Classic, saved.View);
            Assert.Equal(2, saved.Zoom);
            var bytes = File.ReadAllBytes(Path.Combine(directory.FullName, "connection.dat"));
            Assert.DoesNotContain(profile.Token, Encoding.UTF8.GetString(bytes));
            Assert.DoesNotContain(profile.Token, profile.ToString());
            store.Save(profile with { View = PlayerView.Custom, Zoom = 1, Remaining = true, ShowLibrary = true, LibraryWidth = 375, LibraryHeight = 261 });
            Assert.True(store.Load() is { Zoom: 1, Remaining: true, ShowLibrary: true, LibraryWidth: 375, LibraryHeight: 261 });
            store.Forget();
            Assert.Null(store.Load());
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public void SwitchingSkinsKeepsOlderImportsAndHandlesDuplicateNames()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var store = new ProfileStore(directory.FullName);
            var legacy = Path.Combine(directory.FullName, "classic.wsz");
            File.WriteAllBytes(legacy, [1]);
            Assert.Equal(legacy, store.SkinPath(null));
            Assert.Equal("blue.wsz", store.SaveSkin("blue.wsz", [2]));
            Assert.Equal("blue.wsz", store.SaveSkin("blue.wsz", [2]));
            var second = store.SaveSkin("blue.wsz", [3]);
            Assert.Equal("blue (2).wsz", second);
            store.SaveSkin("dark.ZIP", [4]);
            Assert.Equal([null, second, "blue.wsz", "dark.ZIP"], store.SkinFiles());
            store.Save(new Profile(new Uri("https://ha.example/"), "test", "media_player.study", PlayerView.Custom)
                { SkinFile = second });
            var saved = Assert.IsType<Profile>(store.Load());
            Assert.Equal(new byte[] { 3 }, File.ReadAllBytes(store.SkinPath(saved.SkinFile)));
            Assert.Equal(new byte[] { 2 }, File.ReadAllBytes(store.SkinPath("blue.wsz")));
            Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(legacy));
            Assert.Throws<InvalidDataException>(() => store.SaveSkin(@"..\classic.wsz", [5]));
            Assert.Throws<InvalidDataException>(() => store.SaveSkin("connection.dat", [5]));
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public void RemembersDetachedAndDockedWindows()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var store = new ProfileStore(directory.FullName);
            var layout = new WindowLayout(new(-980, 42), false, new(null, true), new(new(250, 140), false));
            store.Save(new Profile(new Uri("https://ha.example/"), "test", "media_player.study") { Layout = layout });
            Assert.Equal(layout, store.Load()?.Layout);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 2)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    public void PreviousProfilesOpenInTheCorrespondingClassicSkin(int oldView, int expected)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var store = new ProfileStore(directory.FullName);
            store.Save(new(new Uri("https://ha.example/"), "test", "media_player.study", (PlayerView)oldView, 9));
            var profile = Assert.IsType<Profile>(store.Load());
            Assert.Equal((PlayerView)expected, profile.View);
            Assert.Equal(3, profile.Zoom);
            Assert.True(profile.ScrollTitle);
        }
        finally { directory.Delete(recursive: true); }
    }

    private sealed class DiscoveryHandler(string states) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/api/states", request.RequestUri?.AbsolutePath);
            Assert.Equal("Bearer test", request.Headers.Authorization?.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(states) });
        }
    }
}
