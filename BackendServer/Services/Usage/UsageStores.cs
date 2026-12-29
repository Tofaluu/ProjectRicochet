using Microsoft.EntityFrameworkCore;

namespace BackendServer.Services
{
    /// <summary>Usage events in memory: used when no database is configured (local runs, tests).</summary>
    public sealed class InMemoryUsageStore : IUsageStore
    {
        private readonly object _gate = new();
        private readonly List<UsageEventRecord> _events = new();
        private readonly Dictionary<DateOnly, int> _peaks = new();

        public Task AddAsync(UsageEventRecord e)
        {
            lock (_gate)
            {
                e.Id = _events.Count + 1;
                _events.Add(e);
            }
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<UsageEventRecord>> GetSinceAsync(DateTime fromUtc)
        {
            lock (_gate)
                return Task.FromResult<IReadOnlyList<UsageEventRecord>>(_events.Where(e => !e.Internal && e.AtUtc >= fromUtc).ToList());
        }

        public Task<IReadOnlyDictionary<string, DateTime>> GetFirstSeenAsync(IReadOnlyCollection<string> guestIds)
        {
            lock (_gate)
            {
                IReadOnlyDictionary<string, DateTime> first = _events
                    .Where(e => !e.Internal && guestIds.Contains(e.GuestId))
                    .GroupBy(e => e.GuestId)
                    .ToDictionary(g => g.Key, g => g.Min(e => e.AtUtc));
                return Task.FromResult(first);
            }
        }

        public Task<IReadOnlySet<string>> GetTouchedAsync(IReadOnlyCollection<string> guestIds)
        {
            lock (_gate)
                return Task.FromResult<IReadOnlySet<string>>(Touched().Where(guestIds.Contains).ToHashSet());
        }

        private HashSet<string> Touched() =>
            _events.Where(e => !e.Internal && !UsageService.Untouched.Contains(e.Kind)).Select(e => e.GuestId).ToHashSet();

        public Task RaisePeakAsync(DateOnly day, int peak, DateTime atUtc)
        {
            lock (_gate)
                if (peak > _peaks.GetValueOrDefault(day))
                    _peaks[day] = peak;
            return Task.CompletedTask;
        }

        public Task<bool> IsInternalAsync(string guestId)
        {
            lock (_gate)
                return Task.FromResult(_events.Any(e => e.Internal && e.GuestId == guestId));
        }

        public Task<IReadOnlyList<string>> GetInternalGuestsAsync()
        {
            lock (_gate)
                return Task.FromResult<IReadOnlyList<string>>(_events.Where(e => e.Internal).Select(e => e.GuestId).Distinct().ToList());
        }

        public Task<UsageCounts> GetAllTimeAsync()
        {
            lock (_gate)
            {
                HashSet<string> touched = Touched();
                List<UsageEventRecord> counted = _events.Where(e => !e.Internal && touched.Contains(e.GuestId)).ToList();
                int players = counted.Where(e => !UsageService.IsAccountKind(e.Kind)).Select(e => e.GuestId).Distinct().Count();
                IReadOnlyDictionary<string, int> kinds = counted.GroupBy(e => e.Kind).ToDictionary(g => g.Key, g => g.Count());
                return Task.FromResult(new UsageCounts(players, kinds, _peaks.Values.DefaultIfEmpty(0).Max()));
            }
        }

        public Task DeleteGuestAsync(string guestId)
        {
            lock (_gate)
                _events.RemoveAll(e => e.GuestId == guestId);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyDictionary<DateOnly, int>> GetPeaksAsync(DateOnly first)
        {
            lock (_gate)
                return Task.FromResult<IReadOnlyDictionary<DateOnly, int>>(_peaks.Where(p => p.Key >= first).ToDictionary(p => p.Key, p => p.Value));
        }
    }

    /// <summary>Usage events in the database (PostgreSQL in production), next to the daily puzzle's tables.</summary>
    public sealed class EfUsageStore : IUsageStore
    {
        private readonly IDbContextFactory<DailyDbContext> _contexts;

        public EfUsageStore(IDbContextFactory<DailyDbContext> contexts)
        {
            _contexts = contexts;
        }

        public async Task AddAsync(UsageEventRecord e)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            db.UsageEvents.Add(e);
            await db.SaveChangesAsync();
        }

        public async Task<IReadOnlyList<UsageEventRecord>> GetSinceAsync(DateTime fromUtc)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.UsageEvents.AsNoTracking().Where(e => !e.Internal && e.AtUtc >= fromUtc).ToListAsync();
        }

        public async Task<IReadOnlyDictionary<string, DateTime>> GetFirstSeenAsync(IReadOnlyCollection<string> guestIds)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            List<string> ids = guestIds.ToList();
            return await db.UsageEvents.AsNoTracking()
                .Where(e => !e.Internal && ids.Contains(e.GuestId))
                .GroupBy(e => e.GuestId)
                .Select(g => new { g.Key, First = g.Min(e => e.AtUtc) })
                .ToDictionaryAsync(x => x.Key, x => x.First);
        }

        public async Task<IReadOnlySet<string>> GetTouchedAsync(IReadOnlyCollection<string> guestIds)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            List<string> ids = guestIds.ToList();
            return await Touched(db).Where(id => ids.Contains(id)).ToHashSetAsync();
        }

        private static IQueryable<string> Touched(DailyDbContext db) => db.UsageEvents.AsNoTracking()
            .Where(e => !e.Internal && !UsageService.Untouched.Contains(e.Kind)).Select(e => e.GuestId).Distinct();

        public async Task RaisePeakAsync(DateOnly day, int peak, DateTime atUtc)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            OnlinePeakRecord? row = await db.OnlinePeaks.FindAsync(day);
            if (row == null)
                db.OnlinePeaks.Add(new OnlinePeakRecord { Day = day, Peak = peak, AtUtc = atUtc });
            else if (peak > row.Peak)
            {
                row.Peak = peak;
                row.AtUtc = atUtc;
            }
            else
                return;
            await db.SaveChangesAsync();
        }

        public async Task<bool> IsInternalAsync(string guestId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.UsageEvents.AnyAsync(e => e.Internal && e.GuestId == guestId);
        }

        public async Task<IReadOnlyList<string>> GetInternalGuestsAsync()
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.UsageEvents.Where(e => e.Internal).Select(e => e.GuestId).Distinct().ToListAsync();
        }

        public async Task<UsageCounts> GetAllTimeAsync()
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            IQueryable<string> touched = Touched(db);
            IQueryable<UsageEventRecord> counted = db.UsageEvents.AsNoTracking().Where(e => !e.Internal && touched.Contains(e.GuestId));
            int players = await counted
                .Where(e => e.Kind != UsageService.AccountNew && e.Kind != UsageService.SignIn)
                .Select(e => e.GuestId).Distinct().CountAsync();
            Dictionary<string, int> kinds = await counted.GroupBy(e => e.Kind)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count);
            int peak = await db.OnlinePeaks.AsNoTracking().MaxAsync(p => (int?)p.Peak) ?? 0;
            return new UsageCounts(players, kinds, peak);
        }

        public async Task DeleteGuestAsync(string guestId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            await db.UsageEvents.Where(e => e.GuestId == guestId).ExecuteDeleteAsync();
        }

        public async Task<IReadOnlyDictionary<DateOnly, int>> GetPeaksAsync(DateOnly first)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.OnlinePeaks.AsNoTracking().Where(p => p.Day >= first).ToDictionaryAsync(p => p.Day, p => p.Peak);
        }
    }
}
