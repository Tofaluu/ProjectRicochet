using Microsoft.EntityFrameworkCore;

namespace BackendServer.Services
{
    /// <summary>A day's mini puzzle (<c>mini_puzzles</c>), numbered like the daily.</summary>
    public class MiniPuzzleRecord
    {
        public int Number { get; set; }

        /// <summary><see cref="SharedLogic.BoardCodec"/> bytes.</summary>
        public byte[] Board { get; set; } = Array.Empty<byte>();

        /// <summary><see cref="SharedLogic.MoveCodec"/> bytes of a shortest solution (sent to players only once its day is over).</summary>
        public byte[] Shortest { get; set; } = Array.Empty<byte>();

        public DateTime CreatedUtc { get; set; }
    }

    /// <summary>One player on one day's mini (<c>mini_entries</c>).</summary>
    public class MiniEntryRecord
    {
        public int Number { get; set; }
        public string GuestId { get; set; } = "";
        public DateTime OpenedUtc { get; set; }

        /// <summary>Seconds played before <see cref="ClockSinceUtc"/>, which is when the clock last started (null = paused).</summary>
        public double PlayedSeconds { get; set; }
        public DateTime? ClockSinceUtc { get; set; }

        /// <summary>0 until solved.</summary>
        public int BestMoves { get; set; }
        public double BestSeconds { get; set; }
        public byte[]? BestSolution { get; set; }
        public DateTime? SolvedUtc { get; set; }

        public double Played(DateTime now) =>
            PlayedSeconds + (ClockSinceUtc.HasValue ? Math.Max(0, (now - ClockSinceUtc.Value).TotalSeconds) : 0);

        public MiniEntryRecord As(string guestId) => new()
        {
            Number = Number, GuestId = guestId, OpenedUtc = OpenedUtc, PlayedSeconds = PlayedSeconds, ClockSinceUtc = ClockSinceUtc,
            BestMoves = BestMoves, BestSeconds = BestSeconds, BestSolution = BestSolution, SolvedUtc = SolvedUtc,
        };

        /// <summary>The better of two results for the same day, as with the daily (<see cref="DailyMerge"/>).</summary>
        public bool IsBetterThan(MiniEntryRecord other)
        {
            if ((BestMoves > 0) != (other.BestMoves > 0))
                return BestMoves > 0;
            if (BestMoves != other.BestMoves)
                return BestMoves < other.BestMoves;
            return BestSeconds != other.BestSeconds ? BestSeconds < other.BestSeconds : OpenedUtc < other.OpenedUtc;
        }
    }

    /// <summary>
    /// One player on a past mini played after its day (<c>mini_archive</c>), kept apart from <see cref="MiniEntryRecord"/> like
    /// the daily's <see cref="DailyArchiveRecord"/>.
    /// </summary>
    public class MiniArchiveRecord
    {
        public int Number { get; set; }
        public string GuestId { get; set; } = "";
        public DateTime OpenedUtc { get; set; }

        /// <summary>0 until solved.</summary>
        public int BestMoves { get; set; }
        public byte[]? BestSolution { get; set; }
        public DateTime? SolvedUtc { get; set; }

        /// <summary>When the player looked at the shortest solution (null = never).</summary>
        public DateTime? SawSolutionUtc { get; set; }

        public MiniArchiveRecord As(string guestId) => new()
        {
            Number = Number, GuestId = guestId, OpenedUtc = OpenedUtc, BestMoves = BestMoves, BestSolution = BestSolution,
            SolvedUtc = SolvedUtc, SawSolutionUtc = SawSolutionUtc,
        };

        /// <summary>Takes over another guest's play of the same day: the better solve, the earlier look at the solution.</summary>
        public void Merge(MiniArchiveRecord other)
        {
            if (other.BestMoves > 0 && (BestMoves == 0 || other.BestMoves < BestMoves))
                (BestMoves, BestSolution, SolvedUtc) = (other.BestMoves, other.BestSolution, other.SolvedUtc);
            if (other.OpenedUtc < OpenedUtc)
                OpenedUtc = other.OpenedUtc;
            if (SawSolutionUtc == null || other.SawSolutionUtc < SawSolutionUtc)
                SawSolutionUtc = other.SawSolutionUtc;
        }
    }

