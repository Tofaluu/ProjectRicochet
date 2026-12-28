using System.Text.Json;
using BackendServer.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SharedLogic;

namespace BackendServer.Tests;

/// <summary>Accounts: signing in claims or merges a device's guest progress; deleting removes everything.</summary>
public class AccountTests
{
    private const string Launch = "2026-10-12";
    private static readonly DateTimeOffset LaunchNoon = new(2026, 10, 12, 16, 0, 0, TimeSpan.Zero);
    private const string Laptop = "laptop-guest-id-0001";
    private const string Phone = "phone-guest-id-00002";
    private const string Tablet = "tablet-guest-id-0003";

    // Tokens "google:<sub>" are valid for that Google user; anything else isn't.
    private sealed class FakeGoogle : IGoogleTokenValidator
    {
        public Task<ExternalIdentity?> ValidateAsync(string idToken) => Task.FromResult(idToken.StartsWith("google:")
            ? new ExternalIdentity(idToken.Substring(7), idToken.Substring(7) + "@gmail.com") : null);
    }

    private sealed record Setup(AccountService Accounts, DailyService Daily, IDailyStore Store, IUsageStore Usage, FakeTimeProvider Time);

    private static Setup Create(IDailyStore store, IUsageStore usage, IAccountStore accounts, IAccountMail? mail = null,
        IPasswordBreachCheck? breachCheck = null)
    {
        var time = new FakeTimeProvider(LaunchNoon);
        var daily = new DailyService(store, Options.Create(new DailyOptions { LaunchDate = Launch, Seed = 7, MinMoves = 4, MaxMoves = 5 }),
            time, NullLogger<DailyService>.Instance, accounts: accounts);
        var service = new AccountService(accounts, store, usage, new FakeGoogle(), time, NullLogger<AccountService>.Instance,
            breachCheck ?? new FakeBreachCheck(), mail);
        return new Setup(service, daily, store, usage, time);
    }

    private sealed class FakeBreachCheck : IPasswordBreachCheck
    {
        public const string Breached = "password";

        public Task<bool> IsBreachedAsync(string password) => password == "unavailable"
            ? Task.FromException<bool>(new HttpRequestException())
            : Task.FromResult(password == Breached);
    }

    private sealed class PendingBreachCheck : IPasswordBreachCheck
    {
        public TaskCompletionSource<bool> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> Finish { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<bool> IsBreachedAsync(string password)
        {
            Started.SetResult(true);
            return Finish.Task;
        }
    }

    private sealed class FakeMail : IAccountMail
    {
        public bool Enabled => true;
        public List<(string Address, string Code)> Messages { get; } = new();

        public bool TrySend(string address, string code, bool reset, DateTime expires)
        {
            Messages.Add((address, code));
            return true;
        }
    }

