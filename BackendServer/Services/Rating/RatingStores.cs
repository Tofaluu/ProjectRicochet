using Microsoft.EntityFrameworkCore;
using SharedLogic;

namespace BackendServer.Services
{
    /// <summary>Where rated boards and ratings live: PostgreSQL in production, memory otherwise.</summary>
    public interface IRatingStore : IGuestStore
    {
        Task<RatedPlayerRecord?> GetPlayerAsync(string guestId);
        Task SavePlayerAsync(RatedPlayerRecord player);

        Task<long> AddBoardAsync(RatedBoardRecord board);
        Task<RatedBoardRecord?> GetBoardAsync(long id);

        /// <summary>How many boards there are of each length.</summary>
        Task<IReadOnlyDictionary<int, int>> CountByLengthAsync();

        /// <summary>The boards of those lengths this player hasn't played closest to <paramref name="rating"/>, closest first (without their contents).</summary>
        Task<IReadOnlyList<(long Id, double Rating)>> NearestAsync(string guestId, double rating, int count, int minMoves, int maxMoves);

        Task<RatedPlayRecord?> GetPlayAsync(string guestId, long boardId);

        /// <summary>The highest rated players with at least that many boards finished, and how many such players there are.</summary>
        Task<(IReadOnlyList<RatedPlayerRecord> Top, int Players)> GetTopAsync(int count, int minPlayed);

        /// <summary>How many of them are rated higher.</summary>
        Task<int> CountAboveAsync(double rating, int minPlayed);

        /// <summary>Saves the play with both sides' new ratings, all or nothing.</summary>
        Task FinishAsync(RatedPlayRecord play, RatedPlayerRecord player, RatedBoardRecord board);

        /// <summary>The player's plays since then, oldest first, after the last one before (without solutions).</summary>
        Task<IReadOnlyList<RatedPlayRecord>> GetHistoryAsync(string guestId, DateTime sinceUtc);

        /// <summary>The player's first solve that took the rating as shown from under <paramref name="rating"/> to it or past it.</summary>
        Task<RatedPlayRecord?> GetCrossingAsync(string guestId, int rating);

        /// <summary>Everyone's finished boards, under the rank they held.</summary>
        Task<IReadOnlyList<PuzzleResult>> GetResultsAsync();
    }

    /// <summary>Which rating stays when a second device's progress joins the first's: the one with more boards behind it.</summary>
    public static class RatingMerge
    {
        public static (RatedPlayerRecord Merged, bool FromWins) Combine(RatedPlayerRecord from, RatedPlayerRecord? into, string guestId)
        {
            bool fromWins = into == null || from.Played > into.Played;
            RatedPlayerRecord kept = fromWins ? from : into!;
            RatedPlayerRecord waiting = into?.BoardId != null ? into : from;
            return (new RatedPlayerRecord
            {
                GuestId = guestId, Rating = kept.Rating, Deviation = kept.Deviation, Best = kept.Best, RankFrom = kept.RankFrom,
                Played = from.Played + (into?.Played ?? 0), LastPlayedUtc = kept.LastPlayedUtc,
                BoardId = waiting.BoardId, PlayedSeconds = waiting.PlayedSeconds, ClockSinceUtc = waiting.ClockSinceUtc,
            }, fromWins);
        }

        public static RatedPlayRecord Move(RatedPlayRecord play, string guestId, bool counts) => new()
        {
            GuestId = guestId, BoardId = play.BoardId, AtUtc = play.AtUtc, Moves = play.Moves, Solution = play.Solution,
            RatingBefore = play.RatingBefore, RatingAfter = counts ? play.RatingAfter : 0, BestBefore = play.BestBefore, RankBefore = play.RankBefore,
            Seconds = play.Seconds, BoardRating = play.BoardRating, SpeedPoints = play.SpeedPoints,
        };
    }

    public static class RatedResults
    {
        /// <summary>Plays from before ranks were stored (<paramref name="rank"/> 0) go by the rating.</summary>
        public static PuzzleResult From(string guestId, int rank, double rating, int moves, int shortest, double seconds) =>
            new(guestId, rank > 0 ? rank : RatingRules.RankAt(new Rating(rating, 0).Shown), moves, shortest, seconds);
    }

    public sealed class InMemoryRatingStore : IRatingStore
    {
        private readonly object _gate = new();
        private readonly Dictionary<long, RatedBoardRecord> _boards = new();
        private readonly Dictionary<string, RatedPlayerRecord> _players = new();
        private readonly Dictionary<(string, long), RatedPlayRecord> _plays = new();

