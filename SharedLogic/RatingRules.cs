using System;

namespace SharedLogic
{
    /// <summary>How a rated board ended.</summary>
    public enum RatedOutcome
    {
        GaveUp = 0,
        /// <summary>3 or more moves over the shortest.</summary>
        Long = 1,
        /// <summary>1 or 2 moves over the shortest.</summary>
        Close = 2,
        Shortest = 3,
    }

    /// <summary>A Glicko rating: the estimate, and how unsure it is (the deviation shrinks with every result).</summary>
    public readonly struct Rating : IEquatable<Rating>
    {
        public double Value { get; }
        public double Deviation { get; }

        public Rating(double value, double deviation)
        {
            Value = value;
            Deviation = deviation;
        }

        /// <summary>As shown to players.</summary>
        public int Shown => (int)Math.Round(Value, MidpointRounding.AwayFromZero);

        public bool Equals(Rating other) => Value.Equals(other.Value) && Deviation.Equals(other.Deviation);
        public override bool Equals(object obj) => obj is Rating other && Equals(other);
        public override int GetHashCode() => Value.GetHashCode() * 397 ^ Deviation.GetHashCode();
    }

    /// <summary>A rating level.</summary>
    public sealed class RatingLevel
    {
        public int Index { get; }
        public string Name { get; }
        public int From { get; }

        /// <summary>The shortest solutions of the boards dealt at this level, in moves.</summary>
        public int MinMoves { get; }
        public int MaxMoves { get; }

        internal RatingLevel(int index, string name, int from, int minMoves, int maxMoves)
        {
            MinMoves = minMoves;
            MaxMoves = maxMoves;
            Index = index;
            Name = name;
            From = from;
        }
    }

    /// <summary>
    /// Rated boards: a play is a game between the player and the board. The shortest solution wins it, giving up loses it,
    /// anything between counts in part, and both ratings move (Glicko: http://www.glicko.net/glicko/glicko.pdf).
    /// </summary>
    public static class RatingRules
    {
        // A first shortest solution is worth about 50 points: strong players climb quicker, without skipping ranks.
        public const double StartRating = 300, StartDeviation = 140;
        /// <summary>Boards are dealt from this far below to this far above the player: the shortest length can't be guessed.</summary>
        public const double Reach = 300;
        // A settled player still moves by about 10 points a board, so progress shows.
        public const double MinPlayerDeviation = 60;
        // From Expert up, half of that: the last ranks take mastery, not a lucky week.
        private const double TopDeviation = 42;
        private const double NewPlayerDeviation = 130;
        private const int BoardsToSettle = 30, BoardsToTrust = 60;

        // The first boards keep counting for more: everyone starts at the bottom, however good they are.
        private static double LeastDeviation(Rating player, int played)
        {
            double settled = MinPlayerDeviation + (TopDeviation - MinPlayerDeviation) * Strictness(player);
            return played >= BoardsToSettle ? settled : NewPlayerDeviation + (settled - NewPlayerDeviation) * played / BoardsToSettle;
        }
        public const double BoardDeviation = 120, MinBoardDeviation = 35;
        public const double MinRating = 100, MaxRating = 3000;
        // Unsureness gained per day away: about 40 days bring a settled player back to 80.
        private const double DriftPerDay = 8;
        private const double Q = 0.0057564627324851142; // ln(10) / 400

        private static readonly RatingLevel[] AllLevels =
        {
            new RatingLevel(0, "Novice", 300, 2, 3),
            new RatingLevel(1, "Apprentice", 600, 3, 5),
            new RatingLevel(2, "Skilled", 950, 5, 8),
            new RatingLevel(3, "Expert", 1400, 8, 12),
            new RatingLevel(4, "Master", 1800, 12, 15),
            new RatingLevel(5, "Grandmaster", 2200, 15, 17),
        };

        public static int LevelCount => AllLevels.Length;
        public static RatingLevel Level(int index) => AllLevels[index];