    [Fact]
    public async Task SigningInAndDeleting_TakeTheRatingAndReminderAlong()
    {
        var daily = new InMemoryDailyStore();
        var rating = new InMemoryRatingStore();
        var reminders = new InMemoryReminderStore();
        var service = new AccountService(new InMemoryAccountStore(), daily, new InMemoryUsageStore(), new FakeGoogle(),
            new FakeTimeProvider(LaunchNoon), NullLogger<AccountService>.Instance, new FakeBreachCheck(), null, new IGuestStore[] { rating, reminders });
        await service.SignInWithGoogleAsync(Laptop, "google:sam");
        await rating.SavePlayerAsync(new RatedPlayerRecord { GuestId = Phone, Rating = 1200, Best = 1210, Deviation = 60, Played = 9 });
        await reminders.SaveAsync(new ReminderRecord { GuestId = Phone, On = true, StopToken = "t" });

        AccountInfo info = await service.SignInWithGoogleAsync(Phone, "google:sam");
        Assert.True(info.Merged);
        Assert.Equal(9, (await rating.GetPlayerAsync(Laptop))!.Played);
        Assert.True((await reminders.GetAsync(Laptop))!.On);

        await service.DeleteAccountAsync(Laptop);
        Assert.Null(await rating.GetPlayerAsync(Laptop));
        Assert.Null(await reminders.GetAsync(Laptop));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PasswordAccounts_CreateLinkResetAndDelete(bool database)
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<DailyDbContext>().UseSqlite(connection).Options;
        using (var db = new DailyDbContext(options))
            db.Database.EnsureCreated();
        var factory = new Factory(options);
        var mail = new FakeMail();
        Setup s = database
            ? Create(new EfDailyStore(factory), new EfUsageStore(factory), new EfAccountStore(factory), mail)
            : Create(new InMemoryDailyStore(), new InMemoryUsageStore(), new InMemoryAccountStore(), mail);
        const string email = "puzzle@example.test";
        const string googleEmail = "google-player@example.test";
        const string firstPassword = "blue jay";
        const string secondPassword = "red fox!";
        const string ip = "192.0.2.20";

        Task Begin(string guest, string mode, string address, string? token = null) =>
            s.Accounts.BeginPasswordAsync(guest, mode, address, token, ip);
        Task<AccountInfo?> Finish(string guest, string mode, string address, string? code, string password, string name = "") =>
            s.Accounts.FinishPasswordAsync(guest, mode, address, code, password, name, false, ip);

        await Begin(Laptop, "create", email);
        string createCode = Assert.Single(mail.Messages).Code;
        Assert.Null(await s.Accounts.GetAccountAsync(Laptop));
        await Assert.ThrowsAsync<HubException>(() => Finish(Phone, "create", email, createCode, firstPassword));
        var tooShort = await Assert.ThrowsAsync<HubException>(() => Finish(Laptop, "create", email, createCode, "s e v e"));
        Assert.Contains("between 8 and", tooShort.Message);
        await RejectBreached(Laptop, "create", email, createCode);
        var unavailable = await Assert.ThrowsAsync<HubException>(() => Finish(Laptop, "create", email, createCode, "unavailable"));
        Assert.Contains("Try again in a moment", unavailable.Message);
        var created = await Finish(Laptop, "create", email, createCode, firstPassword, "Sam");
        Assert.Equal(Laptop, created!.GuestId);
        Assert.True(created.HasPassword);
        await Assert.ThrowsAsync<HubException>(() => Finish(Laptop, "create", email, createCode, firstPassword));

        var puzzle = await s.Daily.GetDailyAsync(Phone, "Other");
        await s.Daily.SubmitAsync(Phone, puzzle.Number, Shortest(puzzle));
        var signedIn = await Finish(Phone, "sign-in", email.ToUpperInvariant(), null, firstPassword);
        Assert.Equal(Laptop, signedIn!.GuestId);
        Assert.Equal("Sam", signedIn.Name);
        Assert.True(signedIn.Merged);

        await Begin(Phone, "reset", "unknown@example.test");
        Assert.Single(mail.Messages);
        await Begin(Phone, "reset", email);
        var resetCode = mail.Messages.Last().Code;
        await RejectBreached(Phone, "reset", email, resetCode);
        Assert.Null(await Finish(Phone, "reset", email, resetCode, secondPassword));
        await Assert.ThrowsAsync<HubException>(() => Finish(Phone, "reset", email, resetCode, firstPassword));
        await Assert.ThrowsAsync<HubException>(() => Finish(Phone, "sign-in", email, null, firstPassword));
        Assert.Equal(Laptop, (await Finish(Phone, "sign-in", email, null, secondPassword))!.GuestId);

        await s.Accounts.SignInWithGoogleAsync(Tablet, "google:sam");
        await Assert.ThrowsAsync<HubException>(() => Begin(Tablet, "link", googleEmail, "google:alex"));
        await Begin(Tablet, "link", googleEmail, "google:sam");
        var linkCode = mail.Messages.Last().Code;
        await RejectBreached(Tablet, "link", googleEmail, linkCode);
        var linked = await Finish(Tablet, "link", googleEmail, linkCode, firstPassword);
        Assert.True(linked!.HasPassword);
        Assert.Equal(Tablet, (await Finish(Phone, "sign-in", googleEmail, null, firstPassword))!.GuestId);
        Assert.Equal(Tablet, (await s.Accounts.SignInWithGoogleAsync(Phone, "google:sam")).GuestId);

        await s.Accounts.DeleteAccountAsync(Tablet);
        await Assert.ThrowsAsync<HubException>(() => Finish(Phone, "sign-in", googleEmail, null, firstPassword));

        async Task RejectBreached(string guest, string mode, string address, string code)
        {
            var rejected = await Assert.ThrowsAsync<HubException>(() => Finish(guest, mode, address, code, FakeBreachCheck.Breached));
            Assert.Contains("appeared in a data breach", rejected.Message);
        }
    }

