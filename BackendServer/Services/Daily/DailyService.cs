using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using SharedLogic;

namespace BackendServer.Services
{
    /// <summary>
    /// The daily puzzle's rules: one board a day for everyone, changing at midnight in <see cref="DailyOptions.TimeZone"/>
    /// and getting harder through the week (<see cref="Difficulty"/>). Players are guests known by a secret id kept on
    /// their device. They may keep improving until the reset; their best is the fewest moves, timed by the server's clock
    /// while the puzzle is on their screen (it pauses when the game says it's hidden or on another screen, and when the
    /// connection drops), and every solution is checked here, so results can't be faked.
    /// </summary>
    public class DailyService
    {
        private static readonly Regex GuestIdPattern = new("^[A-Za-z0-9_-]{16,64}$");
        // Streaks are counted over at most this many days back (a year and a bit).
        private const int StreakWindow = 400;

        private readonly IDailyStore _store;
        private readonly IReadOnlyList<IGuestStore> _others;
        private readonly DailyOptions _options;
        private readonly TimeProvider _time;
        private readonly ILogger<DailyService> _log;
        private readonly TimeZoneInfo _zone;
        private readonly DateOnly _launch;
        private readonly SemaphoreSlim _generating = new(1, 1);
        private readonly IAccountStore? _accounts;
        // Connections whose player's clock is running on today's puzzle, to pause it if the connection drops.
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string GuestId, int Number)> _running = new();

        public DailyService(IDailyStore store, IOptions<DailyOptions> options, TimeProvider time, ILogger<DailyService> log,
            IEnumerable<IGuestStore>? others = null, IAccountStore? accounts = null)
        {
            _store = store;
            _accounts = accounts;
            _others = others?.ToList() ?? new List<IGuestStore>();
            _options = options.Value;
            _time = time;
            _log = log;
            _zone = TimeZoneInfo.FindSystemTimeZoneById(_options.TimeZone);
            _launch = DateOnly.ParseExact(_options.LaunchDate, "yyyy-MM-dd");
        }

        /// <summary>
        /// The day's board length (shortest solution), easy on Monday to hard on Sunday like a newspaper crossword. Each
        /// puzzle gets one of these lengths, picked at random with equal odds (<see cref="PickLength"/>): a search for the
        /// whole range would mostly stop at its lower end. Eased twice (user): 2026-11-04 from Mon 9 ... Sun 16-17, 2026-12-30 from Mon 5 ... Sun 15-16.
        /// </summary>
        public static (int Min, int Max) Difficulty(DayOfWeek day) => DailyRules.Lengths(day);

        /// <summary>One length from <paramref name="min"/>..<paramref name="max"/>, each equally likely.</summary>
        public static int PickLength(int min, int max, Random random) => min + random.Next(max - min + 1);

        private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

        /// <summary>Where the puzzle changes at midnight.</summary>
        public TimeZoneInfo Zone => _zone;

        /// <summary>
        /// How many robots every shortest solution of the day's puzzle must move (user, 2026-11-04): Monday to Wednesday
        /// any, Thursday to Sunday not the target robot alone (2+). Preferred &gt; required tries for more robots for
        /// <see cref="DailyOptions.PreferSeconds"/> first (unused now). Earlier: Mon-Thu 2+, Fri-Sun 3+ (Sunday preferring
        /// all 4 until 2026-11-02: too hard to find, 2 of 222 boards measured).
        /// </summary>
        public static (int Required, int Preferred) Robots(DayOfWeek day) => day switch
        {
            DayOfWeek.Monday or DayOfWeek.Tuesday or DayOfWeek.Wednesday => (1, 1),
            _ => (2, 2),
        };

