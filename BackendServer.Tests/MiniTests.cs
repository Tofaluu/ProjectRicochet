using BackendServer.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SharedLogic;

namespace BackendServer.Tests;

/// <summary>The mini daily: a small board a day with its own clock and streak.</summary>
public class MiniTests
{
    private const string Alice = "alice-guest-id-0001", Bob = "bob-guest-id-000002";
    // A Monday, noon in Toronto.
    private static readonly DateTimeOffset Noon = new(2026, 12, 28, 17, 0, 0, TimeSpan.Zero);

    private static (MiniService Mini, FakeTimeProvider Time) Create(IMiniStore store)
    {
        var time = new FakeTimeProvider(Noon);
        var options = Options.Create(new DailyOptions { LaunchDate = "2026-12-28", Seed = 7 });
        var daily = new DailyService(new InMemoryDailyStore(), options, time, NullLogger<DailyService>.Instance);
        return (new MiniService(store, daily, options, time), time);
    }

    private static byte[] Shortest(DailyPuzzleInfo info) => MoveCodec.Encode(Solver.Solve(BoardCodec.Decode(info.Board)).Moves);

    private static async Task OnBothStores(Func<IMiniStore, Task> scenario)
    {
        await scenario(new InMemoryMiniStore());
        using var connection = new SqliteConnection("DataSource=:memory:");
        await scenario(new EfMiniStore(RatingTests.Database(connection)));
    }

    [Fact]
    public async Task EachDayHasItsLength_AndARobotSitsOut()
    {
        var (mini, time) = Create(new InMemoryMiniStore());
        (int, int)[] lengths = { (3, 3), (4, 4), (5, 5), (5, 6), (6, 7), (7, 7), (8, 8) };
        var out_ = new HashSet<RobotColor>();
        foreach ((int min, int max) in lengths)
        {
            DailyPuzzleInfo info = await mini.GetAsync(Alice);
            RoundSetup round = BoardCodec.Decode(info.Board);
            Assert.Equal(8, round.Grid.Width);
            Assert.InRange(info.ShortestLength, min, max);
            Assert.Equal(info.ShortestLength, Shortest(info).Length);
            RobotColor missing = Enum.GetValues<RobotColor>().Single(r => !round.Grid.IsInBounds(round.Robots[r]));
            Assert.Equal(MiniService.SitsOut(info.Number), missing);
            Assert.NotEqual(missing, round.Target.Robot);
            out_.Add(missing);
            time.Advance(TimeSpan.FromDays(1));
        }
        Assert.Equal(4, out_.Count);
    }

    [Fact]
    public Task SolvingCountsTheClockAndTheStreak() => OnBothStores(async store =>
    {
        var (mini, time) = Create(store);
        MiniStatus before = await mini.GetStatusAsync(Alice);
        Assert.Equal((1, 0, 0), (before.Number, before.BestMoves, before.Streak));
        Assert.Null(await store.GetEntryAsync(1, Alice)); // Home doesn't open it

        DailyPuzzleInfo info = await mini.GetAsync(Alice, "c1");
        time.Advance(TimeSpan.FromSeconds(20));
        Assert.Equal(20, await mini.PauseAsync(Alice, 1, "c1"), 3);
        time.Advance(TimeSpan.FromHours(1));
        await mini.ResumeAsync(Alice, 1, "c2");
        time.Advance(TimeSpan.FromSeconds(10));
        await mini.DisconnectedAsync("c2");
        time.Advance(TimeSpan.FromHours(1));

        DailyResult result = await mini.SubmitAsync(Alice, 1, Shortest(info));
        Assert.True(result.Improved);
        Assert.Equal(30, result.BestSeconds, 3);
        Assert.Equal(1, result.Streak);
        Assert.False((await mini.SubmitAsync(Alice, 1, Shortest(info))).Improved);
        MiniStatus after = await mini.GetStatusAsync(Alice);
        Assert.True(after.Perfect);
        Assert.Equal(info.ShortestLength, after.BestMoves);

        time.Advance(TimeSpan.FromDays(1));
        info = await mini.GetAsync(Alice);
        Assert.Equal((2, 0, 1), (info.Number, info.BestMoves, info.Streak));
        Assert.Equal(2, (await mini.SubmitAsync(Alice, 2, Shortest(info))).Streak);
    });

