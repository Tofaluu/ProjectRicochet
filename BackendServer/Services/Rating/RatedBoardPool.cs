using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Options;
using SharedLogic;

namespace BackendServer.Services
{
    /// <summary>
    /// Keeps the pool of rated boards filled, one board at a time in the background: a set number of every length, and more
    /// around the rating of a player who is running out.
    /// </summary>
    public sealed class RatedBoardPool : BackgroundService
    {
        public const int MinLength = 2, MaxLength = 17, MaxQuickLength = 11;
        private const int LongLength = 14, LongestLength = 17, BoardsPerRequest = 10;

        private readonly IRatingStore _store;
        private readonly RatingOptions _options;
        private readonly TimeProvider _time;
        private readonly ILogger<RatedBoardPool> _log;
        private readonly ConcurrentDictionary<int, int> _wanted = new(); // length -> extra boards asked for
        // Searches that ran out of time and stored a shorter board: counted, so a rare length can't be tried for ever.
        private readonly ConcurrentDictionary<int, int> _missed = new();
        private readonly SemaphoreSlim _wake = new(0, 1);

        public RatedBoardPool(IRatingStore store, IOptions<RatingOptions> options, TimeProvider time, ILogger<RatedBoardPool> log)
        {
            _store = store;
            _options = options.Value;
            _time = time;
            _log = log;
        }

        /// <summary>The length whose new boards start closest to the rating.</summary>
        public static int LengthFor(double rating, bool quick = false) => Enumerable.Range(MinLength, (quick ? MaxQuickLength : MaxLength) - MinLength + 1)
            .MinBy(length => Math.Abs(RatingRules.Estimate(length, 1).Value - rating));

        /// <summary>Asks for more boards near this rating.</summary>
        public void Request(double rating)
        {
            _wanted[LengthFor(rating)] = BoardsPerRequest;
            if (_wake.CurrentCount == 0)
            {
                try { _wake.Release(); }
                catch (SemaphoreFullException) { } // already awake
            }
        }

        /// <summary>The next length to make (null = the pool is full).</summary>
        public int? Next(IReadOnlyDictionary<int, int> counts)
        {
            int? wanted = _wanted.Where(w => w.Value > 0).Select(w => (int?)w.Key).FirstOrDefault();
            double Filled(int length) => (counts.GetValueOrDefault(length) + _missed.GetValueOrDefault(length))
                / (double)Math.Max(1, length >= LongestLength ? _options.LongestBoards : length >= LongLength ? _options.LongBoardsPerLength : _options.BoardsPerLength);
            // The emptiest first, so every level has something to play from the start.
            int emptiest = Enumerable.Range(MinLength, MaxLength - MinLength + 1).MinBy(Filled);
            return wanted ?? (Filled(emptiest) < 1 ? emptiest : null);
        }

        protected override async Task ExecuteAsync(CancellationToken stopping)
        {
            while (!stopping.IsCancellationRequested)
            {
                TimeSpan pause = TimeSpan.FromSeconds(_options.PauseSeconds);
                try
                {
                    if (Next(await _store.CountByLengthAsync()) is int length)
                    {
                        long started = _time.GetTimestamp();
                        if ((await MakeAsync(length, stopping)).Length != length)
                            _missed.AddOrUpdate(length, 1, (_, missed) => missed + 1);
                        // As long a rest as the search took: the rarest lengths keep a core busy for minutes.
                        TimeSpan took = _time.GetElapsedTime(started);
                        if (took > pause)
                            pause = took;
                        _wanted.AddOrUpdate(length, 0, (_, left) => Math.Max(0, left - 1));
                    }
                    else
                    {
                        await _wake.WaitAsync(stopping);
                    }
                }
                catch (OperationCanceledException) when (stopping.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception e)
                {
                    _log.LogWarning(e, "Making a rated board failed");
                    pause = TimeSpan.FromMinutes(1);
                }
                await Task.Delay(pause, _time, stopping);
            }
        }

        /// <summary>Finds and stores a board of that length (the longest found when time runs out).</summary>
        public async Task<RatedBoardRecord> MakeAsync(int length, CancellationToken stopping = default)
        {
            RatedBoardRecord board = await Task.Run(() => Find(length, stopping), stopping);
            board.Id = await _store.AddBoardAsync(board);
            return board;
        }

        private RatedBoardRecord Find(int length, CancellationToken stopping)
        {
            var limit = TimeSpan.FromSeconds(_options.SolverTimeLimitSeconds);
            var search = new BoardSearch(length, _options.Seed.HasValue ? new Random(_options.Seed.Value * 31 + Interlocked.Increment(ref _made)) : new Random(), limit, length);
            var clock = Stopwatch.StartNew();
            while (!search.Step() && (search.Longest == null || clock.Elapsed.TotalSeconds < _options.SearchSeconds))
                stopping.ThrowIfCancellationRequested();
            int moves = search.LongestMoves.Length, robots = Solver.FewestRobots(search.Longest, moves, limit);
            int ways = Solver.CountShortest(search.Longest, moves);
            Rating start = RatingRules.Estimate(moves, robots, ways);
            return new RatedBoardRecord
            {
                Board = BoardCodec.Encode(search.Longest), Shortest = MoveCodec.Encode(search.LongestMoves), Length = moves, Robots = robots, Ways = ways,
                Rating = start.Value, Deviation = start.Deviation, CreatedUtc = _time.GetUtcNow().UtcDateTime,
            };
        }

        private int _made;
    }
}