        /// <summary>The puzzle day at <paramref name="utc"/> (its date where the puzzle changes).</summary>
        public DateOnly DayAt(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, _zone));

        public int NumberOf(DateOnly day) => day.DayNumber - _launch.DayNumber + 1;
        public DateOnly DayOf(int number) => _launch.AddDays(number - 1);
        public int TodaysNumber => NumberOf(DayAt(UtcNow));

        // Midnight at the start of the day after `day`, where the puzzle changes, in UTC.
        private DateTime NextResetUtc(DateOnly day) =>
            TimeZoneInfo.ConvertTimeToUtc(day.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), _zone);

        /// <summary>How long the puzzles of <paramref name="now"/> are still up.</summary>
        public TimeSpan UntilNext(DateTime now) => NextResetUtc(DayAt(now)) - now;

        /// <param name="name">The device's name: a new player's name, else only saved with <paramref name="rename"/>.</param>
        /// <param name="connectionId">The caller's connection: its clock pauses if the connection drops (null = never).</param>
        /// <param name="rename">
        /// The player changed their name on this device since it last heard the stored one. Otherwise the stored name stands
        /// (it may come from another device of the same account) and goes back in <see cref="DailyPuzzleInfo.Name"/>.
        /// </param>
        public async Task<DailyPuzzleInfo> GetDailyAsync(string guestId, string name, string? connectionId = null, bool rename = true)
        {
            guestId = Player(guestId);
            DateTime now = UtcNow;
            DateOnly today = DayAt(now);
            int number = NumberOf(today);
            if (number < 1)
                throw new HubException($"The daily puzzle starts on {_launch:yyyy-MM-dd}.");

            DailyPuzzleRecord puzzle = await EnsurePuzzleAsync(number);
            string storedName = await SettleNameAsync(guestId, name, rename);
            DailyEntryRecord entry = await _store.OpenAsync(number, guestId, storedName, rename: false, now);
            await StartClockAsync(entry, now, connectionId);
            StreakInfo streak = await StreakAsync(guestId, number);
            return new DailyPuzzleInfo
            {
                Number = number,
                Date = today.ToString("yyyy-MM-dd"),
                Board = puzzle.Board,
                ShortestLength = puzzle.Shortest.Length, // one byte per move
                SecondsPlayed = entry.Played(now),
                SecondsUntilNext = (NextResetUtc(today) - now).TotalSeconds,
                BestMoves = entry.BestMoves,
                BestSeconds = entry.BestSeconds,
                BestSolution = entry.BestSolution ?? Array.Empty<byte>(),
                Streak = streak.Current,
                FreezeReady = streak.FreezeReady,
                Frozen = streak.Frozen.ToArray(),
                Name = storedName,
            };
        }

        /// <summary>
        /// The player's stored name; <paramref name="name"/> becomes it for a new player or with <paramref name="rename"/>,
        /// unless it's someone else's (<see cref="NameClaims"/>).
        /// </summary>
        public async Task<string> SettleNameAsync(string guestId, string name, bool rename)
        {
            guestId = Player(guestId);
            string? stored = await _store.GetNameAsync(guestId);
            if (stored == null || rename)
                stored = await NameClaims.ClaimAsync(_store, _accounts, guestId, name, UtcNow);
            await _store.SeenAsync(guestId, UtcNow);
            return CleanName(stored);
        }

        /// <summary>
        /// A rename between puzzles; returns the name they have now (not the new one if it's taken). Someone who never opened
        /// a puzzle isn't stored: their first one brings the name.
        /// </summary>
        public async Task<string> RenameAsync(string guestId, string name)
        {
            guestId = Player(guestId);
            if (await _store.GetNameAsync(guestId) != null)
                return await NameClaims.ClaimAsync(_store, _accounts, guestId, name, UtcNow);
            return await NameClaims.IsTakenAsync(_store, _accounts, guestId, name, UtcNow) ? DefaultName : CleanName(name);
        }

        public Task<int> BlockNameAsync(string name) => NameClaims.BlockAsync(_store, name, UtcNow);
        public Task AllowNameAsync(string key) => _store.AllowNameAsync(key);
        public Task<IReadOnlyList<BlockedNameRecord>> BlockedNamesAsync() => _store.GetBlockedNamesAsync();

        /// <summary>These guests' names as the leaderboards show them.</summary>
        public async Task<IReadOnlyDictionary<string, string>> ListedNamesAsync(IEnumerable<string> guestIds)
        {
            Dictionary<string, string> stored = (await _store.GetPlayersAsync()).ToDictionary(p => p.GuestId, p => p.Name);
            return guestIds.Distinct().ToDictionary(id => id, id => ListedName(Player(id), stored.GetValueOrDefault(Player(id))));
        }

        public async Task<string> ListedNameAsync(string guestId) => ListedName(guestId, await _store.GetNameAsync(guestId));

        /// <summary>
        /// Pauses the player's clock on today's puzzle (the game went out of sight, or to another screen); returns the
        /// seconds played. Nothing for another day's puzzle, or entries timed the old way.
        /// </summary>
        public async Task<double> PauseDailyAsync(string guestId, int number, string? connectionId = null)
        {
            guestId = Player(guestId);
            if (connectionId != null)
                _running.TryRemove(connectionId, out _);
            DateTime now = UtcNow;
            DailyEntryRecord? entry = await _store.GetEntryAsync(number, guestId);
            if (entry == null)
                return 0;
            if (number == NumberOf(DayAt(now)) && entry.PlayedSeconds != null && entry.ClockSinceUtc != null)
            {
                double played = entry.Played(now);
                await _store.SetClockAsync(number, guestId, played, null);
                return played;
            }
            return entry.Played(now);
        }

        /// <summary>Starts the player's clock on today's puzzle again (the game is back in sight); returns the seconds played.</summary>
        public async Task<double> ResumeDailyAsync(string guestId, int number, string? connectionId = null)
        {
            guestId = Player(guestId);
            DateTime now = UtcNow;
            DailyEntryRecord? entry = await _store.GetEntryAsync(number, guestId);
            if (entry == null)
                return 0;
            if (number == NumberOf(DayAt(now)))
                await StartClockAsync(entry, now, connectionId);
            return entry.Played(now);
        }

        /// <summary>The connection dropped: pause the clock it was running.</summary>
        public async Task DisconnectedAsync(string connectionId)
        {
            if (_running.TryRemove(connectionId, out var running))
                await PauseDailyAsync(running.GuestId, running.Number);
        }

        private async Task StartClockAsync(DailyEntryRecord entry, DateTime now, string? connectionId)
        {
            if (entry.PlayedSeconds == null)
                return; // the old way: since opening
            if (connectionId != null)
                _running[connectionId] = (entry.GuestId, entry.Number);
            if (entry.ClockSinceUtc != null)
                return;
            entry.ClockSinceUtc = now;
            await _store.SetClockAsync(entry.Number, entry.GuestId, entry.PlayedSeconds.Value, now);
        }

        public async Task<DailyResult> SubmitAsync(string guestId, int number, byte[] moveData)
        {
            guestId = Player(guestId);
            DateTime now = UtcNow;
            if (number != NumberOf(DayAt(now)))
                throw new HubException("That daily puzzle is over. Load today's puzzle.");
            if (moveData == null || moveData.Length == 0 || moveData.Length > _options.MaxSolutionMoves)
                throw new HubException("That isn't a valid solution.");
            DailyEntryRecord entry = await _store.GetEntryAsync(number, guestId)
                ?? throw new HubException("Open today's puzzle first.");
            DailyPuzzleRecord puzzle = await _store.GetPuzzleAsync(number)
                ?? throw new HubException("Open today's puzzle first.");
            Move[] moves = CheckSolution(puzzle.Board, moveData);

            double seconds = entry.Played(now);
            bool improved = entry.BestMoves == 0 || moves.Length < entry.BestMoves;
            int bestMoves = entry.BestMoves;
            double bestSeconds = entry.BestSeconds;
            byte[] bestSolution = entry.BestSolution ?? Array.Empty<byte>();
            if (improved)
            {
                await _store.SaveBestAsync(number, guestId, moves.Length, seconds, moveData, now);
                bestMoves = moves.Length;
                bestSeconds = seconds;
                bestSolution = moveData;
            }

            (_, int players) = await _store.GetLeaderboardAsync(number, 0);
            return new DailyResult
            {
                Moves = moves.Length,
                Seconds = seconds,
                Improved = improved,
                BestMoves = bestMoves,
                BestSeconds = bestSeconds,
                BestSolution = bestSolution,
                Rank = await _store.GetRankAsync(number, bestMoves, bestSeconds),
                Players = players,
                Streak = (await StreakAsync(guestId, number)).Current,
                ShortestLength = puzzle.Shortest.Length,
            };
        }

        public async Task<DailyLeaderboard> GetLeaderboardAsync(string guestId, int number)
        {
            guestId = Player(guestId);
            if (number < 1 || number > TodaysNumber)
                throw new HubException("There's no such daily puzzle.");
            (IReadOnlyList<DailyRow> top, int players) = await _store.GetLeaderboardAsync(number, _options.LeaderboardSize);
            DailyEntryRecord? mine = await _store.GetEntryAsync(number, guestId);
            return new DailyLeaderboard
            {
                Number = number,
                Top = top.Select(r => new DailyLeaderboardEntry { Name = ListedName(r.GuestId, r.Name), Moves = r.Moves, Seconds = r.Seconds, IsMe = r.GuestId == guestId })
                    .ToArray(),
                MyRank = mine != null && mine.BestMoves > 0 ? await _store.GetRankAsync(number, mine.BestMoves, mine.BestSeconds) : 0,
                Players = players,
            };
        }

        // ---- Past puzzles: played again after their day, never changing its leaderboard or a streak ----

        /// <summary>Every puzzle so far (today's included, which the calendar shows but doesn't open) and the player's results.</summary>
        public async Task<DailyCalendar> GetCalendarAsync(string guestId)
        {
            guestId = Player(guestId);
            int today = TodaysNumber;
            IReadOnlyList<DailySummary> puzzles = await _store.GetSummariesAsync(today);
            Dictionary<int, DailyEntryRecord> entries = (await _store.GetEntriesAsync(guestId)).ToDictionary(e => e.Number);
            Dictionary<int, DailyArchiveRecord> later = (await _store.GetArchiveAsync(guestId)).ToDictionary(e => e.Number);
            return new DailyCalendar
            {
                Today = today,
                Days = puzzles.Select(p =>
                {
                    entries.TryGetValue(p.Number, out DailyEntryRecord? entry);
                    later.TryGetValue(p.Number, out DailyArchiveRecord? play);
                    return new DailyDay
                    {
                        Number = p.Number,
                        Date = p.Date.ToString("yyyy-MM-dd"),
                        ShortestLength = p.ShortestLength,
                        Opened = entry != null,
                        BestMoves = entry?.BestMoves ?? 0,
                        LaterMoves = play?.BestMoves ?? 0,
                        SawSolution = play?.SawSolutionUtc != null,
                    };
                }).ToArray(),
            };
        }

        /// <summary>A puzzle from before today, to play again.</summary>
        public async Task<DailyPastInfo> GetPastAsync(string guestId, int number)
        {
            guestId = Player(guestId);
            DailyPuzzleRecord puzzle = await PastPuzzleAsync(number);
            DailyEntryRecord? entry = await _store.GetEntryAsync(number, guestId);
            DailyArchiveRecord? play = await _store.GetArchiveEntryAsync(number, guestId);
            (_, int players) = await _store.GetLeaderboardAsync(number, 0);
            return new DailyPastInfo
            {
                Number = number,
                Date = puzzle.Date.ToString("yyyy-MM-dd"),
                Board = puzzle.Board,
                ShortestLength = puzzle.Shortest.Length,
                Opened = entry != null,
                BestMoves = entry?.BestMoves ?? 0,
                BestSeconds = entry?.BestSeconds ?? 0,
                BestSolution = entry?.BestSolution ?? Array.Empty<byte>(),
                LaterMoves = play?.BestMoves ?? 0,
                LaterSolution = play?.BestSolution ?? Array.Empty<byte>(),
                SawSolution = play?.SawSolutionUtc != null,
                Players = players,
            };
        }

        /// <summary>A solution to a past puzzle: the player's best later play is kept (fewest moves).</summary>
        public async Task<DailyPastResult> SubmitPastAsync(string guestId, int number, byte[] moveData)
        {
            guestId = Player(guestId);
            DailyPuzzleRecord puzzle = await PastPuzzleAsync(number);
            Move[] moves = CheckSolution(puzzle.Board, moveData);
            DateTime now = UtcNow;
            DailyArchiveRecord play = await _store.GetArchiveEntryAsync(number, guestId)
                ?? new DailyArchiveRecord { Number = number, GuestId = guestId, OpenedUtc = now };
            bool improved = play.BestMoves == 0 || moves.Length < play.BestMoves;
            if (improved)
            {
                play.BestMoves = moves.Length;
                play.BestSolution = moveData;
                play.SolvedUtc = now;
                await _store.SaveArchiveEntryAsync(play);
            }
            return new DailyPastResult
            {
                Moves = moves.Length,
                Improved = improved,
                LaterMoves = play.BestMoves,
                LaterSolution = play.BestSolution ?? Array.Empty<byte>(),
            };
        }

        /// <summary>A past puzzle's shortest solution; the player's calendar marks the day as seen from now on.</summary>
        public async Task<DailySolution> ShowSolutionAsync(string guestId, int number)
        {
            guestId = Player(guestId);
            DailyPuzzleRecord puzzle = await PastPuzzleAsync(number);
            DateTime now = UtcNow;
            DailyArchiveRecord play = await _store.GetArchiveEntryAsync(number, guestId)
                ?? new DailyArchiveRecord { Number = number, GuestId = guestId, OpenedUtc = now };
            if (play.SawSolutionUtc == null)
            {
                play.SawSolutionUtc = now;
                await _store.SaveArchiveEntryAsync(play);
            }
            return new DailySolution { Number = number, Moves = puzzle.Shortest };
        }

        /// <summary>
        /// Every player's longest streak ever (equal ones share a place; among them, those still going first) with the streak
        /// each has going now, and the asking player's.
        /// </summary>
        public async Task<StreakLeaderboard> GetStreakLeaderboardAsync(string guestId)
        {
            guestId = Player(guestId);
            int today = TodaysNumber;
            IReadOnlyList<DailySolve> solves = await _store.GetSolvesAsync(Math.Max(1, today - StreakWindow), today);
            var streaks = solves.GroupBy(s => s.GuestId)
                .Select(g =>
                {
                    StreakInfo streak = StreakOf(g.Select(s => s.Number).ToHashSet(), today);
                    return (GuestId: g.Key, Name: g.First().Name, Days: streak.Longest, Current: streak.Current);
                })
                .OrderByDescending(s => s.Days).ThenByDescending(s => s.Current).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            int RankOf(int days) => 1 + streaks.Count(s => s.Days > days);
            var mine = streaks.FirstOrDefault(s => s.GuestId == guestId);
            return new StreakLeaderboard
            {
                Top = streaks.Take(_options.LeaderboardSize)
                    .Select(s => new StreakEntry { Name = ListedName(s.GuestId, s.Name), Days = s.Days, Current = s.Current, Rank = RankOf(s.Days), IsMe = s.GuestId == guestId })
                    .ToArray(),
                MyBest = mine.Days,
                MyCurrent = mine.Current,
                MyRank = mine.Days > 0 ? RankOf(mine.Days) : 0,
                Players = streaks.Count,
            };
        }

        // Only puzzles whose day is over: today's (and tomorrow's, made ahead) never go out through the archive.
        private async Task<DailyPuzzleRecord> PastPuzzleAsync(int number)
        {
            if (number < 1 || number >= TodaysNumber)
                throw new HubException("That puzzle isn't in the archive.");
            return await _store.GetPuzzleAsync(number) ?? throw new HubException("There's no puzzle for that day.");
        }

        /// <summary>The solution's moves; refuses anything that doesn't solve the board.</summary>
        public Move[] CheckSolution(byte[] board, byte[] moveData)
        {
            if (moveData == null || moveData.Length == 0 || moveData.Length > _options.MaxSolutionMoves)
                throw new HubException("That isn't a valid solution.");
            Move[] moves;
            try
            {
                moves = MoveCodec.Decode(moveData);
            }
            catch (FormatException)
            {
                throw new HubException("That isn't a valid solution.");
            }
            RoundSetup round = BoardCodec.Decode(board);
            if (GameRules.ValidateSolution(round.Grid, round.Robots, round.Target, moves) != SolutionResult.Valid)
                throw new HubException("That isn't a valid solution.");
            return moves;
        }

        /// <summary>
        /// The puzzle for <paramref name="number"/>, generating (and solving) it if nobody has yet. Called ahead of time by
        /// <see cref="DailyPrepareService"/>, so players rarely wait for a board.
        /// </summary>
        public async Task<DailyPuzzleRecord> EnsurePuzzleAsync(int number)
        {
            DailyPuzzleRecord? puzzle = await _store.GetPuzzleAsync(number);
            if (puzzle != null)
                return puzzle;
            await _generating.WaitAsync();
            try
            {
                puzzle = await _store.GetPuzzleAsync(number);
                if (puzzle != null)
                    return puzzle;
                DailyPuzzleRecord made = await Task.Run(() => Generate(number));
                await _store.SavePuzzleAsync(made);
                return await _store.GetPuzzleAsync(number) ?? made;
            }
            finally
            {
                _generating.Release();
            }
        }

        // A board whose shortest solution has the day's length (BoardSearch, like lobby boards); out of time, the
        // longest found that isn't too long. Every board found has a known shortest solution.
        private DailyPuzzleRecord Generate(int number)
        {
            DateOnly day = DayOf(number);
            (int min, int max) = Difficulty(day.DayOfWeek);
            min = _options.MinMoves ?? min;
            max = Math.Max(min, _options.MaxMoves ?? max);
            int seed = _options.Seed.HasValue ? _options.Seed.Value * 10007 + number : Random.Shared.Next();
            var random = new Random(seed);
            int wanted = PickLength(min, max, random);
            // A length override (testing) drops the robots rule unless it's given too: tiny boards rarely need 3 robots.
            (int needRobots, int preferRobots) = _options.MinRobots.HasValue ? (_options.MinRobots.Value, _options.MinRobots.Value)
                : _options.MinMoves.HasValue ? (1, 1) : Robots(day.DayOfWeek);
            var solverLimit = TimeSpan.FromSeconds(_options.SolverTimeLimitSeconds);
            // Sunday's long boards can take a while to find on the server; there's a day to spare.
            var budget = TimeSpan.FromSeconds(wanted >= DailyOptions.LongBoardMoves ? _options.LongSearchSeconds : _options.SearchSeconds);
            var clock = Stopwatch.StartNew();
            BoardSearch search = null;
            if (preferRobots > needRobots)
            {
                // First try for the preferred number of robots for part of the budget.
                var preferred = new BoardSearch(wanted, random, solverLimit, wanted, preferRobots);
                var preferBudget = TimeSpan.FromSeconds(Math.Min(_options.PreferSeconds, budget.TotalSeconds));
                while (!preferred.Step() && clock.Elapsed < preferBudget) { }
                if (preferred.Found)
                    search = preferred;
            }
            if (search == null)
            {
                search = new BoardSearch(wanted, random, solverLimit, wanted, needRobots);
                // Out of time: the longest board found, even if fewer robots can solve it (never no puzzle).
                while (!search.Step(noTimeLimit: clock.Elapsed >= budget && search.Longest == null))
                {
                    if (clock.Elapsed >= budget && search.Longest != null)
                        break;
                }
            }
            int robots = search.Found && search.FoundRobots > 0 ? search.FoundRobots
                : Solver.FewestRobots(search.Longest, search.LongestMoves.Length, solverLimit);
            _log.LogInformation("Daily #{Number} ({Day:yyyy-MM-dd}, {Weekday}): shortest {Moves} moves needing {Robots} robots, wanted {Wanted} of {Min}-{Max} and {Need}+ robots ({Solves} solves, {Ms} ms)",
                number, day, day.DayOfWeek, search.LongestMoves.Length, robots, wanted, min, max, needRobots, search.Solves, clock.ElapsedMilliseconds);
            return new DailyPuzzleRecord
            {
                Number = number,
                Date = day,
                Board = BoardCodec.Encode(search.Longest),
                Shortest = MoveCodec.Encode(search.LongestMoves),
                CreatedUtc = UtcNow,
            };
        }

        private async Task<StreakInfo> StreakAsync(string guestId, int today) =>
            StreakOf(new HashSet<int>(await _store.GetSolvedNumbersAsync(guestId, Math.Max(1, today - StreakWindow), today)), today);

        private StreakInfo StreakOf(HashSet<int> solved, int today) =>
            StreakRules.Count(solved, today, DayOf(today).ToDateTime(TimeOnly.MinValue));

        /// <summary>How a player stands on today's puzzle, without opening it for them (for reminders).</summary>
        public async Task<DailyStanding> GetStandingAsync(string guestId)
        {
            DateTime now = UtcNow;
            DateOnly today = DayAt(now);
            int number = NumberOf(today);
            IReadOnlyList<DailyEntryRecord> entries = await _store.GetEntriesAsync(guestId);
            return new DailyStanding(number, today, NextResetUtc(today) - now, entries.Any(e => e.Number == number && e.BestMoves > 0),
                entries.Count == 0 ? null : entries.Max(e => e.OpenedUtc),
                StreakOf(entries.Where(e => e.BestMoves > 0).Select(e => e.Number).ToHashSet(), number));
        }

        // A valid guest id, as the player it belongs to (a second device's id is its first's: DailyOptions.GuestAliases).
        public string Player(string guestId)
        {
            CheckGuestId(guestId);
            return _options.GuestAliases.TryGetValue(guestId, out string? first) && GuestIdPattern.IsMatch(first) ? first : guestId;
        }

        /// <summary>
        /// Moves each aliased guest's results to the guest it's an alias of (<see cref="DailyOptions.GuestAliases"/>): on
        /// days both played, the better result stays. Run on startup; once merged there's nothing left to move.
        /// </summary>
        public async Task MergeAliasesAsync()
        {
            foreach ((string second, string first) in _options.GuestAliases)
            {
                if (!GuestIdPattern.IsMatch(second) || !GuestIdPattern.IsMatch(first) || second == first)
                {
                    _log.LogWarning("Skipping a guest alias: both ids must be valid and different");
                    continue;
                }
                int moved = await _store.MergeGuestAsync(second, first);
                foreach (IGuestStore other in _others)
                    moved += await other.MergeGuestAsync(second, first);
                if (moved > 0)
                    _log.LogInformation("Merged {Rows} rows of an aliased guest into its first id", moved);
            }
        }

        private static void CheckGuestId(string guestId)
        {
            if (guestId == null || !GuestIdPattern.IsMatch(guestId))
                throw new HubException("Invalid player id.");
        }

        /// <summary>The name given to players who never chose one.</summary>
        public const string DefaultName = "Player";

        /// <summary><see cref="PlayerNames.Clean"/>; empty = <see cref="DefaultName"/>.</summary>
        public static string CleanName(string? name)
        {
            name = PlayerNames.Clean(name);
            return name.Length == 0 ? DefaultName : name;
        }

        /// <summary>The name on a leaderboard. Players without one (or with an offensive one) get a nickname that stays theirs.</summary>
        public static string ListedName(string guestId, string? name)
        {
            name = CleanName(name);
            return name == DefaultName || !NameFilter.IsAllowed(name) ? Nicknames.For(guestId) : name;
        }
    }

    /// <summary>Today's puzzle and one player's place in it.</summary>
    public sealed record DailyStanding(int Number, DateOnly Date, TimeSpan UntilNext, bool Solved, DateTime? LastOpenedUtc, StreakInfo Streak);
}