    private static JsonElement Saved(string json) => JsonDocument.Parse(json).RootElement;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MovingToTheNewAddress_BringsProgressAlong(bool database)
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<DailyDbContext>().UseSqlite(connection).Options;
        using (var db = new DailyDbContext(options))
            db.Database.EnsureCreated();
        var factory = new Factory(options);
        Setup s = database
            ? Create(new EfDailyStore(factory), new EfUsageStore(factory), new EfAccountStore(factory))
            : Create(new InMemoryDailyStore(), new InMemoryUsageStore(), new InMemoryAccountStore());
        var moves = new MoveService(s.Accounts, s.Time);
        string Leave(string guest) => moves.Leave(new MoveRequest(guest, Saved("{\"Ricochet.Palette\":\"night\"}")))!;

        // Never been to the new address: the old id and everything saved with it. The code works once.
        string code = Leave(Laptop);
        MoveResult fresh = (await moves.TakeAsync(new MoveTakeRequest(code, "")))!;
        Assert.Equal(Laptop, fresh.GuestId);
        Assert.Equal("night", fresh.Saved!.Value.GetProperty("Ricochet.Palette").GetString());
        Assert.Null(await moves.TakeAsync(new MoveTakeRequest(code, "")));

        // Played at the new address first: both are one player, under the old id.
        var puzzle = await s.Daily.GetDailyAsync(Phone, "Sam");
        await s.Daily.SubmitAsync(Phone, puzzle.Number, Shortest(puzzle));
        MoveResult both = (await moves.TakeAsync(new MoveTakeRequest(Leave(Laptop), Phone)))!;
        Assert.Equal(Laptop, both.GuestId);
        Assert.NotNull(both.Saved);
        Assert.Equal("Sam", await s.Store.GetNameAsync(Laptop));
        Assert.Null(await s.Store.GetNameAsync(Phone));
        Assert.NotEqual(0, (await s.Daily.GetDailyAsync(Laptop, "")).BestMoves);

        // Again from the same player: nothing to do.
        MoveResult same = (await moves.TakeAsync(new MoveTakeRequest(Leave(Laptop), Laptop)))!;
        Assert.Equal((Laptop, (JsonElement?)null), (same.GuestId, same.Saved));

        // Signed in at the new address: the account stays, and gets the old progress.
        await s.Accounts.SignInWithGoogleAsync(Tablet, "google:sam");
        MoveResult account = (await moves.TakeAsync(new MoveTakeRequest(Leave(Laptop), Tablet)))!;
        Assert.Equal((Tablet, (JsonElement?)null), (account.GuestId, account.Saved));
        Assert.NotEqual(0, (await s.Daily.GetDailyAsync(Tablet, "")).BestMoves);

        // Two accounts stay apart.
        await s.Accounts.SignInWithGoogleAsync(Phone, "google:alex");
        Assert.Equal(Phone, (await moves.TakeAsync(new MoveTakeRequest(Leave(Tablet), Phone)))!.GuestId);
        Assert.NotNull(await s.Accounts.GetAccountAsync(Tablet));
    }

    [Fact]
    public async Task MoveCodes_ExpireAndRefuseNonsense()
    {
        var s = Create(new InMemoryDailyStore(), new InMemoryUsageStore(), new InMemoryAccountStore());
        var moves = new MoveService(s.Accounts, s.Time);
        Assert.Null(moves.Leave(new MoveRequest("short", Saved("{}"))));
        Assert.Null(moves.Leave(new MoveRequest(Laptop, Saved("[]"))));
        Assert.Null(moves.Leave(new MoveRequest(Laptop, default)));
        Assert.Null(moves.Leave(new MoveRequest(Laptop, Saved("{\"a\":\"" + new string('x', MoveService.MaxLength) + "\"}"))));
        string code = moves.Leave(new MoveRequest(Laptop, Saved("{}")))!;
        Assert.Null(await moves.TakeAsync(new MoveTakeRequest("nope", "")));
        Assert.Null(await moves.TakeAsync(new MoveTakeRequest(null, null)));
        s.Time.Advance(MoveService.Lifetime);
        Assert.Null(await moves.TakeAsync(new MoveTakeRequest(code, "")));
    }

