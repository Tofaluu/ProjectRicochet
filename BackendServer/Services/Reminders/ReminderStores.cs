using Microsoft.EntityFrameworkCore;

namespace BackendServer.Services
{
    public interface IReminderStore : IGuestStore
    {
        Task<ReminderRecord?> GetAsync(string guestId);
        Task<ReminderRecord?> FindByTokenAsync(string stopToken);
        Task<IReadOnlyList<ReminderRecord>> GetOnAsync();
        Task SaveAsync(ReminderRecord reminder);

        Task<IReadOnlyList<ReminderDeviceRecord>> GetDevicesAsync(string guestId);

        /// <summary>Adds the device, or hands it to this guest if another had it (one browser, one player).</summary>
        Task SaveDeviceAsync(ReminderDeviceRecord device);
        Task DeleteDeviceAsync(string endpoint);
    }

    public sealed class InMemoryReminderStore : IReminderStore
    {
        private readonly object _gate = new();
        private readonly Dictionary<string, ReminderRecord> _reminders = new();
        private readonly Dictionary<string, ReminderDeviceRecord> _devices = new();

        public Task<ReminderRecord?> GetAsync(string guestId)
        {
            lock (_gate)
                return Task.FromResult(_reminders.TryGetValue(guestId, out ReminderRecord? r) ? Copy(r) : null);
        }

        public Task<ReminderRecord?> FindByTokenAsync(string stopToken)
        {
            lock (_gate)
                return Task.FromResult(_reminders.Values.FirstOrDefault(r => r.StopToken == stopToken) is { } r ? Copy(r) : null);
        }

        public Task<IReadOnlyList<ReminderRecord>> GetOnAsync()
        {
            lock (_gate)
                return Task.FromResult<IReadOnlyList<ReminderRecord>>(_reminders.Values.Where(r => r.On).Select(Copy).ToList());
        }

        public Task SaveAsync(ReminderRecord reminder)
        {
            lock (_gate)
                _reminders[reminder.GuestId] = Copy(reminder);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ReminderDeviceRecord>> GetDevicesAsync(string guestId)
        {
            lock (_gate)
                return Task.FromResult<IReadOnlyList<ReminderDeviceRecord>>(_devices.Values.Where(d => d.GuestId == guestId).ToList());
        }

        public Task SaveDeviceAsync(ReminderDeviceRecord device)
        {
            lock (_gate)
                _devices[device.Endpoint] = device;
            return Task.CompletedTask;
        }

        public Task DeleteDeviceAsync(string endpoint)
        {
            lock (_gate)
                _devices.Remove(endpoint);
            return Task.CompletedTask;
        }

        public Task<int> MergeGuestAsync(string from, string into)
        {
            lock (_gate)
            {
                foreach (ReminderDeviceRecord device in _devices.Values.Where(d => d.GuestId == from))
                    device.GuestId = into;
                if (!_reminders.Remove(from, out ReminderRecord? moved))
                    return Task.FromResult(0);
                if (!_reminders.TryGetValue(into, out ReminderRecord? kept) || (moved.On && !kept.On))
                {
                    moved.GuestId = into;
                    _reminders[into] = moved;
                }
                return Task.FromResult(1);
            }
        }

        public Task DeleteGuestAsync(string guestId)
        {
            lock (_gate)
            {
                _reminders.Remove(guestId);
                foreach (string endpoint in _devices.Values.Where(d => d.GuestId == guestId).Select(d => d.Endpoint).ToList())
                    _devices.Remove(endpoint);
            }
            return Task.CompletedTask;
        }

        public static ReminderRecord Copy(ReminderRecord r) => new()
        {
            GuestId = r.GuestId, On = r.On, Hour = r.Hour, TimeZone = r.TimeZone, ByEmail = r.ByEmail, LastDay = r.LastDay,
            LastSentUtc = r.LastSentUtc, Ignored = r.Ignored, StopToken = r.StopToken,
        };
    }

    public sealed class EfReminderStore : IReminderStore
    {
        private readonly IDbContextFactory<DailyDbContext> _contexts;

        public EfReminderStore(IDbContextFactory<DailyDbContext> contexts)
        {
            _contexts = contexts;
        }

        public async Task<ReminderRecord?> GetAsync(string guestId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.Reminders.AsNoTracking().FirstOrDefaultAsync(r => r.GuestId == guestId);
        }

        public async Task<ReminderRecord?> FindByTokenAsync(string stopToken)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.Reminders.AsNoTracking().FirstOrDefaultAsync(r => r.StopToken == stopToken);
        }

        public async Task<IReadOnlyList<ReminderRecord>> GetOnAsync()
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.Reminders.AsNoTracking().Where(r => r.On).ToListAsync();
        }

        public async Task SaveAsync(ReminderRecord reminder)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            ReminderRecord? stored = await db.Reminders.FindAsync(reminder.GuestId);
            if (stored == null)
                db.Reminders.Add(reminder);
            else
                db.Entry(stored).CurrentValues.SetValues(reminder);
            await db.SaveChangesAsync();
        }

        public async Task<IReadOnlyList<ReminderDeviceRecord>> GetDevicesAsync(string guestId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.ReminderDevices.AsNoTracking().Where(d => d.GuestId == guestId).ToListAsync();
        }

        public async Task SaveDeviceAsync(ReminderDeviceRecord device)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            ReminderDeviceRecord? stored = await db.ReminderDevices.FindAsync(device.Endpoint);
            if (stored == null)
                db.ReminderDevices.Add(device);
            else
                db.Entry(stored).CurrentValues.SetValues(device);
            await db.SaveChangesAsync();
        }

        public async Task DeleteDeviceAsync(string endpoint)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            await db.ReminderDevices.Where(d => d.Endpoint == endpoint).ExecuteDeleteAsync();
        }

        public async Task<int> MergeGuestAsync(string from, string into)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.ReminderDevices.Where(d => d.GuestId == from).ExecuteUpdateAsync(s => s.SetProperty(d => d.GuestId, into));
            ReminderRecord? moved = await db.Reminders.AsNoTracking().FirstOrDefaultAsync(r => r.GuestId == from);
            if (moved != null)
            {
                ReminderRecord? kept = await db.Reminders.AsNoTracking().FirstOrDefaultAsync(r => r.GuestId == into);
                await db.Reminders.Where(r => r.GuestId == from).ExecuteDeleteAsync();
                if (kept == null || (moved.On && !kept.On))
                {
                    await db.Reminders.Where(r => r.GuestId == into).ExecuteDeleteAsync();
                    moved.GuestId = into;
                    db.Reminders.Add(moved);
                    await db.SaveChangesAsync();
                }
            }
            await transaction.CommitAsync();
            return moved == null ? 0 : 1;
        }

        public async Task DeleteGuestAsync(string guestId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            await db.Reminders.Where(r => r.GuestId == guestId).ExecuteDeleteAsync();
            await db.ReminderDevices.Where(d => d.GuestId == guestId).ExecuteDeleteAsync();
        }
    }
}
