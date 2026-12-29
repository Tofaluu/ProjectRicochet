using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace BackendServer.Services
{
    /// <summary>Usage tracking settings (config section <c>Usage</c>).</summary>
    public class UsageOptions
    {
        /// <summary>Opens <c>/api/stats?key=...</c>; set only in the server's environment. Unset = no stats page.</summary>
        public string? StatsKey { get; set; }

        /// <summary>Events one guest may send per hour (more are dropped).</summary>
        public int MaxEventsPerHour { get; set; } = 120;

        /// <summary>Days the stats page shows.</summary>
        public int StatsDays { get; set; } = 14;

        /// <summary>A guest counts as online this long after their last ping (the game pings about once a minute).</summary>
        public int OnlineSeconds { get; set; } = 120;
    }

    /// <summary>One thing a player did, sent by the game (<c>POST /api/events</c>). Stored as <c>usage_events</c>.</summary>
    public class UsageEventRecord
    {
        public long Id { get; set; }
        public DateTime AtUtc { get; set; }
        public string GuestId { get; set; } = "";
        public string Kind { get; set; } = "";

        /// <summary>From a device the developer marked (<c>?internal=1</c>): left out of the stats.</summary>
        public bool Internal { get; set; }

        /// <summary>"phone" (tablets too) or "computer"; null for events from before it was sent.</summary>
        public string? Device { get; set; }
    }

    /// <summary>What the game sends.</summary>
    public sealed class UsageEventRequest
    {
        public string? GuestId { get; set; }
        public string? Kind { get; set; }
        public bool Internal { get; set; }
        public string? Device { get; set; }
    }

    /// <summary>A game still open on someone's screen (<c>POST /api/online</c>, about once a minute while the tab is visible).</summary>
    public sealed class OnlinePingRequest
    {
        public string? GuestId { get; set; }
        public bool Internal { get; set; }
    }

    /// <summary>The most players online at once on one day (Toronto time). Stored as <c>usage_online_peaks</c>.</summary>
    public class OnlinePeakRecord
    {
        public DateOnly Day { get; set; }
        public int Peak { get; set; }

        /// <summary>When the peak was first reached.</summary>
        public DateTime AtUtc { get; set; }
    }

    /// <summary>One day on the stats page (non-internal players only). <c>PeakOnline</c> is 0 for days before it was tracked.</summary>
    public sealed record UsageDay(DateOnly Day, int Players, int NewPlayers, int ReturningPlayers, int Visits,
        int PracticeSolves, int LobbyJoins, int DailyOpens, int DailySolves, int TutorialStarts, int TutorialFinishes,
        int TutorialSkips, int PeakOnline, int NewAccounts, int SignIns, int RatedBoards = 0, int RemindersOn = 0, int ReminderOpens = 0)
    {
        /// <summary>How many of the day's new players came back: null while the time isn't up yet.</summary>
        public int? BackNextDay { get; init; }
        public int? BackWithinWeek { get; init; }

        /// <summary>Devices that opened the game and never tapped, clicked or pressed a key: not players.</summary>
        public int Untouched { get; init; }
    }

    /// <summary>Times the page was opened, how many of those got into the game, and the middle loading time.</summary>
    public sealed record UsageLoads(string Label, int Opened, int Loaded, double? Seconds);

    /// <summary>Different players over the page's days who did something, and how often.</summary>
    public sealed record UsageShare(string Label, int Players, int Times);

    /// <summary>
    /// Totals over a span of days: <c>Players</c> = different devices over the whole span (a player back on 5 days counts
    /// once), <c>NewPlayers</c> = first seen within it, <c>PeakOnline</c> = the highest day's peak.
    /// </summary>
    public sealed record UsageTotals(int Players, int NewPlayers, int Visits, int PracticeSolves, int LobbyJoins, int DailyOpens,
        int DailySolves, int TutorialStarts, int TutorialFinishes, int TutorialSkips, int PeakOnline, int NewAccounts, int SignIns,
        int RatedBoards = 0, int RemindersOn = 0, int ReminderOpens = 0)
    {
        public static UsageTotals From(int players, int newPlayers, Func<string, int> count, int peak) =>
            new(players, newPlayers, count("visit"), count("practice_solve"), count("lobby_join"), count("daily_open"),
                count("daily_solve"), count("tutorial_start"), count("tutorial_finish"), count("tutorial_skip"), peak,
                count(UsageService.AccountNew), count(UsageService.SignIn), count("rated_board"), count("reminder_on"), count("reminder_open"));
    }

    /// <summary>Every non-internal event ever, counted by the store: different players, events per kind, the highest daily peak.</summary>
    public sealed record UsageCounts(int Players, IReadOnlyDictionary<string, int> Kinds, int PeakOnline);

    /// <summary>The stats page's data: players online right now, the last days, their totals and the all-time totals.</summary>
    public sealed record UsageSummary(int OnlineNow, IReadOnlyList<UsageDay> Days, UsageTotals Recent, UsageTotals AllTime)
    {
        /// <summary>What they play.</summary>
        public IReadOnlyList<UsageShare> Modes { get; init; } = Array.Empty<UsageShare>();

        /// <summary>The tutorial step by step, for players who started it within the page's days.</summary>
        public IReadOnlyList<UsageShare> Tutorial { get; init; } = Array.Empty<UsageShare>();

        /// <summary>The wait before the game: who leaves during it.</summary>
        public IReadOnlyList<UsageLoads> Loads { get; init; } = Array.Empty<UsageLoads>();

        /// <summary>Turning the daily reminder on, and opening the game from one.</summary>
        public UsageShare RemindersOn { get; init; } = new("", 0, 0);
        public UsageShare ReminderOpens { get; init; } = new("", 0, 0);

        /// <summary>Who came by and what they did, newest visit first.</summary>
        public IReadOnlyList<UsageVisit> Visits { get; init; } = Array.Empty<UsageVisit>();
    }

    /// <summary>Something a player did during a visit; several in a row are one step, from the first to the last.</summary>
    public sealed record UsageStep(DateTime AtUtc, DateTime LastUtc, string Kind, int Times);

    /// <summary>One player's events with no long gap between them. <c>IsNew</c> = the first ones ever.</summary>
    public sealed record UsageVisit(string GuestId, bool IsNew, IReadOnlyList<UsageStep> Steps, string? Device = null);

    public interface IUsageStore
    {
        Task AddAsync(UsageEventRecord e);

        /// <summary>Non-internal events from <paramref name="fromUtc"/> on.</summary>
        Task<IReadOnlyList<UsageEventRecord>> GetSinceAsync(DateTime fromUtc);

        /// <summary>When each of these guests was first seen (any time, non-internal events).</summary>
        Task<IReadOnlyDictionary<string, DateTime>> GetFirstSeenAsync(IReadOnlyCollection<string> guestIds);

        /// <summary>Those of these guests who ever did something themselves (<see cref="UsageService.Untouched"/>).</summary>
        Task<IReadOnlySet<string>> GetTouchedAsync(IReadOnlyCollection<string> guestIds);

        /// <summary>Raises the day's online peak to <paramref name="peak"/> (a lower one leaves it as it is).</summary>
        Task RaisePeakAsync(DateOnly day, int peak, DateTime atUtc);

        /// <summary>The online peaks of the days from <paramref name="first"/> on.</summary>
        Task<IReadOnlyDictionary<DateOnly, int>> GetPeaksAsync(DateOnly first);

        /// <summary>Whether this guest ever sent an event from a device marked internal.</summary>
        Task<bool> IsInternalAsync(string guestId);

        /// <summary>Every guest who did.</summary>
        Task<IReadOnlyList<string>> GetInternalGuestsAsync();

        /// <summary>
        /// All-time counts (non-internal events of guests who ever did something themselves; players leave out the server's own account events). Counted by the
        /// database, so the page never loads every event.
        /// </summary>
        Task<UsageCounts> GetAllTimeAsync();

        /// <summary>Removes this guest's events (an account deletion).</summary>
        Task DeleteGuestAsync(string guestId);
    }

    /// <summary>
    /// Lightweight usage tracking - our own table, no third-party analytics: the game reports a few events (opening
    /// the game, a practice solve, joining a lobby, opening / solving the daily puzzle, starting / finishing / skipping
    /// the first-time tutorial) with the device's guest id, and
    /// <c>/api/stats</c> turns them into players per day, new vs returning. Events from the developer's own devices
    /// (<c>?internal=1</c>) are stored but never counted. Unvalidated input: known kinds and well-formed ids only,
    /// and a per-guest hourly cap.
    /// A guest counts as a player once they have ever done something themselves: link checkers open the game too.
    /// "Online now": the game also pings while it's open and visible; the last ping per guest lives in memory only (online =
    /// pinged in the last <see cref="UsageOptions.OnlineSeconds"/>), and each day's peak is stored whenever it rises.
    /// </summary>
    public class UsageService
    {
        public static readonly IReadOnlyList<string> Kinds = new[]
        {
            "visit", "practice_solve", "lobby_join", "daily_open", "daily_solve", "tutorial_start", "tutorial_finish", "tutorial_skip",
            // Each tutorial lesson finished (tutorial v2, 2026-12-17): where new players stop.
            "tutorial_lesson_1", "tutorial_lesson_2", "tutorial_lesson_3", "tutorial_lesson_4", "tutorial_lesson_5",
            "tutorial_lesson_6",
            // Rated boards finished; the daily reminder turned on, and the game opened from one.
            "rated_board", "reminder_on", "reminder_open", "mini_open", "mini_solve",
            // The first tap, click or key press after opening the game.
            "first_tap",
            LoadStart, LoadAgain, LoadDone, LoadFail,
        };
        /// <summary>
        /// Sent by the web page around the game, under an id made up for that one opening: a first visit or a later one, then
        /// how it ended. Someone who leaves meanwhile sends only the first.
        /// </summary>
        public const string LoadStart = "load_start", LoadAgain = "load_again", LoadDone = "load_done", LoadFail = "load_fail";

        /// <summary>What happens without the player doing anything.</summary>
        public static readonly string[] Untouched = { "visit", "tutorial_start", LoadStart, LoadAgain, LoadDone, LoadFail };
        private static readonly string[] Devices = { "phone", "computer" };
        private static readonly TimeSpan StillLoading = TimeSpan.FromMinutes(2);
        /// <summary>Written by the server itself (<see cref="AccountService"/>), never accepted from the game.</summary>
        public const string AccountNew = "account_new", SignIn = "sign_in";
        private static readonly TimeSpan VisitGap = TimeSpan.FromMinutes(30);
        private static readonly Regex GuestIdPattern = new("^[A-Za-z0-9_-]{16,64}$");

        private readonly IUsageStore _store;
        private readonly UsageOptions _options;
        private readonly TimeProvider _time;
        private readonly TimeZoneInfo _zone;
        private readonly ConcurrentDictionary<string, (DateTime HourStart, int Count)> _recent = new();
        private readonly ConcurrentDictionary<string, DateTime> _lastPing = new();
        private readonly SemaphoreSlim _peakGate = new(1, 1);
        private DateOnly _peakDay;
        private int _peak = -1; // _peakDay's stored peak; -1 = not read yet

        public UsageService(IUsageStore store, IOptions<UsageOptions> options, IOptions<DailyOptions> daily, TimeProvider time)
        {
            _store = store;
            _options = options.Value;
            _time = time;
            _zone = TimeZoneInfo.FindSystemTimeZoneById(daily.Value.TimeZone);
        }

        /// <summary>Records the event; false if it was refused (bad input, or too many from this guest).</summary>
        public async Task<bool> RecordAsync(UsageEventRequest request)
        {
            if (request.GuestId == null || !GuestIdPattern.IsMatch(request.GuestId) || !Kinds.Contains(request.Kind))
                return false;
            DateTime now = _time.GetUtcNow().UtcDateTime;
            if (!UnderCap(request.GuestId, now))
                return false;
            await _store.AddAsync(new UsageEventRecord { AtUtc = now, GuestId = request.GuestId, Kind = request.Kind!, Internal = request.Internal,
                Device = Devices.Contains(request.Device) ? request.Device : null });
            return true;
        }

        /// <summary>
        /// A sign-in (<see cref="AccountNew"/> for a new account, else <see cref="SignIn"/>) under the account's home id;
        /// internal if the signing-in device was marked internal.
        /// </summary>
        public static async Task RecordAccountAsync(IUsageStore store, string kind, string homeGuestId, string deviceGuestId, DateTime now)
        {
            bool isInternal = await store.IsInternalAsync(deviceGuestId) || await store.IsInternalAsync(homeGuestId);
            await store.AddAsync(new UsageEventRecord { AtUtc = now, GuestId = homeGuestId, Kind = kind, Internal = isInternal });
        }

        private bool UnderCap(string guestId, DateTime now)
        {
            if (_recent.Count > 10_000)
                _recent.Clear(); // a crude bound on memory; the cap is only against floods
            var entry = _recent.AddOrUpdate(guestId, (now, 1), (_, e) => now - e.HourStart >= TimeSpan.FromHours(1) ? (now, 1) : (e.HourStart, e.Count + 1));
            return entry.Count <= _options.MaxEventsPerHour;
        }

        /// <summary>
        /// Notes that this guest's game is open; false if refused (bad id). Internal devices are never counted. Pings
        /// touch the database only when they raise the day's peak.
        /// </summary>
        public async Task<bool> PingAsync(OnlinePingRequest request)
        {
            if (request.GuestId == null || !GuestIdPattern.IsMatch(request.GuestId))
                return false;
            if (request.Internal)
                return true;
            DateTime now = _time.GetUtcNow().UtcDateTime;
            _lastPing[request.GuestId] = now;
            int online = OnlineNow(now);

            DateOnly today = DayOf(now);
            await _peakGate.WaitAsync();
            try
            {
                if (today != _peakDay || _peak < 0)
                {
                    _peak = (await _store.GetPeaksAsync(today)).GetValueOrDefault(today);
                    _peakDay = today;
                }
                if (online > _peak)
                {
                    _peak = online;
                    await _store.RaisePeakAsync(today, online, now);
                }
            }
            finally
            {
                _peakGate.Release();
            }
            return true;
        }

        private int OnlineNow(DateTime now)
        {
            DateTime since = now - TimeSpan.FromSeconds(_options.OnlineSeconds);
            int online = 0;
            foreach (var (guest, at) in _lastPing)
            {
                if (at >= since)
                    online++;
                else
                    _lastPing.TryRemove(new KeyValuePair<string, DateTime>(guest, at)); // only if it hasn't pinged again since
            }
            return online;
        }

        private DateOnly DayOf(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, _zone));

        public bool StatsKeyMatches(string? key) =>
            !string.IsNullOrEmpty(_options.StatsKey) && key != null
            && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(key), System.Text.Encoding.UTF8.GetBytes(_options.StatsKey));

        /// <summary>The last <see cref="UsageOptions.StatsDays"/> days (in the daily puzzle's time zone), newest first.</summary>
        public async Task<UsageSummary> SummaryAsync()
        {
            DateTime now = _time.GetUtcNow().UtcDateTime;
            DateOnly today = DayOf(now);
            DateOnly first = today.AddDays(1 - _options.StatsDays);
            DateTime fromUtc = TimeZoneInfo.ConvertTimeToUtc(first.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), _zone);

            ILookup<bool, UsageEventRecord> sent = (await _store.GetSinceAsync(fromUtc)).ToLookup(e => IsLoadKind(e.Kind));
            IReadOnlySet<string> touched = await _store.GetTouchedAsync(sent[false].Select(e => e.GuestId).Distinct().ToList());
            IReadOnlyList<UsageEventRecord> events = sent[false].Where(e => touched.Contains(e.GuestId)).ToList();
            Dictionary<DateOnly, int> untouched = sent[false].Where(e => !touched.Contains(e.GuestId))
                .GroupBy(e => DayOf(e.AtUtc)).ToDictionary(g => g.Key, g => g.Select(e => e.GuestId).Distinct().Count());
            IReadOnlyDictionary<string, DateTime> firstSeen = await _store.GetFirstSeenAsync(events.Select(e => e.GuestId).Distinct().ToList());
            IReadOnlyDictionary<DateOnly, int> peaks = await _store.GetPeaksAsync(first);

            Dictionary<string, HashSet<DateOnly>> playedOn = events.Where(e => !IsAccountKind(e.Kind))
                .GroupBy(e => e.GuestId).ToDictionary(g => g.Key, g => g.Select(e => DayOf(e.AtUtc)).ToHashSet());
            var days = new List<UsageDay>();
            var recentPlayers = new HashSet<string>();
            for (DateOnly day = today; day >= first; day = day.AddDays(-1))
            {
                List<UsageEventRecord> on = events.Where(e => DayOf(e.AtUtc) == day).ToList();
                List<string> players = on.Where(e => !IsAccountKind(e.Kind)).Select(e => e.GuestId).Distinct().ToList();
                recentPlayers.UnionWith(players);
                List<string> newcomers = players.Where(g => DayOf(firstSeen[g]) == day).ToList();
                int newPlayers = newcomers.Count;
                // Counted once the last of those days is over: before that, more could still come back.
                int? Back(int within) => day.AddDays(within) >= today ? null
                    : newcomers.Count(g => playedOn[g].Any(d => d > day && d <= day.AddDays(within)));
                int Count(string kind) => on.Count(e => e.Kind == kind);
                days.Add(new UsageDay(day, players.Count, newPlayers, players.Count - newPlayers, Count("visit"),
                    Count("practice_solve"), Count("lobby_join"), Count("daily_open"), Count("daily_solve"),
                    Count("tutorial_start"), Count("tutorial_finish"), Count("tutorial_skip"), peaks.GetValueOrDefault(day),
                    Count(AccountNew), Count(SignIn), Count("rated_board"), Count("reminder_on"), Count("reminder_open"))
                { BackNextDay = Back(1), BackWithinWeek = Back(7), Untouched = untouched.GetValueOrDefault(day) });
            }
            UsageTotals recent = UsageTotals.From(recentPlayers.Count, days.Sum(d => d.NewPlayers),
                kind => events.Count(e => e.Kind == kind), days.Max(d => d.PeakOnline));

            UsageCounts all = await _store.GetAllTimeAsync();
            UsageTotals allTime = UsageTotals.From(all.Players, all.Players, kind => all.Kinds.GetValueOrDefault(kind), all.PeakOnline);

            UsageShare Share(string label, string kind, HashSet<string>? among = null)
            {
                List<UsageEventRecord> did = events.Where(e => e.Kind == kind && (among == null || among.Contains(e.GuestId))).ToList();
                return new UsageShare(label, did.Select(e => e.GuestId).Distinct().Count(), did.Count);
            }
            HashSet<string> started = events.Where(e => e.Kind == "tutorial_start").Select(e => e.GuestId).ToHashSet();
            return new UsageSummary(OnlineNow(now), days, recent, allTime)
            {
                Modes = new[]
                {
                    Share("Daily puzzle", "daily_solve"), Share("Mini daily", "mini_solve"), Share("Puzzles", "rated_board"),
                    Share("Play with friends", "lobby_join"), Share("Practice", "practice_solve"),
                },
                Tutorial = new[]
                {
                    Share("Started", "tutorial_start"), Share("Lesson 1", "tutorial_lesson_1", started),
                    Share("Lesson 2", "tutorial_lesson_2", started), Share("Lesson 3", "tutorial_lesson_3", started),
                    Share("Lesson 4", "tutorial_lesson_4", started), Share("Lesson 5", "tutorial_lesson_5", started),
                    Share("Lesson 6", "tutorial_lesson_6", started), Share("Finished", "tutorial_finish", started),
                },
                RemindersOn = Share("Turned on", "reminder_on"),
                ReminderOpens = Share("Opened from one", "reminder_open"),
                Visits = Visits(events, firstSeen),
                Loads = Loads(sent[true], now),
            };
        }

        private static IReadOnlyList<UsageLoads> Loads(IEnumerable<UsageEventRecord> events, DateTime now)
        {
            var loads = new List<(string Label, double? Seconds)>();
            foreach (IGrouping<string, UsageEventRecord> load in events.GroupBy(e => e.GuestId))
            {
                UsageEventRecord? start = load.FirstOrDefault(e => e.Kind == LoadStart || e.Kind == LoadAgain);
                UsageEventRecord? done = load.FirstOrDefault(e => e.Kind == LoadDone);
                if (start == null || (done == null && now - start.AtUtc < StillLoading))
                    continue;
                loads.Add(((start.Kind == LoadStart ? "First visit" : "Back again") + (start.Device == "phone" ? ", phone" : ", computer"),
                    done == null ? null : (done.AtUtc - start.AtUtc).TotalSeconds));
            }
            return loads.GroupBy(l => l.Label).OrderByDescending(g => g.Key).Select(g =>
            {
                List<double> took = g.Where(l => l.Seconds != null).Select(l => l.Seconds!.Value).Order().ToList();
                return new UsageLoads(g.Key, g.Count(), took.Count, took.Count > 0 ? took[took.Count / 2] : null);
            }).ToList();
        }

        private static IReadOnlyList<UsageVisit> Visits(IReadOnlyList<UsageEventRecord> events, IReadOnlyDictionary<string, DateTime> firstSeen)
        {
            var visits = new List<UsageVisit>();
            foreach (IGrouping<string, UsageEventRecord> guest in events.GroupBy(e => e.GuestId))
            {
                var steps = new List<UsageStep>();
                string? device = null;
                void Close()
                {
                    if (steps.Count > 0)
                        visits.Add(new UsageVisit(guest.Key, steps[0].AtUtc == firstSeen[guest.Key], steps, device));
                    steps = new List<UsageStep>();
                    device = null;
                }
                foreach (UsageEventRecord e in guest.OrderBy(e => e.AtUtc).ThenBy(e => e.Id))
                {
                    if (steps.Count > 0 && e.AtUtc - steps[^1].LastUtc > VisitGap)
                        Close();
                    device ??= e.Device;
                    if (e.Kind == "first_tap" && steps.Count > 0)
                        continue; // the rest of the visit says more
                    if (steps.Count > 0 && steps[^1].Kind == e.Kind)
                        steps[^1] = steps[^1] with { LastUtc = e.AtUtc, Times = steps[^1].Times + 1 };
                    else
                        steps.Add(new UsageStep(e.AtUtc, e.AtUtc, e.Kind, 1));
                }
                Close();
            }
            return visits.OrderByDescending(v => v.Steps[0].AtUtc).ToList();
        }

        private static bool IsLoadKind(string kind) => kind is LoadStart or LoadAgain or LoadDone or LoadFail;

        /// <summary>Events the server writes for accounts: not a sign of someone playing, so left out of player counts.</summary>
        public static bool IsAccountKind(string kind) => kind == AccountNew || kind == SignIn;
    }
}
