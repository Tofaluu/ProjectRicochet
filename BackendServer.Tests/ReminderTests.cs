using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using BackendServer.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SharedLogic;

namespace BackendServer.Tests;

/// <summary>The daily reminder: when it goes out, what it says, when it stops, and the push encryption.</summary>
public class ReminderTests
{
    // Launch on a Monday after freezes exist; noon in Toronto (EST, UTC-5).
    private static readonly DateTimeOffset MondayNoon = new(2027, 1, 4, 17, 0, 0, TimeSpan.Zero);
    private const string Alice = "alice-guest-id-0001";
    private const string Bob = "bob-guest-id-000002";
    private const string Endpoint = "https://fcm.googleapis.com/fcm/send/abc";

    private sealed class FakePush : IPushSender
    {
        public string? PublicKey => "key";
        public PushResult Result = PushResult.Sent;
        public List<(string Endpoint, string Title, string Body)> Messages { get; } = new();
        public Task<PushResult> SendAsync(ReminderDeviceRecord device, string title, string body, TimeSpan expires, CancellationToken stopping = default)
        {
            Messages.Add((device.Endpoint, title, body));
            return Task.FromResult(Result);
        }
    }

    private sealed class FakeMail : IReminderMail
    {
        public bool Enabled => true;
        public List<(string Address, string Subject, string Text, string StopUrl)> Messages { get; } = new();
        public bool TrySendReminder(string address, string subject, string text, string stopUrl, DateTime expires)
        {
            Messages.Add((address, subject, text, stopUrl));
            return true;
        }
    }

    private sealed record Setup(ReminderService Reminders, IReminderStore Store, DailyService Daily, IAccountStore Accounts, FakePush Push,
        FakeMail Mail, FakeTimeProvider Time)
    {
        /// <summary>Checks once an hour, like the sender does every minute, until then.</summary>
        public async Task<int> RunHoursAsync(int hours)
        {
            int sent = 0;
            for (int i = 0; i < hours; i++)
            {
                Time.Advance(TimeSpan.FromHours(1));
                sent += await Reminders.SendDueAsync();
            }
            return sent;
        }

        public async Task SolveAsync(string guest)
        {
            DailyPuzzleInfo info = await Daily.GetDailyAsync(guest, "Someone");
            await Daily.SubmitAsync(guest, info.Number, MoveCodec.Encode(Solver.Solve(BoardCodec.Decode(info.Board)).Moves));
        }
    }

    private static Setup Create(IReminderStore? store = null, ReminderOptions? options = null)
    {
        store ??= new InMemoryReminderStore();
        var time = new FakeTimeProvider(MondayNoon);
        var daily = new DailyService(new InMemoryDailyStore(), Options.Create(new DailyOptions { LaunchDate = "2027-01-04", Seed = 7, MinMoves = 3, MaxMoves = 3 }),
            time, NullLogger<DailyService>.Instance);
        var accounts = new InMemoryAccountStore();
        FakePush push = new();
        FakeMail mail = new();
        return new Setup(new ReminderService(store, daily, accounts, push, Options.Create(options ?? new ReminderOptions()), time,
            NullLogger<ReminderService>.Instance, mail), store, daily, accounts, push, mail, time);
    }

    private static ReminderChange ByPush(int hour = 18, string zone = "America/Toronto", string endpoint = Endpoint)
    {
        return new ReminderChange { On = true, Hour = hour, TimeZone = zone, Endpoint = endpoint, P256dh = WebPushSender.MakeKeys().Public, Auth = "BTBZMqHH6r4Tts7J_aSIgg" };
    }

    private static async Task OnBothAsync(Func<IReminderStore, Task> scenario)
    {
        await scenario(new InMemoryReminderStore());
        using var connection = new SqliteConnection("DataSource=:memory:");
        await scenario(new EfReminderStore(RatingTests.Database(connection)));
    }

    [Fact]
    public Task OneADay_AtTheHour_OnlyIfUnsolved() => OnBothAsync(async store =>
    {
        Setup s = Create(store);
        await s.SolveAsync(Alice);
        Assert.False((await s.Reminders.GetAsync(Alice)).On);
        ReminderInfo info = await s.Reminders.SetAsync(Alice, ByPush());
        Assert.True(info.On);
        Assert.Equal(18, info.Hour);
        Assert.Equal(0, await s.RunHoursAsync(24)); // solved today; noon to noon
        Assert.Equal(0, await s.RunHoursAsync(5));
        Assert.Equal(1, await s.RunHoursAsync(1)); // Tuesday, 18:00
        Assert.Equal((Endpoint, "No. 2 is up", "Make it 2 days in a row."), s.Push.Messages.Single());
        Assert.Equal(0, await s.RunHoursAsync(18)); // once a day
        await s.SolveAsync(Alice); // Wednesday
        Assert.Equal(0, await s.RunHoursAsync(18));
    });

