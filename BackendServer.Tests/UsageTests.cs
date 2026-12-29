using BackendServer.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace BackendServer.Tests;

/// <summary>Usage tracking: what's accepted, the per-guest cap, and the stats (internal devices left out).</summary>
public class UsageTests
{
    // Noon in Toronto (EDT, UTC-4).
    private static readonly DateTimeOffset Noon = new(2026, 10, 19, 16, 0, 0, TimeSpan.Zero);
    private const string Alice = "alice-guest-id-0001";
    private const string Bob = "bob-guest-id-000002";
    private const string Carol = "carol-guest-id-0003";
    private const string Me = "developer-guest-0001";

    private static (UsageService usage, FakeTimeProvider time) Create(IUsageStore? store = null, string? key = "secret",
        DateTimeOffset? start = null)
    {
        var time = new FakeTimeProvider(start ?? Noon);
        var usage = new UsageService(store ?? new InMemoryUsageStore(),
            Options.Create(new UsageOptions { StatsKey = key, MaxEventsPerHour = 5, StatsDays = 3 }),
            Options.Create(new DailyOptions()), time);
        return (usage, time);
    }

    private static UsageEventRequest E(string guest, string kind, bool isInternal = false) =>
        new() { GuestId = guest, Kind = kind, Internal = isInternal };

    [Fact]
    public async Task OnlyKnownKindsAndWellFormedIds_AndAHourlyCap()
    {
        var (usage, time) = Create();
        Assert.False(await usage.RecordAsync(E("short", "visit")));
        Assert.False(await usage.RecordAsync(E(Alice, "hack")));
        Assert.False(await usage.RecordAsync(new UsageEventRequest { Kind = "visit" }));

        for (int i = 0; i < 5; i++)
            Assert.True(await usage.RecordAsync(E(Alice, "visit")));
        Assert.False(await usage.RecordAsync(E(Alice, "visit"))); // 6th this hour
        Assert.True(await usage.RecordAsync(E(Bob, "visit"))); // others aren't affected

        time.Advance(TimeSpan.FromHours(1));
        Assert.True(await usage.RecordAsync(E(Alice, "visit")));
    }

    [Fact]
    public async Task StatsKey_MustMatch_AndNoKeyMeansNoPage()
    {
        var (usage, _) = Create();
        Assert.True(usage.StatsKeyMatches("secret"));
        Assert.False(usage.StatsKeyMatches("wrong"));
        Assert.False(usage.StatsKeyMatches(null));
        Assert.False(Create(key: null).usage.StatsKeyMatches(""));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Summary_CountsPlayersNewAndReturning_LeavingOutInternalDevices()
    {
        await SummaryScenario(new InMemoryUsageStore());
    }

    [Fact]
    public async Task TheDatabaseStore_WorksTheSame()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<DailyDbContext>().UseSqlite(connection).Options;
        using (var db = new DailyDbContext(options))
            db.Database.EnsureCreated();
        await SummaryScenario(new EfUsageStore(new Factory(options)));
        await OnlineScenario(new EfUsageStore(new Factory(options)));
    }

    [Fact]
    public async Task Online_CountsRecentPings_AndKeepsEachDaysPeak()
    {
        await OnlineScenario(new InMemoryUsageStore());
    }

