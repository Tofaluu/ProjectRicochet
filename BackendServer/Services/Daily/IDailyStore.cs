namespace BackendServer.Services
{
    /// <summary>
    /// Where daily puzzles and results live: PostgreSQL in production (<see cref="EfDailyStore"/>), memory when no
    /// database is configured (local runs, tests: <see cref="InMemoryDailyStore"/>). Rules live in <see cref="DailyService"/>.
    /// </summary>
    public interface IDailyStore
    {
        Task<DailyPuzzleRecord?> GetPuzzleAsync(int number);

        /// <summary>Saves a puzzle unless that number already has one (another server got there first).</summary>
        Task SavePuzzleAsync(DailyPuzzleRecord puzzle);

        /// <summary>
        /// Records the player (creating them with <paramref name="name"/>; an existing player's name changes only with
        /// <paramref name="rename"/>) and returns their entry for the puzzle,
        /// creating it with <paramref name="now"/> as the opening time if it's their first look (clock running from then).
        /// </summary>
        Task<DailyEntryRecord> OpenAsync(int number, string guestId, string name, bool rename, DateTime now);

        /// <summary>The player's stored name, or null if they have never played.</summary>
        Task<string?> GetNameAsync(string guestId);

        /// <summary>Sets the player's name, creating the player if they have never played.</summary>
        Task SetNameAsync(string guestId, string name, DateTime now);

        /// <summary>Every player: id, name and when they last played.</summary>
        Task<IReadOnlyList<DailyPlayerRecord>> GetPlayersAsync();

        /// <summary>The names nobody may have, newest first.</summary>
        Task<IReadOnlyList<BlockedNameRecord>> GetBlockedNamesAsync();

        /// <summary>Blocks a name; nothing if it already is.</summary>
        Task BlockNameAsync(BlockedNameRecord name);
        Task AllowNameAsync(string key);

        /// <summary>The player is playing now; nothing if they aren't stored.</summary>
        Task SeenAsync(string guestId, DateTime now);

        /// <summary>Sets the player's clock on the puzzle (see <see cref="DailyEntryRecord.PlayedSeconds"/>); no entry = nothing.</summary>
        Task SetClockAsync(int number, string guestId, double playedSeconds, DateTime? since);

        /// <summary>The player's entry for the puzzle, if they've opened it.</summary>
        Task<DailyEntryRecord?> GetEntryAsync(int number, string guestId);

        /// <summary>Sets the player's best for the puzzle (the caller has checked it's better).</summary>
        Task SaveBestAsync(int number, string guestId, int moves, double seconds, byte[] solution, DateTime now);

        /// <summary>The best <paramref name="count"/> solvers (fewest moves, then fastest) and how many solved it.</summary>
        Task<(IReadOnlyList<DailyRow> Top, int Players)> GetLeaderboardAsync(int number, int count);

        /// <summary>1 + how many solvers did strictly better (fewer moves, or as few in less time).</summary>
        Task<int> GetRankAsync(int number, int moves, double seconds);

        /// <summary>The puzzle numbers in [<paramref name="from"/>, <paramref name="to"/>] the player has solved.</summary>
        Task<IReadOnlyList<int>> GetSolvedNumbersAsync(string guestId, int from, int to);

        /// <summary>Every stored puzzle numbered up to <paramref name="to"/>, oldest first, without boards.</summary>
        Task<IReadOnlyList<DailySummary>> GetSummariesAsync(int to);

        /// <summary>The player's entries (days they opened), any number.</summary>
        Task<IReadOnlyList<DailyEntryRecord>> GetEntriesAsync(string guestId);

        /// <summary>The player's past-puzzle plays, any number.</summary>
        Task<IReadOnlyList<DailyArchiveRecord>> GetArchiveAsync(string guestId);

        Task<DailyArchiveRecord?> GetArchiveEntryAsync(int number, string guestId);

        /// <summary>Adds or replaces the player's past-puzzle play for that number.</summary>
        Task SaveArchiveEntryAsync(DailyArchiveRecord entry);

        /// <summary>Every player's solved days (on the day) in [<paramref name="from"/>, <paramref name="to"/>], with their names.</summary>
        Task<IReadOnlyList<DailySolve>> GetSolvesAsync(int from, int to);

        /// <summary>
        /// Everyone's result on the day for the puzzles in [<paramref name="from"/>, <paramref name="to"/>]: the time to their
        /// best solution, or the time played so far without one.
        /// </summary>
        Task<IReadOnlyList<PuzzleResult>> GetResultsAsync(int from, int to);

        /// <summary>
        /// Moves guest <paramref name="from"/>'s entries and past plays to <paramref name="into"/> (on numbers both have,
        /// the better one stays: <see cref="DailyMerge"/>) and removes <paramref name="from"/>. Returns the rows moved or
        /// merged (0 = nothing left of <paramref name="from"/>).
        /// </summary>
        Task<int> MergeGuestAsync(string from, string into);

        /// <summary>Removes everything stored under this guest id: entries, past plays and the player (an account deletion).</summary>
        Task DeleteGuestAsync(string guestId);
    }
}
