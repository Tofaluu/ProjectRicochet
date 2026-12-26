using SharedLogic;

namespace BackendServer.Tests;

/// <summary>Many lobbies wanting a board at once.</summary>
public class SearchTurnsTests
{
    [Fact]
    public async Task LobbiesTakeTurnsSearching_AndAllGetABoard()
    {
        var h = new LobbyHarness(o => o.MaxBoardSearches = 1);
        var hosts = new List<TestClient>();
        for (int i = 0; i < 5; i++)
            hosts.Add(await h.JoinAsync("Host", "id-" + i, "ROOM" + i));
        TestClient left = await h.JoinAsync("Gone", "id-gone", "ROOM9");
        foreach (TestClient host in hosts.Append(left))
            await h.Manager.StartMatchAsync(host.ConnectionId);
        await h.Manager.LeaveAsync(left.ConnectionId);

        await h.AdvanceUntil(() => hosts.All(host => host.Count(HubMethods.RoundStarted) == 1), "a board in every lobby");
        Assert.Equal(0, left.Count(HubMethods.RoundStarted));
    }
}