        public Task<RatedPlayerRecord?> GetPlayerAsync(string guestId)
        {
            lock (_gate)
                return Task.FromResult(_players.TryGetValue(guestId, out RatedPlayerRecord? player) ? Copy(player) : null);
        }

        public Task SavePlayerAsync(RatedPlayerRecord player)
        {
            lock (_gate)
                _players[player.GuestId] = Copy(player);
            return Task.CompletedTask;
        }

        public Task<long> AddBoardAsync(RatedBoardRecord board)
        {
            lock (_gate)
            {
                board.Id = _boards.Count + 1;
                _boards[board.Id] = Copy(board);
                return Task.FromResult(board.Id);
            }
        }

        public Task<RatedBoardRecord?> GetBoardAsync(long id)
        {
            lock (_gate)
                return Task.FromResult(_boards.TryGetValue(id, out RatedBoardRecord? board) ? Copy(board) : null);
        }

        public Task<IReadOnlyDictionary<int, int>> CountByLengthAsync()
        {
            lock (_gate)
                return Task.FromResult<IReadOnlyDictionary<int, int>>(_boards.Values.GroupBy(b => b.Length).ToDictionary(g => g.Key, g => g.Count()));
        }

        public Task<IReadOnlyList<(long Id, double Rating)>> NearestAsync(string guestId, double rating, int count, int minMoves, int maxMoves)
        {
            lock (_gate)
                return Task.FromResult<IReadOnlyList<(long, double)>>(_boards.Values
                    .Where(b => b.Length >= minMoves && b.Length <= maxMoves && !_plays.ContainsKey((guestId, b.Id)))
                    .OrderBy(b => Math.Abs(b.Rating - rating)).ThenBy(b => b.Id).Take(count).Select(b => (b.Id, b.Rating)).ToList());
        }

        public Task<RatedPlayRecord?> GetPlayAsync(string guestId, long boardId)
        {
            lock (_gate)
                return Task.FromResult(_plays.GetValueOrDefault((guestId, boardId)));
        }

        public Task<(IReadOnlyList<RatedPlayerRecord> Top, int Players)> GetTopAsync(int count, int minPlayed)
        {
            lock (_gate)
            {
                List<RatedPlayerRecord> players = _players.Values.Where(p => p.Played >= minPlayed).ToList();
                return Task.FromResult<(IReadOnlyList<RatedPlayerRecord>, int)>((players.OrderByDescending(p => p.Rating).ThenBy(p => p.GuestId)
                    .Take(count).Select(Copy).ToList(), players.Count));
            }
        }

        public Task<int> CountAboveAsync(double rating, int minPlayed)
        {
            lock (_gate)
                return Task.FromResult(_players.Values.Count(p => p.Played >= minPlayed && p.Rating > rating));
        }

