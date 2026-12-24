using System.Security.Cryptography;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using SharedLogic;

namespace BackendServer.Services
{
    /// <summary>
    /// The daily reminder: at the player's hour, one notification (or email) if today's puzzle isn't solved yet. A week of
    /// reminders without the daily being opened turns it off.
    /// </summary>
    public class ReminderService
    {
        public const int DefaultHour = 18;
        private const int MaxDevices = 5;
        // A server that was down at the hour still sends this long after it.
        private const int LateHours = 3;

        private readonly IReminderStore _store;
        private readonly DailyService _daily;
        private readonly IAccountStore _accounts;
        private readonly IPushSender _push;
        private readonly IReminderMail? _mail;
        private readonly ReminderOptions _options;
        private readonly TimeProvider _time;
        private readonly ILogger<ReminderService> _log;
        private DateOnly _mailDay;
        private int _mailed;

        public ReminderService(IReminderStore store, DailyService daily, IAccountStore accounts, IPushSender push,
            IOptions<ReminderOptions> options, TimeProvider time, ILogger<ReminderService> log, IReminderMail? mail = null)
        {
            _store = store;
            _daily = daily;
            _accounts = accounts;
            _push = push;
            _mail = mail;
            _options = options.Value;
            _time = time;
            _log = log;
        }

        private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

        public async Task<ReminderInfo> GetAsync(string guestId)
        {
            guestId = _daily.Player(guestId);
            ReminderRecord? reminder = await _store.GetAsync(guestId);
            AccountRecord? account = await _accounts.FindByHomeAsync(guestId);
            return new ReminderInfo
            {
                On = reminder?.On ?? false,
                Hour = reminder?.Hour ?? DefaultHour,
                ByEmail = reminder?.ByEmail ?? false,
                PushKey = _push.PublicKey ?? "",
                CanEmail = _mail?.Enabled ?? false,
                Email = account?.Email ?? "",
            };
        }

        public async Task<ReminderInfo> SetAsync(string guestId, ReminderChange change)
        {
            guestId = _daily.Player(guestId);
            if (change == null || change.Hour is < 0 or > 23 || !TryZone(change.TimeZone, out TimeZoneInfo zone))
                throw new HubException("That reminder time isn't valid.");
            if (!string.IsNullOrEmpty(change.Endpoint))
                await AddDeviceAsync(guestId, change);
            if (change.On && change.ByEmail)
            {
                if (!(_mail?.Enabled ?? false))
                    throw new HubException("Email reminders aren't available right now.");
                if (string.IsNullOrEmpty((await _accounts.FindByHomeAsync(guestId))?.Email))
                    throw new HubException("Sign in first, so we know where to send it.");
            }
            else if (change.On && (await _store.GetDevicesAsync(guestId)).Count == 0)
            {
                throw new HubException("Notifications aren't allowed on this device yet.");
            }

            ReminderRecord reminder = await _store.GetAsync(guestId) ?? new ReminderRecord { GuestId = guestId };
            if (reminder.StopToken.Length == 0)
                reminder.StopToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            reminder.On = change.On;
            reminder.Hour = change.Hour;
            reminder.TimeZone = change.TimeZone;
            reminder.ByEmail = change.ByEmail;
            reminder.Ignored = 0;
            // Set after today's hour: the first one is tomorrow's, not right now. Set before it: today's still comes.
            DateTime local = TimeZoneInfo.ConvertTimeFromUtc(UtcNow, zone);
            reminder.LastDay = local.Hour >= change.Hour ? DateOnly.FromDateTime(local) : null;
            await _store.SaveAsync(reminder);
            return await GetAsync(guestId);
        }

        private async Task AddDeviceAsync(string guestId, ReminderChange change)
        {
            if (change.Endpoint.Length > 1000 || !WebPushSender.IsPushService(change.Endpoint)
                || !WebPushSender.AreKeys(change.P256dh ?? "", change.Auth ?? ""))
                throw new HubException("This browser's notifications aren't supported.");
            IReadOnlyList<ReminderDeviceRecord> devices = await _store.GetDevicesAsync(guestId);
            if (devices.All(d => d.Endpoint != change.Endpoint))
                foreach (ReminderDeviceRecord old in devices.OrderByDescending(d => d.CreatedUtc).Skip(MaxDevices - 1))
                    await _store.DeleteDeviceAsync(old.Endpoint);
            await _store.SaveDeviceAsync(new ReminderDeviceRecord
            {
                Endpoint = change.Endpoint, GuestId = guestId, P256dh = change.P256dh!, Auth = change.Auth!, CreatedUtc = UtcNow,
            });
        }

        /// <summary>The "stop" link of an email; false if there's no such reminder.</summary>
        public async Task<bool> StopAsync(string? token)
        {
            if (string.IsNullOrEmpty(token) || await _store.FindByTokenAsync(token) is not { } reminder)
                return false;
            reminder.On = false;
            await _store.SaveAsync(reminder);
            return true;
        }

        /// <summary>Sends every reminder that's due now; returns how many went out. Called about once a minute.</summary>
        public async Task<int> SendDueAsync(CancellationToken stopping = default)
        {
            int sent = 0;
            foreach (ReminderRecord reminder in await _store.GetOnAsync())
            {
                if (!TryZone(reminder.TimeZone, out TimeZoneInfo zone))
                    continue;
                DateTime local = TimeZoneInfo.ConvertTimeFromUtc(UtcNow, zone);
                DateOnly day = DateOnly.FromDateTime(local);
                if (reminder.LastDay >= day || local.Hour < reminder.Hour || local.Hour >= reminder.Hour + LateHours)
                    continue;
                try
                {
                    if (await RemindAsync(reminder, day, zone, stopping))
                        sent++;
                }
                catch (Exception e) when (!stopping.IsCancellationRequested)
                {
                    _log.LogWarning(e, "A reminder failed"); // the others still go out
                }
            }
            return sent;
        }