    /// <summary>Where the minis live: PostgreSQL in production, memory otherwise.</summary>
    public interface IMiniStore : IGuestStore
    {
        Task<MiniPuzzleRecord?> GetPuzzleAsync(int number);

        /// <summary>Keeps the one already stored if there is one.</summary>
        Task SavePuzzleAsync(MiniPuzzleRecord puzzle);

        Task<MiniEntryRecord?> GetEntryAsync(int number, string guestId);
        Task SaveEntryAsync(MiniEntryRecord entry);
        Task<IReadOnlyList<int>> GetSolvedNumbersAsync(string guestId, int from, int to);

        /// <summary>The day's best results (fewest moves, then fastest) and how many solved it.</summary>
        Task<(IReadOnlyList<MiniEntryRecord> Top, int Players)> GetLeaderboardAsync(int number, int count);
        Task<int> GetRankAsync(int number, int moves, double seconds);

        /// <summary>The minis up to a day, oldest first, with their shortest lengths.</summary>
        Task<IReadOnlyList<(int Number, int ShortestLength)>> GetLengthsAsync(int upTo);
        Task<IReadOnlyList<MiniEntryRecord>> GetEntriesAsync(string guestId);
        Task<IReadOnlyList<MiniArchiveRecord>> GetArchiveAsync(string guestId);
        Task<MiniArchiveRecord?> GetArchiveEntryAsync(int number, string guestId);
        Task SaveArchiveEntryAsync(MiniArchiveRecord entry);
    }

    public sealed class InMemoryMiniStore : IMiniStore
    {
        private readonly object _gate = new();
        private readonly Dictionary<int, MiniPuzzleRecord> _puzzles = new();
        private readonly Dictionary<(int Number, string GuestId), MiniEntryRecord> _entries = new();
        private readonly Dictionary<(int Number, string GuestId), MiniArchiveRecord> _archive = new();

        public Task<MiniPuzzleRecord?> GetPuzzleAsync(int number)
        {
            lock (_gate)
                return Task.FromResult(_puzzles.GetValueOrDefault(number));
        }

        public Task SavePuzzleAsync(MiniPuzzleRecord puzzle)
        {
            lock (_gate)
                _puzzles.TryAdd(puzzle.Number, puzzle);
            return Task.CompletedTask;
        }

        public Task<MiniEntryRecord?> GetEntryAsync(int number, string guestId)
        {
            lock (_gate)
                return Task.FromResult(_entries.TryGetValue((number, guestId), out MiniEntryRecord? entry) ? entry.As(guestId) : null);
        }