        public Task FinishAsync(RatedPlayRecord play, RatedPlayerRecord player, RatedBoardRecord board)
        {
            lock (_gate)
            {
                _plays[(play.GuestId, play.BoardId)] = play;
                _players[player.GuestId] = Copy(player);
                _boards[board.Id] = Copy(board);
            }
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<RatedPlayRecord>> GetHistoryAsync(string guestId, DateTime sinceUtc)
        {
            lock (_gate)
            {
                List<RatedPlayRecord> plays = _plays.Values.Where(p => p.GuestId == guestId && p.RatingAfter > 0).OrderBy(p => p.AtUtc).ToList();
                int first = plays.FindIndex(p => p.AtUtc >= sinceUtc);
                return Task.FromResult<IReadOnlyList<RatedPlayRecord>>(plays.Skip(Math.Max(0, first < 0 ? plays.Count - 1 : first - 1)).ToList());
            }
        }

        public Task<RatedPlayRecord?> GetCrossingAsync(string guestId, int rating)
        {
            double line = rating - 0.5; // shown rounded
            lock (_gate)
                return Task.FromResult(_plays.Values.Where(p => p.GuestId == guestId && p.Solution != null && p.RatingBefore < line && p.RatingAfter >= line)
                    .OrderBy(p => p.AtUtc).FirstOrDefault());
        }

        public Task<IReadOnlyList<PuzzleResult>> GetResultsAsync()
        {
            lock (_gate)
                return Task.FromResult<IReadOnlyList<PuzzleResult>>(_plays.Values
                    .Select(p => RatedResults.From(p.GuestId, p.RankBefore, p.RatingBefore, p.Moves, _boards[p.BoardId].Length, p.Seconds)).ToList());
        }

        public Task<int> MergeGuestAsync(string from, string into)
        {
            lock (_gate)
            {
                if (!_players.Remove(from, out RatedPlayerRecord? player))
                    return Task.FromResult(0);
                (RatedPlayerRecord merged, bool fromWins) = RatingMerge.Combine(player, _players.GetValueOrDefault(into), into);
                if (fromWins)
                    foreach (var key in _plays.Keys.Where(k => k.Item1 == into).ToList())
                        _plays[key] = RatingMerge.Move(_plays[key], into, false);
                foreach (var key in _plays.Keys.Where(k => k.Item1 == from).ToList())
                {
                    _plays.Remove(key, out RatedPlayRecord? play);
                    // A board both played: the play behind the rating that's kept.
                    if (fromWins)
                        _plays[(into, key.Item2)] = RatingMerge.Move(play!, into, true);
                    else
                        _plays.TryAdd((into, key.Item2), RatingMerge.Move(play!, into, false));
                }
                if (merged.BoardId is long board && _plays.ContainsKey((into, board)))
                    merged.BoardId = null;
                _players[into] = merged;
                return Task.FromResult(1);
            }
        }

        public Task DeleteGuestAsync(string guestId)
        {
            lock (_gate)
            {
                _players.Remove(guestId);
                foreach (var key in _plays.Keys.Where(k => k.Item1 == guestId).ToList())
                    _plays.Remove(key);
            }
            return Task.CompletedTask;
        }

        private static RatedPlayerRecord Copy(RatedPlayerRecord p) => new()
        {
            GuestId = p.GuestId, Rating = p.Rating, Deviation = p.Deviation, Best = p.Best, RankFrom = p.RankFrom, Played = p.Played,
            LastPlayedUtc = p.LastPlayedUtc, BoardId = p.BoardId, PlayedSeconds = p.PlayedSeconds, ClockSinceUtc = p.ClockSinceUtc,
        };

        private static RatedBoardRecord Copy(RatedBoardRecord b) => new()
        {
            Id = b.Id, Board = b.Board, Shortest = b.Shortest, Length = b.Length, Robots = b.Robots, Ways = b.Ways, Rating = b.Rating,
            Deviation = b.Deviation, Plays = b.Plays, CreatedUtc = b.CreatedUtc,
        };
    }

    public sealed class EfRatingStore : IRatingStore
    {
        private readonly IDbContextFactory<DailyDbContext> _contexts;

        public EfRatingStore(IDbContextFactory<DailyDbContext> contexts)
        {
            _contexts = contexts;
        }

        public async Task<RatedPlayerRecord?> GetPlayerAsync(string guestId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.RatedPlayers.AsNoTracking().FirstOrDefaultAsync(p => p.GuestId == guestId);
        }

        public async Task SavePlayerAsync(RatedPlayerRecord player)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            await PutAsync(db, player);
            await db.SaveChangesAsync();
        }

        private static async Task PutAsync(DailyDbContext db, RatedPlayerRecord player)
        {
            RatedPlayerRecord? stored = await db.RatedPlayers.FindAsync(player.GuestId);
            if (stored == null)
                db.RatedPlayers.Add(player);
            else
                db.Entry(stored).CurrentValues.SetValues(player);
        }

        public async Task<long> AddBoardAsync(RatedBoardRecord board)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            db.RatedBoards.Add(board);
            await db.SaveChangesAsync();
            return board.Id;
        }

