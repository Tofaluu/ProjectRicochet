using BackendServer.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SharedLogic;

namespace BackendServer.Tests;

/// <summary>Rated boards, on both stores: dealing, the first solution, giving up, merging and deleting.</summary>
public class RatingTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 23, 17, 0, 0, TimeSpan.Zero);
    private const string Alice = "alice-guest-id-0001";
    private const string Bob = "bob-guest-id-000002";

    private sealed class Contexts : IDbContextFactory<DailyDbContext>
    {
        private readonly DbContextOptions<DailyDbContext> _options;
        public Contexts(DbContextOptions<DailyDbContext> options) => _options = options;
        public DailyDbContext CreateDbContext() => new(_options);
    }

    public static IDbContextFactory<DailyDbContext> Database(SqliteConnection connection)
    {
        connection.Open();
        var contexts = new Contexts(new DbContextOptionsBuilder<DailyDbContext>().UseSqlite(connection).Options);
        using DailyDbContext db = contexts.CreateDbContext();
        db.Database.EnsureCreated();
        return contexts;
    }

    private sealed record Setup(RatingService Rating, IRatingStore Store, RatedBoardPool Pool, FakeTimeProvider Time);

    private static async Task<Setup> CreateAsync(IRatingStore store, int boards = 12)
    {
        var time = new FakeTimeProvider(Noon);
        IOptions<RatingOptions> options = Options.Create(new RatingOptions { Seed = 5 });
        var daily = new DailyService(new InMemoryDailyStore(), Options.Create(new DailyOptions()), time, NullLogger<DailyService>.Instance);
        var pool = new RatedBoardPool(store, options, time, NullLogger<RatedBoardPool>.Instance);
        for (int i = 0; i < boards; i++)
            await pool.MakeAsync(2 + i % 4);
        return new Setup(new RatingService(store, pool, daily, options, time), store, pool, time);
    }

    private static byte[] Shortest(RatedBoard board) => MoveCodec.Encode(Solver.Solve(BoardCodec.Decode(board.Board)).Moves);

    private static async Task OnBothAsync(Func<IRatingStore, Task> scenario)
    {
        await scenario(new InMemoryRatingStore());
        using var connection = new SqliteConnection("DataSource=:memory:");
        await scenario(new EfRatingStore(Database(connection)));
    }

    [Fact]
    public Task ABoardWaits_AndItsFirstSolutionCounts() => OnBothAsync(async store =>
    {
        var (rating, _, _, _) = await CreateAsync(store);
        RatingStatus before = await rating.GetStatusAsync(Alice);
        Assert.Equal((300, 0, false), (before.Rating, before.Played, before.Waiting));
        Assert.Empty(before.History);

        RatedBoard board = await rating.GetBoardAsync(Alice);
        Assert.Equal(board.Id, (await rating.GetBoardAsync(Alice)).Id); // leaving doesn't deal another
        Assert.True((await rating.GetStatusAsync(Alice)).Waiting);

        RatedResult result = await rating.FinishAsync(Alice, board.Id, Shortest(board));
        Assert.True(result.Change > 0 && result.SpeedPoints > 0);
        Assert.Equal(result.Moves, result.Shortest.Length);
        Assert.Equal(300 + result.Change, result.Status.Rating);
        Assert.Equal(300, result.BestBefore);
        Assert.Equal(new[] { 300, result.Status.Rating }, result.Status.History);
        Assert.False(result.Status.Waiting);

        // Sent again (a dropped connection): the same answer, no second change.
        RatedResult again = await rating.FinishAsync(Alice, board.Id, Array.Empty<byte>());
        Assert.Equal((result.Moves, result.Change, result.Status.Rating, 1), (again.Moves, again.Change, again.Status.Rating, again.Status.Played));

        Assert.NotEqual(board.Id, (await rating.GetBoardAsync(Alice)).Id);
        RatedBoardRecord stored = (await store.GetBoardAsync(board.Id))!;
        Assert.Equal(1, stored.Plays);
        Assert.Equal(RatingRules.Estimate(stored.Length, stored.Robots, stored.Ways).Value, stored.Rating); // plays never move it
        Assert.Equal(result.BoardRating, RatingRules.Estimate(stored.Length, stored.Robots, stored.Ways).Shown);
    });

    [Theory]
    [InlineData(40)]
    [InlineData(0)] // a new server: made on the spot
    public Task TheFirstBoardEver_TakesTwoMoves(int boards) => OnBothAsync(async store =>
    {
        var (rating, _, _, _) = await CreateAsync(store, boards);
        for (int i = 0; i < 12; i++)
        {
            RatedBoard board = await rating.GetBoardAsync($"new-player-guest-id-{i:00}");
            Assert.Equal(2, Solver.Solve(BoardCodec.Decode(board.Board)).Moves.Length);
        }
    });

    [Fact]
    public Task ARank_IsLostALittleBelowItsStart() => OnBothAsync(async store =>
    {
        var (rating, _, _, _) = await CreateAsync(store);
        async Task<RatedResult> GiveUpAt(double at, int held)
        {
            await store.SavePlayerAsync(new RatedPlayerRecord { GuestId = Alice, Rating = at, Deviation = 60, Best = 460, RankFrom = held, Played = 40 });
            return await rating.FinishAsync(Alice, (await rating.GetBoardAsync(Alice)).Id, Array.Empty<byte>());
        }
        RatedResult kept = await GiveUpAt(401, 400), lost = await GiveUpAt(340.6, 400);
        Assert.True(kept.Status.Rating < 400 && lost.Status.Rating < 340);
        Assert.Equal((400, 400), (kept.RankBefore, kept.Status.RankFrom));
        Assert.Equal((400, 300), (lost.RankBefore, lost.Status.RankFrom));
        Assert.Equal(300, (await rating.GetStatusAsync(Alice)).RankFrom);
        Assert.Equal(300, Assert.Single((await rating.GetLeaderboardAsync(Alice)).Top).RankFrom);
    });

    [Fact]
    public Task ARanksBoard_IsTheOneThatFirstReachedIt() => OnBothAsync(async store =>
    {
        var (rating, _, _, time) = await CreateAsync(store);
        async Task<(RatedBoard Board, byte[] Moves, RatedResult Result)> SolveAt(double at)
        {
            await store.SavePlayerAsync(new RatedPlayerRecord { GuestId = Alice, Rating = at, Deviation = 60, Best = at, Played = 40 });
            RatedBoard board = await rating.GetBoardAsync(Alice);
            byte[] moves = Shortest(board);
            time.Advance(TimeSpan.FromMinutes(1));
            return (board, moves, await rating.FinishAsync(Alice, board.Id, moves));
        }
        Assert.Empty((await rating.GetRankBoardAsync(Alice, 400)).Board);
        await SolveAt(320); // still under it
        Assert.Empty((await rating.GetRankBoardAsync(Alice, 400)).Board);
        var first = await SolveAt(399);
        await SolveAt(450); // past it already
        await SolveAt(398); // lost and reached again
        Assert.True(first.Result.Status.Rating >= 400);
        RankBoard reached = await rating.GetRankBoardAsync(Alice, 400);
        Assert.Equal(first.Board.Board, reached.Board);
        Assert.Equal(first.Moves, reached.Solution);
        Assert.Empty((await rating.GetRankBoardAsync(Alice, 600)).Board);
        Assert.Empty((await rating.GetRankBoardAsync(Bob, 400)).Board);
    });

    [Fact]
    public Task GivingUp_Loses_AndTheBestStays() => OnBothAsync(async store =>
    {
        var (rating, _, _, time) = await CreateAsync(store);
        RatedBoard first = await rating.GetBoardAsync(Alice);
        int best = (await rating.FinishAsync(Alice, first.Id, Shortest(first))).Status.Rating;
        time.Advance(TimeSpan.FromDays(2));
        RatedBoard second = await rating.GetBoardAsync(Alice);
        RatedResult result = await rating.FinishAsync(Alice, second.Id, Array.Empty<byte>());
        Assert.Equal(0, result.Moves);
        Assert.True(result.Change < 0);
        Assert.Equal(best, result.Status.Best);
        Assert.Equal(new[] { 300, best, best, result.Status.Rating }, result.Status.History); // the day between repeats
    });

    [Fact]
    public async Task OnlyTheDealtBoard_AndOnlyRealSolutions()
    {
        var (rating, _, _, _) = await CreateAsync(new InMemoryRatingStore());
        RatedBoard board = await rating.GetBoardAsync(Alice);
        await Assert.ThrowsAsync<HubException>(() => rating.FinishAsync(Bob, board.Id, Shortest(board)));
        await Assert.ThrowsAsync<HubException>(() => rating.FinishAsync(Alice, board.Id % 12 + 1, Array.Empty<byte>()));
        await Assert.ThrowsAsync<HubException>(() => rating.FinishAsync(Alice, 9999, Array.Empty<byte>()));
        await Assert.ThrowsAsync<HubException>(() => rating.FinishAsync(Alice, board.Id, new byte[] { 255 }));
        await Assert.ThrowsAsync<HubException>(() => rating.FinishAsync(Alice, board.Id, new byte[65]));
        await Assert.ThrowsAsync<HubException>(() => rating.GetStatusAsync("short"));
        Assert.Equal(0, (await rating.GetStatusAsync(Alice)).Played);
    }

    [Fact]
    public Task TheClock_RunsOnlyInSight_AndASlowSolveEarnsLess() => OnBothAsync(async store =>
    {
        var (rating, _, _, time) = await CreateAsync(store);
        RatedBoard board = await rating.GetBoardAsync(Alice, "Ann", connectionId: "c1");
        Assert.Equal(("Ann", 0), (board.Name, board.SecondsPlayed));
        time.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(30, await rating.PauseAsync(Alice, board.Id, "c1"));
        time.Advance(TimeSpan.FromHours(3));
        Assert.Equal(30, await rating.ResumeAsync(Alice, board.Id, "c1"));
        time.Advance(TimeSpan.FromSeconds(5));
        await rating.DisconnectedAsync("c1");
        time.Advance(TimeSpan.FromHours(3));
        Assert.Equal(0, await rating.ResumeAsync(Bob, board.Id));
        Assert.Equal(35, (await rating.GetBoardAsync(Alice, "Other")).SecondsPlayed);
        time.Advance(TimeSpan.FromMinutes(5));
        RatedResult result = await rating.FinishAsync(Alice, board.Id, Shortest(board));
        Assert.Equal((335, 0), (result.Seconds, result.SpeedPoints));
        Assert.True(result.Change > 0);
        RatedBoard next = await rating.GetBoardAsync(Alice, "Other");
        Assert.Equal(("Ann", 0), (next.Name, next.SecondsPlayed)); // a new board, a new clock; the stored name stands
    });

    [Fact]
    public Task TheLeaderboard_NeedsAFinishedBoard() => OnBothAsync(async store =>
    {
        var (rating, _, _, _) = await CreateAsync(store, boards: 16);
        async Task PlayAsync(string who, string name, int boards, bool solve)
        {
            for (int i = 0; i < boards; i++)
            {
                RatedBoard board = await rating.GetBoardAsync(who, name);
                await rating.FinishAsync(who, board.Id, solve ? Shortest(board) : Array.Empty<byte>());
            }
        }
        await PlayAsync(Alice, "Ann", 1, false);
        await rating.GetBoardAsync(Bob, "Bob"); // opened, not finished
        RatingLeaderboard before = await rating.GetLeaderboardAsync(Bob);
        Assert.Equal((1, 0, 1), (before.Players, before.MyRank, before.Needed));
        await PlayAsync(Bob, "Bob", 1, true);
        RatingLeaderboard after = await rating.GetLeaderboardAsync(Alice);
        Assert.Equal(new[] { "Bob", "Ann" }, after.Top.Select(e => e.Name));
        Assert.Equal((2, 2, 0), (after.Players, after.MyRank, after.Needed));
        Assert.True(after.Top[1].IsMe && !after.Top[0].IsMe);
    });

    [Fact]
    public void PlayersWithoutAName_AreToldApart()
    {
        string first = DailyService.ListedName(Alice, "Player");
        Assert.Matches("^[A-Z][a-z]+ [A-Z][a-z]+$", first);
        Assert.Equal(first, DailyService.ListedName(Alice, null)); // stays theirs
        Assert.NotEqual(first, DailyService.ListedName(Bob, "Player"));
        Assert.Equal("Ann", DailyService.ListedName(Alice, " Ann "));
    }

    [Fact]
    public void Nicknames_FitTheNameLimit_AndRarelyRepeat()
    {
        Assert.Equal(Nicknames.Adjectives.Length, Nicknames.Adjectives.Distinct().Count());
        Assert.Equal(Nicknames.Animals.Length, Nicknames.Animals.Distinct().Count());
        Assert.True(Nicknames.Adjectives.Max(w => w.Length) + 1 + Nicknames.Animals.Max(w => w.Length) <= 20);
        string[] names = Enumerable.Range(0, 100).Select(i => Nicknames.For($"guest-{i:D12}")).ToArray();
        Assert.InRange(names.Distinct().Count(), 90, 100);
    }

    [Theory]
    [InlineData(1200, 5, 8)]
    [InlineData(1399, 5, 12)]
    [InlineData(1600, 8, 12)]
    [InlineData(1900, 8, 15)]
    [InlineData(2200, 12, 17)]
    [InlineData(2900, 15, 17)]
    public async Task BoardsComeInMixedLengths_OfTheLevel(int at, int from, int to)
    {
        var store = new InMemoryRatingStore();
        var (rating, _, _, _) = await CreateAsync(store, boards: 0);
        for (int length = 2; length <= 17; length++)
            for (int i = 0; i < 20; i++)
                await store.AddBoardAsync(new RatedBoardRecord { Length = length, Rating = RatingRules.Estimate(length, 1 + i % 2, 1 << Math.Max(0, length - 6 + i % 5)).Value, Deviation = 120 });
        var lengths = new List<int>();
        for (int i = 0; i < 60; i++)
        {
            string guest = $"mixed-guest-id-{i:000}";
            await store.SavePlayerAsync(new RatedPlayerRecord { GuestId = guest, Rating = at, Deviation = 60, Best = at, Played = 40 });
            lengths.Add((await store.GetBoardAsync((await rating.GetBoardAsync(guest)).Id))!.Length);
        }
        string mix = string.Join(" ", lengths.GroupBy(l => l).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}"));
        Assert.True(lengths.All(l => l >= from && l <= to), mix);
        Assert.True(lengths.Distinct().Count() >= 3, mix);
        Assert.True(lengths.GroupBy(l => l).Max(g => g.Count()) < 45, mix);
    }

    [Fact]
    public async Task EveryBoardOnce_ThenNewOnesAreMade()
    {
        var (rating, store, pool, _) = await CreateAsync(new InMemoryRatingStore(), boards: 5);
        var seen = new HashSet<long>();
        for (int i = 0; i < 8; i++)
        {
            RatedBoard board = await rating.GetBoardAsync(Alice);
            Assert.True(seen.Add(board.Id));
            await rating.FinishAsync(Alice, board.Id, Array.Empty<byte>());
        }
        Assert.True((await store.CountByLengthAsync()).Values.Sum() > 5);
        // The pool was asked for more near her rating, before filling the rest.
        Assert.Equal(RatedBoardPool.MinLength, pool.Next(new Dictionary<int, int>()));
    }

    [Fact]
    public void ThePool_FillsTheEmptiestLengthFirst_ThenRests()
    {
        var pool = new RatedBoardPool(new InMemoryRatingStore(), Options.Create(new RatingOptions { BoardsPerLength = 2, LongBoardsPerLength = 1, LongestBoards = 1 }),
            new FakeTimeProvider(Noon), NullLogger<RatedBoardPool>.Instance);
        var counts = Enumerable.Range(2, 16).ToDictionary(l => l, l => l >= 14 ? 1 : 2);
        Assert.Null(pool.Next(counts));
        counts[9] = 0;
        Assert.Equal(9, pool.Next(counts));
        counts[9] = 2;
        pool.Request(1500);
        Assert.Equal(RatedBoardPool.LengthFor(1500), pool.Next(counts));
        Assert.Equal(6, RatedBoardPool.LengthFor(980));
    }

    [Fact]
    public Task Merging_KeepsTheRatingWithMorePlays_AndNeverDealsABoardTwice() => OnBothAsync(async store =>
    {
        var (rating, _, _, time) = await CreateAsync(store);
        async Task<int> PlayAsync(string who, bool solve)
        {
            time.Advance(TimeSpan.FromMinutes(1));
            RatedBoard board = await rating.GetBoardAsync(who);
            return (await rating.FinishAsync(who, board.Id, solve ? Shortest(board) : Array.Empty<byte>())).Status.Rating;
        }
        await PlayAsync(Alice, false);
        await PlayAsync(Bob, true);
        await PlayAsync(Bob, true);
        int bobs = await PlayAsync(Bob, true);
        long waiting = (await rating.GetBoardAsync(Bob)).Id;

        Assert.Equal(1, await store.MergeGuestAsync(Bob, Alice));
        RatingStatus merged = await rating.GetStatusAsync(Alice);
        Assert.Equal((bobs, 4), (merged.Rating, merged.Played));
        Assert.Equal(new[] { 300, bobs }, merged.History); // her own old rating isn't mixed in
        Assert.Null(await store.GetPlayerAsync(Bob));
        Assert.Equal(0, await store.MergeGuestAsync(Bob, Alice));
        var seen = new HashSet<long>();
        for (int i = 0; i < 8; i++)
        {
            RatedBoard board = await rating.GetBoardAsync(Alice);
            Assert.True(seen.Add(board.Id));
            await rating.FinishAsync(Alice, board.Id, Array.Empty<byte>());
        }
        Assert.Equal(12, (await rating.GetStatusAsync(Alice)).Played);

        await store.DeleteGuestAsync(Alice);
        Assert.Equal(0, (await rating.GetStatusAsync(Alice)).Played);
        Assert.Equal(300, (await rating.GetStatusAsync(Alice)).Rating);
    });
}