    [Fact]
    public async Task TheHourIsWhereThePlayerLives_AndTooLateMeansTomorrow()
    {
        Setup s = Create();
        // 17:00 UTC is 10:00 in Phoenix (no clock changes): 11:00 there is an hour away.
        await s.Reminders.SetAsync(Alice, ByPush(11, "America/Phoenix"));
        Assert.Equal(1, await s.RunHoursAsync(1));
        // Bob turns his on in the evening for an hour that's gone: nothing today.
        await s.Reminders.SetAsync(Bob, ByPush(9, "America/Toronto", Endpoint + "2"));
        Assert.Equal(0, await s.RunHoursAsync(10));
        Assert.Equal(1, await s.RunHoursAsync(12));
        Assert.Equal(Endpoint + "2", s.Push.Messages[^1].Endpoint);
    }

    [Fact]
    public async Task AWeekIgnored_AndItStops()
    {
        Setup s = Create();
        await s.Reminders.SetAsync(Alice, ByPush());
        Assert.Equal(7, await s.RunHoursAsync(24 * 12));
        Assert.False((await s.Reminders.GetAsync(Alice)).On);

        // Opening the daily in between starts the week over.
        await s.Reminders.SetAsync(Bob, ByPush(18, "America/Toronto", Endpoint + "2"));
        Assert.Equal(5, await s.RunHoursAsync(24 * 5));
        await s.Daily.GetDailyAsync(Bob, "Bob");
        Assert.Equal(7, await s.RunHoursAsync(24 * 10));
    }

    [Fact]
    public async Task ADeviceThatIsGone_IsForgotten_AndWithNoneLeftItTurnsOff()
    {
        Setup s = Create();
        await s.Reminders.SetAsync(Alice, ByPush());
        s.Push.Result = PushResult.Failed; // a hiccup changes nothing
        await s.RunHoursAsync(24);
        Assert.True((await s.Reminders.GetAsync(Alice)).On);
        s.Push.Result = PushResult.Gone;
        await s.RunHoursAsync(24);
        Assert.False((await s.Reminders.GetAsync(Alice)).On);
        Assert.Empty(await s.Store.GetDevicesAsync(Alice));
        await Assert.ThrowsAsync<HubException>(() => s.Reminders.SetAsync(Alice, new ReminderChange { On = true, Hour = 18, TimeZone = "America/Toronto" }));
    }

    [Fact]
    public async Task ByEmail_NeedsAnAccount_AndTheLinkStopsIt()
    {
        Setup s = Create(options: new ReminderOptions { MaxEmailsPerDay = 1 });
        var change = new ReminderChange { On = true, Hour = 18, TimeZone = "America/Toronto", ByEmail = true };
        await Assert.ThrowsAsync<HubException>(() => s.Reminders.SetAsync(Alice, change));
        await s.Accounts.CreateAsync(Alice, "google", "1", "alice@example.com", MondayNoon.UtcDateTime);
        await s.Accounts.CreateAsync(Bob, "google", "2", "bob@example.com", MondayNoon.UtcDateTime);
        ReminderInfo info = await s.Reminders.SetAsync(Alice, change);
        Assert.Equal(("alice@example.com", true, true), (info.Email, info.CanEmail, info.ByEmail));
        await s.Reminders.SetAsync(Bob, change);
        Assert.Equal(1, await s.RunHoursAsync(6)); // the day's limit
        var mail = s.Mail.Messages.Single();
        Assert.Empty(s.Push.Messages);
        Assert.Contains("https://ricochet.thomasliu.dev/?daily=1", mail.Text);

        Assert.False(await s.Reminders.StopAsync("nonsense"));
        Assert.False(await s.Reminders.StopAsync(null));
        Assert.True(await s.Reminders.StopAsync(mail.StopUrl.Split("token=")[1]));
        Assert.False((await s.Reminders.GetAsync(mail.Address.StartsWith("alice") ? Alice : Bob)).On);
    }

