using System;
using System.Collections.Generic;

namespace SharedLogic
{
    /// <summary>The mini boards: 8x8 with three robots, more corner walls than a quarter of the big board has.</summary>
    public static class MiniBoard
    {
        public const int Size = 8;
        /// <summary>Longer minis are too rare to look for while a player waits.</summary>
        public const int MaxMoves = 10;
        /// <summary>The longest unless a player asks for more: 9 and 10 are hard on so small a board.</summary>
        public const int DefaultMaxMoves = 8;
        private const int Corners = 8;

        private static readonly Direction[] Sides = { Direction.Up, Direction.Right, Direction.Down, Direction.Left };

        /// <param name="sitsOut">The robot that isn't in play (<see cref="GridPos.OffBoard"/>).</param>
        public static RoundSetup Generate(Random random, RobotColor sitsOut)
        {
            while (true)
            {
                RoundSetup board = TryGenerate(random, sitsOut);
                if (board != null)
                    return board;
            }
        }

        /// <summary>
        /// A board solved in exactly <paramref name="moves"/> at best, that needs a second robot from 5 moves up and has few
        /// ways to do it. After <paramref name="tries"/> boards, any of that length.
        /// </summary>
        public static RoundSetup Find(int moves, Random random, RobotColor sitsOut, out Move[] shortest, int tries = 20000)
        {
            for (int i = 0; ; i++)
            {
                RoundSetup board = Generate(random, sitsOut);
                SolverResult result = Solver.Solve(board, maxMoves: moves);
                if (!result.Solved || result.Moves.Length != moves)
                    continue;
                if (i < tries && !IsGood(board, moves))
                    continue;
                shortest = result.Moves;
                return board;
            }
        }

        /// <summary>A second robot is needed from 5 moves up, and there are few ways to solve it in <paramref name="moves"/>, its shortest.</summary>
        public static bool IsGood(RoundSetup board, int moves)
        {
            if (moves >= 5 && Solver.FewestRobots(board, moves) < 2)
                return false;
            int most = moves >= 8 ? 12 : 4;
            return Solver.CountShortest(board, moves, most + 1) <= most;
        }

        // Null when the walls made a pocket.
        private static RoundSetup TryGenerate(Random random, RobotColor sitsOut)
        {
            var inPlay = new List<RobotColor>();
            for (int r = 0; r < Robot.Count; r++)
                if ((RobotColor)r != sitsOut)
                    inPlay.Add((RobotColor)r);

            var grid = new GridState(Size, Size);
            var taken = new List<GridPos>();
            int turn = random.Next(4);
            for (int i = 0; i < Corners; i++)
            {
                if (!TryPlaceCorner(random, taken, out GridPos at))
                    continue;
                grid.AddWall(at, Sides[(turn + i) % 4]);
                grid.AddWall(at, Sides[(turn + i + 1) % 4]);
                grid.AddTarget(new Target(at, i == 0 ? (RobotColor?)null : inPlay[i % inPlay.Count])); // one for any robot, as on the big board
                taken.Add(at);
            }
            // One stub on each side, as on the big board.
            grid.AddWall(new GridPos(1 + random.Next(Size - 2), 0), Direction.Right);
            grid.AddWall(new GridPos(1 + random.Next(Size - 2), Size - 1), Direction.Left);
            grid.AddWall(new GridPos(0, 1 + random.Next(Size - 2)), Direction.Up);
            grid.AddWall(new GridPos(Size - 1, 1 + random.Next(Size - 2)), Direction.Down);
            if (HasPocket(grid))
                return null;

            var robots = new RobotPositions(GridPos.OffBoard, GridPos.OffBoard, GridPos.OffBoard, GridPos.OffBoard);
            foreach (RobotColor robot in inPlay)
            {
                GridPos at;
                do
                    at = new GridPos(random.Next(Size), random.Next(Size));
                while (taken.Contains(at));
                taken.Add(at);
                robots = robots.With(robot, at);
            }
            return new RoundSetup(grid, robots, random.Next(grid.Targets.Count));
        }

        // Off the edge and never touching another corner.
        private static bool TryPlaceCorner(Random random, List<GridPos> taken, out GridPos at)
        {
            for (int i = 0; i < 60; i++)
            {
                at = new GridPos(1 + random.Next(Size - 2), 1 + random.Next(Size - 2));
                bool clear = true;
                foreach (GridPos other in taken)
                    clear &= Math.Max(Math.Abs(other.X - at.X), Math.Abs(other.Y - at.Y)) >= 2;
                if (clear)
                    return true;
            }
            at = default;
            return false;
        }

        private static bool HasPocket(GridState grid)
        {
            for (int x = 0; x < Size; x++)
            {
                for (int y = 0; y < Size; y++)
                {
                    int blocked = 0;
                    foreach (Direction side in Sides)
                        if (grid.IsBlocked(new GridPos(x, y), side))
                            blocked++;
                    if (blocked >= 3)
                        return true;
                }
            }
            return false;
        }
    }
}