    [Fact]
    public Task TheLeaderboardIsFewestMovesThenFastest() => OnBothStores(async store =>
    {
        var (mini, _) = Create(store);
        MiniEntryRecord Entry(string guest, int moves, double seconds, int number = 1) => new()
            { Number = number, GuestId = guest, OpenedUtc = Noon.UtcDateTime, BestMoves = moves, BestSeconds = seconds };
        Assert.Equal("Bob", (await mini.GetAsync(Bob, name: "Bob", rename: true)).Name);
        await store.SaveEntryAsync(Entry(Alice, 4, 5));
        await store.SaveEntryAsync(Entry(Bob, 3, 40));
        await store.SaveEntryAsync(Entry("carol-guest-id-0003", 3, 20));
        await store.SaveEntryAsync(Entry("dave-guest-id-00004", 0, 0));
        await store.SaveEntryAsync(Entry("erin-guest-id-00005", 1, 1, number: 2));

        DailyLeaderboard board = await mini.GetLeaderboardAsync(Bob, 1);
        Assert.Equal(new[] { (3, 20.0), (3, 40.0), (4, 5.0) }, board.Top.Select(e => (e.Moves, e.Seconds)));
        Assert.Equal((2, 3), (board.MyRank, board.Players));
        Assert.Equal(("Bob", true), (board.Top[1].Name, board.Top[1].IsMe));
        Assert.DoesNotContain(board.Top, e => e.Name is "" or "Player"); // nicknames for the rest
        Assert.Equal(0, (await mini.GetLeaderboardAsync("dave-guest-id-00004", 1)).MyRank);
        await Assert.ThrowsAsync<HubException>(() => mini.GetLeaderboardAsync(Bob, 2)); // tomorrow's
    });

    [Fact]
    public async Task RefusesWhatDoesntSolveIt_OrIsForAnotherDay()
    {
        var (mini, time) = Create(new InMemoryMiniStore());
        await Assert.ThrowsAsync<HubException>(() => mini.SubmitAsync(Alice, 1, new byte[] { 0 })); // not opened
        DailyPuzzleInfo info = await mini.GetAsync(Alice);
        byte[] solution = Shortest(info);
        await Assert.ThrowsAsync<HubException>(() => mini.SubmitAsync(Alice, 1, solution[..^1]));
        byte[] sitting = MoveCodec.Encode(new[] { new Move(MiniService.SitsOut(1), Direction.Up) });
        await Assert.ThrowsAsync<HubException>(() => mini.SubmitAsync(Alice, 1, sitting));
        time.Advance(TimeSpan.FromDays(1));
        await Assert.ThrowsAsync<HubException>(() => mini.SubmitAsync(Alice, 1, solution));
    }

    [Fact]
    public Task MergingKeepsTheBetterDay_AndDeletingRemovesThem() => OnBothStores(async store =>
    {
        MiniEntryRecord Entry(int number, string guest, int moves) => new()
            { Number = number, GuestId = guest, OpenedUtc = Noon.UtcDateTime, BestMoves = moves, BestSeconds = 10 };
        await store.SaveEntryAsync(Entry(1, Alice, 5));
        await store.SaveEntryAsync(Entry(1, Bob, 4));
        await store.SaveEntryAsync(Entry(2, Alice, 3));
        await store.SaveEntryAsync(Entry(2, Bob, 0));
        await store.SaveEntryAsync(Entry(3, Bob, 6));
        Assert.Equal(3, await store.MergeGuestAsync(Bob, Alice));
        Assert.Equal(0, await store.MergeGuestAsync(Bob, Alice));
        Assert.Equal(new[] { 4, 3, 6 }, new[] { 1, 2, 3 }.Select(n => store.GetEntryAsync(n, Alice).Result!.BestMoves));
        Assert.Null(await store.GetEntryAsync(1, Bob));
        await store.DeleteGuestAsync(Alice);
        Assert.Empty(await store.GetSolvedNumbersAsync(Alice, 1, 9));
    });
}