    [Theory]
    [InlineData("http://fcm.googleapis.com/x")]
    [InlineData("https://localhost/x")]
    [InlineData("https://169.254.169.254/latest")]
    [InlineData("https://fcm.googleapis.com.evil.example/x")]
    [InlineData("https://fcm.googleapis.com:8443/x")]
    [InlineData("https://fcm.googleapis.com@evil.example/x")]
    [InlineData("not an address")]
    public async Task TheServerOnlyPostsToPushServices(string endpoint)
    {
        Setup s = Create();
        await Assert.ThrowsAsync<HubException>(() => s.Reminders.SetAsync(Alice, ByPush(endpoint: endpoint)));
        Assert.Empty(await s.Store.GetDevicesAsync(Alice));
    }

    [Fact]
    public async Task BadChanges_AreRefused()
    {
        Setup s = Create();
        await Assert.ThrowsAsync<HubException>(() => s.Reminders.SetAsync(Alice, ByPush(24)));
        await Assert.ThrowsAsync<HubException>(() => s.Reminders.SetAsync(Alice, ByPush(zone: "Mars/Olympus")));
        ReminderChange bad = ByPush();
        bad.P256dh = "AAAA";
        await Assert.ThrowsAsync<HubException>(() => s.Reminders.SetAsync(Alice, bad));
        await Assert.ThrowsAsync<HubException>(() => s.Reminders.SetAsync("short", ByPush()));
    }

    [Fact]
    public Task Merging_MovesDevicesAndTheReminder() => OnBothAsync(async store =>
    {
        Setup s = Create(store);
        await s.Reminders.SetAsync(Alice, ByPush(20));
        Assert.Equal(1, await store.MergeGuestAsync(Alice, Bob));
        Assert.Equal((true, 20), ((await s.Reminders.GetAsync(Bob)).On, (await s.Reminders.GetAsync(Bob)).Hour));
        Assert.Single(await store.GetDevicesAsync(Bob));
        Assert.False((await s.Reminders.GetAsync(Alice)).On);
        await store.DeleteGuestAsync(Bob);
        Assert.Empty(await store.GetDevicesAsync(Bob));
        Assert.Null(await store.GetAsync(Bob));
    });

    [Fact]
    public void WhatItSays()
    {
        (string, string) Say(int today, int[] solved, bool midnight = true)
        {
            DateTime date = MondayNoon.UtcDateTime.Date.AddDays(today - 1);
            return ReminderText.For(new DailyStanding(today, DateOnly.FromDateTime(date), TimeSpan.FromHours(6), false, null,
                StreakRules.Count(solved, today, date)), midnight);
        }
        Assert.Equal(("No. 1 is up", "It's one of the week's easy ones."), Say(1, new int[0]));
        Assert.Equal(("No. 3 is up", "Make it 3 days in a row."), Say(3, new[] { 1, 2 }));
        Assert.Equal(("Your freeze saved your streak", "You missed Tuesday. No. 3 is up now."), Say(3, new[] { 1 }));
        Assert.Equal(("No. 4 is up", "Your 2-day streak ends at midnight."), Say(4, new[] { 1, 3 }));
        Assert.Equal(("No. 4 is up", "Your 2-day streak ends in 6 hours."), Say(4, new[] { 1, 3 }, midnight: false));
        Assert.Equal(("No. 6 is a big one", "It's Saturday. No time? Your freeze has you covered."), Say(6, new[] { 1, 2, 3, 4, 5 }));
    }

    [Fact]
    public void Encryption_MatchesTheStandardsExample()
    {
        // RFC 8291, section 5.
        byte[] D(string s) => Base64Url.DecodeFromChars(s);
        byte[] point = D("BP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A8");
        using ECDiffieHellman sender = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = point[1..33], Y = point[33..] },
            D = D("yfWPiYE-n46HLnH0KqZOF1fJJU3MYrct3AELtAQ-oRw"),
        });
        byte[] body = WebPushSender.Encrypt(Encoding.ASCII.GetBytes("When I grow up, I want to be a watermelon"),
            D("BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4"),
            D("BTBZMqHH6r4Tts7J_aSIgg"), sender, D("DGv6ra1nlYgDCS1FRnbzlw"));
        Assert.Equal("DGv6ra1nlYgDCS1FRnbzlwAAEABBBP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A_yl95bQpu6cVPT"
            + "pK4Mqgkf1CXztLVBSt2Ks3oZwbuwXPXLWyouBWLVWGNWQexSgSxsj_Qulcy4a-fN", Base64Url.EncodeToString(body));
    }
}
