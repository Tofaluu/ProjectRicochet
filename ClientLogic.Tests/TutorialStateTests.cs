using System.Collections.Generic;
using System.Linq;
using Ricochet.Client.Game;
using SharedLogic;
using Xunit;

namespace ClientLogic.Tests
{
    public class TutorialStateTests
    {
        private static Move M(RobotColor robot, Direction direction) => new Move(robot, direction);
        private static readonly RobotColor G = RobotColor.Green, R = RobotColor.Red, Y = RobotColor.Yellow;

        private static RobotPositions After(RoundSetup round, params Move[] moves)
        {
            RobotPositions robots = round.Robots;
            foreach (Move move in moves)
                Assert.True(GameRules.TryMove(round.Grid, robots, move, out robots));
            return robots;
        }

        private static bool IsSolved(RoundSetup round, Move[] moves) =>
            GameRules.ValidateSolution(round.Grid, round.Robots, round.Target, moves) == SolutionResult.Valid;

        // Every shortest solution moving only the given robots, by breadth-first search (the solver can't take robots
        // that stand off the board, so the lessons are checked with the game's own rules).
        private static List<Move[]> Shortest(RoundSetup round, RobotColor[] movable, int maxMoves)
        {
            var frontier = new List<(RobotPositions, Move[])> { (round.Robots, new Move[0]) };
            var seen = new HashSet<RobotPositions> { round.Robots };
            for (int depth = 1; depth <= maxMoves; depth++)
            {
                var next = new List<(RobotPositions, Move[])>();
                var found = new List<Move[]>();
                foreach ((RobotPositions robots, Move[] path) in frontier)
                    foreach (RobotColor robot in movable)
                        for (int d = 0; d < 4; d++)
                        {
                            var move = new Move(robot, (Direction)d);
                            if (!GameRules.TryMove(round.Grid, robots, move, out RobotPositions after))
                                continue;
                            Move[] path2 = path.Append(move).ToArray();
                            if (IsSolved(round, path2))
                                found.Add(path2);
                            else if (seen.Add(after))
                                next.Add((after, path2));
                        }
                if (found.Count > 0)
                    return found;
                frontier = next;
            }
            return new List<Move[]>();
        }

        private static RobotColor[] OnBoard(RoundSetup round) =>
            new[] { RobotColor.Red, RobotColor.Blue, RobotColor.Green, RobotColor.Yellow }.Where(r => round.Grid.IsInBounds(round.Robots[r])).ToArray();

        [Theory]
        [InlineData(1, 1)]
        [InlineData(2, 2)]
        [InlineData(3, 3)]
        [InlineData(4, 3)]
        public void EachLesson_IsSolvedInItsBestMoves(int lesson, int best)
        {
            RoundSetup round = TutorialState.Board(lesson);
            Assert.Equal(8, round.Grid.Width);
            List<Move[]> shortest = Shortest(round, OnBoard(round), 8);
            Assert.NotEmpty(shortest);
            Assert.Equal(best, shortest[0].Length);
        }

        [Fact]
        public void LessonFour_NeedsYellow_AndGreenAloneTakesSix()
        {
            RoundSetup round = TutorialState.Board(4);
            List<Move[]> best = Shortest(round, OnBoard(round), 4);
            Assert.All(best, s => Assert.Contains(s, m => m.Robot == Y));
            Assert.Equal(new[] { M(Y, Direction.Left), M(G, Direction.Down), M(G, Direction.Right) }, Assert.Single(best));
            Assert.Equal(6, Shortest(round, new[] { G }, 8)[0].Length);
        }

        [Fact]
        public void UnusedRobots_StandOffTheBoard()
        {
            Assert.Equal(new[] { G }, OnBoard(TutorialState.Board(1)));
            Assert.Equal(new[] { R, G }, OnBoard(TutorialState.Board(3)));
            Assert.Equal(new[] { G, Y }, OnBoard(TutorialState.Board(4)));
        }

        [Fact]
        public void LessonOne_HintsTheSlide_ThenSays_ItStops()
        {
            var t = new TutorialState();
            t.Start();
            Assert.Equal(M(G, Direction.Right), t.Hint);
            Assert.Equal("Tap the dot and I’ll slide!", t.Line(touch: true));
            Assert.Equal("Click the dot and I’ll slide!", t.Line(touch: false));

            t.Update(After(t.Round, M(G, Direction.Right)), 1, true);
            Assert.True(t.Solved);
            Assert.Null(t.Hint);
            Assert.Equal("No brakes! Only\u00A0walls\u00A0stop\u00A0me", t.Line(true));
        }

        [Fact]
        public void AWrongMove_GoesAstray()
        {
            var t = new TutorialState();
            t.Start();
            Assert.True(t.Update(After(t.Round, M(G, Direction.Down)), 1, false));
            Assert.True(t.WentAstray);
            Assert.Equal("Oops, not that way!", t.Line(true));
            t.Update(t.Round.Robots, 0, false); // the move is taken back
            Assert.False(t.WentAstray);
            Assert.Equal(M(G, Direction.Right), t.Hint);
        }

        [Fact]
        public void LessonTwo_DownThenRight()
        {
            var t = new TutorialState();
            t.Start();
            t.NextLesson();
            Assert.Equal(M(G, Direction.Down), t.Hint);
            t.Update(After(t.Round, M(G, Direction.Down)), 1, false);
            Assert.Equal(M(G, Direction.Right), t.Hint);
            Assert.Equal("Now right", t.Line(true));
            t.Update(After(t.Round, M(G, Direction.Down), M(G, Direction.Right)), 2, true);
            Assert.Equal("Lined up and in!", t.Line(true));
        }