        public Task SaveEntryAsync(MiniEntryRecord entry)
        {
            lock (_gate)
                _entries[(entry.Number, entry.GuestId)] = entry.As(entry.GuestId);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<int>> GetSolvedNumbersAsync(string guestId, int from, int to)
        {
            lock (_gate)
                return Task.FromResult<IReadOnlyList<int>>(_entries.Values
                    .Where(e => e.GuestId == guestId && e.BestMoves > 0 && e.Number >= from && e.Number <= to).Select(e => e.Number).ToList());
        }

        public Task<(IReadOnlyList<MiniEntryRecord> Top, int Players)> GetLeaderboardAsync(int number, int count)
        {
            lock (_gate)
            {
                List<MiniEntryRecord> solved = _entries.Values.Where(e => e.Number == number && e.BestMoves > 0)
                    .OrderBy(e => e.BestMoves).ThenBy(e => e.BestSeconds).ToList();
                return Task.FromResult<(IReadOnlyList<MiniEntryRecord>, int)>((solved.Take(count).Select(e => e.As(e.GuestId)).ToList(), solved.Count));
            }
        }

        public Task<int> GetRankAsync(int number, int moves, double seconds)
        {
            lock (_gate)
                return Task.FromResult(1 + _entries.Values.Count(e => e.Number == number && e.BestMoves > 0
                    && (e.BestMoves < moves || (e.BestMoves == moves && e.BestSeconds < seconds))));
        }

        public Task<IReadOnlyList<(int Number, int ShortestLength)>> GetLengthsAsync(int upTo)
        {
            lock (_gate)
                return Task.FromResult<IReadOnlyList<(int, int)>>(_puzzles.Values.Where(p => p.Number <= upTo).OrderBy(p => p.Number)
                    .Select(p => (p.Number, p.Shortest.Length)).ToList());
        }

        public Task<IReadOnlyList<MiniEntryRecord>> GetEntriesAsync(string guestId)
        {
            lock (_gate)
                return Task.FromResult<IReadOnlyList<MiniEntryRecord>>(_entries.Values.Where(e => e.GuestId == guestId).Select(e => e.As(guestId)).ToList());
        }

        public Task<IReadOnlyList<MiniArchiveRecord>> GetArchiveAsync(string guestId)
        {
            lock (_gate)
                return Task.FromResult<IReadOnlyList<MiniArchiveRecord>>(_archive.Values.Where(e => e.GuestId == guestId).Select(e => e.As(guestId)).ToList());
        }

        public Task<MiniArchiveRecord?> GetArchiveEntryAsync(int number, string guestId)
        {
            lock (_gate)
                return Task.FromResult(_archive.TryGetValue((number, guestId), out MiniArchiveRecord? entry) ? entry.As(guestId) : null);
        }

        public Task SaveArchiveEntryAsync(MiniArchiveRecord entry)
        {
            lock (_gate)
                _archive[(entry.Number, entry.GuestId)] = entry.As(entry.GuestId);
            return Task.CompletedTask;
        }

        public Task<int> MergeGuestAsync(string from, string into)
        {
            lock (_gate)
            {
                List<MiniEntryRecord> moved = _entries.Values.Where(e => e.GuestId == from).ToList();
                foreach (MiniEntryRecord entry in moved)
                {
                    _entries.Remove((entry.Number, from));
                    if (!_entries.TryGetValue((entry.Number, into), out MiniEntryRecord? kept) || entry.IsBetterThan(kept))
                        _entries[(entry.Number, into)] = entry.As(into);
                }
                List<MiniArchiveRecord> plays = _archive.Values.Where(e => e.GuestId == from).ToList();
                foreach (MiniArchiveRecord play in plays)
                {
                    _archive.Remove((play.Number, from));
                    if (_archive.TryGetValue((play.Number, into), out MiniArchiveRecord? kept))
                        kept.Merge(play);
                    else
                        _archive[(play.Number, into)] = play.As(into);
                }
                return Task.FromResult(moved.Count + plays.Count);
            }
        }

        public Task DeleteGuestAsync(string guestId)
        {
            lock (_gate)
            {
                foreach (var key in _entries.Keys.Where(k => k.GuestId == guestId).ToList())
                    _entries.Remove(key);
                foreach (var key in _archive.Keys.Where(k => k.GuestId == guestId).ToList())
                    _archive.Remove(key);
            }
            return Task.CompletedTask;
        }
    }

    public sealed class EfMiniStore : IMiniStore
    {
        private readonly IDbContextFactory<DailyDbContext> _contexts;

        public EfMiniStore(IDbContextFactory<DailyDbContext> contexts)
        {
            _contexts = contexts;
        }

        public async Task<MiniPuzzleRecord?> GetPuzzleAsync(int number)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.MiniPuzzles.AsNoTracking().FirstOrDefaultAsync(p => p.Number == number);
        }

        public async Task SavePuzzleAsync(MiniPuzzleRecord puzzle)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            if (await db.MiniPuzzles.AnyAsync(p => p.Number == puzzle.Number))
                return;
            db.MiniPuzzles.Add(puzzle);
            await db.SaveChangesAsync();
        }

        public async Task<MiniEntryRecord?> GetEntryAsync(int number, string guestId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.MiniEntries.AsNoTracking().FirstOrDefaultAsync(e => e.Number == number && e.GuestId == guestId);
        }

