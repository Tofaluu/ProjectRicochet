using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace BackendServer.Services
{
    /// <summary>
    /// The daily puzzle's tables. Schema changes go through EF Core migrations (<c>BackendServer/Migrations</c>,
    /// applied at startup): <c>dotnet ef migrations add Name --project BackendServer</c>.
    /// </summary>
    public class DailyDbContext : DbContext
    {
        public DailyDbContext(DbContextOptions<DailyDbContext> options) : base(options) { }

        public DbSet<DailyPuzzleRecord> Puzzles => Set<DailyPuzzleRecord>();
        public DbSet<DailyPlayerRecord> Players => Set<DailyPlayerRecord>();
        public DbSet<DailyEntryRecord> Entries => Set<DailyEntryRecord>();
        public DbSet<DailyArchiveRecord> Archive => Set<DailyArchiveRecord>();
        public DbSet<UsageEventRecord> UsageEvents => Set<UsageEventRecord>();
        public DbSet<OnlinePeakRecord> OnlinePeaks => Set<OnlinePeakRecord>();
        public DbSet<AccountRecord> Accounts => Set<AccountRecord>();
        public DbSet<AccountLoginRecord> AccountLogins => Set<AccountLoginRecord>();

        protected override void OnModelCreating(ModelBuilder model)
        {
            model.Entity<DailyPuzzleRecord>(e =>
            {
                e.ToTable("daily_puzzles");
                e.HasKey(p => p.Number);
                e.Property(p => p.Number).ValueGeneratedNever();
                e.HasIndex(p => p.Date).IsUnique();
            });
            model.Entity<DailyPlayerRecord>(e =>
            {
                e.ToTable("daily_players");
                e.HasKey(p => p.GuestId);
                e.Property(p => p.GuestId).HasMaxLength(64);
                e.Property(p => p.Name).HasMaxLength(20);
            });
            model.Entity<DailyEntryRecord>(e =>
            {
                e.ToTable("daily_entries");
                e.HasKey(x => new { x.Number, x.GuestId });
                e.Property(x => x.GuestId).HasMaxLength(64);
                // The leaderboard: one day's solvers, fewest moves then fastest.
                e.HasIndex(x => new { x.Number, x.BestMoves, x.BestSeconds });
                e.HasIndex(x => x.GuestId);
            });
            model.Entity<DailyArchiveRecord>(e =>
            {
                e.ToTable("daily_archive");
                e.HasKey(x => new { x.Number, x.GuestId });
                e.Property(x => x.GuestId).HasMaxLength(64);
                e.HasIndex(x => x.GuestId);
            });
            model.Entity<UsageEventRecord>(e =>
            {
                e.ToTable("usage_events");
                e.HasKey(x => x.Id);
                e.Property(x => x.GuestId).HasMaxLength(64);
                e.Property(x => x.Kind).HasMaxLength(32);
                e.HasIndex(x => x.AtUtc);
                e.HasIndex(x => x.GuestId);
            });
            model.Entity<OnlinePeakRecord>(e =>
            {
                e.ToTable("usage_online_peaks");
                e.HasKey(x => x.Day);
            });
            model.Entity<AccountRecord>(e =>
            {
                e.ToTable("accounts");
                e.HasKey(x => x.Id);
                e.Property(x => x.HomeGuestId).HasMaxLength(64);
                e.Property(x => x.Email).HasMaxLength(320);
                e.HasIndex(x => x.HomeGuestId).IsUnique();
            });
            model.Entity<AccountLoginRecord>(e =>
            {
                e.ToTable("account_logins");
                e.HasKey(x => new { x.Provider, x.Subject });
                e.Property(x => x.Provider).HasMaxLength(16);
                e.Property(x => x.Subject).HasMaxLength(255);
                e.HasIndex(x => x.AccountId);
                e.HasOne<AccountRecord>().WithMany(x => x.Logins).HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
            });
        }
    }

    /// <summary>For <c>dotnet ef</c> (generating migrations doesn't connect to a database).</summary>
    public class DailyDbContextFactory : IDesignTimeDbContextFactory<DailyDbContext>
    {
        public DailyDbContext CreateDbContext(string[] args) =>
            new(new DbContextOptionsBuilder<DailyDbContext>().UseNpgsql("Host=localhost;Database=ricochet").Options);
    }
}
