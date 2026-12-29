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
        public DbSet<BlockedNameRecord> BlockedNames => Set<BlockedNameRecord>();
        public DbSet<DailyEntryRecord> Entries => Set<DailyEntryRecord>();
        public DbSet<DailyArchiveRecord> Archive => Set<DailyArchiveRecord>();
        public DbSet<MiniArchiveRecord> MiniArchive => Set<MiniArchiveRecord>();
        public DbSet<MiniPuzzleRecord> MiniPuzzles => Set<MiniPuzzleRecord>();
        public DbSet<MiniEntryRecord> MiniEntries => Set<MiniEntryRecord>();
        public DbSet<UsageEventRecord> UsageEvents => Set<UsageEventRecord>();
        public DbSet<OnlinePeakRecord> OnlinePeaks => Set<OnlinePeakRecord>();
        public DbSet<FeedbackRecord> Feedback => Set<FeedbackRecord>();
        public DbSet<AccountRecord> Accounts => Set<AccountRecord>();
        public DbSet<RatedBoardRecord> RatedBoards => Set<RatedBoardRecord>();
        public DbSet<RatedPlayerRecord> RatedPlayers => Set<RatedPlayerRecord>();
        public DbSet<RatedPlayRecord> RatedPlays => Set<RatedPlayRecord>();
        public DbSet<ReminderRecord> Reminders => Set<ReminderRecord>();
        public DbSet<ReminderDeviceRecord> ReminderDevices => Set<ReminderDeviceRecord>();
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
            model.Entity<BlockedNameRecord>(e =>
            {
                e.ToTable("blocked_names");
                e.HasKey(b => b.Key);
                e.Property(b => b.Key).HasMaxLength(100);
                e.Property(b => b.Name).HasMaxLength(20);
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
            model.Entity<MiniPuzzleRecord>(e =>
            {
                e.ToTable("mini_puzzles");
                e.HasKey(p => p.Number);
                e.Property(p => p.Number).ValueGeneratedNever();
            });
            model.Entity<MiniEntryRecord>(e =>
            {
                e.ToTable("mini_entries");
                e.HasKey(x => new { x.Number, x.GuestId });
                e.Property(x => x.GuestId).HasMaxLength(64);
                e.HasIndex(x => x.GuestId);
            });
            model.Entity<MiniArchiveRecord>(e =>
            {
                e.ToTable("mini_archive");
                e.HasKey(x => new { x.Number, x.GuestId });
                e.Property(x => x.GuestId).HasMaxLength(64);
                e.HasIndex(x => x.GuestId);
            });
            model.Entity<RatedBoardRecord>(e =>
            {
                e.ToTable("rated_boards");
                e.HasKey(x => x.Id);
                e.HasIndex(x => x.Rating);
            });
            model.Entity<RatedPlayerRecord>(e =>
            {
                e.ToTable("rated_players");
                e.HasKey(x => x.GuestId);
                e.Property(x => x.GuestId).HasMaxLength(64);
            });
            model.Entity<RatedPlayRecord>(e =>
            {
                e.ToTable("rated_plays");
                e.HasKey(x => new { x.GuestId, x.BoardId }); // one go per board
                e.Property(x => x.GuestId).HasMaxLength(64);
                e.HasIndex(x => new { x.GuestId, x.AtUtc });
            });
            model.Entity<ReminderRecord>(e =>
            {
                e.ToTable("reminders");
                e.HasKey(x => x.GuestId);
                e.Property(x => x.GuestId).HasMaxLength(64);
                e.Property(x => x.TimeZone).HasMaxLength(64);
                e.Property(x => x.StopToken).HasMaxLength(32);
                e.HasIndex(x => x.On);
                e.HasIndex(x => x.StopToken).IsUnique();
            });
            model.Entity<ReminderDeviceRecord>(e =>
            {
                e.ToTable("reminder_devices");
                e.HasKey(x => x.Endpoint);
                e.Property(x => x.Endpoint).HasMaxLength(1000);
                e.Property(x => x.GuestId).HasMaxLength(64);
                e.Property(x => x.P256dh).HasMaxLength(100);
                e.Property(x => x.Auth).HasMaxLength(40);
                e.HasIndex(x => x.GuestId);
            });
            model.Entity<UsageEventRecord>(e =>
            {
                e.ToTable("usage_events");
                e.HasKey(x => x.Id);
                e.Property(x => x.GuestId).HasMaxLength(64);
                e.Property(x => x.Kind).HasMaxLength(32);
                e.Property(x => x.Device).HasMaxLength(16);
                e.HasIndex(x => x.AtUtc);
                e.HasIndex(x => x.GuestId);
            });
            model.Entity<FeedbackRecord>(e =>
            {
                e.ToTable("feedback");
                e.HasKey(x => x.Id);
                e.Property(x => x.GuestId).HasMaxLength(64);
                e.Property(x => x.Text).HasMaxLength(FeedbackService.MaxLength);
                e.Property(x => x.Email).HasMaxLength(FeedbackService.MaxEmailLength);
                e.Property(x => x.Device).HasMaxLength(16);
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
