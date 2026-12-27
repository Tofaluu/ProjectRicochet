using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using SharedLogic;

namespace BackendServer.Services
{
    /// <summary>
    /// The mini daily: a small board with three robots every day (<see cref="MiniBoard"/>), changing with the daily and
    /// following its rules (fewest moves, a clock that pauses out of sight, solutions checked here), with its own streak and leaderboard.
    /// </summary>
    public class MiniService
    {
        private const int StreakWindow = 400;

        private readonly IMiniStore _store;
        private readonly DailyService _daily;
        private readonly DailyOptions _options;
        private readonly TimeProvider _time;
        private readonly SemaphoreSlim _generating = new(1, 1);
        // Connections whose player's clock is running, to pause it if the connection drops.
        private readonly ConcurrentDictionary<string, (string GuestId, int Number)> _running = new();

        public MiniService(IMiniStore store, DailyService daily, IOptions<DailyOptions> options, TimeProvider time)
        {
            _store = store;
            _daily = daily;
            _options = options.Value;
            _time = time;
        }

        private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

        /// <summary>The robot that isn't on the day's board: each in turn.</summary>
        public static RobotColor SitsOut(int number) => (RobotColor)(number % Robot.Count);

        public async Task<MiniStatus> GetStatusAsync(string guestId)
        {
            guestId = _daily.Player(guestId);
            DateTime now = UtcNow;
            int number = Today(now);
            MiniEntryRecord? entry = await _store.GetEntryAsync(number, guestId);
            MiniPuzzleRecord? puzzle = entry?.BestMoves > 0 ? await _store.GetPuzzleAsync(number) : null;
            return new MiniStatus
            {
                Number = number,
                BestMoves = entry?.BestMoves ?? 0,
                BestSeconds = entry?.BestSeconds ?? 0,
                Perfect = puzzle != null && entry!.BestMoves <= puzzle.Shortest.Length,
                Streak = (await StreakAsync(guestId, number)).Current,
                SecondsUntilNext = _daily.UntilNext(now).TotalSeconds,
            };
        }

        public async Task<DailyPuzzleInfo> GetAsync(string guestId, string? connectionId = null, string name = "", bool rename = false)
        {
            guestId = _daily.Player(guestId);
            DateTime now = UtcNow;
            int number = Today(now);
            MiniPuzzleRecord puzzle = await EnsurePuzzleAsync(number);
            string storedName = await _daily.SettleNameAsync(guestId, name, rename);
            MiniEntryRecord entry = await _store.GetEntryAsync(number, guestId)
                ?? new MiniEntryRecord { Number = number, GuestId = guestId, OpenedUtc = now };
            await StartClockAsync(entry, now, connectionId);
            StreakInfo streak = await StreakAsync(guestId, number);
            return new DailyPuzzleInfo
            {
                Number = number,
                Date = _daily.DayOf(number).ToString("yyyy-MM-dd"),
                Board = puzzle.Board,
                ShortestLength = puzzle.Shortest.Length, // one byte per move
                SecondsPlayed = entry.Played(now),
                SecondsUntilNext = _daily.UntilNext(now).TotalSeconds,
                BestMoves = entry.BestMoves,
                BestSeconds = entry.BestSeconds,
                BestSolution = entry.BestSolution ?? Array.Empty<byte>(),
                Streak = streak.Current,
                FreezeReady = streak.FreezeReady,
                Frozen = streak.Frozen.ToArray(),
                Name = storedName,
            };
        }

        public async Task<DailyLeaderboard> GetLeaderboardAsync(string guestId, int number)
        {
            guestId = _daily.Player(guestId);
            if (number < 1 || number > Today(UtcNow))
                throw new HubException("There's no such mini.");
            (IReadOnlyList<MiniEntryRecord> top, int players) = await _store.GetLeaderboardAsync(number, _options.LeaderboardSize);
            MiniEntryRecord? mine = await _store.GetEntryAsync(number, guestId);
            var entries = new List<DailyLeaderboardEntry>();
            foreach (MiniEntryRecord entry in top)
                entries.Add(new DailyLeaderboardEntry
                {
                    Name = await _daily.ListedNameAsync(entry.GuestId), Moves = entry.BestMoves, Seconds = entry.BestSeconds, IsMe = entry.GuestId == guestId,
                });
            return new DailyLeaderboard
            {
                Number = number,
                Top = entries.ToArray(),
                MyRank = mine?.BestMoves > 0 ? await _store.GetRankAsync(number, mine.BestMoves, mine.BestSeconds) : 0,
                Players = players,
            };
        }