        public async Task<RatedBoardRecord?> GetBoardAsync(long id)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.RatedBoards.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id);
        }

        public async Task<IReadOnlyDictionary<int, int>> CountByLengthAsync()
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.RatedBoards.GroupBy(b => b.Length).Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count);
        }

        public async Task<IReadOnlyList<(long Id, double Rating)>> NearestAsync(string guestId, double rating, int count, int minMoves, int maxMoves)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            var rows = await db.RatedBoards.Where(b => b.Length >= minMoves && b.Length <= maxMoves
                    && !db.RatedPlays.Any(p => p.GuestId == guestId && p.BoardId == b.Id))
                .OrderBy(b => Math.Abs(b.Rating - rating)).ThenBy(b => b.Id).Take(count)
                .Select(b => new { b.Id, b.Rating }).ToListAsync();
            return rows.Select(r => (r.Id, r.Rating)).ToList();
        }

        public async Task<RatedPlayRecord?> GetPlayAsync(string guestId, long boardId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.RatedPlays.AsNoTracking().FirstOrDefaultAsync(p => p.GuestId == guestId && p.BoardId == boardId);
        }

        public async Task<(IReadOnlyList<RatedPlayerRecord> Top, int Players)> GetTopAsync(int count, int minPlayed)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            IQueryable<RatedPlayerRecord> players = db.RatedPlayers.AsNoTracking().Where(p => p.Played >= minPlayed);
            return (await players.OrderByDescending(p => p.Rating).ThenBy(p => p.GuestId).Take(count).ToListAsync(), await players.CountAsync());
        }

        public async Task<int> CountAboveAsync(double rating, int minPlayed)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.RatedPlayers.CountAsync(p => p.Played >= minPlayed && p.Rating > rating);
        }

        public async Task FinishAsync(RatedPlayRecord play, RatedPlayerRecord player, RatedBoardRecord board)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            db.RatedPlays.Add(play);
            await PutAsync(db, player);
            RatedBoardRecord stored = await db.RatedBoards.FirstAsync(b => b.Id == board.Id);
            stored.Rating = board.Rating;
            stored.Deviation = board.Deviation;
            stored.Plays = board.Plays;
            await db.SaveChangesAsync(); // one transaction
        }

        public async Task<IReadOnlyList<RatedPlayRecord>> GetHistoryAsync(string guestId, DateTime sinceUtc)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            IQueryable<RatedPlayRecord> plays = db.RatedPlays.AsNoTracking().Where(p => p.GuestId == guestId && p.RatingAfter > 0)
                .Select(p => new RatedPlayRecord
                {
                    GuestId = p.GuestId, BoardId = p.BoardId, AtUtc = p.AtUtc, Moves = p.Moves, RatingBefore = p.RatingBefore,
                    RatingAfter = p.RatingAfter, BestBefore = p.BestBefore,
                });
            List<RatedPlayRecord> history = await plays.Where(p => p.AtUtc >= sinceUtc).OrderBy(p => p.AtUtc).ToListAsync();
            RatedPlayRecord? before = await plays.Where(p => p.AtUtc < sinceUtc).OrderByDescending(p => p.AtUtc).FirstOrDefaultAsync();
            if (before != null)
                history.Insert(0, before);
            return history;
        }

        public async Task<RatedPlayRecord?> GetCrossingAsync(string guestId, int rating)
        {
            double line = rating - 0.5; // shown rounded
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.RatedPlays.AsNoTracking()
                .Where(p => p.GuestId == guestId && p.Solution != null && p.RatingBefore < line && p.RatingAfter >= line)
                .OrderBy(p => p.AtUtc).FirstOrDefaultAsync();
        }

        public async Task<IReadOnlyList<PuzzleResult>> GetResultsAsync()
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            var rows = await db.RatedPlays.Join(db.RatedBoards, p => p.BoardId, b => b.Id,
                (p, b) => new { p.GuestId, p.RankBefore, p.RatingBefore, p.Moves, b.Length, p.Seconds }).ToListAsync();
            return rows.Select(r => RatedResults.From(r.GuestId, r.RankBefore, r.RatingBefore, r.Moves, r.Length, r.Seconds)).ToList();
        }

        public async Task<int> MergeGuestAsync(string from, string into)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            RatedPlayerRecord? player = await db.RatedPlayers.FindAsync(from);
            if (player == null)
                return 0;
            await using var transaction = await db.Database.BeginTransactionAsync();
            (RatedPlayerRecord merged, bool fromWins) = RatingMerge.Combine(player, await db.RatedPlayers.AsNoTracking()
                .FirstOrDefaultAsync(p => p.GuestId == into), into);
            List<RatedPlayRecord> kept = await db.RatedPlays.Where(p => p.GuestId == into).ToListAsync();
            if (fromWins)
                kept.ForEach(p => p.RatingAfter = 0);
            HashSet<long> played = kept.Select(p => p.BoardId).ToHashSet();
            foreach (RatedPlayRecord play in await db.RatedPlays.Where(p => p.GuestId == from).ToListAsync())
            {
                db.RatedPlays.Remove(play);
                if (played.Add(play.BoardId))
                    db.RatedPlays.Add(RatingMerge.Move(play, into, fromWins));
                else if (fromWins) // a board both played: the play behind the rating that's kept
                    db.Entry(kept.Single(p => p.BoardId == play.BoardId)).CurrentValues.SetValues(RatingMerge.Move(play, into, true));
            }
            if (merged.BoardId is long board && played.Contains(board))
                merged.BoardId = null;
            db.RatedPlayers.Remove(player);
            await PutAsync(db, merged);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return 1;
        }

        public async Task DeleteGuestAsync(string guestId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            await db.RatedPlays.Where(p => p.GuestId == guestId).ExecuteDeleteAsync();
            await db.RatedPlayers.Where(p => p.GuestId == guestId).ExecuteDeleteAsync();
        }
    }
}
