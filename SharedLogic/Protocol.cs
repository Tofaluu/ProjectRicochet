namespace SharedLogic
{
    /// <summary>
    /// SignalR method names and message types shared by the server hub and the Unity client,
    /// so both sides always agree on the wire contract.
    /// </summary>
    /// <remarks>
    /// Boards travel as <see cref="BoardCodec"/> bytes and solutions as <see cref="MoveCodec"/>
    /// bytes (base64 in JSON), never as <see cref="Move"/> structs: System.Text.Json ignores
    /// fields by default, so a <see cref="Move"/> would arrive as all-default values.
    /// </remarks>
    public static class HubMethods
    {
        public const string HubPath = "/gamehub";

        /// <summary>
        /// Bump whenever the wire contract changes (method names, arguments, DTOs, codecs). The server
        /// refuses joins from any other version with a clear "update your game" message.
        /// </summary>
        public const int ProtocolVersion = 27;

        // Client -> server

        /// <summary>
        /// (string playerName, string lobbyCode, int protocolVersion, string playerId) returns string: the
        /// name as shown in the lobby, made unique (e.g. "Sam 2"). Clients use it to find themselves in
        /// <see cref="LobbyState"/>. Fails if protocolVersion != <see cref="ProtocolVersion"/>.
        /// playerId is a random id the client keeps for its whole run: joining again with it (e.g. after
        /// an automatic reconnect) takes back the player's seat and score. A dropped player's seat is
        /// kept for a while; joining with the same name also reclaims it (e.g. after restarting the game).
        /// </summary>
        public const string JoinLobby = "JoinLobby";

        /// <summary>() Leave the current lobby; same as disconnecting, but the connection stays open.</summary>
        public const string LeaveLobby = "LeaveLobby";

        /// <summary>
        /// (string playerName) Host only: takes a player out of the lobby (they get <see cref="Removed"/>) and keeps them
        /// from joining it again. Protocol 26.
        /// </summary>
        public const string RemovePlayer = "RemovePlayer";

        /// <summary>
        /// () Host only, when no match is running: resets scores and starts a match with the lobby's
        /// <see cref="MatchSettings"/>. Also "Play again" after a match.
        /// </summary>
        public const string StartMatch = "StartMatch";

        /// <summary>(MatchSettings settings) Host only, between matches. Out-of-range values are clamped.</summary>
        public const string UpdateSettings = "UpdateSettings";

        /// <summary>
        /// (int roundNumber, byte[] moves). An attempt at the lead: accepted only if shorter than the current
        /// best. Either way a valid solution is kept as the player's own best for the match history.
        /// </summary>
        public const string SubmitSolution = "SubmitSolution";

        /// <summary>
        /// (int roundNumber, byte[] moves). A valid solution that doesn't beat the current best, kept only as
        /// the player's own best for the match history (<see cref="RoundRecord.Solutions"/>); no reply.
        /// </summary>
        public const string RecordSolution = "RecordSolution";

        /// <summary>
        /// (int roundNumber, bool done). Vote to end the round early; toggleable. The current leader
        /// can't vote and isn't waited on. When every other player is done the round ends now:
        /// skipped (no winner, no point) if nobody has solved it, otherwise as if the timer ran out.
        /// Re-checked whenever the lead changes, so taking the lead can end the round immediately.
        /// After the round ends the same vote means "skip the replay": once everyone except the winner
        /// has voted, the next board comes straight away.
        /// </summary>
        public const string SetDone = "SetDone";

        // Daily puzzle (no lobby needed). One board a day for everyone, resetting at midnight Eastern. guestId is a
        // random secret the client keeps on the device (16-64 letters, digits, '-' or '_'): it carries the player's
        // results and streak without an account. Errors (bad id, invalid solution, a day that's over) are HubExceptions.

        /// <summary>
        /// (string guestId, string name, bool nameChanged, int protocolVersion) returns <see cref="DailyPuzzleInfo"/>: today's
        /// puzzle and how the player stands on it. Starts (or restarts) the player's clock. Protocol 18: the server owns the
        /// name - name is saved for a new player or with nameChanged (renamed on this device since it last heard the stored
        /// one); <see cref="DailyPuzzleInfo.Name"/> is the stored name, which the device adopts. Fails if protocolVersion !=
        /// <see cref="ProtocolVersion"/>.
        /// </summary>
        public const string GetDaily = "GetDaily";

        /// <summary>
        /// (string guestId, int number) returns double: the seconds played. Protocol 16: the clock only runs while today's
        /// puzzle is on the player's screen - the game pauses it when the tab is hidden or the player leaves the daily
        /// screen, and resumes it when they're back (no button); a dropped connection pauses it too.
        /// </summary>
        public const string PauseDaily = "PauseDaily";

        /// <summary>(string guestId, int number) returns double: the seconds played. Starts the clock again (see <see cref="PauseDaily"/>).</summary>
        public const string ResumeDaily = "ResumeDaily";

        /// <summary>
        /// (string guestId, int number, byte[] moves) returns <see cref="DailyResult"/>. A solution to today's puzzle
        /// (number = <see cref="DailyPuzzleInfo.Number"/>). Players may keep improving until the reset; their best is
        /// the fewest moves, timed by the player's clock (a later solution of the same length doesn't replace it).
        /// </summary>
        public const string SubmitDaily = "SubmitDaily";

        /// <summary>(string guestId, int number) returns <see cref="DailyLeaderboard"/>: the top players and the caller's rank.</summary>
        public const string GetDailyLeaderboard = "GetDailyLeaderboard";

        // Past puzzles (protocol 14). Any puzzle before today can be played again; those plays are kept apart from the
        // day's own results, so they never change its leaderboard or anyone's streak. Today's puzzle and its solution are
        // never sent through these.

        /// <summary>(string guestId) returns <see cref="DailyCalendar"/>: every puzzle so far and how the player did on it.</summary>
        public const string GetDailyCalendar = "GetDailyCalendar";

        /// <summary>(string guestId, int number) returns <see cref="DailyPastInfo"/>: a past puzzle (before today) to play again.</summary>
        public const string GetPastDaily = "GetPastDaily";

        /// <summary>
        /// (string guestId, int number, byte[] moves) returns <see cref="DailyPastResult"/>: a solution to a past puzzle,
        /// recorded as played later (the player's best later play is kept).
        /// </summary>
        public const string SubmitPastDaily = "SubmitPastDaily";

        /// <summary>
        /// (string guestId, int number) returns <see cref="DailySolution"/>: a past puzzle's shortest solution. The player's
        /// calendar marks the day as seen from then on.
        /// </summary>
        public const string ShowDailySolution = "ShowDailySolution";

        /// <summary>(string guestId) returns <see cref="StreakLeaderboard"/>: the longest streaks ever, marking those still going.</summary>
        public const string GetStreakLeaderboard = "GetStreakLeaderboard";

        // The mini daily (protocol 22): a small board a day with its own clock, streak and leaderboard. It shares the
        // daily's day numbers.

        /// <summary>(string guestId, int protocolVersion) returns <see cref="MiniStatus"/>; doesn't start the clock.</summary>
        public const string GetMiniStatus = "GetMiniStatus";

        /// <summary>
        /// (string guestId, string name, bool nameChanged, int protocolVersion) returns <see cref="DailyPuzzleInfo"/>: today's
        /// mini. Starts its clock; the name works as in <see cref="GetDaily"/>.
        /// </summary>
        public const string GetMini = "GetMini";

        /// <summary>(string guestId, int number) returns the seconds played (double): the mini went out of sight.</summary>
        public const string PauseMini = "PauseMini";

        /// <summary>(string guestId, int number) returns the seconds played (double): the mini is back in sight.</summary>
        public const string ResumeMini = "ResumeMini";

        /// <summary>(string guestId, int number, byte[] moves) returns <see cref="DailyResult"/> (without a rank).</summary>
        public const string SubmitMini = "SubmitMini";

        /// <summary>(string guestId, int number) returns <see cref="DailyLeaderboard"/>: a day's mini.</summary>
        public const string GetMiniLeaderboard = "GetMiniLeaderboard";

        // Past minis (protocol 25), like the past dailies: same arguments and answers, kept apart from the day's results.

        /// <summary>(string guestId) returns <see cref="DailyCalendar"/>.</summary>
        public const string GetMiniCalendar = "GetMiniCalendar";

        /// <summary>(string guestId, int number) returns <see cref="DailyPastInfo"/>.</summary>
        public const string GetPastMini = "GetPastMini";

        /// <summary>(string guestId, int number, byte[] moves) returns <see cref="DailyPastResult"/>.</summary>
        public const string SubmitPastMini = "SubmitPastMini";

        /// <summary>(string guestId, int number) returns <see cref="DailySolution"/>.</summary>
        public const string ShowMiniSolution = "ShowMiniSolution";

        // Rated boards (protocol 20): the player and the board each have a rating; every board is dealt once per player.

        /// <summary>(string guestId, int protocolVersion) returns <see cref="RatingStatus"/>.</summary>
        public const string GetRating = "GetRating";

        /// <summary>
        /// (string guestId, string name, bool nameChanged, int protocolVersion) returns <see cref="RatedBoard"/>: the board
        /// the player hasn't finished yet, else a new one around their rating. Starts its clock. The name works as in
        /// <see cref="GetDaily"/>.
        /// </summary>
        public const string GetRatedBoard = "GetRatedBoard";

        /// <summary>
        /// (string guestId, long boardId, byte[] moves) returns <see cref="RatedResult"/>: the player's first solution, or no
        /// moves to give up. Sending it again returns the same result.
        /// </summary>
        public const string FinishRatedBoard = "FinishRatedBoard";

        /// <summary>(string guestId, string name) returns the name they have now: a rename the leaderboards show at once, or the old name (or "Player") if someone else has it.</summary>
        public const string Rename = "Rename";

        /// <summary>(string guestId, long boardId) returns the seconds played (double): the board went out of sight.</summary>
        public const string PauseRated = "PauseRated";

        /// <summary>(string guestId, long boardId) returns the seconds played (double): the board is back in sight.</summary>
        public const string ResumeRated = "ResumeRated";

        /// <summary>(string guestId) returns <see cref="RatingLeaderboard"/>.</summary>
        public const string GetRatingLeaderboard = "GetRatingLeaderboard";

        /// <summary>
        /// (string guestId, int rankFrom) returns <see cref="RankBoard"/>: the board that first took the player to that rank
        /// (as in <see cref="RatingStatus.RankFrom"/>). Protocol 24.
        /// </summary>
        public const string GetRankBoard = "GetRankBoard";

        // The daily reminder (protocol 20): one message a day, only if the day's puzzle isn't solved yet.

        /// <summary>(string guestId) returns <see cref="ReminderInfo"/>.</summary>
        public const string GetReminder = "GetReminder";

        /// <summary>(string guestId, ReminderChange change) returns <see cref="ReminderInfo"/>.</summary>
        public const string SetReminder = "SetReminder";

        // Accounts (protocol 17, optional): an account is a "home" guest id that every signed-in device plays as. Signing in
        // hands the device that id (the device's own progress is merged into it, or becomes it on a first sign-in); signing
        // out is the client starting a fresh guest id.

        /// <summary>
        /// (string guestId, string googleIdToken, string name, bool nameChanged, int protocolVersion) returns
        /// <see cref="AccountInfo"/>: signs in with a Google ID token (Google Identity Services); the client then uses
        /// <see cref="AccountInfo.GuestId"/> as its guest id and <see cref="AccountInfo.Name"/> as its name.
        /// </summary>
        public const string SignInWithGoogle = "SignInWithGoogle";
        public const string BeginPassword = "BeginPassword";
        public const string FinishPassword = "FinishPassword";

        /// <summary>(string guestId) returns <see cref="AccountInfo"/>, or null when the id isn't an account's (plain guest, or deleted).</summary>
        public const string GetAccount = "GetAccount";

        /// <summary>(string guestId): deletes the account whose home this id is and everything stored under it.</summary>
        public const string DeleteAccount = "DeleteAccount";

        // Server -> client

        /// <summary>
        /// (LobbyState state). Sent to the whole lobby whenever players, scores, the host, the settings
        /// or the match phase change.
        /// </summary>
        public const string LobbyState = "LobbyState";

        /// <summary>
        /// (double seconds). The next board (the match's first, or the one after a round's replays) is
        /// dealt in this many seconds. Also sent to players who join during the countdown.
        /// </summary>
        public const string RoundCountdown = "RoundCountdown";

        /// <summary>(int roundNumber, byte[] board)</summary>
        public const string RoundStarted = "RoundStarted";

        /// <summary>
        /// (int roundNumber, double secondsRemaining). Sent when the first valid solution starts the
        /// countdown and whenever a better solution extends it. Replaces the round's time limit.
        /// </summary>
        public const string TimerUpdated = "TimerUpdated";

        /// <summary>
        /// (int roundNumber, double secondsRemaining). The round's time limit
        /// (<see cref="MatchSettings.RoundLimitSeconds"/>), sent after <see cref="RoundStarted"/> while
        /// nobody has solved the board. If it runs out first, the board ends unsolved (no point). The
        /// first solution switches to the normal timer (<see cref="TimerUpdated"/>) instead.
        /// </summary>
        public const string RoundTimeLimit = "RoundTimeLimit";

        /// <summary>
        /// (int roundNumber, string playerName, int moveCount, byte[] moves). moves is empty unless the lobby's
        /// <see cref="MatchSettings.ShowBestSolution"/> is on.
        /// </summary>
        public const string NewBestSolution = "NewBestSolution";

        /// <summary>(string lobbyCode) Sent only to a player the host removed from the lobby: they're out.</summary>
        public const string Removed = "Removed";

        /// <summary>(string reason). Sent only to the player whose submission was rejected.</summary>
        public const string SolutionRejected = "SolutionRejected";

        /// <summary>
        /// (RoundResult result). The round ended: timer ran out, everyone else was done, or someone
        /// matched the shortest possible solution. The next round's countdown starts after the replays
        /// (or sooner if everyone but the winner votes to skip).
        /// </summary>
        public const string RoundEnded = "RoundEnded";

        /// <summary>
        /// (RoundRecord[] rounds). The current (or just finished) match's boards so far, sent to a player who
        /// joins or rejoins mid-match or on the results; later boards arrive with each <see cref="RoundEnded"/>.
        /// </summary>
        public const string MatchHistory = "MatchHistory";
    }

    /// <summary>One player's best solution for a board (<see cref="MoveCodec"/> bytes).</summary>
    public class PlayerSolution
    {
        public string Name { get; set; }
        public byte[] Moves { get; set; }
    }

    /// <summary>A finished board of the match, for the match history: the board and everyone's solutions.</summary>
    public class RoundRecord
    {
        /// <summary>1-based within the match.</summary>
        public int MatchRound { get; set; }

        /// <summary><see cref="BoardCodec"/> bytes.</summary>
        public byte[] Board { get; set; }

        /// <summary>Who took the point; null if nobody solved it.</summary>
        public string WinnerName { get; set; }

        /// <summary>Each player's best solution, shortest first (equal lengths: whoever found it first).</summary>
        public PlayerSolution[] Solutions { get; set; }

        /// <summary><see cref="MoveCodec"/> bytes of a shortest solution; empty if the solver gave up on this board.</summary>
        public byte[] ShortestMoves { get; set; }
    }

    /// <summary>
    /// How a round ended, and what to replay (<see cref="Replays"/>): the winner's solution, or the shortest if nobody
    /// solved it, each from the round's start.
    /// </summary>
    public class RoundResult
    {
        public int RoundNumber { get; set; }

        /// <summary>The best solver (they only score if still in the lobby); null if nobody solved it.</summary>
        public string WinnerName { get; set; }

        /// <summary><see cref="MoveCodec"/> bytes; empty if nobody solved it.</summary>
        public byte[] WinnerMoves { get; set; }

        /// <summary><see cref="MoveCodec"/> bytes of a shortest solution; empty if the solver gave up on this board.</summary>
        public byte[] ShortestMoves { get; set; }

        /// <summary>The match's setting: what clients replay.</summary>
        public MatchReplays Replays { get; set; }

        public double ReplayStepSeconds { get; set; }
        public double ShortestReplayStepSeconds { get; set; }

        /// <summary>Pause on the starting position before each replay.</summary>
        public double ReplayPauseSeconds { get; set; }

        /// <summary>
        /// Pause before the replays when the round ended the moment a solution came in (the shortest possible, or
        /// the last player still in), so the solver's robot finishes its slide and burst first; 0 otherwise.
        /// </summary>
        public double SolvedPauseSeconds { get; set; }

        /// <summary>Nobody solved the board before the round's time limit ran out.</summary>
        public bool OutOfTime { get; set; }

        /// <summary>
        /// Set when this round's point won the match. The lobby switches to
        /// <see cref="MatchPhase.Finished"/> once the replays are over.
        /// </summary>
        public string MatchWinnerName { get; set; }

        /// <summary>This board for the match history, with everyone's solutions.</summary>
        public RoundRecord Record { get; set; }
    }

    public enum GameMode
    {
        /// <summary>Shortest solution when the timer runs out wins the round.</summary>
        Classic = 0,
    }

    public enum MatchPhase
    {
        /// <summary>Lobby just created: waiting for the host to start the first match.</summary>
        Waiting = 0,
        /// <summary>Rounds are being played.</summary>
        Playing = 1,
        /// <summary>Someone reached the points target; results until the host starts again.</summary>
        Finished = 2,
    }

    /// <summary>What everyone watches after each board.</summary>
    public enum MatchReplays
    {
        /// <summary>The winner's solution; the shortest if nobody solved the board.</summary>
        Winner = 0,
        /// <summary>The winner's solution, then the shortest if it's shorter.</summary>
        WinnerAndShortest = 1,
        Off = 2,
    }

    /// <summary>Chosen by the host between matches.</summary>
    public class MatchSettings
    {
        public const int MinPointsToWin = 1, MaxPointsToWin = 50;
        public const int MinTimerSeconds = 10, MaxTimerSeconds = 600;
        public const int MinRoundLimitSeconds = 60, MaxRoundLimitSeconds = 3600;
        // The range for both ends of the board length (MinMoves..MaxMoves). Boards of 16+ moves are too rare to
        // find while players wait (about 1 in 2400 random boards).
        public const int MinMinMoves = 2, MaxMinMoves = 15, DefaultMinMoves = 3, DefaultMaxMoves = MaxMinMoves;
        public const int DefaultRoundLimitSeconds = 300, MiniRoundLimitSeconds = 120;

        public GameMode Mode { get; set; }
        public int PointsToWin { get; set; }

        /// <summary>Timer started by the first valid solution of a round.</summary>
        public int FirstTimerSeconds { get; set; }

        /// <summary>Each better solution tops the timer up to at least this much.</summary>
        public int ExtensionSeconds { get; set; }

        /// <summary>
        /// Time to find a first solution before the board ends unsolved; 0 = no limit. Once someone
        /// solves it the normal timer takes over, so a late solution still gets its full countdown.
        /// </summary>
        public int RoundLimitSeconds { get; set; }

        /// <summary>
        /// When someone takes the lead, everyone gets the moves too (<see cref="HubMethods.NewBestSolution"/>)
        /// and can watch them on their own board. Only shorter solutions count, so copying gains nothing.
        /// </summary>
        public bool ShowBestSolution { get; set; }

        public MatchReplays Replays { get; set; }

        /// <summary>
        /// Boards are dealt with a shortest solution of <see cref="MinMoves"/> to <see cref="MaxMoves"/> moves. If
        /// the server can't find one in time it deals the longest it found that isn't past the maximum.
        /// </summary>
        public int MinMoves { get; set; }

        /// <summary>See <see cref="MinMoves"/>; 0 (unset) = <see cref="DefaultMaxMoves"/>; never below the minimum.</summary>
        public int MaxMoves { get; set; }

        /// <summary>8x8 boards with three robots (<see cref="MiniBoard"/>), up to <see cref="MiniBoard.MaxMoves"/> moves.</summary>
        public bool Mini { get; set; }

        /// <summary>Switches the kind of board, with the lengths that suit it, and the time limit unless the host picked their own.</summary>
        public void UseMini(bool mini)
        {
            if (Mini == mini)
                return;
            if (RoundLimitSeconds == (Mini ? MiniRoundLimitSeconds : DefaultRoundLimitSeconds))
                RoundLimitSeconds = mini ? MiniRoundLimitSeconds : DefaultRoundLimitSeconds;
            Mini = mini;
            MinMoves = DefaultMinMoves;
            MaxMoves = mini ? MiniBoard.DefaultMaxMoves : DefaultMaxMoves;
        }

        /// <param name="maxMinMoves">The highest board length allowed (a dev server can allow longer boards); defaults to <see cref="MaxMinMoves"/>.</param>
        public MatchSettings Clamped(int maxMinMoves = MaxMinMoves)
        {
            if (Mini)
                maxMinMoves = Clamp(maxMinMoves, MinMinMoves, MiniBoard.MaxMoves);
            return new MatchSettings
            {
                Mini = Mini,
                Mode = GameMode.Classic, // the only mode so far
                PointsToWin = Clamp(PointsToWin, MinPointsToWin, MaxPointsToWin),
                FirstTimerSeconds = Clamp(FirstTimerSeconds, MinTimerSeconds, MaxTimerSeconds),
                ExtensionSeconds = Clamp(ExtensionSeconds, MinTimerSeconds, MaxTimerSeconds),
                RoundLimitSeconds = RoundLimitSeconds <= 0 ? 0 : Clamp(RoundLimitSeconds, MinRoundLimitSeconds, MaxRoundLimitSeconds),
                ShowBestSolution = ShowBestSolution,
                Replays = Replays == MatchReplays.WinnerAndShortest || Replays == MatchReplays.Off ? Replays : MatchReplays.Winner,
                MinMoves = Clamp(MinMoves, MinMinMoves, maxMinMoves),
                MaxMoves = Clamp(MaxMoves <= 0 ? DefaultMaxMoves : MaxMoves, Clamp(MinMoves, MinMinMoves, maxMinMoves), maxMinMoves),
            };
        }

        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    }

    public class PlayerInfo
    {
        public string Name { get; set; }
        public int Score { get; set; }

        /// <summary>Has voted to end this round early (see <see cref="HubMethods.SetDone"/>).</summary>
        public bool Done { get; set; }

        /// <summary>Holds the current best solution this round.</summary>
        public bool Leading { get; set; }

        /// <summary>False while their connection is lost; the seat is kept for them to come back.</summary>
        public bool Connected { get; set; }
    }

    public class LobbyState
    {
        public string Code { get; set; }

        /// <summary>In join order.</summary>
        public PlayerInfo[] Players { get; set; }

        /// <summary>Name of the host, who starts matches and picks the settings. Passes to the next player if they leave.</summary>
        public string Host { get; set; }

        public MatchPhase Phase { get; set; }
        public MatchSettings Settings { get; set; }

        /// <summary>Round number within the current match (1-based; 0 before the first board).</summary>
        public int MatchRound { get; set; }

        /// <summary>Set while <see cref="Phase"/> is <see cref="MatchPhase.Finished"/>.</summary>
        public string MatchWinner { get; set; }

        /// <summary>
        /// True from <see cref="HubMethods.RoundEnded"/> until the next board (replays, then the countdown):
        /// the current board can't be solved any more. Tells a player who (re)joins then.
        /// </summary>
        public bool RoundOver { get; set; }
    }

    public static class AccountPasswordPolicy
    {
        public const int MinimumLength = 8;
        public const int MaximumLength = 256;
    }

    /// <summary>A signed-in account (<see cref="HubMethods.SignInWithGoogle"/>, <see cref="HubMethods.GetAccount"/>).</summary>
    public class AccountInfo
    {
        public bool HasPassword { get; set; }
        /// <summary>The account's home guest id: the device plays as it from now on (keep it secret, like any guest id).</summary>
        public string GuestId { get; set; }

        /// <summary>Who the player is signed in as (may be empty if the provider gave no verified email).</summary>
        public string Email { get; set; }

        /// <summary>This sign-in brought the device's guest progress into the account.</summary>
        public bool Merged { get; set; }

        /// <summary>The account's name (protocol 18; from <see cref="HubMethods.SignInWithGoogle"/>): the device adopts it.</summary>
        public string Name { get; set; }
    }

    /// <summary>A player's rating (<see cref="HubMethods.GetRating"/>).</summary>
    public class RatingStatus
    {
        public int Rating { get; set; }

        /// <summary>The highest so far.</summary>
        public int Best { get; set; }

        /// <summary>The rank they hold now, as the rating it starts at (<see cref="RatingRules.RankAt"/>).</summary>
        public int RankFrom { get; set; }

        /// <summary>Rated boards finished.</summary>
        public int Played { get; set; }

        /// <summary>The rating at the end of each of the last 30 days, today last (empty before the first board).</summary>
        public int[] History { get; set; }

        /// <summary>A board is waiting to be finished.</summary>
        public bool Waiting { get; set; }
    }

    /// <summary>
    /// A rated board to solve (<see cref="HubMethods.GetRatedBoard"/>). Its rating is only told with the result, like the
    /// shortest: it would give the length away.
    /// </summary>
    public class RatedBoard
    {
        public long Id { get; set; }

        /// <summary><see cref="BoardCodec"/> bytes.</summary>
        public byte[] Board { get; set; }

        /// <summary>Time already spent on it.</summary>
        public double SecondsPlayed { get; set; }

        /// <summary>The player's stored name.</summary>
        public string Name { get; set; }

        public RatingStatus Status { get; set; }
    }

    /// <summary>The board behind a rank (<see cref="HubMethods.GetRankBoard"/>); both empty if it isn't known.</summary>
    public class RankBoard
    {
        /// <summary><see cref="BoardCodec"/> bytes.</summary>
        public byte[] Board { get; set; }

        /// <summary>The player's solution, <see cref="MoveCodec"/> bytes.</summary>
        public byte[] Solution { get; set; }
    }

    /// <summary>The highest puzzle ratings (<see cref="HubMethods.GetRatingLeaderboard"/>).</summary>
    public class RatingLeaderboard
    {
        public RatingEntry[] Top { get; set; }

        /// <summary>The asking player's place; 0 = not on it yet.</summary>
        public int MyRank { get; set; }

        /// <summary>Boards the asking player still has to finish to get on it.</summary>
        public int Needed { get; set; }

        public int Players { get; set; }
    }

    public class RatingEntry
    {
        public int Rank { get; set; }
        public string Name { get; set; }
        public int Rating { get; set; }

        /// <summary>As in <see cref="RatingStatus.RankFrom"/>.</summary>
        public int RankFrom { get; set; }
        public bool IsMe { get; set; }
    }

    /// <summary>How a rated board went (<see cref="HubMethods.FinishRatedBoard"/>).</summary>
    public class RatedResult
    {
        public long Id { get; set; }

        /// <summary>0 = gave up.</summary>
        public int Moves { get; set; }

        /// <summary><see cref="MoveCodec"/> bytes of a shortest solution.</summary>
        public byte[] Shortest { get; set; }

        public int Change { get; set; }

        /// <summary>The part of <see cref="Change"/> earned by speed.</summary>
        public int SpeedPoints { get; set; }

        public double Seconds { get; set; }

        /// <summary>The board's rating when it was played.</summary>
        public int BoardRating { get; set; }

        /// <summary>The highest rating before this board (to tell a rank reached for the first time).</summary>
        public int BestBefore { get; set; }

        /// <summary>The rank held before this board, as in <see cref="RatingStatus.RankFrom"/>.</summary>
        public int RankBefore { get; set; }

        public RatingStatus Status { get; set; }
    }

    /// <summary>The player's daily reminder (<see cref="HubMethods.GetReminder"/>).</summary>
    public class ReminderInfo
    {
        public bool On { get; set; }

        /// <summary>The hour it's sent, 0-23, where the player lives.</summary>
        public int Hour { get; set; }

        /// <summary>Sent as an email instead of notifications.</summary>
        public bool ByEmail { get; set; }

        /// <summary>The server's public key browsers need to subscribe to notifications; empty = notifications are off.</summary>
        public string PushKey { get; set; }

        /// <summary>The server can email reminders.</summary>
        public bool CanEmail { get; set; }

        /// <summary>The signed-in account's address reminders would go to; empty for guests.</summary>
        public string Email { get; set; }
    }

    /// <summary>A change to the reminder (<see cref="HubMethods.SetReminder"/>).</summary>
    public class ReminderChange
    {
        public bool On { get; set; }
        public int Hour { get; set; }

        /// <summary>The device's time zone (IANA id).</summary>
        public string TimeZone { get; set; }

        public bool ByEmail { get; set; }

        /// <summary>This device's notification subscription (empty = unchanged).</summary>
        public string Endpoint { get; set; }
        public string P256dh { get; set; }
        public string Auth { get; set; }
    }

    /// <summary>Today's daily puzzle and how the asking player stands on it (<see cref="HubMethods.GetDaily"/>).</summary>
    public class DailyPuzzleInfo
    {
        /// <summary>Puzzle #1 was the launch day; one per day after that.</summary>
        public int Number { get; set; }

        /// <summary>The player's stored name (protocol 18): the device adopts it, since another device may have renamed them.</summary>
        public string Name { get; set; }

        /// <summary>The puzzle's day in Eastern time, "yyyy-MM-dd".</summary>
        public string Date { get; set; }

        /// <summary><see cref="BoardCodec"/> bytes.</summary>
        public byte[] Board { get; set; }

        /// <summary>The shortest possible solution's length (the solution itself is never sent).</summary>
        public int ShortestLength { get; set; }

        /// <summary>The player's clock: time spent with today's puzzle on screen (it runs from this answer on).</summary>
        public double SecondsPlayed { get; set; }

        /// <summary>Until the next puzzle (midnight Eastern).</summary>
        public double SecondsUntilNext { get; set; }

        /// <summary>The player's best today: moves (0 = not solved yet) and the time it took.</summary>
        public int BestMoves { get; set; }
        public double BestSeconds { get; set; }

        /// <summary><see cref="MoveCodec"/> bytes of the player's own best solution (empty until solved), for their share text.</summary>
        public byte[] BestSolution { get; set; }

        /// <summary>Days in a row solved, counting today if solved, else up to yesterday.</summary>
        public int Streak { get; set; }

        /// <summary>This week's streak freeze is unused (<see cref="StreakRules"/>).</summary>
        public bool FreezeReady { get; set; }

        /// <summary>The days of the current streak a freeze covered.</summary>
        public int[] Frozen { get; set; }
    }

    /// <summary>How the player stands on today's mini, for Home.</summary>
    public class MiniStatus
    {
        public int Number { get; set; }

        /// <summary>0 = not solved yet.</summary>
        public int BestMoves { get; set; }
        public double BestSeconds { get; set; }
        public bool Perfect { get; set; }

        public int Streak { get; set; }
        public double SecondsUntilNext { get; set; }
    }

    /// <summary>The answer to <see cref="HubMethods.SubmitDaily"/>.</summary>
    public class DailyResult
    {
        /// <summary>This solution: its length and the player's clock when it was sent.</summary>
        public int Moves { get; set; }
        public double Seconds { get; set; }

        /// <summary>It's the player's new best (their first solve, or fewer moves than before).</summary>
        public bool Improved { get; set; }

        /// <summary>The player's best after this solution, and its moves (<see cref="MoveCodec"/> bytes).</summary>
        public int BestMoves { get; set; }
        public double BestSeconds { get; set; }
        public byte[] BestSolution { get; set; }

        /// <summary>The player's place among today's solvers (1 = first) and how many have solved it.</summary>
        public int Rank { get; set; }
        public int Players { get; set; }

        public int Streak { get; set; }
        public int ShortestLength { get; set; }
    }

    /// <summary>The answer to <see cref="HubMethods.GetDailyLeaderboard"/>: fewest moves first, then fastest.</summary>
    public class DailyLeaderboard
    {
        public int Number { get; set; }
        public DailyLeaderboardEntry[] Top { get; set; }

        /// <summary>The asking player's place (0 = not solved yet) and how many have solved it.</summary>
        public int MyRank { get; set; }
        public int Players { get; set; }
    }

    public class DailyLeaderboardEntry
    {
        public string Name { get; set; }
        public int Moves { get; set; }
        public double Seconds { get; set; }

        /// <summary>The asking player.</summary>
        public bool IsMe { get; set; }
    }

    /// <summary>The answer to <see cref="HubMethods.GetDailyCalendar"/>.</summary>
    public class DailyCalendar
    {
        /// <summary>Today's puzzle number (its day is in <see cref="Days"/> too, but can't be played from the calendar).</summary>
        public int Today { get; set; }

        /// <summary>Every puzzle from #1 to today, oldest first. Days the server has no puzzle for are left out.</summary>
        public DailyDay[] Days { get; set; }
    }

    /// <summary>One day of <see cref="DailyCalendar"/>, from the asking player's side.</summary>
    public class DailyDay
    {
        public int Number { get; set; }

        /// <summary>"yyyy-MM-dd", Eastern time.</summary>
        public string Date { get; set; }

        public int ShortestLength { get; set; }

        /// <summary>The player opened it on its day; <see cref="BestMoves"/> is their best then (0 = not solved).</summary>
        public bool Opened { get; set; }
        public int BestMoves { get; set; }

        /// <summary>Their best when playing it later (0 = not solved later), and whether they've looked at its solution.</summary>
        public int LaterMoves { get; set; }
        public bool SawSolution { get; set; }
    }

    /// <summary>The answer to <see cref="HubMethods.GetPastDaily"/>: a past puzzle and the player's results on it.</summary>
    public class DailyPastInfo
    {
        public int Number { get; set; }
        public string Date { get; set; }

        /// <summary><see cref="BoardCodec"/> bytes.</summary>
        public byte[] Board { get; set; }

        public int ShortestLength { get; set; }

        /// <summary>The player's result on the day (moves 0 = not solved then), with their solution's <see cref="MoveCodec"/> bytes.</summary>
        public bool Opened { get; set; }
        public int BestMoves { get; set; }
        public double BestSeconds { get; set; }
        public byte[] BestSolution { get; set; }

        /// <summary>Their best when playing it later (0 = none yet) and its moves.</summary>
        public int LaterMoves { get; set; }
        public byte[] LaterSolution { get; set; }

        public bool SawSolution { get; set; }

        /// <summary>How many solved it on its day.</summary>
        public int Players { get; set; }
    }

    /// <summary>The answer to <see cref="HubMethods.SubmitPastDaily"/>.</summary>
    public class DailyPastResult
    {
        public int Moves { get; set; }

        /// <summary>It's the player's new best later play (their first, or fewer moves).</summary>
        public bool Improved { get; set; }

        public int LaterMoves { get; set; }
        public byte[] LaterSolution { get; set; }
    }

    /// <summary>The answer to <see cref="HubMethods.ShowDailySolution"/>.</summary>
    public class DailySolution
    {
        public int Number { get; set; }

        /// <summary><see cref="MoveCodec"/> bytes of a shortest solution.</summary>
        public byte[] Moves { get; set; }
    }

    /// <summary>
    /// The answer to <see cref="HubMethods.GetStreakLeaderboard"/>: each player's longest streak ever, longest first (protocol 15;
    /// it was current streaks only, too few names while the game is small).
    /// </summary>
    public class StreakLeaderboard
    {
        public StreakEntry[] Top { get; set; }

        /// <summary>The asking player's longest streak and place (0 = never solved one), their streak going now, and how many players are listed.</summary>
        public int MyBest { get; set; }
        public int MyCurrent { get; set; }
        public int MyRank { get; set; }
        public int Players { get; set; }
    }

    public class StreakEntry
    {
        public string Name { get; set; }

        /// <summary>The player's longest run of days in a row solved.</summary>
        public int Days { get; set; }

        /// <summary>
        /// Their streak going now (up to today, or yesterday while today can still be saved; 0 = none). Equal to
        /// <see cref="Days"/> when the longest is the one still going.
        /// </summary>
        public int Current { get; set; }

        /// <summary>Equal streaks share a place.</summary>
        public int Rank { get; set; }

        public bool IsMe { get; set; }
    }
}
