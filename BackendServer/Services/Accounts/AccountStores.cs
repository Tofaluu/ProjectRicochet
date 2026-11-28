using Microsoft.EntityFrameworkCore;

namespace BackendServer.Services
{
    /// <summary>Where accounts live: PostgreSQL in production (<see cref="EfAccountStore"/>), memory otherwise.</summary>
    public interface IAccountStore
    {
        Task<AccountRecord?> FindByLoginAsync(string provider, string subject);
        Task<AccountRecord?> FindByHomeAsync(string guestId);
        Task<AccountLoginRecord?> FindPasswordAsync(string email);
        Task<bool> HasPasswordAsync(long accountId);
        Task AddPasswordAsync(long accountId, string email, string hash, DateTime now);
        Task<bool> UpdatePasswordAsync(string email, string previousHash, string hash);

        /// <summary>A new account with its first login.</summary>
        Task<AccountRecord> CreateAsync(string homeGuestId, string provider, string subject, string? email, DateTime now,
            string? passwordHash = null);

        Task TouchAsync(long accountId, string? email, DateTime now);

        /// <summary>Removes the account and its logins (its results are the caller's to delete).</summary>
        Task DeleteAsync(long accountId);
    }

    public sealed class InMemoryAccountStore : IAccountStore
    {
        private readonly object _gate = new();
        private readonly List<AccountRecord> _accounts = new();
        private readonly List<AccountLoginRecord> _logins = new();

        public Task<AccountRecord?> FindByLoginAsync(string provider, string subject)
        {
            lock (_gate)
            {
                AccountLoginRecord? login = _logins.FirstOrDefault(l => l.Provider == provider && l.Subject == subject);
                return Task.FromResult(login == null ? null : Copy(_accounts.First(a => a.Id == login.AccountId)));
            }
        }

        public Task<AccountRecord?> FindByHomeAsync(string guestId)
        {
            lock (_gate)
            {
                AccountRecord? account = _accounts.FirstOrDefault(a => a.HomeGuestId == guestId);
                return Task.FromResult(account == null ? null : Copy(account));
            }
        }

        public Task<AccountRecord> CreateAsync(string homeGuestId, string provider, string subject, string? email, DateTime now,
            string? passwordHash = null)
        {
            lock (_gate)
            {
                var account = new AccountRecord
                {
                    Id = _accounts.Count == 0 ? 1 : _accounts.Max(a => a.Id) + 1, HomeGuestId = homeGuestId, Email = email,
                    CreatedUtc = now, LastSignInUtc = now,
                };
                _accounts.Add(account);
                _logins.Add(new AccountLoginRecord { Provider = provider, Subject = subject, AccountId = account.Id, CreatedUtc = now, PasswordHash = passwordHash });
                return Task.FromResult(Copy(account));
            }
        }

        public Task<AccountLoginRecord?> FindPasswordAsync(string email)
        {
            lock (_gate)
            {
                var login = _logins.Find(l => l.Provider == AccountService.Password && l.Subject == email);
                return Task.FromResult(login == null ? null : new AccountLoginRecord
                {
                    AccountId = login.AccountId, Subject = login.Subject, PasswordHash = login.PasswordHash,
                });
            }
        }

        public Task<bool> HasPasswordAsync(long accountId)
        {
            lock (_gate)
                return Task.FromResult(_logins.Exists(l => l.Provider == AccountService.Password && l.AccountId == accountId));
        }

        public Task AddPasswordAsync(long accountId, string email, string hash, DateTime now)
        {
            lock (_gate)
                _logins.Add(new AccountLoginRecord { AccountId = accountId, Provider = AccountService.Password,
                    Subject = email, PasswordHash = hash, CreatedUtc = now });
            return Task.CompletedTask;
        }

        public Task<bool> UpdatePasswordAsync(string email, string previousHash, string hash)
        {
            lock (_gate)
            {
                var login = _logins.Find(l => l.Provider == AccountService.Password && l.Subject == email);
                if (login == null || login.PasswordHash != previousHash)
                    return Task.FromResult(false);
                login.PasswordHash = hash;
                return Task.FromResult(true);
            }
        }

