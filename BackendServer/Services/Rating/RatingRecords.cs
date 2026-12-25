namespace BackendServer.Services
{
    /// <summary>Rated board settings (config section <c>Rating</c>).</summary>
    public class RatingOptions
    {
        /// <summary>The pool's size: this many boards of each length from 2 to 13 moves...</summary>
        public int BoardsPerLength { get; set; } = 40;

        /// <summary>...of the rarer 14 to 16, which can take a minute each to find...</summary>
        public int LongBoardsPerLength { get; set; } = 35;

        /// <summary>...and of 17, the rarest.</summary>
        public int LongestBoards { get; set; } = 15;

        /// <summary>Rest between boards while filling the pool: the server has other work.</summary>
        public double PauseSeconds { get; set; } = 3;

        public double SearchSeconds { get; set; } = 120;
        public double SolverTimeLimitSeconds { get; set; } = 5;
        public int MaxSolutionMoves { get; set; } = 64;

        /// <summary>For tests: seeds the boards made and picked.</summary>
        public int? Seed { get; set; }
    }

    /// <summary>A board of the pool with its own rating (the <c>rated_boards</c> table).</summary>
    public class RatedBoardRecord
    {
        public long Id { get; set; }

        /// <summary><see cref="SharedLogic.BoardCodec"/> bytes.</summary>
        public byte[] Board { get; set; } = Array.Empty<byte>();

        /// <summary><see cref="SharedLogic.MoveCodec"/> bytes; only sent once the player is done with the board.</summary>
        public byte[] Shortest { get; set; } = Array.Empty<byte>();

        /// <summary>The shortest solution's moves, and the fewest robots that can do it.</summary>
        public int Length { get; set; }
        public int Robots { get; set; }

        /// <summary>How many shortest solutions there are (0 = unknown).</summary>
        public int Ways { get; set; }

        public double Rating { get; set; }
        public double Deviation { get; set; }
        public int Plays { get; set; }
        public DateTime CreatedUtc { get; set; }
    }

    /// <summary>A player's rating (the <c>rated_players</c> table).</summary>
    public class RatedPlayerRecord
    {
        public string GuestId { get; set; } = "";
        public double Rating { get; set; }
        public double Deviation { get; set; }
        public double Best { get; set; }

        /// <summary>The rank they hold, as the rating it starts at (<see cref="RatingRules.RankAt"/>); 0 = by the rating alone.</summary>
        public int RankFrom { get; set; }
        public int Played { get; set; }
        public DateTime? LastPlayedUtc { get; set; }

        /// <summary>The board dealt and not finished yet: it waits for them.</summary>
        public long? BoardId { get; set; }

        /// <summary>Time spent on that board, plus what's run since <see cref="ClockSinceUtc"/> (null = paused).</summary>
        public double PlayedSeconds { get; set; }
        public DateTime? ClockSinceUtc { get; set; }

        public double SecondsAt(DateTime now) => PlayedSeconds + (ClockSinceUtc is DateTime since ? Math.Max(0, (now - since).TotalSeconds) : 0);
    }

    /// <summary>One player's one go at one board (the <c>rated_plays</c> table).</summary>
    public class RatedPlayRecord
    {
        public string GuestId { get; set; } = "";
        public long BoardId { get; set; }
        public DateTime AtUtc { get; set; }

        /// <summary>0 = gave up.</summary>
        public int Moves { get; set; }
        public byte[]? Solution { get; set; }
        public double Seconds { get; set; }

        /// <summary>The board's rating when it was played.</summary>
        public double BoardRating { get; set; }

        public double RatingBefore { get; set; }

        /// <summary>0 = from another device's rating, before the two were merged: left out of the history.</summary>
        public double RatingAfter { get; set; }
        public double BestBefore { get; set; }
        public int RankBefore { get; set; }
        public int SpeedPoints { get; set; }
    }
}
