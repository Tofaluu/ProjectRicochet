using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using SharedLogic;

namespace BackendServer.Services
{
    /// <summary>
    /// Rated boards: deals each player boards around their rating from a stored pool, checks their first solution and moves
    /// their rating (<see cref="RatingRules"/>). The clock runs while the board is in sight; an unfinished board waits. The
    /// daily puzzle isn't rated.
    /// </summary>
    public class RatingService
    {
        private const int HistoryDays = 30;
        // The next board is one of this many closest to the rating picked, so equal players don't all get the same order.
        private const int Choices = 6;
        // Closest boards further away than this mean the pool is running out there.
        private const double Near = 80;
        private const int LeaderboardSize = 10;
        /// <summary>Boards to finish before the leaderboard shows a player.</summary>
        public const int LeaderboardBoards = 1;

        private readonly IRatingStore _store;
        private readonly RatedBoardPool _pool;
        private readonly DailyService _daily;
        private readonly RatingOptions _options;
        private readonly TimeProvider _time;
        private readonly Random _random;
        private readonly ConcurrentDictionary<string, (string GuestId, long BoardId)> _running = new(); // connection -> its clock
        private readonly SemaphoreSlim _gate = new(1, 1); // a double tap can't finish a board twice or be dealt two

        public RatingService(IRatingStore store, RatedBoardPool pool, DailyService daily, IOptions<RatingOptions> options, TimeProvider time)
        {
            _store = store;
            _pool = pool;
            _daily = daily;
            _options = options.Value;
            _time = time;
            _random = _options.Seed.HasValue ? new Random(_options.Seed.Value) : new Random();
        }

        private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

        public async Task<RatingStatus> GetStatusAsync(string guestId)
        {
            guestId = _daily.Player(guestId);
            return await StatusAsync(guestId, await _store.GetPlayerAsync(guestId));
        }