        /// <summary>The level a rating is in (below the first one's line: still the first).</summary>
        public static RatingLevel LevelOf(int rating)
        {
            RatingLevel level = AllLevels[0];
            foreach (RatingLevel next in AllLevels)
                if (rating >= next.From)
                    level = next;
            return level;
        }

        /// <summary>
        /// The rating of the next board: anywhere within reach that the player's level has boards, not the closest (at one
        /// rating every board would have the same length). <paramref name="roll"/> is 0 to 1.
        /// </summary>
        public static double Deal(double rating, double roll)
        {
            RatingLevel level = LevelOf(new Rating(rating, 0).Shown);
            double easiest = Estimate(level.MinMoves, 1).Value, hardest = Estimate(level.MaxMoves, 2).Value;
            double middle = Math.Max(easiest, Math.Min(hardest, rating));
            double from = Math.Max(easiest, middle - Reach), to = Math.Min(hardest, middle + Reach);
            return from + (to - from) * roll;
        }

        public const int Divisions = 3;

        /// <summary>The step within the level, 1 to <see cref="Divisions"/> ("Skilled 2"); 0 for the top level, which has none.</summary>
        public static int DivisionOf(int rating)
        {
            RatingLevel level = LevelOf(rating);
            if (level.Index == LevelCount - 1)
                return 0;
            int division = Divisions;
            while (division > 1 && rating < DivisionFrom(level, division))
                division--;
            return division;
        }

        /// <summary>Where a division starts; the one after the last is the next level.</summary>
        public static int DivisionFrom(RatingLevel level, int division) =>
            level.From + (AllLevels[level.Index + 1].From - level.From) * (division - 1) / Divisions;

        /// <summary>"Skilled 2".</summary>
        public static string RankName(int rating)
        {
            int division = DivisionOf(rating);
            return LevelOf(rating).Name + (division > 0 ? " " + division : "");
        }

        public static Rating NewPlayer => new Rating(StartRating, StartDeviation);

        public static RatedOutcome Outcome(int moves, int shortest)
        {
            if (moves <= 0) return RatedOutcome.GaveUp;
            if (moves <= shortest) return RatedOutcome.Shortest;
            return moves <= shortest + 2 ? RatedOutcome.Close : RatedOutcome.Long;
        }

        private const double StrictFrom = 950, StrictAt = 1400;

        // 0 up to Skilled, 1 from Expert.
        private static double Strictness(Rating player) => Math.Max(0, Math.Min(1, (player.Value - StrictFrom) / (StrictAt - StrictFrom)));

        // The share of the win for a longer solution. Low ranks: half for a close one. By Expert it's always less than expected
        // of them, so missing the shortest costs points there, whatever the board.
        private static double LongerScore(Rating player, double expected, RatedOutcome outcome)
        {
            if (outcome == RatedOutcome.GaveUp)
                return 0;
            (double easy, double hard) = outcome == RatedOutcome.Close ? (0.5, 0.5 * expected) : (0.25, 0.2 * expected);
            return easy + (hard - easy) * Strictness(player);
        }

        /// <summary>
        /// A new board's rating from what the solver knows: longer solutions, ones needing more robots and ones with few
        /// alternatives are harder. Only a start: the board's own results take over.
        /// </summary>
        /// <param name="ways">How many shortest solutions there are (<see cref="Solver.CountShortest"/>); 0 = unknown.</param>
        public static Rating Estimate(int shortest, int robots, int ways = 0)
        {
            int length = Math.Max(2, shortest);
            double value = length - 2 < ByLength.Length ? ByLength[length - 2] : ByLength[ByLength.Length - 1] + 130 * (length - 1 - ByLength.Length);
            value += 60 * (Math.Max(1, robots) - 1);
            if (ways > 0)
            {
                // Measured on 430 boards: the usual number doubles about every 1.2 moves from 4 on.
                double usual = Math.Max(0, 0.85 * (length - 4));
                value -= Math.Max(-120, Math.Min(120, 40 * (Math.Log(ways, 2) - usual)));
            }
            return new Rating(value, BoardDeviation);
        }