        /// <summary>The mini went out of sight; returns the seconds played.</summary>
        public async Task<double> PauseAsync(string guestId, int number, string? connectionId = null)
        {
            guestId = _daily.Player(guestId);
            if (connectionId != null)
                _running.TryRemove(connectionId, out _);
            MiniEntryRecord? entry = await _store.GetEntryAsync(number, guestId);
            if (entry == null)
                return 0;
            DateTime now = UtcNow;
            double played = entry.Played(now);
            if (entry.ClockSinceUtc != null && number == Today(now))
            {
                entry.PlayedSeconds = played;
                entry.ClockSinceUtc = null;
                await _store.SaveEntryAsync(entry);
            }
            return played;
        }

        /// <summary>The mini is back in sight; returns the seconds played.</summary>
        public async Task<double> ResumeAsync(string guestId, int number, string? connectionId = null)
        {
            guestId = _daily.Player(guestId);
            MiniEntryRecord? entry = await _store.GetEntryAsync(number, guestId);
            if (entry == null)
                return 0;
            DateTime now = UtcNow;
            if (number == Today(now))
                await StartClockAsync(entry, now, connectionId);
            return entry.Played(now);
        }

        public async Task DisconnectedAsync(string connectionId)
        {
            if (_running.TryRemove(connectionId, out var running))
                await PauseAsync(running.GuestId, running.Number);
        }

        public async Task<DailyResult> SubmitAsync(string guestId, int number, byte[] moveData)
        {
            guestId = _daily.Player(guestId);
            DateTime now = UtcNow;
            if (number != Today(now))
                throw new HubException("That mini is over. Load today's.");
            MiniEntryRecord? entry = await _store.GetEntryAsync(number, guestId);
            MiniPuzzleRecord? puzzle = await _store.GetPuzzleAsync(number);
            if (entry == null || puzzle == null)
                throw new HubException("Open today's mini first.");
            Move[] moves = _daily.CheckSolution(puzzle.Board, moveData);

            double seconds = entry.Played(now);
            bool improved = entry.BestMoves == 0 || moves.Length < entry.BestMoves;
            if (improved)
            {
                entry.BestMoves = moves.Length;
                entry.BestSeconds = seconds;
                entry.BestSolution = moveData;
                entry.SolvedUtc = now;
                await _store.SaveEntryAsync(entry);
            }
            return new DailyResult
            {
                Moves = moves.Length,
                Seconds = seconds,
                Improved = improved,
                BestMoves = entry.BestMoves,
                BestSeconds = entry.BestSeconds,
                BestSolution = entry.BestSolution ?? Array.Empty<byte>(),
                Streak = (await StreakAsync(guestId, number)).Current,
                ShortestLength = puzzle.Shortest.Length,
            };
        }

        // ---- Past minis: played again after their day, never changing its leaderboard or a streak ----

        /// <summary>Every mini so far, today's included, and the player's results.</summary>
        public async Task<DailyCalendar> GetCalendarAsync(string guestId)
        {
            guestId = _daily.Player(guestId);
            int today = Today(UtcNow);
            IReadOnlyList<(int Number, int ShortestLength)> puzzles = await _store.GetLengthsAsync(today);
            Dictionary<int, MiniEntryRecord> entries = (await _store.GetEntriesAsync(guestId)).ToDictionary(e => e.Number);
            Dictionary<int, MiniArchiveRecord> later = (await _store.GetArchiveAsync(guestId)).ToDictionary(e => e.Number);
            return new DailyCalendar
            {
                Today = today,
                Days = puzzles.Select(p =>
                {
                    entries.TryGetValue(p.Number, out MiniEntryRecord? entry);
                    later.TryGetValue(p.Number, out MiniArchiveRecord? play);
                    return new DailyDay
                    {
                        Number = p.Number,
                        Date = _daily.DayOf(p.Number).ToString("yyyy-MM-dd"),
                        ShortestLength = p.ShortestLength,
                        Opened = entry != null,
                        BestMoves = entry?.BestMoves ?? 0,
                        LaterMoves = play?.BestMoves ?? 0,
                        SawSolution = play?.SawSolutionUtc != null,
                    };
                }).ToArray(),
            };
        }