        private async Task<bool> RemindAsync(ReminderRecord reminder, DateOnly day, TimeZoneInfo zone, CancellationToken stopping)
        {
            DailyStanding standing = await _daily.GetStandingAsync(reminder.GuestId);
            // Dealt with before sending: if anything goes wrong they miss one rather than getting it twice.
            reminder.LastDay = day;
            if (standing.LastOpenedUtc > reminder.LastSentUtc)
                reminder.Ignored = 0;
            bool send = !standing.Solved && standing.Number > 0;
            if (send && reminder.Ignored >= _options.StopAfterIgnored)
            {
                reminder.On = send = false;
                _log.LogInformation("A reminder stopped after being ignored");
            }
            await _store.SaveAsync(reminder);
            if (!send)
                return false;

            (string title, string body) = ReminderText.For(standing, SameClock(zone));
            bool sent = reminder.ByEmail ? await MailAsync(reminder, title, body, standing)
                : await PushAsync(reminder, title, body, standing.UntilNext, stopping);
            if (sent)
            {
                reminder.LastSentUtc = UtcNow;
                reminder.Ignored++;
            }
            await _store.SaveAsync(reminder);
            return sent;
        }

        private async Task<bool> PushAsync(ReminderRecord reminder, string title, string body, TimeSpan untilNext, CancellationToken stopping)
        {
            IReadOnlyList<ReminderDeviceRecord> devices = await _store.GetDevicesAsync(reminder.GuestId);
            bool sent = false;
            int gone = 0;
            foreach (ReminderDeviceRecord device in devices)
            {
                PushResult result = await _push.SendAsync(device, title, body, untilNext, stopping);
                sent |= result == PushResult.Sent;
                if (result != PushResult.Gone)
                    continue;
                await _store.DeleteDeviceAsync(device.Endpoint);
                gone++;
            }
            if (gone == devices.Count)
                reminder.On = false; // notifications were turned off everywhere
            return sent;
        }

        private async Task<bool> MailAsync(ReminderRecord reminder, string title, string body, DailyStanding standing)
        {
            string? address = (await _accounts.FindByHomeAsync(reminder.GuestId))?.Email;
            if (string.IsNullOrEmpty(address) || _mail == null)
            {
                reminder.On = false;
                return false;
            }
            DateOnly today = DateOnly.FromDateTime(UtcNow);
            if (today != _mailDay)
                (_mailDay, _mailed) = (today, 0);
            if (_mailed >= _options.MaxEmailsPerDay)
            {
                _log.LogWarning("Today's reminder emails are used up");
                return false;
            }
            string site = _options.SiteUrl.TrimEnd('/');
            if (!_mail.TrySendReminder(address, title, $"{body}\n\nPlay: {site}/?daily=1", $"{site}/api/reminders/stop?token={reminder.StopToken}",
                    UtcNow + standing.UntilNext))
                return false;
            _mailed++;
            return true;
        }

        // Whether midnight there is when the puzzle changes.
        private bool SameClock(TimeZoneInfo zone) => zone.GetUtcOffset(UtcNow) == _daily.Zone.GetUtcOffset(UtcNow);

        private static bool TryZone(string? id, out TimeZoneInfo zone)
        {
            zone = TimeZoneInfo.Utc;
            return !string.IsNullOrEmpty(id) && id.Length <= 64 && TimeZoneInfo.TryFindSystemTimeZoneById(id, out zone!);
        }
    }

    /// <summary>What a reminder says.</summary>
    public static class ReminderText
    {
        public static (string Title, string Body) For(DailyStanding day, bool endsAtMidnight)
        {
            StreakInfo streak = day.Streak;
            if (streak.Frozen.Count > 0 && streak.Frozen[^1] == day.Number - 1)
                return ("Your freeze saved your streak", $"You missed {day.Date.AddDays(-1).DayOfWeek}. No. {day.Number} is up now.");
            bool big = day.Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            string title = big ? $"No. {day.Number} is a big one" : $"No. {day.Number} is up";
            if (streak.Current == 0)
                return (title, day.Date.DayOfWeek is DayOfWeek.Monday or DayOfWeek.Tuesday ? "It's one of the week's easy ones." : "Start a new streak today.");
            if (!streak.FreezeReady)
            {
                int hours = Math.Max(1, (int)Math.Round(day.UntilNext.TotalHours));
                return (title, $"Your {streak.Current}-day streak ends {(endsAtMidnight ? "at midnight" : hours == 1 ? "in an hour" : $"in {hours} hours")}.");
            }
            return (title, big ? $"It's {day.Date.DayOfWeek}. No time? Your freeze has you covered." : $"Make it {streak.Current + 1} days in a row.");
        }
    }

    /// <summary>Checks for due reminders once a minute.</summary>
    public sealed class ReminderSender : BackgroundService
    {
        private readonly ReminderService _reminders;
        private readonly TimeProvider _time;
        private readonly ILogger<ReminderSender> _log;

        public ReminderSender(ReminderService reminders, TimeProvider time, ILogger<ReminderSender> log)
        {
            _reminders = reminders;
            _time = time;
            _log = log;
        }

        protected override async Task ExecuteAsync(CancellationToken stopping)
        {
            while (!stopping.IsCancellationRequested)
            {
                try
                {
                    await _reminders.SendDueAsync(stopping);
                }
                catch (Exception e) when (!stopping.IsCancellationRequested)
                {
                    _log.LogWarning(e, "Sending reminders failed");
                }
                await Task.Delay(TimeSpan.FromMinutes(1), _time, stopping);
            }
        }
    }
}
