using BackendServer.Services;
using SharedLogic;

namespace BackendServer.Tests;

/// <summary>What the server does with an offensive name.</summary>
public class NameFilterServerTests
{
    [Fact]
    public async Task OffensiveNames_ReachNoLeaderboardOrLobby()
    {
        var store = new InMemoryDailyStore();
        string id = new('a', 32);
        DateTime now = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);

        Assert.Equal(DailyService.DefaultName, await NameClaims.ClaimAsync(store, null, id, "fuck", now));
        Assert.Equal("Sam", await NameClaims.ClaimAsync(store, null, id, "Sam", now));
        Assert.Equal("Sam", await NameClaims.ClaimAsync(store, null, id, "fuck", now));
        Assert.Equal(Nicknames.For(id), DailyService.ListedName(id, "fuck"));

        TestClient player = await new LobbyHarness().JoinAsync("fuck");
        Assert.Equal("Player", player.Name);
    }

    [Fact]
    public void EveryNickname_IsAllowed()
    {
        foreach (string adjective in Nicknames.Adjectives)
            foreach (string animal in Nicknames.Animals)
                Assert.True(NameFilter.IsAllowed($"{adjective} {animal}"), $"{adjective} {animal}");
    }
}
