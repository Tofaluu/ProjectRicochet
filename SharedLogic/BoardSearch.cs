using System;

namespace SharedLogic
{
    /// <summary>
    /// Looks for a board whose shortest solution has between <see cref="MinMoves"/> and <see cref="MaxMoves"/>
    /// moves (lobbies: a minimum only; practice: an exact length), one solve per <see cref="Step"/> so the caller
    /// decides how long to search (the server: a time budget on a background thread; the browser, which has no
    /// threads: a few steps per frame).
    /// </summary>
    /// <remarks>
    /// Long boards are rare (about 1 in 350 random boards reaches 14), so a board that falls short is nudged
    /// (<see cref="BoardGenerator.Nudge"/>: one robot moved or another target), keeping any change that isn't
    /// shorter (nor past the maximum). That climbs to long boards far faster than rerolling; after
    /// <see cref="ClimbSteps"/> nudges, or from a fresh board already past the maximum, it starts over. Boards
    /// the solver gives up on are skipped, so every board found has a known shortest solution.
    /// </remarks>
    public sealed class BoardSearch
    {
        public const int ClimbSteps = 40;

        private readonly Random _random;
        private readonly TimeSpan? _solverTimeLimit;
        private RoundSetup _current;
        private int _currentLength;
        private int _step;
        private readonly bool _mini;
        private readonly int _miniMoves;

        /// <param name="minRobots">
        /// Only boards whose every shortest solution moves at least this many robots count as found
        /// (<see cref="Solver.FewestRobots"/>); 1 = any.
        /// </param>
        /// <param name="maxRobots">Only boards that this many robots can solve in the shortest length count as found.</param>
        /// <param name="mini">
        /// Looks for a <see cref="MiniBoard"/> instead, of one length picked from the range up front (short ones are so
        /// much more common that the first board in range would nearly always be one).
        /// </param>
        public BoardSearch(int minMoves, Random random, TimeSpan? solverTimeLimit, int maxMoves = int.MaxValue, int minRobots = 1, bool mini = false, int maxRobots = Robot.Count)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            if (maxMoves < minMoves) throw new ArgumentOutOfRangeException(nameof(maxMoves));
            if (minRobots < 1 || minRobots > Robot.Count) throw new ArgumentOutOfRangeException(nameof(minRobots));
            if (maxRobots < minRobots || maxRobots > Robot.Count) throw new ArgumentOutOfRangeException(nameof(maxRobots));
            MinMoves = minMoves;
            MaxMoves = maxMoves;
            MinRobots = minRobots;
            MaxRobots = maxRobots;
            _random = random;
            _solverTimeLimit = solverTimeLimit;
            _mini = mini;
            if (mini)
            {
                MaxMoves = Math.Min(maxMoves, MiniBoard.MaxMoves);
                MinMoves = Math.Min(minMoves, MaxMoves);
                _miniMoves = random.Next(MinMoves, MaxMoves + 1);
            }
        }

        public int MinMoves { get; }
        public int MaxMoves { get; }
        public int MinRobots { get; }
        public int MaxRobots { get; }

        /// <summary>The found board's <see cref="Solver.FewestRobots"/> (0 until checked: never when any number will do).</summary>
        public int FoundRobots { get; private set; }

        /// <summary>Solves so far.</summary>
        public int Solves { get; private set; }

        /// <summary>A board in the range was found: it's <see cref="Longest"/>.</summary>
        public bool Found { get; private set; }

        /// <summary>
        /// The longest board found so far that isn't past <see cref="MaxMoves"/> (null until one is solved),
        /// for giving up early.
        /// </summary>
        public RoundSetup Longest { get; private set; }

        /// <summary><see cref="Longest"/>'s shortest solution.</summary>
        public Move[] LongestMoves { get; private set; }

        /// <summary>
        /// Generates or nudges one board and solves it. True once a board is in the range (then
        /// <see cref="Found"/>; further steps do nothing). <paramref name="noTimeLimit"/> lets the solver
        /// take as long as it needs (when nothing was solved in time and the caller can't wait for luck).
        /// </summary>
        public bool Step(bool noTimeLimit = false)
        {
            if (Found)
                return true;
            if (_mini)
                return StepMini(noTimeLimit);
            if (_current == null || _step > ClimbSteps)
            {
                _current = BoardGenerator.GenerateRound(_random);
                _currentLength = -1;
                _step = 0;
            }

            RoundSetup candidate = _step == 0 ? _current : BoardGenerator.Nudge(_current, _random);
            SolverResult solved = Solver.Solve(candidate, timeLimit: noTimeLimit ? null : _solverTimeLimit);
            Solves++;
            bool usable = solved.Solved && solved.Moves.Length <= MaxMoves;
            if (!usable && _step == 0)
            {
                _current = null; // too hard to solve in time, or already too long: a fresh board next
                return false;
            }
            _step++;
            if (usable && solved.Moves.Length >= _currentLength)
            {
                _current = candidate;
                _currentLength = solved.Moves.Length;
                if (Longest == null || _currentLength > LongestMoves.Length)
                {
                    Longest = candidate;
                    LongestMoves = solved.Moves;
                }
                if (_currentLength >= MinMoves && HasRightRobots(candidate))
                {
                    // The board that's in range (an earlier, equally long one may be Longest).
                    Longest = candidate;
                    LongestMoves = solved.Moves;
                    Found = true;
                }
            }
            return Found;
        }

        // Minis are quick to make and solve: a fresh one every time.
        private bool StepMini(bool noTimeLimit)
        {
            RoundSetup board = MiniBoard.Generate(_random, (RobotColor)_random.Next(Robot.Count));
            SolverResult solved = Solver.Solve(board, maxMoves: _miniMoves, timeLimit: noTimeLimit ? null : _solverTimeLimit);
            Solves++;
            if (!solved.Solved)
                return false;
            Found = solved.Moves.Length == _miniMoves && MiniBoard.IsGood(board, _miniMoves);
            if (Found || Longest == null || solved.Moves.Length > LongestMoves.Length)
            {
                Longest = board;
                LongestMoves = solved.Moves;
            }
            return Found;
        }

        // Long enough boards that need too few or too many robots keep the search going (nudged further).
        private bool HasRightRobots(RoundSetup candidate)
        {
            if (MinRobots <= 1 && MaxRobots >= Robot.Count)
                return true;
            FoundRobots = Solver.FewestRobots(candidate, _currentLength, _solverTimeLimit);
            return FoundRobots >= MinRobots && FoundRobots <= MaxRobots;
        }
    }
}