        [Fact]
        public void LessonThree_MissesFirst_ThenUsesRedAsTheWall()
        {
            var t = new TutorialState();
            t.Start();
            t.NextLesson();
            t.NextLesson();
            RoundSetup round = t.Round;
            Assert.Equal(M(G, Direction.Right), t.Hint);
            Assert.False(t.AsksToPick(R)); // the first one is picked for them

            t.Update(After(round, M(G, Direction.Right)), 1, false);
            Assert.True(t.Overshooting);
            Assert.Null(t.Hint);
            Assert.Equal("Whoosh! Too far. Tap\u00A0Undo", t.Line(true));
            Assert.Equal("Whoosh! Too far. Click\u00A0Undo", t.Line(false));

            t.Update(round.Robots, 0, false); // undo
            Assert.Equal(M(R, Direction.Up), t.Hint);
            Assert.True(t.AsksToPick(G)); // green is still selected
            Assert.Equal(R, t.Speaker);
            Assert.Equal("I can help! Tap\u00A0me", t.Line(true, G));
            Assert.Equal("I can help! Click\u00A0me", t.Line(false, G));
            Assert.False(t.AsksToPick(R));
            Assert.Equal("Now send me up", t.Line(true, R));

            t.Update(After(round, M(R, Direction.Up)), 1, false);
            Assert.Equal(M(G, Direction.Right), t.Hint);
            Assert.Equal(G, t.Speaker);
            Assert.Equal("My turn! Tap\u00A0me", t.Line(true, R));
            Assert.Equal("Thanks, Red! Now right", t.Line(true, G));
            t.Update(After(round, M(R, Direction.Up), M(G, Direction.Right)), 2, false);
            Assert.Equal(M(G, Direction.Down), t.Hint);
            Assert.Equal("Now down", t.Line(true));
            Move[] solution = { M(R, Direction.Up), M(G, Direction.Right), M(G, Direction.Down) };
            Assert.True(IsSolved(round, solution));
            t.Update(After(round, solution), 3, true);
            Assert.Equal("Robots make good walls too!", t.Line(true));
        }

        [Fact]
        public void LessonThree_RedFirst_SkipsTheMiss()
        {
            var t = new TutorialState();
            t.Start();
            t.NextLesson();
            t.NextLesson();
            t.Update(After(t.Round, M(R, Direction.Up)), 1, false);
            Assert.Equal(M(G, Direction.Right), t.Hint);
            Assert.False(t.WentAstray);
        }

        [Fact]
        public void LessonFour_NoHints_ThenShowMe_AfterFiveMoves()
        {
            var t = new TutorialState();
            t.Start();
            for (int i = 0; i < 3; i++)
                t.NextLesson();
            Assert.Equal(4, t.Lesson);
            Assert.Null(t.Hint);
            Assert.Equal("Your turn! Best\u00A0is\u00A03\u00A0moves", t.Line(true));
            Assert.False(t.CanShowMe);

            // Wandering never counts as astray here; after 5 moves the answer is offered.
            t.Update(t.Round.Robots, 4, false);
            Assert.False(t.WentAstray);
            Assert.False(t.CanShowMe);
            t.Update(t.Round.Robots, 5, false);
            Assert.True(t.CanShowMe);

            t.ShowMe();
            t.Update(t.Round.Robots, 0, false);
            Assert.False(t.CanShowMe);
            Assert.Equal(M(Y, Direction.Left), t.Hint);
            Assert.Equal("Send me left first", t.Line(true));
            Assert.Equal(Y, t.Speaker);
            t.Update(After(t.Round, M(Y, Direction.Left)), 1, false);
            Assert.Equal("Now send me down", t.Line(true));
            t.Update(After(t.Round, M(Y, Direction.Left), M(G, Direction.Down)), 2, false);
            Assert.Equal(M(G, Direction.Right), t.Hint);
        }

        [Fact]
        public void LessonFour_SolvedLong_OffersShowMe_SolvedBest_DoesNot()
        {
            var t = new TutorialState();
            t.Start();
            for (int i = 0; i < 3; i++)
                t.NextLesson();
            t.Update(t.Round.Robots, 3, true);
            Assert.Equal("3\u00A0moves! Can’t\u00A0beat\u00A0that", t.Line(true));
            Assert.False(t.CanShowMe);
            t.Update(t.Round.Robots, 4, true);
            Assert.Equal("Solved in 4! Best\u00A0is\u00A03\u00A0moves", t.Line(true));
            Assert.True(t.CanShowMe);
        }

        [Fact]
        public void AfterLessonFour_TheDoneScreen()
        {
            var t = new TutorialState();
            t.Start();
            for (int i = 0; i < 4; i++)
                t.NextLesson();
            Assert.True(t.IsDone);
            Assert.Null(t.Round);
            Assert.Equal("Fewest moves wins!", t.Line(true));
        }

        [Fact]
        public void Session_NeverSelectsARobotOffTheBoard()
        {
            var board = new BoardSession();
            board.Load(TutorialState.Board(4), practice: true);
            Assert.Equal(G, board.Selected);
            board.Select(R);
            Assert.Equal(G, board.Selected);
            board.SelectNext();
            Assert.Equal(Y, board.Selected);
            board.SelectNext();
            Assert.Equal(G, board.Selected);
            Assert.False(board.IsOnBoard(RobotColor.Blue));
        }
    }
}