        public async Task<DailyPastInfo> GetPastAsync(string guestId, int number)
        {
            guestId = _daily.Player(guestId);
            MiniPuzzleRecord puzzle = await PastPuzzleAsync(number);
            MiniEntryRecord? entry = await _store.GetEntryAsync(number, guestId);
            MiniArchiveRecord? play = await _store.GetArchiveEntryAsync(number, guestId);
            (_, int players) = await _store.GetLeaderboardAsync(number, 0);
            return new DailyPastInfo
            {
                Number = number,
                Date = _daily.DayOf(number).ToString("yyyy-MM-dd"),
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

        public async Task<DailyPastResult> SubmitPastAsync(string guestId, int number, byte[] moveData)
        {
            guestId = _daily.Player(guestId);
            MiniPuzzleRecord puzzle = await PastPuzzleAsync(number);
            Move[] moves = _daily.CheckSolution(puzzle.Board, moveData);
            MiniArchiveRecord play = await ArchiveEntryAsync(number, guestId);
            bool improved = play.BestMoves == 0 || moves.Length < play.BestMoves;
            if (improved)
            {
                play.BestMoves = moves.Length;
                play.BestSolution = moveData;
                play.SolvedUtc = UtcNow;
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

        public async Task<DailySolution> ShowSolutionAsync(string guestId, int number)
        {
            guestId = _daily.Player(guestId);
            MiniPuzzleRecord puzzle = await PastPuzzleAsync(number);
            MiniArchiveRecord play = await ArchiveEntryAsync(number, guestId);
            if (play.SawSolutionUtc == null)
            {
                play.SawSolutionUtc = UtcNow;
                await _store.SaveArchiveEntryAsync(play);
            }
            return new DailySolution { Number = number, Moves = puzzle.Shortest };
        }

        private async Task<MiniArchiveRecord> ArchiveEntryAsync(int number, string guestId) =>
            await _store.GetArchiveEntryAsync(number, guestId)
            ?? new MiniArchiveRecord { Number = number, GuestId = guestId, OpenedUtc = UtcNow };

        // Only days before today: today's and tomorrow's (made ahead of time) never leave through the archive.
        private async Task<MiniPuzzleRecord> PastPuzzleAsync(int number)
        {
            MiniPuzzleRecord? puzzle = number >= 1 && number < Today(UtcNow) ? await _store.GetPuzzleAsync(number) : null;
            return puzzle ?? throw new HubException("There's no such past mini.");
        }

        /// <summary>The day's mini, made if nobody has yet (<see cref="DailyPrepareService"/> makes them ahead of time).</summary>
        public async Task<MiniPuzzleRecord> EnsurePuzzleAsync(int number)
        {
            MiniPuzzleRecord? puzzle = await _store.GetPuzzleAsync(number);
            if (puzzle != null)
                return puzzle;
            await _generating.WaitAsync();
            try
            {
                puzzle = await _store.GetPuzzleAsync(number);
                if (puzzle != null)
                    return puzzle;
                MiniPuzzleRecord made = await Task.Run(() => Generate(number));
                await _store.SavePuzzleAsync(made);
                return await _store.GetPuzzleAsync(number) ?? made;
            }
            finally
            {
                _generating.Release();
            }
        }

        private MiniPuzzleRecord Generate(int number)
        {
            (int min, int max) = DailyRules.MiniLengths(_daily.DayOf(number).DayOfWeek);
            min = _options.MiniMoves ?? min;
            max = _options.MiniMoves ?? max;
            var random = new Random(_options.Seed.HasValue ? _options.Seed.Value * 10009 + number : Random.Shared.Next());
            RoundSetup board = MiniBoard.Find(DailyService.PickLength(min, max, random), random, SitsOut(number), out Move[] shortest);
            return new MiniPuzzleRecord
            {
                Number = number, Board = BoardCodec.Encode(board), Shortest = MoveCodec.Encode(shortest), CreatedUtc = UtcNow,
            };
        }

        private int Today(DateTime now)
        {
            int number = _daily.NumberOf(_daily.DayAt(now));
            return number >= 1 ? number : throw new HubException("The mini hasn't started yet.");
        }

        // A connection plays one board at a time: opening tomorrow's just takes the place of today's.
        private async Task StartClockAsync(MiniEntryRecord entry, DateTime now, string? connectionId)
        {
            if (connectionId != null)
                _running[connectionId] = (entry.GuestId, entry.Number);
            if (entry.ClockSinceUtc != null)
                return;
            entry.ClockSinceUtc = now;
            await _store.SaveEntryAsync(entry);
        }

        private async Task<StreakInfo> StreakAsync(string guestId, int today) => StreakRules.Count(
            new HashSet<int>(await _store.GetSolvedNumbersAsync(guestId, Math.Max(1, today - StreakWindow), today)), today,
            _daily.DayOf(today).ToDateTime(TimeOnly.MinValue));
    }
}
