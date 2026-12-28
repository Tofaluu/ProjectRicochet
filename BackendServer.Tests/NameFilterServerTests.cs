using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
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
    public Task BlockedNames_AreTakenAwayForGood() => BlockScenario(new InMemoryDailyStore());

    [Fact]
    public async Task TheDatabaseStore_BlocksNames()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<DailyDbContext>().UseSqlite(connection).Options;
        using (var db = new DailyDbContext(options))
            db.Database.EnsureCreated();
        await BlockScenario(new EfDailyStore(new Factory(options)));
    }

    private sealed class Factory(DbContextOptions<DailyDbContext> options) : IDbContextFactory<DailyDbContext>
    {
        public DailyDbContext CreateDbContext() => new(options);
    }

    private static async Task BlockScenario(IDailyStore store)
    {
        string first = new('a', 32), second = new('b', 32), kim = new('c', 32);
        DateTime now = new(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);
        await NameClaims.ClaimAsync(store, null, first, "Bad Name", now);
        await store.SetNameAsync(second, "B4d Name", now);
        await NameClaims.ClaimAsync(store, null, kim, "Kim", now);

        Assert.Equal(1, await NameClaims.BlockAsync(store, "bad name", now));
        Assert.Equal(DailyService.DefaultName, await store.GetNameAsync(first));
        Assert.Equal("Kim", await store.GetNameAsync(kim));
        Assert.Equal(DailyService.DefaultName, await NameClaims.ClaimAsync(store, null, first, "BAD_NAME", now));
        Assert.True(await NameClaims.IsTakenAsync(store, null, second, "Bad N\u0430me", now));

        await store.AllowNameAsync((await store.GetBlockedNamesAsync()).Single().Key);
        Assert.Equal("Bad Name", await NameClaims.ClaimAsync(store, null, first, "Bad Name", now));
        Assert.Equal(0, await NameClaims.BlockAsync(store, "Player", now));
        Assert.Empty(await store.GetBlockedNamesAsync());
    }

    [Fact]
    public async Task LookalikesOfAPlayer_AreTaken()
    {
        var store = new InMemoryDailyStore();
        string sam = new('a', 32), other = new('b', 32);
        DateTime now = new(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);
        await NameClaims.ClaimAsync(store, null, sam, "Tofalu", now);
        foreach (string copy in new[] { "T0falu", "Tofa1u", "TofaIu", "Tof\u0430lu", "Tofalu.", "_Tofalu_" })
            Assert.Equal(DailyService.DefaultName, await NameClaims.ClaimAsync(store, null, other, copy, now));
        Assert.Equal("Tofalu2", await NameClaims.ClaimAsync(store, null, other, "Tofalu2", now));
    }

    [Fact]
    public void EveryNickname_IsAllowed()
    {
        foreach (string adjective in Nicknames.Adjectives)
            foreach (string animal in Nicknames.Animals)
                Assert.True(NameFilter.IsAllowed($"{adjective} {animal}"), $"{adjective} {animal}");
    }
}