        public Task TouchAsync(long accountId, string? email, DateTime now)
        {
            lock (_gate)
            {
                AccountRecord account = _accounts.First(a => a.Id == accountId);
                account.LastSignInUtc = now;
                if (email != null)
                    account.Email = email;
            }
            return Task.CompletedTask;
        }

        public Task DeleteAsync(long accountId)
        {
            lock (_gate)
            {
                _accounts.RemoveAll(a => a.Id == accountId);
                _logins.RemoveAll(l => l.AccountId == accountId);
            }
            return Task.CompletedTask;
        }

        private static AccountRecord Copy(AccountRecord a) => new()
        {
            Id = a.Id, HomeGuestId = a.HomeGuestId, Email = a.Email, CreatedUtc = a.CreatedUtc, LastSignInUtc = a.LastSignInUtc,
        };
    }

    /// <summary>Accounts in the database, next to the daily puzzle's tables.</summary>
    public sealed class EfAccountStore : IAccountStore
    {
        private readonly IDbContextFactory<DailyDbContext> _contexts;

        public EfAccountStore(IDbContextFactory<DailyDbContext> contexts)
        {
            _contexts = contexts;
        }

        public async Task<AccountRecord?> FindByLoginAsync(string provider, string subject)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.AccountLogins.AsNoTracking()
                .Where(l => l.Provider == provider && l.Subject == subject)
                .Join(db.Accounts, l => l.AccountId, a => a.Id, (l, a) => a)
                .FirstOrDefaultAsync();
        }

        public async Task<AccountRecord?> FindByHomeAsync(string guestId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.HomeGuestId == guestId);
        }

        public async Task<AccountRecord> CreateAsync(string homeGuestId, string provider, string subject, string? email, DateTime now,
            string? passwordHash = null)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            var account = new AccountRecord { HomeGuestId = homeGuestId, Email = email, CreatedUtc = now, LastSignInUtc = now };
            account.Logins.Add(new AccountLoginRecord { Provider = provider, Subject = subject, CreatedUtc = now, PasswordHash = passwordHash });
            db.Accounts.Add(account);
            await db.SaveChangesAsync();
            return account;
        }

        public async Task<AccountLoginRecord?> FindPasswordAsync(string email)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.AccountLogins.AsNoTracking()
                .FirstOrDefaultAsync(l => l.Provider == AccountService.Password && l.Subject == email);
        }

        public async Task<bool> HasPasswordAsync(long accountId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.AccountLogins.AnyAsync(l => l.Provider == AccountService.Password && l.AccountId == accountId);
        }

        public async Task AddPasswordAsync(long accountId, string email, string hash, DateTime now)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            db.AccountLogins.Add(new AccountLoginRecord { AccountId = accountId, Provider = AccountService.Password,
                Subject = email, PasswordHash = hash, CreatedUtc = now });
            await db.SaveChangesAsync();
        }

        public async Task<bool> UpdatePasswordAsync(string email, string previousHash, string hash)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            return await db.AccountLogins.Where(l => l.Provider == AccountService.Password && l.Subject == email
                    && l.PasswordHash == previousHash)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.PasswordHash, hash)) == 1;
        }

        public async Task TouchAsync(long accountId, string? email, DateTime now)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            AccountRecord account = await db.Accounts.FirstAsync(a => a.Id == accountId);
            account.LastSignInUtc = now;
            if (email != null)
                account.Email = email;
            await db.SaveChangesAsync();
        }

        public async Task DeleteAsync(long accountId)
        {
            await using DailyDbContext db = await _contexts.CreateDbContextAsync();
            await db.AccountLogins.Where(l => l.AccountId == accountId).ExecuteDeleteAsync();
            await db.Accounts.Where(a => a.Id == accountId).ExecuteDeleteAsync();
        }
    }
}
