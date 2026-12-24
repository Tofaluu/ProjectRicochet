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

        internal RatingLevel(int index, string name, int from)
        {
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
        private const double NewPlayerDeviation = 130;
        private const int BoardsToSettle = 30, BoardsToTrust = 60;

        // The first boards keep counting for more: everyone starts at the bottom, however good they are.
        private static double LeastDeviation(int played) => played >= BoardsToSettle ? MinPlayerDeviation
            : NewPlayerDeviation + (MinPlayerDeviation - NewPlayerDeviation) * played / BoardsToSettle;
        public const double BoardDeviation = 120, MinBoardDeviation = 35;
        public const double MinRating = 100, MaxRating = 3000;
        // Unsureness gained per day away: about 40 days bring a settled player back to 80.
        private const double DriftPerDay = 8;
        private const double Q = 0.0057564627324851142; // ln(10) / 400

        private static readonly RatingLevel[] AllLevels =
        {
            new RatingLevel(0, "Novice", 300),
            new RatingLevel(1, "Skilled", 700),
            new RatingLevel(2, "Expert", 1100),
            new RatingLevel(3, "Master", 1400),
            new RatingLevel(4, "Grandmaster", 1700),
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

        public static Rating NewPlayer => new Rating(StartRating, StartDeviation);

        public static RatedOutcome Outcome(int moves, int shortest)
        {
            if (moves <= 0) return RatedOutcome.GaveUp;
            if (moves <= shortest) return RatedOutcome.Shortest;
            return moves <= shortest + 2 ? RatedOutcome.Close : RatedOutcome.Long;
        }

        /// <summary>The player's share of the win.</summary>
        public static double Score(RatedOutcome outcome)
        {
            switch (outcome)
            {
                case RatedOutcome.Shortest: return 1;
                case RatedOutcome.Close: return 0.5;
                case RatedOutcome.Long: return 0.25;
                default: return 0;
            }
        }

        /// <summary>
        /// A new board's rating from what the solver knows: longer solutions, ones needing more robots and ones with few
        /// alternatives are harder. Only a start: the board's own results take over.
        /// </summary>
        /// <param name="ways">How many shortest solutions there are (<see cref="Solver.CountShortest"/>); 0 = unknown.</param>
        public static Rating Estimate(int shortest, int robots, int ways = 0)
        {
            int length = Math.Max(2, shortest);
            double value = length - 2 < ByLength.Length ? ByLength[length - 2] : ByLength[ByLength.Length - 1] + 55 * (length - 1 - ByLength.Length);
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
        private static readonly double[] ByLength = { 300, 500, 700, 850, 1000, 1130, 1250, 1350, 1450, 1530, 1600, 1670, 1740, 1800 };

        // ---- The speed bonus: only for the shortest solution. It goes by the player's rating, so it tells nothing about the board. ----

        /// <summary>What the shortest still earns once the bonus is gone. More than a close solution's score, so it always beats one.</summary>
        private const double SlowShare = 0.65;

        /// <summary>Seconds before the bonus starts to shrink, and until it's gone.</summary>
        public static (double Free, double End) SpeedWindow(int rating)
        {
            double t = Math.Max(0, Math.Min(1400, rating - 300));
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
            Update(player, board, Score(player, board, outcome, speed), LeastDeviation(played));

        // Slower means a smaller gain, never a loss.
        private static double Score(Rating player, Rating board, RatedOutcome outcome, double speed)
        {
            if (outcome != RatedOutcome.Shortest)
                return Score(outcome);
            double expected = Expected(player, board);
            return expected + (1 - expected) * (SlowShare + (1 - SlowShare) * speed);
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
