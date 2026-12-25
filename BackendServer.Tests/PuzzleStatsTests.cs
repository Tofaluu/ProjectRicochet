using BackendServer.Services;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace BackendServer.Tests;

/// <summary>The stats page's Puzzles section: results by rank and by daily, with the developer left out.</summary>
public class PuzzleStatsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 25, 17, 0, 0, TimeSpan.Zero);
    private const string Alice = "alice-guest-id-0001";
    private const string Bob = "bob-guest-id-000002";
    private const string Me = "developer-guest-0001";

    [Fact]
    public async Task ResultsByRankAndByDaily_OnBothStores()
    {
        await Scenario(new InMemoryRatingStore(), new InMemoryDailyStore(), new InMemoryUsageStore());
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var database = RatingTests.Database(connection);
        await Scenario(new EfRatingStore(database), new EfDailyStore(database), new EfUsageStore(database));
    }

    [Fact]
    public void Medians_AndNoTimesFromNobody()
    {
        PuzzleRow row = PuzzleRow.From("x", new[] { new PuzzleResult(Alice, 1, 5, 5, 10), new PuzzleResult(Alice, 1, 5, 5, 30), new PuzzleResult(Bob, 1, 9, 5, 5000) });
        Assert.Equal(30, row.SolveSeconds);
        Assert.Null(row.UnsolvedSeconds);
        Assert.Equal(20, PuzzleRow.From("x", new[] { new PuzzleResult(Alice, 1, 5, 5, 10), new PuzzleResult(Bob, 1, 5, 5, 30) }).SolveSeconds);
    }

    private static async Task Scenario(IRatingStore ratings, IDailyStore dailies, IUsageStore usage)
    {
        DateTime now = Noon.UtcDateTime;
        async Task Play(string who, int rank, double rating, int moves, double seconds)
        {
            var board = new RatedBoardRecord { Length = 4, CreatedUtc = now };
            board.Id = await ratings.AddBoardAsync(board);
            var player = new RatedPlayerRecord { GuestId = who, Rating = rating };
            await ratings.FinishAsync(new RatedPlayRecord
            {
                GuestId = who, BoardId = board.Id, AtUtc = now, Moves = moves, Seconds = seconds, RankBefore = rank, RatingBefore = rating,
            }, player, board);
        }
        await Play(Alice, 0, 310, 4, 20);    // from before ranks were stored: by the rating
        await Play(Alice, 500, 520, 5, 40);
        await Play(Bob, 300, 300, 6, 60);
        await Play(Bob, 300, 300, 7, 80);
        await Play(Bob, 300, 300, 0, 125);
        await Play(Alice, 600, 590, 4, 90);  // just under the line, still Apprentice
        await Play(Me, 600, 700, 4, 1);

        var time = new FakeTimeProvider(Noon);
        var daily = new DailyService(dailies, Options.Create(new DailyOptions()), time, NullLogger<DailyService>.Instance);
        int today = daily.TodaysNumber;
        foreach (int number in new[] { today - 3, today - 1, today })
            await dailies.SavePuzzleAsync(new DailyPuzzleRecord { Number = number, Date = daily.DayAt(now).AddDays(number - today), Shortest = new byte[9], CreatedUtc = now });
        async Task Daily(string who, int number, int moves, double seconds)
        {
            await dailies.OpenAsync(number, who, who, false, now);
            await dailies.SetClockAsync(number, who, seconds, null);
            if (moves > 0)
                await dailies.SaveBestAsync(number, who, moves, seconds, new byte[moves], now);
        }
        await Daily(Alice, today, 9, 300);
        await Daily(Bob, today, 0, 45);
        await Daily(Me, today, 16, 315);
        await Daily(Bob, today - 1, 10, 3700);
        await Daily(Bob, today - 3, 9, 100); // older than the days asked for
        await usage.AddAsync(new UsageEventRecord { AtUtc = now, GuestId = Me, Kind = "visit", Internal = true });
        await usage.AddAsync(new UsageEventRecord { AtUtc = now, GuestId = Me, Kind = "visit" }); // once without the mark

        PuzzleSummary puzzles = await new PuzzleStats(ratings, dailies, usage, daily).SummaryAsync(3);
        Assert.Equal(new[]
        {
            new PuzzleRow("Novice", 2, 1, 1, 1, 1, 1, 50, 125),
            new PuzzleRow("Apprentice", 1, 1, 0, 0, 0, 0, 90, null),
        }, puzzles.Ranks);
        Assert.Equal(new[]
        {
            new PuzzleRow($"No. {today} (today)", 2, 1, 0, 0, 0, 1, 300, 45),
            new PuzzleRow($"No. {today - 1} (9 moves)", 1, 0, 1, 0, 0, 0, 3700, null),
        }, puzzles.Dailies);

        var service = new UsageService(usage, Options.Create(new UsageOptions { StatsDays = 3 }), Options.Create(new DailyOptions()), time);
        string page = UsagePage.Render(await service.SummaryAsync(), puzzles: puzzles);
        Assert.Contains("<td>1<small>20%</small></td>", page);
        Assert.Contains("<td>0:50</td><td>2:05</td>", page);
        Assert.Contains("1h 1m", page);
        Assert.DoesNotContain(Alice, page);
    }
}
