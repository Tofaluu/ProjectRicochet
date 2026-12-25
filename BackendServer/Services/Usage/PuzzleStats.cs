using SharedLogic;

namespace BackendServer.Services
{
    /// <summary>
    /// One player's result on one puzzle. <c>Group</c> = the rank held (the rating it starts at) for a rated board, the
    /// puzzle's number for a daily. <c>Moves</c> is 0 for giving up, or a daily opened and not solved.
    /// </summary>
    public sealed record PuzzleResult(string GuestId, int Group, int Moves, int Shortest, double Seconds);

    /// <summary>A line of the stats page's Puzzles section. The times are medians, null with nobody to take them from.</summary>
    public sealed record PuzzleRow(string Label, int Players, int Shortest, int OneOver, int TwoOver, int Long, int Unsolved,
        double? SolveSeconds, double? UnsolvedSeconds)
    {
        public int Results => Shortest + OneOver + TwoOver + Long + Unsolved;

        public static PuzzleRow From(string label, IReadOnlyCollection<PuzzleResult> results)
        {
            int Count(RatedOutcome outcome) => results.Count(r => RatingRules.Outcome(r.Moves, r.Shortest) == outcome);
            return new PuzzleRow(label, results.Select(r => r.GuestId).Distinct().Count(), Count(RatedOutcome.Shortest),
                Count(RatedOutcome.OneOver), Count(RatedOutcome.TwoOver), Count(RatedOutcome.Long), Count(RatedOutcome.GaveUp),
                Median(results.Where(r => r.Moves > 0)), Median(results.Where(r => r.Moves == 0)));
        }

        // Not the mean: one board left open for an hour would drown the rest.
        private static double? Median(IEnumerable<PuzzleResult> results)
        {
            List<double> seconds = results.Select(r => r.Seconds).OrderBy(s => s).ToList();
            return seconds.Count == 0 ? null : (seconds[(seconds.Count - 1) / 2] + seconds[seconds.Count / 2]) / 2;
        }
    }

    /// <summary>Rated boards by the rank held when playing them (all time), and the last days' daily puzzles, newest first.</summary>
    public sealed record PuzzleSummary(IReadOnlyList<PuzzleRow> Ranks, IReadOnlyList<PuzzleRow> Dailies);

    /// <summary>How puzzles go for players, from the results already stored. Anyone who ever played on an internal device is left out.</summary>
    public class PuzzleStats
    {
        private readonly IRatingStore _ratings;
        private readonly IDailyStore _dailies;
        private readonly IUsageStore _usage;
        private readonly DailyService _daily;

        public PuzzleStats(IRatingStore ratings, IDailyStore dailies, IUsageStore usage, DailyService daily)
        {
            _ratings = ratings;
            _dailies = dailies;
            _usage = usage;
            _daily = daily;
        }

        public async Task<PuzzleSummary> SummaryAsync(int days)
        {
            HashSet<string> mine = (await _usage.GetInternalGuestsAsync()).Select(_daily.Player).ToHashSet();
            ILookup<int, PuzzleResult> rated = (await _ratings.GetResultsAsync()).Where(r => !mine.Contains(r.GuestId))
                .ToLookup(r => RatingRules.LevelOf(r.Group).Index);
            int today = _daily.TodaysNumber;
            ILookup<int, PuzzleResult> solved = (await _dailies.GetResultsAsync(today - days + 1, today)).Where(r => !mine.Contains(r.GuestId))
                .ToLookup(r => r.Group);
            return new PuzzleSummary(
                Enumerable.Range(0, RatingRules.LevelCount).Where(rated.Contains)
                    .Select(i => PuzzleRow.From(RatingRules.Level(i).Name, rated[i].ToList())).ToList(),
                solved.OrderByDescending(g => g.Key).Select(g => PuzzleRow.From(DailyLabel(g.Key, g.First().Shortest, today), g.ToList())).ToList());
        }

        // Today's length is left out: whoever reads the page may not have solved it yet.
        private static string DailyLabel(int number, int shortest, int today) =>
            $"No. {number}" + (number == today ? " (today)" : $" ({shortest} moves)");
    }
}