    [Fact]
    public async Task PasswordCodes_ExpireAndHaveAttemptLimits()
    {
        var mail = new FakeMail();
        var s = Create(new InMemoryDailyStore(), new InMemoryUsageStore(), new InMemoryAccountStore(), mail);
        const string email = "puzzle@example.test";
        const string ip = "192.0.2.20";
        string password = Guid.NewGuid().ToString();
        Task Begin() => s.Accounts.BeginPasswordAsync(Laptop, "create", email, null, ip);
        Task<AccountInfo?> Finish(string code) =>
            s.Accounts.FinishPasswordAsync(Laptop, "create", email, code, password, "Sam", false, ip);

        await Begin();
        var expired = mail.Messages.Last().Code;
        s.Time.Advance(TimeSpan.FromMinutes(15));
        await Assert.ThrowsAsync<HubException>(() => Finish(expired));
        await Begin();
        var current = mail.Messages.Last().Code;
        for (int i = 0; i < 5; i++)
            await Assert.ThrowsAsync<HubException>(() => Finish("bad-code"));
        await Assert.ThrowsAsync<HubException>(() => Finish(current));
        await Begin();
        await Begin();
        await Assert.ThrowsAsync<HubException>(Begin);
        Assert.Equal(4, mail.Messages.Count);
    }

    [Fact]
    public async Task OneNetwork_CantUseUpTheMailOrLockOthersOut()
    {
        var mail = new FakeMail();
        var s = Create(new InMemoryDailyStore(), new InMemoryUsageStore(), new InMemoryAccountStore(), mail);
        for (int i = 0; i < 40; i++)
        {
            try
            {
                await s.Accounts.BeginPasswordAsync(Laptop, "create", $"stranger{i}@example.test", null, "192.0.2.66");
            }
            catch (HubException)
            {
            }
            s.Time.Advance(TimeSpan.FromMinutes(11));
        }
        Assert.Equal(10, mail.Messages.Count);

        const string email = "puzzle@example.test";
        const string password = "correct horse battery";
        await s.Accounts.BeginPasswordAsync(Laptop, "create", email, null, "192.0.2.1");
        await s.Accounts.FinishPasswordAsync(Laptop, "create", email, mail.Messages.Last().Code, password, "Sam", false, "192.0.2.1");
        for (int i = 0; i < 200; i++)
            await Assert.ThrowsAsync<HubException>(() =>
                s.Accounts.FinishPasswordAsync(Phone, "sign-in", email, null, "wrong", "Sam", false, "192.0.2.66"));
        Assert.NotNull(await s.Accounts.FinishPasswordAsync(Phone, "sign-in", email, null, password, "Sam", false, "192.0.2.1"));
    }

