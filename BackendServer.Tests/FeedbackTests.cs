using BackendServer.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace BackendServer.Tests;

/// <summary>Players' messages: what's accepted, the caps, and that they can't put markup on the stats page.</summary>
public class FeedbackTests
{
    private const string Alice = "alice-guest-id-0001", Bob = "bob-guest-id-000002";

    private static FeedbackRequest From(string guest, string? text = "Nice game", string? email = null) =>
        new() { GuestId = guest, Text = text, Email = email, Device = "phone" };

    [Fact]
    public async Task OnlyShortTextsFromWellFormedIds()
    {
        var feedback = new FeedbackService(new InMemoryFeedbackStore(), new FakeTimeProvider());
        foreach (FeedbackRequest bad in new[] { From("short"), From(Alice, "  "), From(Alice, null), From(Alice, new string('a', 1001)), From(Alice, "Hi", "nope"), From(Alice, "a\0b") })
            Assert.Equal(FeedbackOutcome.Refused, await feedback.SendAsync(bad));
        Assert.Empty(await feedback.LatestAsync());
        Assert.Equal(FeedbackOutcome.Saved, await feedback.SendAsync(From(Alice, " Hi ", "a@example.com")));
        FeedbackRecord saved = Assert.Single(await feedback.LatestAsync());
        Assert.Equal(("Hi", "a@example.com", "phone"), (saved.Text, saved.Email, saved.Device));
    }

    [Fact]
    public async Task CapsPerPlayerAndForEveryone()
    {
        var time = new FakeTimeProvider();
        var feedback = new FeedbackService(new InMemoryFeedbackStore(), time);
        for (int i = 0; i < FeedbackService.MaxPerPlayer; i++)
            Assert.Equal(FeedbackOutcome.Saved, await feedback.SendAsync(From(Alice)));
        Assert.Equal(FeedbackOutcome.TooMany, await feedback.SendAsync(From(Alice)));
        for (int i = FeedbackService.MaxPerPlayer; i < FeedbackService.MaxPerDay; i++)
            Assert.Equal(FeedbackOutcome.Saved, await feedback.SendAsync(From($"made-up-guest-{i:0000}")));
        Assert.Equal(FeedbackOutcome.TooMany, await feedback.SendAsync(From(Bob)));
        time.Advance(TimeSpan.FromDays(1.01));
        Assert.Equal(FeedbackOutcome.Saved, await feedback.SendAsync(From(Alice)));
    }

    [Fact]
    public async Task TheDatabaseStore_KeepsMovesAndDeletes()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        DbContextOptions<DailyDbContext> options = new DbContextOptionsBuilder<DailyDbContext>().UseSqlite(connection).Options;
        await using (var db = new DailyDbContext(options))
            await db.Database.EnsureCreatedAsync();
        var store = new EfFeedbackStore(new Factory(options));
        var feedback = new FeedbackService(store, new FakeTimeProvider(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero)));
        await feedback.SendAsync(From(Alice, "first"));
        await feedback.SendAsync(From(Bob, "second"));
        Assert.Equal(new[] { "second", "first" }, (await feedback.LatestAsync()).Select(f => f.Text));
        Assert.Equal(1, await store.MergeGuestAsync(Alice, Bob));
        await store.DeleteGuestAsync(Bob);
        Assert.Empty(await feedback.LatestAsync());
    }

    [Fact]
    public async Task MarkupIsShownAsText()
    {
        var usage = new UsageService(new InMemoryUsageStore(), Microsoft.Extensions.Options.Options.Create(new UsageOptions()),
            Microsoft.Extensions.Options.Options.Create(new DailyOptions()), new FakeTimeProvider(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero)));
        string page = UsagePage.Render(await usage.SummaryAsync(), new[]
        {
            new FeedbackRecord { GuestId = Alice, Text = "<script>alert(1)</script>", Email = "\"<b>@x", AtUtc = new DateTime(2026, 12, 24, 3, 0, 0, DateTimeKind.Utc) },
        });
        Assert.DoesNotContain("<script", page);
        Assert.Contains("&lt;script&gt;", page);
        Assert.DoesNotContain("<b>@x", page);
        Assert.DoesNotContain(Alice, page);
    }

    private sealed class Factory(DbContextOptions<DailyDbContext> options) : IDbContextFactory<DailyDbContext>
    {
        public DailyDbContext CreateDbContext() => new(options);
    }
}