    // Alice and Bob ping (the developer's device too, never counted); Bob closes the game, so after 2 minutes only Alice is
    // online, but the day's peak stays 2. A new service (server restart) never lowers the stored peak. Next day starts at 0.
    private static async Task OnlineScenario(IUsageStore store)
    {
        var (usage, time) = Create(store, start: Noon.AddDays(10));
        Assert.False(await usage.PingAsync(new OnlinePingRequest { GuestId = "short" }));
        Assert.True(await usage.PingAsync(new OnlinePingRequest { GuestId = Alice }));
        Assert.True(await usage.PingAsync(new OnlinePingRequest { GuestId = Bob }));
        Assert.True(await usage.PingAsync(new OnlinePingRequest { GuestId = Me, Internal = true }));
        UsageSummary summary = await usage.SummaryAsync();
        Assert.Equal(2, summary.OnlineNow);
        Assert.Equal(2, summary.Days[0].PeakOnline);

        time.Advance(TimeSpan.FromSeconds(60));
        await usage.PingAsync(new OnlinePingRequest { GuestId = Alice });
        time.Advance(TimeSpan.FromSeconds(70)); // Bob's last ping is 130 s old, Alice's 70 s
        summary = await usage.SummaryAsync();
        Assert.Equal(1, summary.OnlineNow);
        Assert.Equal(2, summary.Days[0].PeakOnline);

        var (restarted, _) = Create(store, start: time.GetUtcNow());
        Assert.True(await restarted.PingAsync(new OnlinePingRequest { GuestId = Bob }));
        summary = await restarted.SummaryAsync();
        Assert.Equal(1, summary.OnlineNow); // memory only: Alice's earlier ping is gone
        Assert.Equal(2, summary.Days[0].PeakOnline);

        time.Advance(TimeSpan.FromDays(1));
        summary = await usage.SummaryAsync();
        Assert.Equal(0, summary.OnlineNow);
        Assert.Equal(0, summary.Days[0].PeakOnline);
        Assert.Equal(2, summary.Days[1].PeakOnline);
        Assert.Contains("<small>Online now</small><b>0</b>", UsagePage.Render(summary));
    }

    // Yesterday: Alice visits and solves in practice. Today: Alice comes back, Bob is new and opens + solves the daily,
    // and the developer's marked device plays too (never counted).
    private static async Task SummaryScenario(IUsageStore store)
    {
        var (usage, time) = Create(store, start: Noon.AddDays(-10)); // Carol: before the page's days, only in all time
        await usage.RecordAsync(E(Carol, "visit"));
        await usage.RecordAsync(E(Carol, "practice_solve"));

        time.SetUtcNow(Noon.AddDays(-1));
        await usage.RecordAsync(E(Alice, "visit"));
        await usage.RecordAsync(E(Alice, "practice_solve"));
        await usage.RecordAsync(E(Me, "visit", isInternal: true));

        time.SetUtcNow(Noon);
        await usage.RecordAsync(E(Alice, "visit"));
        await usage.RecordAsync(E(Bob, "visit"));
        await usage.RecordAsync(E(Bob, "daily_open"));
        await usage.RecordAsync(E(Bob, "daily_solve"));
        await usage.RecordAsync(E(Bob, "tutorial_start"));
        await usage.RecordAsync(E(Bob, "tutorial_finish"));
        await usage.RecordAsync(E(Me, "visit", isInternal: true));
        await usage.RecordAsync(E(Me, "lobby_join", isInternal: true));

        UsageSummary summary = await usage.SummaryAsync();
        IReadOnlyList<UsageDay> days = summary.Days;
        Assert.Equal(3, days.Count); // StatsDays, newest first
        Assert.Equal(new DateOnly(2026, 10, 19), days[0].Day);
        Assert.Equal(new UsageDay(new DateOnly(2026, 10, 19), 2, 1, 1, 2, 0, 0, 1, 1, 1, 1, 0, 0, 0, 0), days[0]);
        Assert.Equal(new UsageDay(new DateOnly(2026, 10, 18), 1, 1, 0, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0), days[1]); // back today: not counted until today is over
        Assert.Equal(0, days[2].Players);
        // Alice played on 2 days but is one player; Carol only counts all time; the developer's device never
        Assert.Equal(new UsageTotals(2, 2, 3, 1, 0, 1, 1, 1, 1, 0, 0, 0, 0), summary.Recent);
        Assert.Equal(new UsageTotals(3, 3, 4, 2, 0, 1, 1, 1, 1, 0, 0, 0, 0), summary.AllTime);

        string page = UsagePage.Render(summary);
        Assert.Contains("Mon Oct 19", page);
        Assert.Contains("Tutorial finished", page);
        Assert.Contains("Last 3 days", page);
        Assert.Contains("All time", page);
        Assert.DoesNotContain(Me, page); // no ids on the page
    }