        // From 2 moves on.
        private static readonly double[] ByLength = { 300, 500, 700, 850, 1000, 1130, 1250, 1380, 1510, 1640, 1770, 1900, 2030, 2160, 2290, 2420 };

        // ---- The speed bonus: only for the shortest solution. It goes by the player's rating, so it tells nothing about the board. ----

        /// <summary>What the shortest still earns once the bonus is gone, at low ranks and from Expert up. Never nothing: thinking is the game.</summary>
        private const double SlowShare = 0.65, TopSlowShare = 0.25;

        /// <summary>Seconds before the bonus starts to shrink, and until it's gone.</summary>
        public static (double Free, double End) SpeedWindow(int rating)
        {
            double t = Math.Max(0, Math.Min(1900, rating - 300));
            return (10 + t / 70, t < 700 ? 60 + 120 * t / 700 : 180 + 180 * (t - 700) / 700);
        }

        /// <summary>The share of the speed bonus left, 1 to 0.</summary>
        public static double SpeedLeft(int rating, double seconds)
        {
            (double free, double end) = SpeedWindow(rating);
            return Math.Max(0, Math.Min(1, (end - seconds) / (end - free)));
        }

        /// <summary>The share of the win expected against that opponent.</summary>
        public static double Expected(Rating player, Rating opponent) =>
            1 / (1 + Math.Pow(10, -G(opponent.Deviation) * (player.Value - opponent.Value) / 400));

        /// <summary>The player's rating after the play.</summary>
        /// <param name="played">Boards they've finished before this one.</param>
        public static Rating After(Rating player, Rating board, RatedOutcome outcome, double speed = 1, int played = BoardsToSettle) =>
            Update(player, board, Score(player, board, outcome, speed), LeastDeviation(player, played));

        // Slower means a smaller gain, never a loss.
        private static double Score(Rating player, Rating board, RatedOutcome outcome, double speed)
        {
            double expected = Expected(player, board);
            if (outcome != RatedOutcome.Shortest)
                return LongerScore(player, expected, outcome);
            double slow = SlowShare + (TopSlowShare - SlowShare) * Strictness(player);
            return expected + (1 - expected) * (slow + (1 - slow) * speed);
        }

        /// <summary>
        /// The board's rating after the play (it wins what the player doesn't). Players still climbing from the start don't
        /// move it: they're better than their rating says, and would drag every board down.
        /// </summary>
        /// <param name="played">Boards the player has finished before this one.</param>
        public static Rating BoardAfter(Rating board, Rating player, RatedOutcome outcome, double speed = 1, int played = BoardsToTrust) =>
            played < BoardsToTrust ? board : Update(board, player, 1 - Score(player, board, outcome, speed), MinBoardDeviation);

        /// <summary>A player back after some days: a little less sure of their rating.</summary>
        public static Rating Rested(Rating player, double days) => new Rating(player.Value,
            Math.Min(StartDeviation, Math.Sqrt(player.Deviation * player.Deviation + DriftPerDay * DriftPerDay * Math.Max(0, days))));

        private static double G(double deviation) => 1 / Math.Sqrt(1 + 3 * Q * Q * deviation * deviation / (Math.PI * Math.PI));

        private static Rating Update(Rating rating, Rating opponent, double score, double minDeviation)
        {
            double g = G(opponent.Deviation), expected = Expected(rating, opponent);
            double precision = 1 / (rating.Deviation * rating.Deviation) + Q * Q * g * g * expected * (1 - expected);
            double value = rating.Value + Q / precision * g * (score - expected);
            return new Rating(Math.Min(MaxRating, Math.Max(MinRating, value)), Math.Max(minDeviation, Math.Sqrt(1 / precision)));
        }
    }
}