        /// <param name="connectionId">The caller's connection: the clock pauses if it drops (null = never).</param>
        public async Task<RatedBoard> GetBoardAsync(string guestId, string name = "", bool rename = false, string? connectionId = null)
        {
            guestId = _daily.Player(guestId);
            string stored = await _daily.SettleNameAsync(guestId, name, rename);
            await _gate.WaitAsync();
            try
            {
                RatedPlayerRecord player = await _store.GetPlayerAsync(guestId) ?? new RatedPlayerRecord
                {
                    GuestId = guestId, Rating = RatingRules.StartRating, Deviation = RatingRules.StartDeviation, Best = RatingRules.StartRating,
                };
                RatedBoardRecord? board = player.BoardId is long waiting ? await _store.GetBoardAsync(waiting) : null;
                if (board == null)
                {
                    board = await PickAsync(player);
                    player.BoardId = board.Id;
                    player.PlayedSeconds = 0;
                    player.ClockSinceUtc = null;
                }
                player.ClockSinceUtc ??= UtcNow;
                await _store.SavePlayerAsync(player);
                if (connectionId != null)
                    _running[connectionId] = (guestId, board.Id);
                return new RatedBoard
                {
                    Id = board.Id,
                    Board = board.Board,
                    SecondsPlayed = player.SecondsAt(UtcNow),
                    Name = stored,
                    Status = await StatusAsync(guestId, player),
                };
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task<RatedBoardRecord> PickAsync(RatedPlayerRecord player)
        {
            // Everyone's first is the shortest there is, so opening Puzzles isn't overwhelming.
            if (player.Played == 0)
            {
                const int length = RatedBoardPool.MinLength;
                var easy = await _store.NearestAsync(player.GuestId, RatingRules.Estimate(length, 1).Value, Choices, length, length);
                return easy.Count > 0 && await _store.GetBoardAsync(easy[_random.Next(easy.Count)].Id) is { } first
                    ? first : await _pool.MakeAsync(length);
            }
            (int minMoves, int maxMoves) = RatingRules.DealMoves(player.Rating);
            double wanted = RatingRules.Deal(player.Rating, _random.NextDouble());
            IReadOnlyList<(long Id, double Rating)> near = await _store.NearestAsync(player.GuestId, wanted, Choices, minMoves, maxMoves);
            if (near.Count < Choices || Math.Abs(near[^1].Rating - wanted) > Near)
                _pool.Request(wanted);
            List<(long Id, double Rating)> close = near.Where(b => Math.Abs(b.Rating - wanted) <= Near).ToList();
            if (close.Count == 0)
            {
                // Nothing left at their level: the closest of any length, rather than a wait of minutes for a long one.
                if (near.Count == 0)
                    near = await _store.NearestAsync(player.GuestId, wanted, 1, RatedBoardPool.MinLength, RatedBoardPool.MaxLength);
                if (near.Count > 0 && (Math.Abs(near[0].Rating - player.Rating) <= RatingRules.Reach || minMoves > RatedBoardPool.MaxQuickLength))
                    close.Add(near[0]);
            }
            if (close.Count > 0 && await _store.GetBoardAsync(close[_random.Next(close.Count)].Id) is { } picked)
                return picked;
            return await _pool.MakeAsync(RatedBoardPool.LengthFor(wanted, quick: true)); // a new server's first minutes
        }

        /// <summary>The board went out of sight; returns the seconds played. Nothing for a board that isn't the player's.</summary>
        public Task<double> PauseAsync(string guestId, long boardId, string? connectionId = null)
        {
            if (connectionId != null)
                _running.TryRemove(connectionId, out _);
            return SetClockAsync(guestId, boardId, run: false);
        }

        public Task<double> ResumeAsync(string guestId, long boardId, string? connectionId = null)
        {
            if (connectionId != null)
                _running[connectionId] = (guestId, boardId);
            return SetClockAsync(guestId, boardId, run: true);
        }

        public async Task DisconnectedAsync(string connectionId)
        {
            if (_running.TryRemove(connectionId, out var running))
                await SetClockAsync(running.GuestId, running.BoardId, run: false);
        }

        private async Task<double> SetClockAsync(string guestId, long boardId, bool run)
        {
            guestId = _daily.Player(guestId);
            await _gate.WaitAsync();
            try
            {
                RatedPlayerRecord? player = await _store.GetPlayerAsync(guestId);
                if (player == null || player.BoardId != boardId)
                    return 0;
                DateTime now = UtcNow;
                if (run != (player.ClockSinceUtc != null))
                {
                    player.PlayedSeconds = player.SecondsAt(now);
                    player.ClockSinceUtc = run ? now : null;
                    await _store.SavePlayerAsync(player);
                }
                return player.SecondsAt(now);
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<RatingLeaderboard> GetLeaderboardAsync(string guestId)
        {
            guestId = _daily.Player(guestId);
            (IReadOnlyList<RatedPlayerRecord> top, int players) = await _store.GetTopAsync(LeaderboardSize, LeaderboardBoards);
            RatedPlayerRecord? me = await _store.GetPlayerAsync(guestId);
            int needed = Math.Max(0, LeaderboardBoards - (me?.Played ?? 0));
            var entries = new List<RatingEntry>();
            foreach (RatedPlayerRecord player in top)
                entries.Add(new RatingEntry
                {
                    // Equal ratings, as shown, share a place.
                    Rank = entries.Count > 0 && entries[^1].Rating == Shown(player.Rating) ? entries[^1].Rank : entries.Count + 1,
                    Name = await _daily.ListedNameAsync(player.GuestId), Rating = Shown(player.Rating), RankFrom = RankOf(player),
                    IsMe = player.GuestId == guestId,
                });
            return new RatingLeaderboard
            {
                Top = entries.ToArray(),
                MyRank = needed > 0 ? 0 : entries.Find(e => e.IsMe)?.Rank ?? 1 + await _store.CountAboveAsync(me!.Rating, LeaderboardBoards),
                Needed = needed,
                Players = players,
            };
        }

        /// <summary>The board that first took the player over a rank's start, with their solution.</summary>
        public async Task<RankBoard> GetRankBoardAsync(string guestId, int rankFrom)
        {
            RatedPlayRecord? play = await _store.GetCrossingAsync(_daily.Player(guestId), rankFrom);
            RatedBoardRecord? board = play == null ? null : await _store.GetBoardAsync(play.BoardId);
            return new RankBoard { Board = board?.Board ?? Array.Empty<byte>(), Solution = board == null ? Array.Empty<byte>() : play!.Solution! };
        }

        /// <param name="moveData">The solution's <see cref="MoveCodec"/> bytes; empty = giving up.</param>
        public async Task<RatedResult> FinishAsync(string guestId, long boardId, byte[] moveData)
        {
            guestId = _daily.Player(guestId);
            await _gate.WaitAsync();
            try
            {
                RatedBoardRecord board = await _store.GetBoardAsync(boardId) ?? throw new HubException("That board doesn't exist.");
                RatedPlayRecord? play = await _store.GetPlayAsync(guestId, boardId);
                RatedPlayerRecord? player = await _store.GetPlayerAsync(guestId);
                if (play == null)
                {
                    if (player == null || player.BoardId != boardId)
                        throw new HubException("That isn't your board.");
                    int moves = CheckSolution(board, moveData);
                    play = await RateAsync(player, board, moves, moveData);
                }
                return new RatedResult
                {
                    Id = boardId,
                    Moves = play.Moves,
                    Shortest = board.Shortest,
                    Change = (play.RatingAfter > 0 ? Shown(play.RatingAfter) : Shown(play.RatingBefore)) - Shown(play.RatingBefore),
                    SpeedPoints = play.SpeedPoints,
                    Seconds = play.Seconds,
                    BoardRating = Shown(play.BoardRating),
                    BestBefore = Shown(play.BestBefore),
                    RankBefore = play.RankBefore,
                    Status = await StatusAsync(guestId, player),
                };
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task<RatedPlayRecord> RateAsync(RatedPlayerRecord player, RatedBoardRecord board, int moves, byte[] moveData)
        {
            RatedOutcome outcome = RatingRules.Outcome(moves, board.Length);
            Rating mine = RatingOf(player), its = new Rating(board.Rating, board.Deviation);
            DateTime now = UtcNow;
            double seconds = player.SecondsAt(now), speed = RatingRules.SpeedLeft(Shown(player.Rating), seconds);
            Rating after = RatingRules.After(mine, its, outcome, speed, player.Played);
            var play = new RatedPlayRecord
            {
                GuestId = player.GuestId, BoardId = board.Id, AtUtc = now, Moves = moves, Solution = moves > 0 ? moveData : null,
                RatingBefore = mine.Value, RatingAfter = after.Value, BestBefore = player.Best, RankBefore = RankOf(player),
                Seconds = seconds, BoardRating = its.Value, SpeedPoints = after.Shown - RatingRules.After(mine, its, outcome, 0, player.Played).Shown,
            };
            player.RankFrom = RatingRules.RankAt(after.Shown, play.RankBefore);
            player.Rating = after.Value;
            player.Deviation = after.Deviation;
            player.Best = Math.Max(player.Best, after.Value);
            player.Played++;
            player.LastPlayedUtc = play.AtUtc;
            player.BoardId = null;
            player.PlayedSeconds = 0;
            player.ClockSinceUtc = null;
            board.Plays++;
            await _store.FinishAsync(play, player, board);
            return play;
        }

        // The solution's length, 0 for giving up.
        private int CheckSolution(RatedBoardRecord board, byte[] moveData)
        {
            if (moveData == null || moveData.Length == 0)
                return 0;
            if (moveData.Length > _options.MaxSolutionMoves)
                throw new HubException("That isn't a valid solution.");
            Move[] moves;
            try
            {
                moves = MoveCodec.Decode(moveData);
            }
            catch (FormatException)
            {
                throw new HubException("That isn't a valid solution.");
            }
            RoundSetup round = BoardCodec.Decode(board.Board);
            if (GameRules.ValidateSolution(round.Grid, round.Robots, round.Target, moves) != SolutionResult.Valid)
                throw new HubException("That isn't a valid solution.");
            return moves.Length;
        }

        private Rating RatingOf(RatedPlayerRecord player) => RatingRules.Rested(new Rating(player.Rating, player.Deviation),
            player.LastPlayedUtc is DateTime last ? (UtcNow - last).TotalDays : 0);

        private static int Shown(double rating) => new Rating(rating, 0).Shown;

        private static int RankOf(RatedPlayerRecord player) => RatingRules.RankAt(Shown(player.Rating), player.RankFrom);

        private async Task<RatingStatus> StatusAsync(string guestId, RatedPlayerRecord? player) => new()
        {
            Rating = Shown(player?.Rating ?? RatingRules.StartRating),
            Best = Shown(player?.Best ?? RatingRules.StartRating),
            RankFrom = player == null ? RatingRules.RankAt((int)RatingRules.StartRating) : RankOf(player),
            Played = player?.Played ?? 0,
            Waiting = player?.BoardId != null,
            History = player == null || player.Played == 0 ? Array.Empty<int>() : await HistoryAsync(guestId),
        };

        // The rating at the end of each day; days without a play repeat the one before. Starts with the rating before the first
        // play shown, so one day's play already makes a line.
        private async Task<int[]> HistoryAsync(string guestId)
        {
            DateTime now = UtcNow;
            DateOnly today = _daily.DayAt(now), first = today.AddDays(1 - HistoryDays);
            IReadOnlyList<RatedPlayRecord> plays = await _store.GetHistoryAsync(guestId, now.AddDays(-HistoryDays - 1));
            if (plays.Count == 0)
                return Array.Empty<int>();
            DateOnly day = _daily.DayAt(plays[0].AtUtc);
            if (day < first)
                day = first;
            var history = new List<int>();
            double rating = plays[0].RatingBefore;
            foreach (RatedPlayRecord play in plays.Where(p => _daily.DayAt(p.AtUtc) < day))
                rating = play.RatingAfter;
            history.Add(Shown(rating));
            for (; day <= today; day = day.AddDays(1))
            {
                foreach (RatedPlayRecord play in plays.Where(p => _daily.DayAt(p.AtUtc) == day))
                    rating = play.RatingAfter;
                history.Add(Shown(rating));
            }
            return history.TakeLast(HistoryDays + 1).ToArray();
        }
    }
}