    // Noon: Alice arrives, solves three boards; an hour later she's back. Then Bob, whose name is markup.
    [Fact]
    public async Task Activity_ListsEachVisitWithItsTimes_NewestFirst()
    {
        var (usage, time) = Create();
        await usage.RecordAsync(E(Alice, "visit"));
        foreach (int minutes in new[] { 2, 5, 4 })
        {
            time.Advance(TimeSpan.FromMinutes(minutes));
            await usage.RecordAsync(E(Alice, "rated_board"));
        }
        await usage.RecordAsync(E(Me, "visit", isInternal: true));
        time.Advance(TimeSpan.FromHours(1));
        await usage.RecordAsync(E(Alice, "daily_solve"));
        await usage.RecordAsync(E(Bob, "tutorial_lesson_2"));

        UsageSummary summary = await usage.SummaryAsync();
        Assert.Equal(3, summary.Visits.Count);
        Assert.Equal(1, summary.Visits.Count(v => v.GuestId == Alice && v.IsNew));
        UsageVisit first = summary.Visits[^1];
        Assert.True(first.IsNew);
        Assert.Equal(new[] { ("visit", 1), ("rated_board", 3) }, first.Steps.Select(s => (s.Kind, s.Times)));

        string page = UsagePage.Render(summary, names: new Dictionary<string, string> { [Alice] = "Tofalu", [Bob] = "<b>x" });
        Assert.Contains("Mon Oct 19 · 3 visits", page);
        Assert.Contains("<b>Tofalu</b><em class=\"back\">returning</em>", page);
        Assert.Contains("<small>12:02 PM</small><span>Finished 3 puzzles <small>(last 12:11 PM)</small>", page);
        Assert.Contains("Finished tutorial lesson 2", page);
        Assert.Contains("&lt;b&gt;x", page);
        Assert.DoesNotContain(Alice, page);
    }

    // Alice, Bob and Carol are new on day 1; Alice is back the next day, Bob 5 days later, Carol never.
    [Fact]
    public async Task NewPlayersWhoComeBack_CountOnceTheTimeIsUp()
    {
        var time = new FakeTimeProvider(Noon);
        var usage = new UsageService(new InMemoryUsageStore(), Options.Create(new UsageOptions { StatsDays = 14 }), Options.Create(new DailyOptions()), time);
        foreach (string guest in new[] { Alice, Bob, Carol })
            await usage.RecordAsync(E(guest, "tutorial_start"));
        await usage.RecordAsync(E(Carol, "first_tap"));
        await usage.RecordAsync(E(Alice, "tutorial_lesson_1"));
        await usage.RecordAsync(E(Bob, "tutorial_lesson_1"));
        await usage.RecordAsync(E(Bob, "tutorial_lesson_5"));
        await usage.RecordAsync(E(Bob, "tutorial_finish"));
        time.Advance(TimeSpan.FromDays(1));
        await usage.RecordAsync(E(Alice, "rated_board"));
        await usage.RecordAsync(E(Alice, "rated_board"));
        Assert.Null((await usage.SummaryAsync()).Days[1].BackNextDay);

        time.Advance(TimeSpan.FromDays(4));
        await usage.RecordAsync(E(Bob, "reminder_open"));
        UsageSummary summary = await usage.SummaryAsync();
        Assert.Equal(1, summary.Days[5].BackNextDay);
        Assert.Null(summary.Days[5].BackWithinWeek);

        time.Advance(TimeSpan.FromDays(3));
        summary = await usage.SummaryAsync();
        Assert.Equal(1, summary.Days[8].BackNextDay);
        Assert.Equal(2, summary.Days[8].BackWithinWeek);
        Assert.Equal(new[] { 3, 2, 0, 0, 0, 1, 0, 1 }, summary.Tutorial.Select(t => t.Players));
        Assert.Equal(new UsageShare("Puzzles", 1, 2), summary.Modes[2]);
        Assert.Contains("33%", UsagePage.Render(summary));
        Assert.Contains("within a week (2 of 3)", UsagePage.Render(summary));
    }

