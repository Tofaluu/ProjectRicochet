namespace BackendServer.Services
{
    /// <summary>Daily puzzle settings (config section <c>Daily</c>).</summary>
    public class DailyOptions
    {
        /// <summary>Puzzle #1's day ("yyyy-MM-dd", in <see cref="TimeZone"/>); each day after is the next number.</summary>
        public string LaunchDate { get; set; } = "2026-10-17";

        /// <summary>The puzzle changes at midnight here (IANA id).</summary>
        public string TimeZone { get; set; } = "America/Toronto";

        /// <summary>How many players <see cref="SharedLogic.HubMethods.GetDailyLeaderboard"/> lists.</summary>
        public int LeaderboardSize { get; set; } = 50;

        /// <summary>Time to find a board of the day's length; after it, the longest found that isn't too long.</summary>
        public double SearchSeconds { get; set; } = 60;

        /// <summary><see cref="SearchSeconds"/> for boards of <see cref="LongBoardMoves"/>+ moves (Sunday's), which are rare:
        /// they're generated a day ahead in the background, so they can take their time.</summary>
        public double LongSearchSeconds { get; set; } = 1800;

        public const int LongBoardMoves = 15;

        /// <summary>
        /// Time spent looking for a board needing the day's preferred number of robots (Sunday: all 4) before settling for the
        /// required number (<see cref="DailyService.Robots"/>).
        /// </summary>
        public double PreferSeconds { get; set; } = 900;

        /// <summary>Time the solver gets per candidate board (boards it gives up on are skipped).</summary>
        public double SolverTimeLimitSeconds { get; set; } = 5;

        public int MaxSolutionMoves { get; set; } = 64;

        /// <summary>For testing (e.g. a dev server): every puzzle's length range instead of the weekday's.</summary>
        public int? MinMoves { get; set; }
        public int? MaxMoves { get; set; }

        /// <summary>For testing: every mini's length.</summary>
        public int? MiniMoves { get; set; }

        /// <summary>For testing: how many robots every shortest solution must move (else the weekday's; 1 when the length is overridden).</summary>
        public int? MinRobots { get; set; }

        /// <summary>
        /// For testing past puzzles on a fresh dev server (whose memory store has none): also generate this many days
        /// before today. 0 in production, where every day's puzzle was made on time.
        /// </summary>
        public int BackfillDays { get; set; }

        /// <summary>
        /// Guest ids that are another guest (the same person on a second device), until accounts can link them: second id ->
        /// first id. The server's environment only (<c>Daily__GuestAliases__&lt;second&gt;=&lt;first&gt;</c> in db.env: guest
        /// ids are secrets). On startup the second's results move to the first (<see cref="DailyService.MergeAliasesAsync"/>),
        /// and every call with the second id is treated as the first.
        /// </summary>
        public Dictionary<string, string> GuestAliases { get; set; } = new();

        /// <summary>Seeds board generation (for tests); null picks a random seed per puzzle.</summary>
        public int? Seed { get; set; }
    }
}
