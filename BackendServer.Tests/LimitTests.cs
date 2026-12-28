using System.Net;
using BackendServer.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SharedLogic;

namespace BackendServer.Tests;

/// <summary>What one network, or one stranger in a lobby, can do.</summary>
public class LimitTests
{
    private static ClientLimits Create(FakeTimeProvider time) => new(Options.Create(new LimitOptions
        { Connections = 2, CallsPerMinute = 3, GuestsPerDay = 2, EventsPerHour = 1, FeedbackPerDay = 1 }), Options.Create(new AccountOptions()), time);

    [Fact]
    public void EachNetwork_HasItsOwnLimits()
    {
        var time = new FakeTimeProvider();
        ClientLimits limits = Create(time);
        for (int i = 0; i < 3; i++)
            Assert.True(limits.Call("a"));
        Assert.False(limits.Call("a"));
        Assert.True(limits.Call("b"));
        time.Advance(TimeSpan.FromMinutes(1));
        Assert.True(limits.Call("a"));
    }

    [Fact]
    public void Guests_CountOnceEach()
    {
        var time = new FakeTimeProvider();
        ClientLimits limits = Create(time);
        for (int i = 0; i < 5; i++)
            Assert.True(limits.Guest("a", "one"));
        Assert.True(limits.Guest("a", "two"));
        Assert.False(limits.Guest("a", "three"));
        Assert.True(limits.Guest("a", "one"));
        Assert.True(limits.Guest("b", "three"));
        time.Advance(TimeSpan.FromDays(1));
        Assert.True(limits.Guest("a", "three"));
    }

    [Fact]
    public void ClosedConnections_MakeRoom()
    {
        ClientLimits limits = Create(new FakeTimeProvider());
        Assert.True(limits.Connect("a"));
        Assert.True(limits.Connect("a"));
        Assert.False(limits.Connect("a"));
        limits.Disconnect("a");
        Assert.True(limits.Connect("a"));
    }

    [Fact]
    public void AnIpv6Home_IsOneNetwork()
    {
        Assert.Equal(ClientLimits.NetworkOf(IPAddress.Parse("2001:db8:1:2::1")), ClientLimits.NetworkOf(IPAddress.Parse("2001:db8:1:2:ffff::9")));
        Assert.NotEqual(ClientLimits.NetworkOf(IPAddress.Parse("2001:db8:1:2::1")), ClientLimits.NetworkOf(IPAddress.Parse("2001:db8:1:3::1")));
        Assert.Equal("192.0.2.1", ClientLimits.NetworkOf(IPAddress.Parse("::ffff:192.0.2.1")));
    }

    [Fact]
    public async Task Lobbies_AreCapped()
    {
        var h = new LobbyHarness(o => { o.MaxLobbyPlayers = 2; o.MaxLobbies = 1; });
        TestClient ana = await h.JoinAsync("Ana");
        TestClient ben = await h.JoinAsync("Ben");
        await Assert.ThrowsAsync<HubException>(() => h.JoinAsync("Cy"));
        await Assert.ThrowsAsync<HubException>(() => h.JoinAsync("Cy", code: "OTHER"));
        await h.DropAsync(ben);
        Assert.Equal("Ben", (await h.RejoinAsync(ben)).Name); // a full lobby keeps their seat
        Assert.Equal(2, ana.State.Players.Length);
    }

    [Fact]
    public async Task ARemovedPlayer_IsOutAndStaysOut()
    {
        var h = new LobbyHarness();
        await h.Manager.JoinAsync("host", "Ana", LobbyHarness.Code, "id-ana", "home");
        await h.Manager.JoinAsync("brother", "Ben", LobbyHarness.Code, "id-ben", "home");
        await h.Manager.JoinAsync("stranger", "Rude", LobbyHarness.Code, "id-rude", "elsewhere");

        await Assert.ThrowsAsync<HubException>(() => h.Manager.RemovePlayerAsync("brother", "Rude"));
        await Assert.ThrowsAsync<HubException>(() => h.Manager.RemovePlayerAsync("host", "Ana"));
        await h.Manager.RemovePlayerAsync("host", "Rude");
        await h.Manager.RemovePlayerAsync("host", "Rude"); // already gone

        Assert.Single(h.Hub.Inbox("stranger"), m => m.Method == HubMethods.Removed);
        var state = (LobbyState)h.Hub.Inbox("host").Last(m => m.Method == HubMethods.LobbyState).Args[0]!;
        Assert.Equal(new[] { "Ana", "Ben" }, state.Players.Select(p => p.Name));
        await Assert.ThrowsAsync<HubException>(() => h.Manager.JoinAsync("again", "Rude", LobbyHarness.Code, "id-rude", "phone"));
        await Assert.ThrowsAsync<HubException>(() => h.Manager.JoinAsync("again", "Nice", LobbyHarness.Code, "id-new", "elsewhere"));
        await h.Manager.JoinAsync("again", "Rude", "OTHER", "id-rude", "elsewhere");

        // Someone on the host's own network can only be told apart by their id.
        await h.Manager.RemovePlayerAsync("host", "Ben");
        await h.Manager.JoinAsync("sister", "Cy", LobbyHarness.Code, "id-cy", "home");
    }

    [Fact]
    public async Task RemovingTheLastOneStillSolving_EndsTheRound()
    {
        var h = new LobbyHarness();
        TestClient ana = await h.JoinAsync("Ana");
        await h.JoinAsync("Ben");
        await h.StartMatchAsync(ana);
        await ana.SetDoneAsync();
        Assert.Equal(0, ana.Count(HubMethods.RoundEnded));
        await h.Manager.RemovePlayerAsync(ana.ConnectionId, "Ben");
        await LobbyHarness.Until(() => ana.Count(HubMethods.RoundEnded) == 1, "the round's end");
    }
}