    [Fact]
    public async Task OnlyGuestsWhoEverTouchedTheGame_CountAsPlayers() => await UntouchedScenario(new InMemoryUsageStore());

    [Fact]
    public async Task OnlyGuestsWhoEverTouchedTheGame_CountAsPlayers_Database()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<DailyDbContext>().UseSqlite(connection).Options;
        using (var db = new DailyDbContext(options))
            db.Database.EnsureCreated();
        await UntouchedScenario(new EfUsageStore(new Factory(options)));
    }

    // Bob only ever looks. Alice taps on the second day, so her first day counts too.
    private static async Task UntouchedScenario(IUsageStore store)
    {
        var (usage, time) = Create(store, start: Noon.AddDays(-1));
        foreach (string guest in new[] { Alice, Bob })
        {
            await usage.RecordAsync(E(guest, "visit"));
            await usage.RecordAsync(E(guest, "tutorial_start"));
        }
        Assert.Equal(2, (await usage.SummaryAsync()).Days[0].Untouched);

        time.SetUtcNow(Noon);
        await usage.RecordAsync(new UsageEventRequest { GuestId = Alice, Kind = "visit", Device = "phone" });
        await usage.RecordAsync(new UsageEventRequest { GuestId = Alice, Kind = "first_tap", Device = "phone" });
        UsageSummary summary = await usage.SummaryAsync();
        Assert.Equal((1, 0), (summary.Days[0].Players, summary.Days[0].Untouched));
        Assert.Equal((1, 1), (summary.Days[1].Players, summary.Days[1].Untouched));
        Assert.Equal((1, 2, 1), (summary.AllTime.Players, summary.AllTime.Visits, summary.AllTime.TutorialStarts));
        Assert.Equal(1, summary.Tutorial[0].Players);
        Assert.All(summary.Visits, v => Assert.Equal(Alice, v.GuestId));
        Assert.Equal("phone", summary.Visits[0].Device);
        Assert.Equal(new[] { "visit" }, summary.Visits[0].Steps.Select(s => s.Kind));
        Assert.Contains("<small>phone</small>", UsagePage.Render(summary));
    }

    // Three first visits on phones (in after 8 and 12 s, one leaves), a return on a computer, and one still loading.
    [Fact]
    public async Task Loading_CountsWhoLeaves_AndNeverAddsPlayers()
    {
        var (usage, time) = Create();
        async Task Load(string id, string kind, string? device, int seconds)
        {
            await usage.RecordAsync(new UsageEventRequest { GuestId = id, Kind = kind, Device = device });
            if (seconds == 0)
                return;
            time.Advance(TimeSpan.FromSeconds(seconds));
            await usage.RecordAsync(new UsageEventRequest { GuestId = id, Kind = "load_done", Device = device });
        }
        await Load("load-0000000000001", "load_start", "phone", 8);
        await Load("load-0000000000002", "load_start", "phone", 12);
        await Load("load-0000000000003", "load_start", "phone", 0);
        await Load("load-0000000000004", "load_again", "toaster", 3); // an unknown device isn't stored
        time.Advance(TimeSpan.FromMinutes(3));
        await Load("load-0000000000005", "load_start", "phone", 0);

        UsageSummary summary = await usage.SummaryAsync();
        Assert.Equal(new[] { new UsageLoads("First visit, phone", 3, 2, 12), new UsageLoads("Back again, computer", 1, 1, 3) }, summary.Loads);
        Assert.Equal((0, 0), (summary.Days[0].Players, summary.Days[0].Untouched));
        Assert.Equal(0, summary.AllTime.Players);
        Assert.Empty(summary.Visits);
        Assert.Contains("<td>1 (33%)</td><td>12 s</td>", UsagePage.Render(summary));
    }

    private sealed class Factory : IDbContextFactory<DailyDbContext>
    {
        private readonly DbContextOptions<DailyDbContext> _options;
        public Factory(DbContextOptions<DailyDbContext> options) => _options = options;
        public DailyDbContext CreateDbContext() => new(_options);
    }
}
