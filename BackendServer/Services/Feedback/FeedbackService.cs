using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace BackendServer.Services
{
    /// <summary>A message from a player to the developer. Stored as <c>feedback</c>; shown on the private stats page only.</summary>
    public class FeedbackRecord
    {
        public long Id { get; set; }
        public DateTime AtUtc { get; set; }
        public string GuestId { get; set; } = "";
        public string Text { get; set; } = "";

        /// <summary>Where they'd like an answer, if they said.</summary>
        public string? Email { get; set; }

        /// <summary>"phone", "tablet" or "computer".</summary>
        public string Device { get; set; } = "";
        public bool Internal { get; set; }
    }

    /// <summary>What the game sends (<c>POST /api/feedback</c>).</summary>
    public sealed class FeedbackRequest
    {
        public string? GuestId { get; set; }
        public string? Text { get; set; }
        public string? Email { get; set; }
        public string? Device { get; set; }
        public bool Internal { get; set; }
    }

    public interface IFeedbackStore : IGuestStore
    {
        Task AddAsync(FeedbackRecord feedback);

        /// <summary>The newest messages first.</summary>
        Task<IReadOnlyList<FeedbackRecord>> GetLatestAsync(int count);

        /// <summary>Messages since then, from everyone.</summary>
        Task<int> CountSinceAsync(DateTime fromUtc);
    }

    public enum FeedbackOutcome { Saved, Refused, TooMany }

    /// <summary>Takes players' messages: a well-formed id, a short text, and caps per player and for everyone (ids can be made up).</summary>
    public sealed class FeedbackService
    {
        public const int MaxLength = 1000, MaxEmailLength = 254, MaxPerPlayer = 5, MaxPerDay = 200;
        private static readonly string[] Devices = { "phone", "tablet", "computer" };
        private static readonly Regex GuestIdPattern = new("^[A-Za-z0-9_-]{16,64}$");

        private readonly IFeedbackStore _store;
        private readonly TimeProvider _time;
        private readonly ConcurrentDictionary<string, (DateTime Start, int Count)> _recent = new();
        private readonly SemaphoreSlim _gate = new(1, 1);

        public FeedbackService(IFeedbackStore store, TimeProvider time)
        {
            _store = store;
            _time = time;
        }

        public async Task<FeedbackOutcome> SendAsync(FeedbackRequest request)
        {
            string text = (request.Text ?? "").Trim(), email = (request.Email ?? "").Trim();
            if (request.GuestId == null || !GuestIdPattern.IsMatch(request.GuestId) || text.Length == 0 || text.Length > MaxLength
                || email.Length > MaxEmailLength || (email.Length > 0 && !email.Contains('@')) || text.Contains('\0') || email.Contains('\0'))
                return FeedbackOutcome.Refused;
            DateTime now = _time.GetUtcNow().UtcDateTime;
            await _gate.WaitAsync();
            try
            {
                if (_recent.Count > 10_000)
                    _recent.Clear(); // a crude bound on memory; the cap for everyone still holds
                (DateTime start, int count) = _recent.GetValueOrDefault(request.GuestId);
                if (now - start >= TimeSpan.FromDays(1))
                    (start, count) = (now, 0);
                if (count >= MaxPerPlayer || await _store.CountSinceAsync(now.AddDays(-1)) >= MaxPerDay)
                    return FeedbackOutcome.TooMany;
                await _store.AddAsync(new FeedbackRecord
                {
                    AtUtc = now, GuestId = request.GuestId, Text = text, Email = email.Length > 0 ? email : null,
                    Device = Devices.Contains(request.Device) ? request.Device! : "", Internal = request.Internal,
                });
                _recent[request.GuestId] = (start, count + 1);
                return FeedbackOutcome.Saved;
            }
            finally
            {
                _gate.Release();
            }
        }

        public Task<IReadOnlyList<FeedbackRecord>> LatestAsync() => _store.GetLatestAsync(50);
    }

    /// <summary>Messages in memory: used when no database is configured (local runs, tests).</summary>
    public sealed class InMemoryFeedbackStore : IFeedbackStore
    {
        private readonly object _gate = new();
        private readonly List<FeedbackRecord> _all = new();

        public Task AddAsync(FeedbackRecord feedback)
        {
            lock (_gate)
                _all.Add(feedback);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<FeedbackRecord>> GetLatestAsync(int count)
        {
            lock (_gate)
                return Task.FromResult<IReadOnlyList<FeedbackRecord>>(Enumerable.Reverse(_all).Take(count).ToList());
        }

        public Task<int> CountSinceAsync(DateTime fromUtc)
        {
            lock (_gate)
                return Task.FromResult(_all.Count(f => f.AtUtc >= fromUtc));
        }

        public Task<int> MergeGuestAsync(string from, string into)
        {
            lock (_gate)
            {
                List<FeedbackRecord> moved = _all.Where(f => f.GuestId == from).ToList();
                moved.ForEach(f => f.GuestId = into);
                return Task.FromResult(moved.Count);
            }
        }

        public Task DeleteGuestAsync(string guestId)
        {
            lock (_gate)
                _all.RemoveAll(f => f.GuestId == guestId);
            return Task.CompletedTask;
        }
    }

    public sealed class EfFeedbackStore : IFeedbackStore
    {
        private readonly IDbContextFactory<DailyDbContext> _contexts;

        public EfFeedbackStore(IDbContextFactory<DailyDbContext> contexts)
        {
            _contexts = contexts;
        }

        public async Task AddAsync(FeedbackRecord feedback)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            db.Feedback.Add(feedback);
            await db.SaveChangesAsync();
        }

        public async Task<IReadOnlyList<FeedbackRecord>> GetLatestAsync(int count)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.Feedback.AsNoTracking().OrderByDescending(f => f.Id).Take(count).ToListAsync();
        }

        public async Task<int> CountSinceAsync(DateTime fromUtc)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.Feedback.CountAsync(f => f.AtUtc >= fromUtc);
        }

        public async Task<int> MergeGuestAsync(string from, string into)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.Feedback.Where(f => f.GuestId == from).ExecuteUpdateAsync(s => s.SetProperty(f => f.GuestId, into));
        }

        public async Task DeleteGuestAsync(string guestId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            await db.Feedback.Where(f => f.GuestId == guestId).ExecuteDeleteAsync();
        }
    }
}
