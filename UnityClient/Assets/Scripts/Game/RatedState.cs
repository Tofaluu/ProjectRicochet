using System;
using System.Collections.Generic;
using System.Globalization;
using SharedLogic;

namespace Ricochet.Client.Game
{
    public enum RatedStage
    {
        /// <summary>No board yet.</summary>
        None,
        Loading,
        Playing,
        /// <summary>The player's go is on its way to the server.</summary>
        Sending,
        Done,
        /// <summary>Loading or sending failed (<see cref="RatedState.Error"/>); trying again does the same thing again.</summary>
        Error,
    }

    /// <summary>
    /// Rated boards as this player sees them: their rating, the board they're on and how the last one went. Plain C#: the
    /// views read it. The board stays when they look at another screen (<see cref="IsActive"/> false).
    /// </summary>
    public sealed class RatedState
    {
        /// <summary>The rated screen is showing.</summary>
        public bool IsActive { get; set; }
        public RatedStage Stage { get; private set; }
        public string Error { get; private set; }

        /// <summary>The rating as last heard (a new player's until then).</summary>
        public RatingStatus Status { get; private set; } = NewPlayer();

        public long BoardId { get; private set; }
        public RoundSetup Round { get; private set; }

        // Time on the board: it runs only while it's in sight (<see cref="Pause"/>, <see cref="Resume"/>).
        private double _played;
        private float _runningSince;
        public bool ClockRunning { get; private set; }
        public double Elapsed(float now) => _played + (ClockRunning ? Math.Max(0f, now - _runningSince) : 0f);

        /// <summary>The share of the speed bonus left, 1 to 0.</summary>
        public float SpeedLeft(float now) => (float)RatingRules.SpeedLeft(Status.Rating, Elapsed(now));

        /// <summary>The player's go: their first solution, or empty for giving up. Null until then.</summary>
        public Move[] Moves { get; private set; }
        public RatedResult Result { get; private set; }
        public Move[] Shortest { get; private set; }

        /// <summary>The level this board brought them to for the first time, else null.</summary>
        public RatingLevel NewLevel { get; private set; }

        // From here on a division takes long enough to be a moment of its own.
        private const int FirstBigDivisionLevel = 1;

        /// <summary>Reached for the first time and worth the whole board: any rank, and from Apprentice on any division.</summary>
        public bool IsBigMoment => NewLevel != null || (RankMove > 0 && RatingRules.LevelOf(Result.Status.RankFrom).Index >= FirstBigDivisionLevel
            && Result.Status.RankFrom > RatingRules.RankAt(Result.BestBefore));

        /// <summary>1 = this board brought them up a rank or division, -1 = down, 0 = neither.</summary>
        public int RankMove => Result == null || Result.RankBefore == 0 ? 0 : Math.Sign(Result.Status.RankFrom - Result.RankBefore);

        public static RatingStatus NewPlayer() => new RatingStatus
        {
            Rating = (int)RatingRules.StartRating, Best = (int)RatingRules.StartRating, RankFrom = RatingRules.RankAt((int)RatingRules.StartRating), History = new int[0],
        };

        public void OnStatus(RatingStatus status)
        {
            if (status == null || status.Rating <= 0)
                return;
            if (status.RankFrom == 0) // remembered from before ranks could be lost
                status.RankFrom = RatingRules.RankAt(status.Rating);
            Status = status;
        }

        public void BeginLoading()
        {
            Stage = RatedStage.Loading;
            Error = null;
            Moves = null;
        }

        public void Pause(float now)
        {
            _played = Elapsed(now);
            ClockRunning = false;
        }

        public void Resume(float now)
        {
            if (ClockRunning)
                return;
            _runningSince = now;
            ClockRunning = true;
        }

        /// <summary>The server's clock wins over the local count.</summary>
        public void SyncClock(double seconds, float now)
        {
            _played = seconds;
            _runningSince = now;
        }

        /// <summary>A board to play; the server has started its clock.</summary>
        public void OnBoard(RatedBoard board, float now)
        {
            Round = BoardCodec.Decode(board.Board);
            BoardId = board.Id;
            ClockRunning = true;
            SyncClock(board.SecondsPlayed, now);
            Moves = null;
            Result = null;
            Shortest = null;
            NewLevel = null;
            Error = null;
            Stage = RatedStage.Playing;
            OnStatus(board.Status);
        }

        /// <summary>The player solved it, or gave up (no moves). False if this board already had its go.</summary>
        public bool Finish(Move[] moves, float now)
        {
            if (Stage != RatedStage.Playing)
                return false;
            Pause(now);
            Moves = moves;
            Stage = RatedStage.Sending;
            return true;
        }