    [Fact]
    public async Task ResendReplacesCodeWhilePasswordCheckIsPending()
    {
        var mail = new FakeMail();
        var check = new PendingBreachCheck();
        var s = Create(new InMemoryDailyStore(), new InMemoryUsageStore(), new InMemoryAccountStore(), mail, check);
        const string email = "puzzle@example.test";
        const string ip = "192.0.2.20";
        Task Begin() => s.Accounts.BeginPasswordAsync(Laptop, "create", email, null, ip);

        await Begin();
        var pending = s.Accounts.FinishPasswordAsync(Laptop, "create", email, mail.Messages.Single().Code,
            Guid.NewGuid().ToString(), "Sam", false, ip);
        await check.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            await Begin().WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            check.Finish.SetResult(false);
        }
        await Assert.ThrowsAsync<HubException>(() => pending);
        Assert.Null(await s.Accounts.GetAccountAsync(Laptop));
    }

    private static byte[] Shortest(DailyPuzzleInfo info) => MoveCodec.Encode(Solver.Solve(BoardCodec.Decode(info.Board)).Moves);

    [Fact]
    public async Task InMemory() => await Scenario(Create(new InMemoryDailyStore(), new InMemoryUsageStore(), new InMemoryAccountStore()));

    [Fact]
    public async Task TheDatabaseStores_WorkTheSame()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<DailyDbContext>().UseSqlite(connection).Options;
        using (var db = new DailyDbContext(options))
            db.Database.EnsureCreated();
        var factory = new Factory(options);
        await Scenario(Create(new EfDailyStore(factory), new EfUsageStore(factory), new EfAccountStore(factory)));
    }

    // The laptop solves day 1 and signs in (its progress becomes the account's). The phone played day 1 slower and day 2,
    // then signs in: its days join the account, the laptop's faster day 1 stays. A tablet signed in to the account then signs
    // in as someone else: a new, empty account, the first one untouched. Deleting the first account removes its results.
    private static async Task Scenario(Setup s)
    {
        DailyPuzzleInfo day1 = await s.Daily.GetDailyAsync(Laptop, "Sam");
        s.Time.Advance(TimeSpan.FromSeconds(30));
        await s.Daily.SubmitAsync(Laptop, 1, Shortest(day1));
        await s.Usage.AddAsync(new UsageEventRecord { AtUtc = LaunchNoon.UtcDateTime, GuestId = Laptop, Kind = "visit" });

        Assert.Null(await s.Accounts.GetAccountAsync(Laptop));
        await Assert.ThrowsAsync<HubException>(() => s.Accounts.SignInWithGoogleAsync(Laptop, "forged"));
        AccountInfo first = await s.Accounts.SignInWithGoogleAsync(Laptop, "google:sam");
        Assert.Equal(Laptop, first.GuestId); // the device's own id becomes the account's home
        Assert.Equal("sam@gmail.com", first.Email);
        Assert.False(first.Merged);

        await s.Daily.GetDailyAsync(Phone, "Sam");
        s.Time.Advance(TimeSpan.FromMinutes(5));
        await s.Daily.SubmitAsync(Phone, 1, Shortest(day1));
        s.Time.Advance(TimeSpan.FromDays(1));
        DailyPuzzleInfo day2 = await s.Daily.GetDailyAsync(Phone, "Sam");
        await s.Daily.SubmitAsync(Phone, 2, Shortest(day2));

        AccountInfo phone = await s.Accounts.SignInWithGoogleAsync(Phone, "google:sam");
        Assert.Equal(Laptop, phone.GuestId);
        Assert.True(phone.Merged);
        IReadOnlyList<DailyEntryRecord> entries = await s.Store.GetEntriesAsync(Laptop);
        Assert.Equal(new[] { 1, 2 }, entries.Select(e => e.Number).OrderBy(n => n));
        Assert.Equal(30, entries.Single(e => e.Number == 1).BestSeconds, 3); // the faster day 1
        Assert.Empty(await s.Store.GetEntriesAsync(Phone));
        Assert.False((await s.Accounts.SignInWithGoogleAsync(Laptop, "google:sam")).Merged); // signing in again: nothing to move

        AccountInfo other = await s.Accounts.SignInWithGoogleAsync(Laptop, "google:alex"); // a device playing as Sam's account
        Assert.NotEqual(Laptop, other.GuestId);
        Assert.Equal(2, (await s.Store.GetEntriesAsync(Laptop)).Count); // Sam's progress stays Sam's
        Assert.Equal("alex@gmail.com", (await s.Accounts.GetAccountAsync(other.GuestId))!.Email);

        // The stats page's counts: new accounts and sign-ins to existing ones, under the account's home id.
        IReadOnlyList<UsageEventRecord> events = await s.Usage.GetSinceAsync(DateTime.MinValue);
        Assert.Equal(new[] { Laptop, other.GuestId }, events.Where(e => e.Kind == UsageService.AccountNew).Select(e => e.GuestId));
        Assert.Equal(new[] { Laptop, Laptop }, events.Where(e => e.Kind == UsageService.SignIn).Select(e => e.GuestId));

        await Assert.ThrowsAsync<HubException>(() => s.Accounts.DeleteAccountAsync(Tablet)); // not an account
        await s.Accounts.DeleteAccountAsync(Laptop);
        Assert.Null(await s.Accounts.GetAccountAsync(Laptop));
        Assert.Empty(await s.Store.GetEntriesAsync(Laptop));
        Assert.DoesNotContain(await s.Usage.GetSinceAsync(DateTime.MinValue), e => e.GuestId == Laptop);
        Assert.NotNull(await s.Accounts.GetAccountAsync(other.GuestId)); // other accounts untouched

        await s.Usage.AddAsync(new UsageEventRecord { AtUtc = LaunchNoon.UtcDateTime, GuestId = Tablet, Kind = "visit", Internal = true });
        AccountInfo again = await s.Accounts.SignInWithGoogleAsync(Tablet, "google:sam"); // a deleted account starts over
        Assert.Equal(Tablet, again.GuestId);
        Assert.DoesNotContain(await s.Usage.GetSinceAsync(DateTime.MinValue), e => e.GuestId == Tablet); // signed in on a device marked internal: not counted
    }

    [Fact]
    public async Task Names_InMemory() => await NamesScenario(Create(new InMemoryDailyStore(), new InMemoryUsageStore(), new InMemoryAccountStore()));

    [Fact]
    public async Task Names_TheDatabaseStores()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<DailyDbContext>().UseSqlite(connection).Options;
        using (var db = new DailyDbContext(options))
            db.Database.EnsureCreated();
        var factory = new Factory(options);
        await NamesScenario(Create(new EfDailyStore(factory), new EfUsageStore(factory), new EfAccountStore(factory)));
    }

    // The server owns the name: a device's own name only replaces the stored one when renamed there, and signing in on a
    // new device (a private window's "Player") brings the account's name instead of overwriting it.
    private static async Task NamesScenario(Setup s)
    {
        const string Desk = "desk-guest-id-000004";
        Assert.Equal("Sam", (await s.Daily.GetDailyAsync(Laptop, "Sam", rename: false)).Name); // new player: their name
        Assert.Equal("Sam", (await s.Daily.GetDailyAsync(Laptop, "", rename: false)).Name); // not renamed here: stored name stands
        Assert.Equal("Sammy", (await s.Daily.GetDailyAsync(Laptop, "Sammy", rename: true)).Name);

        Assert.Equal("Sammy", (await s.Accounts.SignInWithGoogleAsync(Laptop, "google:sam", "Sammy")).Name);
        Assert.Equal("Sammy", (await s.Accounts.SignInWithGoogleAsync(Phone, "google:sam", "")).Name); // private window
        Assert.Equal("Sammy", await s.Store.GetNameAsync(Laptop));

        // Renamed on the phone; the laptop's stale local name doesn't undo it.
        Assert.Equal("Sam L", (await s.Daily.GetDailyAsync(Laptop, "Sam L", rename: true)).Name);
        Assert.Equal("Sam L", (await s.Daily.GetDailyAsync(Laptop, "Sammy", rename: false)).Name);

        // Renamed between puzzles: stored at once. Nobody is stored for a name alone.
        Assert.Equal("Sam", await s.Daily.RenameAsync(Laptop, " Sam "));
        Assert.Equal("Sam", await s.Store.GetNameAsync(Laptop));
        Assert.Equal("Kim", await s.Daily.RenameAsync("never-played-guest-01", "Kim"));
        Assert.Null(await s.Store.GetNameAsync("never-played-guest-01"));

        // An account that never chose a name takes the first real one a device brings; after that it stands.
        await s.Daily.GetDailyAsync(Tablet, "", rename: false);
        Assert.Equal("Player", (await s.Accounts.SignInWithGoogleAsync(Tablet, "google:alex", "")).Name);
        Assert.Equal("Alex", (await s.Accounts.SignInWithGoogleAsync(Desk, "google:alex", "Alex")).Name);
        Assert.Equal("Alex", (await s.Accounts.SignInWithGoogleAsync(Phone, "google:alex", "Al", rename: true)).Name);
        // ...except on the home device itself, where a rename since it last heard the name is the player's choice.
        Assert.Equal("Lexi", (await s.Accounts.SignInWithGoogleAsync(Tablet, "google:alex", "Lexi", rename: true)).Name);
        Assert.Equal("Lexi", await s.Store.GetNameAsync(Tablet));
    }

    [Fact]
    public async Task UniqueNames_InMemory() =>
        await UniqueNamesScenario(Create(new InMemoryDailyStore(), new InMemoryUsageStore(), new InMemoryAccountStore()));

    [Fact]
    public async Task UniqueNames_TheDatabaseStores()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<DailyDbContext>().UseSqlite(connection).Options;
        using (var db = new DailyDbContext(options))
            db.Database.EnsureCreated();
        var factory = new Factory(options);
        await UniqueNamesScenario(Create(new EfDailyStore(factory), new EfUsageStore(factory), new EfAccountStore(factory)));
    }

    private static async Task UniqueNamesScenario(Setup s)
    {
        const string Desk = "desk-guest-id-000004";
        await s.Daily.GetDailyAsync(Laptop, "Sam", rename: true);
        await s.Daily.GetDailyAsync(Phone, "Kim", rename: true);

        // Looks the same = the same. The name they had stands.
        foreach (string copy in new[] { "Sam", "sam", " S a m ", "S\u200bam", "\uff33am" })
            Assert.Equal("Kim", await s.Daily.RenameAsync(Phone, copy));
        Assert.Equal("Kim", (await s.Daily.GetDailyAsync(Phone, "SAM", rename: true)).Name);
        Assert.Equal("Player", (await s.Daily.GetDailyAsync(Tablet, "Sam", rename: true)).Name); // a new player: none yet
        Assert.Equal("Player", await s.Daily.RenameAsync("never-played-guest-01", "sam"));
        Assert.Equal("Player", await s.Daily.RenameAsync(Tablet, "player")); // like no name at all
        Assert.Equal("Player", await s.Daily.RenameAsync(Tablet, "\u200b"));
        Assert.Equal("Kim", await s.Daily.RenameAsync(Phone, Nicknames.For(Tablet))); // on the leaderboards too

        // Their own name is always theirs, in any capitals; an old one is free at once.
        Assert.Equal("SAM", await s.Daily.RenameAsync(Laptop, "SAM"));
        Assert.Equal("Alex", await s.Daily.RenameAsync(Laptop, "Alex"));
        Assert.Equal("Sam", await s.Daily.RenameAsync(Tablet, "Sam"));

        // Players who shared a name from before both keep it.
        await s.Store.SetNameAsync(Desk, "Kim", s.Time.GetUtcNow().UtcDateTime);
        Assert.Equal("Kim", (await s.Daily.GetDailyAsync(Desk, "Kim", rename: true)).Name);
        Assert.Equal("Kim", (await s.Daily.GetDailyAsync(Phone, "Kim", rename: true)).Name);

        // Away for two months: a guest's name is free, an account's isn't.
        await s.Accounts.SignInWithGoogleAsync(Laptop, "google:alex", "Alex");
        s.Time.Advance(NameClaims.HeldFor - TimeSpan.FromDays(1));
        Assert.Equal("Kim", await s.Daily.RenameAsync(Phone, "Sam"));
        await s.Daily.GetDailyAsync(Phone, "Kim", rename: false);
        s.Time.Advance(TimeSpan.FromDays(2));
        Assert.Equal("Kim", await s.Daily.RenameAsync(Phone, "Alex"));
        Assert.Equal("Sam", await s.Daily.RenameAsync(Phone, "Sam"));
        Assert.Equal("Player", (await s.Daily.GetDailyAsync(Tablet, "Sam", rename: false)).Name); // it moved on

        // An account without a name doesn't get someone else's from a device.
        await s.Accounts.SignInWithGoogleAsync(Desk, "google:kit", "");
        await s.Daily.RenameAsync(Desk, "");
        Assert.Equal("Player", (await s.Accounts.SignInWithGoogleAsync("fresh-device-guest-01", "google:kit", "Sam", rename: true)).Name);
    }

    [Fact]
    public async Task TheRealGoogleCheck_RefusesJunk_AndIsOffWithoutAClientId()
    {
        var off = new GoogleTokenValidator(Options.Create(new AccountOptions()));
        Assert.Null(await off.ValidateAsync("google:sam"));
        var on = new GoogleTokenValidator(Options.Create(new AccountOptions { GoogleClientId = "test.apps.googleusercontent.com" }));
        Assert.Null(await on.ValidateAsync("not-a-token"));
        Assert.Null(await on.ValidateAsync(""));
    }

    private sealed class Factory : IDbContextFactory<DailyDbContext>
    {
        private readonly DbContextOptions<DailyDbContext> _options;
        public Factory(DbContextOptions<DailyDbContext> options) => _options = options;
        public DailyDbContext CreateDbContext() => new(_options);
    }
}