        public async Task SaveEntryAsync(MiniEntryRecord entry)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            MiniEntryRecord? stored = await db.MiniEntries.FindAsync(entry.Number, entry.GuestId);
            if (stored == null)
                db.MiniEntries.Add(entry);
            else
                db.Entry(stored).CurrentValues.SetValues(entry);
            await db.SaveChangesAsync();
        }

        public async Task<IReadOnlyList<int>> GetSolvedNumbersAsync(string guestId, int from, int to)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.MiniEntries.Where(e => e.GuestId == guestId && e.BestMoves > 0 && e.Number >= from && e.Number <= to)
                .Select(e => e.Number).ToListAsync();
        }

        public async Task<(IReadOnlyList<MiniEntryRecord> Top, int Players)> GetLeaderboardAsync(int number, int count)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            IQueryable<MiniEntryRecord> solved = db.MiniEntries.AsNoTracking().Where(e => e.Number == number && e.BestMoves > 0);
            return (await solved.OrderBy(e => e.BestMoves).ThenBy(e => e.BestSeconds).Take(count).ToListAsync(), await solved.CountAsync());
        }

        public async Task<int> GetRankAsync(int number, int moves, double seconds)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return 1 + await db.MiniEntries.CountAsync(e => e.Number == number && e.BestMoves > 0
                && (e.BestMoves < moves || (e.BestMoves == moves && e.BestSeconds < seconds)));
        }

        public async Task<IReadOnlyList<(int Number, int ShortestLength)>> GetLengthsAsync(int upTo)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            var rows = await db.MiniPuzzles.Where(p => p.Number <= upTo).OrderBy(p => p.Number)
                .Select(p => new { p.Number, p.Shortest.Length }).ToListAsync();
            return rows.Select(r => (r.Number, r.Length)).ToList();
        }

        public async Task<IReadOnlyList<MiniEntryRecord>> GetEntriesAsync(string guestId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.MiniEntries.AsNoTracking().Where(e => e.GuestId == guestId).ToListAsync();
        }

        public async Task<IReadOnlyList<MiniArchiveRecord>> GetArchiveAsync(string guestId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.MiniArchive.AsNoTracking().Where(e => e.GuestId == guestId).ToListAsync();
        }

        public async Task<MiniArchiveRecord?> GetArchiveEntryAsync(int number, string guestId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.MiniArchive.AsNoTracking().FirstOrDefaultAsync(e => e.Number == number && e.GuestId == guestId);
        }

        public async Task SaveArchiveEntryAsync(MiniArchiveRecord entry)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            MiniArchiveRecord? stored = await db.MiniArchive.FindAsync(entry.Number, entry.GuestId);
            if (stored == null)
                db.MiniArchive.Add(entry);
            else
                db.Entry(stored).CurrentValues.SetValues(entry);
            await db.SaveChangesAsync();
        }

        public async Task<int> MergeGuestAsync(string from, string into)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            List<MiniEntryRecord> moved = await db.MiniEntries.Where(e => e.GuestId == from).ToListAsync();
            List<MiniArchiveRecord> plays = await db.MiniArchive.Where(e => e.GuestId == from).ToListAsync();
            if (moved.Count + plays.Count == 0)
                return 0;
            Dictionary<int, MiniEntryRecord> kept = await db.MiniEntries.Where(e => e.GuestId == into).ToDictionaryAsync(e => e.Number);
            foreach (MiniEntryRecord entry in moved)
            {
                db.MiniEntries.Remove(entry);
                if (!kept.TryGetValue(entry.Number, out MiniEntryRecord? mine))
                    db.MiniEntries.Add(entry.As(into));
                else if (entry.IsBetterThan(mine))
                    db.Entry(mine).CurrentValues.SetValues(entry.As(into));
            }
            Dictionary<int, MiniArchiveRecord> keptPlays = await db.MiniArchive.Where(e => e.GuestId == into).ToDictionaryAsync(e => e.Number);
            foreach (MiniArchiveRecord play in plays)
            {
                db.MiniArchive.Remove(play);
                if (keptPlays.TryGetValue(play.Number, out MiniArchiveRecord? mine))
                    mine.Merge(play);
                else
                    db.MiniArchive.Add(play.As(into));
            }
            await db.SaveChangesAsync(); // one transaction
            return moved.Count + plays.Count;
        }

        public async Task DeleteGuestAsync(string guestId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            await db.MiniEntries.Where(e => e.GuestId == guestId).ExecuteDeleteAsync();
            await db.MiniArchive.Where(e => e.GuestId == guestId).ExecuteDeleteAsync();
        }
    }
}