        public void OnResult(RatedResult result)
        {
            if (result == null || result.Id != BoardId)
                return;
            Result = result;
            Shortest = MoveCodec.Decode(result.Shortest ?? new byte[0]);
            RatingLevel level = RatingRules.LevelOf(result.Status.RankFrom);
            NewLevel = level.Index > RatingRules.LevelOf(result.BestBefore).Index ? level : null;
            Stage = RatedStage.Done;
            Error = null;
            OnStatus(result.Status);
        }

        public void OnFailed(string message)
        {
            Stage = RatedStage.Error;
            Error = message;
        }

        /// <summary>Tries a failed send again. False if it was the loading that failed.</summary>
        public bool Resend()
        {
            if (Stage != RatedStage.Error || Moves == null)
                return false;
            Stage = RatedStage.Sending;
            Error = null;
            return true;
        }

        // ---- What it says ----

        public string Headline
        {
            get
            {
                if (Result == null) return "";
                if (Result.Moves == 0) return "Not this one";
                return Result.Moves <= Shortest.Length ? $"Solved in {Result.Moves}. The shortest!" : $"Solved in {Result.Moves}";
            }
        }

        public string Detail
        {
            get
            {
                if (Result == null) return "";
                if (RankMove > 0) return $"You're {RatingRules.RankName(Result.Status.RankFrom)} now!";
                int over = Result.Moves - Shortest.Length;
                if (Result.Moves == 0) return $"The shortest was {Shortest.Length}.";
                return over <= 0 ? "" : over == 1 ? $"The shortest was {Shortest.Length}. So close." : $"The shortest was {Shortest.Length}.";
            }
        }

        /// <summary>"Board rated 1,180 · 0:42 · +19 for speed".</summary>
        public string Facts => Result == null ? "" : $"Board rated {Number(Result.BoardRating)}"
            + (Result.Moves > 0 ? $" · {DailyState.Clock(Result.Seconds)}" : "")
            + (Result.SpeedPoints > 0 ? $" · {Signed(Result.SpeedPoints)} for speed" : "");

        public string ShareText(string link) => $"I made {RatingRules.LevelOf(Status.RankFrom).Name} on Ricochet: {Number(Status.Rating)}\n{link}";

        /// <summary>"1,240".</summary>
        public static string Number(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

        /// <summary>"+12", "−8" (a real minus sign), "0".</summary>
        public static string Signed(int change) => change > 0 ? "+" + change : change < 0 ? "\u2212" + -change : "0";

        /// <summary>What a longer solve costs at the player's rank.</summary>
        public static string Stakes(RatingStatus status)
        {
            int over = RatingRules.LosesFrom(status.Rating);
            return "Your first solve counts. " + (over > 1 ? $"{over} or more moves over the shortest loses points" : "Only the shortest wins points");
        }

        /// <summary>"Skilled 2 · 60 to go", "Skilled 3 · 60 to Expert"; the top level is just its name.</summary>
        public static string LevelLine(RatingStatus status)
        {
            RatingLevel level = RatingRules.LevelOf(status.RankFrom);
            int division = RatingRules.DivisionOf(status.RankFrom);
            if (division == 0)
                return level.Name;
            int next = RatingRules.DivisionFrom(level, division + 1);
            if (next <= status.Rating) // the next one is about to be shown
                return RatingRules.RankName(status.RankFrom);
            string goal = division < RatingRules.Divisions ? "go" : RatingRules.LevelOf(next).Name;
            return $"{RatingRules.RankName(status.RankFrom)} · {next - status.Rating} to {goal}";
        }

        /// <summary>"Best: Expert 2" for someone who was higher once, else empty.</summary>
        public static string BestLine(RatingStatus status) =>
            RatingRules.RankAt(status.Best) > status.RankFrom ? "Best: " + RatingRules.RankName(status.Best) : "";

        /// <summary>How far a rating is through its player's division, 0-1 (the top level is always full).</summary>
        public static float Progress(int rating, int rankFrom)
        {
            RatingLevel level = RatingRules.LevelOf(rankFrom);
            int division = RatingRules.DivisionOf(rankFrom);
            if (division == 0)
                return 1f;
            float from = RatingRules.DivisionFrom(level, division), to = RatingRules.DivisionFrom(level, division + 1);
            return Math.Max(0f, Math.Min(1f, (rating - from) / (to - from)));
        }

        /// <summary>The change over the days the history covers (up to 30).</summary>
        public static int RecentChange(RatingStatus status) =>
            status.History == null || status.History.Length < 2 ? 0 : status.History[status.History.Length - 1] - status.History[0];
    }
}
