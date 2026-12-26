using SharedLogic;

namespace SharedLogic.Tests;

public class MiniBoardTests
{
    [Fact]
    public void ARobotThatSitsOut_SurvivesTheWire_AndNeverMoves()
    {
        for (int seed = 0; seed < 40; seed++)
        {
            var sitsOut = (RobotColor)(seed % 4);
            RoundSetup made = MiniBoard.Generate(new Random(seed), sitsOut);
            RoundSetup board = BoardCodec.Decode(BoardCodec.Encode(made));
            Assert.Equal(made.Robots, board.Robots);
            Assert.Equal(GridPos.OffBoard, board.Robots[sitsOut]);
            Assert.False(GameRules.TryMove(board.Grid, board.Robots, new Move(sitsOut, Direction.Up), out RobotPositions after));
            Assert.Equal(board.Robots, after);
        }
    }

    // Against a plain breadth-first search, which knows nothing of the solver's shortcuts.
    [Fact]
    public void TheSolverFindsTheShortest_WithARobotMissing()
    {
        for (int seed = 0; seed < 60; seed++)
        {
            RoundSetup board = MiniBoard.Generate(new Random(seed), (RobotColor)(seed % 4));
            SolverResult result = Solver.Solve(board, maxMoves: 6);
            Assert.Equal(BreadthFirst(board, 6), result.Solved ? result.Moves.Length : -1);
            if (result.Solved)
                Assert.Equal(SolutionResult.Valid, GameRules.ValidateSolution(board.Grid, board.Robots, board.Target, result.Moves));
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(10)]
    public void FindsABoardOfTheLength(int moves)
    {
        RoundSetup board = MiniBoard.Find(moves, new Random(moves), RobotColor.Blue, out Move[] shortest);
        Assert.Equal(moves, shortest.Length);
        if (moves >= 5)
            Assert.True(Solver.FewestRobots(board, moves) >= 2);
    }

    [Fact]
    public void EveryBoardHasOneTargetForAnyRobot()
    {
        int rainbow = 0;
        for (int seed = 0; seed < 200; seed++)
        {
            RoundSetup board = BoardCodec.Decode(BoardCodec.Encode(MiniBoard.Generate(new Random(seed), (RobotColor)(seed % 4))));
            Assert.Single(board.Grid.Targets, t => t.Robot == null);
            if (board.Target.Robot == null)
                rainbow++;
        }
        Assert.InRange(rainbow, 5, 60);
    }

    private static int BreadthFirst(RoundSetup board, int most)
    {
        var seen = new HashSet<RobotPositions> { board.Robots };
        var frontier = new List<RobotPositions> { board.Robots };
        for (int depth = 1; depth <= most; depth++)
        {
            var next = new List<RobotPositions>();
            foreach (RobotPositions robots in frontier)
                for (int r = 0; r < 4; r++)
                    for (int d = 0; d < 4; d++)
                    {
                        if (!GameRules.TryMove(board.Grid, robots, new Move((RobotColor)r, (Direction)d), out RobotPositions after))
                            continue;
                        if (board.Target.AcceptsRobot((RobotColor)r) && after[(RobotColor)r] == board.Target.Position)
                            return depth;
                        if (seen.Add(after))
                            next.Add(after);
                    }
            frontier = next;
        }
        return -1;
    }
}
