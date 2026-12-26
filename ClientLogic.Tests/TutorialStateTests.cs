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
        [InlineData(3, 2)]
        [InlineData(4, 3)]
        [InlineData(5, 2)]
        [InlineData(6, 1)]
        public void EachLesson_IsSolvedInItsBestMoves(int lesson, int best)
        {
            RoundSetup round = TutorialState.Board(lesson);
            Assert.Equal(lesson == 6 ? 16 : 8, round.Grid.Width);
            List<Move[]> shortest = Shortest(round, OnBoard(round), 8);
            Assert.NotEmpty(shortest);
            Assert.Equal(best, shortest[0].Length);
        }

        [Fact]
        public void OnYourOwn_OneClearIdeaEach()
        {
            RoundSetup line = TutorialState.Board(3), clear = TutorialState.Board(5);
            Assert.Equal(new[] { M(G, Direction.Left), M(G, Direction.Up) }, Assert.Single(Shortest(line, OnBoard(line), 3)));
            // Yellow may go either way.
            List<Move[]> ways = Shortest(clear, OnBoard(clear), 3);
            Assert.Equal(2, ways.Count);
            Assert.All(ways, w => Assert.Equal((Y, M(G, Direction.Right)), (w[0].Robot, w[1])));
        }

        // Wherever the player wanders, the target can still be reached.
        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        [InlineData(5)]
        public void NoDeadEnds(int lesson)
        {
            RoundSetup round = TutorialState.Board(lesson);
            var seen = new HashSet<RobotPositions> { round.Robots };
            var left = new Stack<RobotPositions>(seen);
            while (left.Count > 0)
            {
                RobotPositions at = left.Pop();
                Assert.NotEmpty(Shortest(new RoundSetup(round.Grid, at, 0), OnBoard(round), 8));
                foreach (RobotColor robot in OnBoard(round))
                    for (int d = 0; d < 4; d++)
                        if (GameRules.TryMove(round.Grid, at, new Move(robot, (Direction)d), out RobotPositions after)
                            && after[G] != round.Target.Position && seen.Add(after))
                            left.Push(after);
            }
        }

        [Fact]
        public void UnusedRobots_StandOffTheBoard()
        {
            Assert.Equal(new[] { G }, OnBoard(TutorialState.Board(1)));
            Assert.Equal(new[] { G }, OnBoard(TutorialState.Board(3)));
            Assert.Equal(new[] { R, G }, OnBoard(TutorialState.Board(4)));
            Assert.Equal(new[] { G, Y }, OnBoard(TutorialState.Board(5)));
            Assert.Equal(4, OnBoard(TutorialState.Board(6)).Length);
        }

        [Fact]
        public void LessonOne_HintsTheSlide_ThenSays_ItStops()
        {
            var t = new TutorialState();
            t.Start();
            Assert.Equal(M(G, Direction.Right), t.Hint);
            Assert.Equal("I only stop at walls! Tap the triangle to slide me there", t.Line(touch: true));
            Assert.Equal("I only stop at walls! Click the triangle to slide me there, or press\u00A0D", t.Line(touch: false));

            t.Update(After(t.Round, M(G, Direction.Right)), 1, true);
            Assert.True(t.Solved);
            Assert.Null(t.Hint);
            Assert.Equal("Wheee! No\u00A0brakes!", t.Line(true));
        }

        [Fact]
        public void LessonOne_LetsThemRoam_AndLeadsBack()
        {
            var t = new TutorialState();
            t.Start();
            RobotPositions robots = After(t.Round, M(G, Direction.Up));
            int moves = 1;
            t.Update(robots, moves, false);
            Assert.False(t.WentAstray);
            Assert.Equal("I slide until something stops me! Follow\u00A0the\u00A0dot", t.Line(true));
            while (robots[G] != t.Round.Target.Position)
            {
                Assert.True(GameRules.TryMove(t.Round.Grid, robots, t.Hint.Value, out robots));
                t.Update(robots, ++moves, robots[G] == t.Round.Target.Position);
            }
            Assert.InRange(moves, 2, 6);
            Assert.True(t.Solved);
        }

        [Fact]
        public void AWrongMove_GoesAstray()
        {
            var t = At(2);
            Assert.True(t.Update(After(t.Round, M(G, Direction.Right)), 1, false));
            Assert.True(t.WentAstray);
            Assert.Equal("Oops, let’s try that again", t.Line(true));
            t.Update(t.Round.Robots, 0, false); // the move is taken back
            Assert.False(t.WentAstray);
            Assert.Equal(M(G, Direction.Down), t.Hint);
        }

        private static TutorialState At(int lesson)
        {
            var t = new TutorialState();
            t.Start();
            while (t.Lesson < lesson)
                t.NextLesson();
            return t;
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
            Assert.True(t.HintIsSwipe);
            Assert.Equal("Now swipe me right", t.Line(true));
            Assert.Equal("Now right\u00A0(D)", t.Line(false));
            t.Update(After(t.Round, M(G, Direction.Down), M(G, Direction.Right)), 2, true);
            Assert.Equal("Lined up and in!", t.Line(true));
        }

        [Fact]
        public void LessonFour_MissesFirst_ThenUsesRedAsTheWall()
        {
            var t = At(4);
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
            Assert.Equal("I can help! Click me, or press\u00A0Tab", t.Line(false, G));
            Assert.False(t.AsksToPick(R));
            Assert.Equal("Now send me up", t.Line(true, R));

            t.Update(After(round, M(R, Direction.Up)), 1, false);
            Assert.Equal(M(G, Direction.Right), t.Hint);
            Assert.Equal(G, t.Speaker);
            Assert.Equal("My turn! Tap\u00A0me", t.Line(true, R));
            Assert.Equal("My turn! Click\u00A0me\u00A0(Tab)", t.Line(false, R));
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
        public void LessonFour_RedFirst_SkipsTheMiss()
        {
            var t = At(4);
            t.Update(After(t.Round, M(R, Direction.Up)), 1, false);
            Assert.Equal(M(G, Direction.Right), t.Hint);
            Assert.False(t.WentAstray);
        }

        [Theory]
        [InlineData(0, 11f, true, false)]
        [InlineData(2, 3f, true, false)]
        [InlineData(0, 21f, true, true)]
        [InlineData(3, 3f, true, true)]
        [InlineData(1, 3f, false, false)]
        public void OnYourOwn_ANudgeThenShowMe(int moves, float seconds, bool nudge, bool showMe)
        {
            foreach (int lesson in new[] { 3, 5, 6 })
            {
                TutorialState t = At(lesson);
                t.Update(t.Round.Robots, moves, false, seconds);
                Assert.Null(t.Hint);
                Assert.False(t.WentAstray);
                Assert.Equal((nudge, showMe), (t.Nudging, t.CanShowMe));
            }
        }

        [Fact]
        public void LessonFive_YellowAsksToBeMoved()
        {
            TutorialState t = At(5);
            Assert.Equal("Your turn! Yellow’s in my\u00A0way", t.Line(true, G));
            Assert.Null(t.Beckoning(G));
            t.Update(After(t.Round, M(Y, Direction.Down)), 1, false, 2f); // a quick player hears it too
            Assert.Equal("All clear! Now me", t.Line(true, Y));
            t.Update(t.Round.Robots, 0, false, 11f);
            Assert.Equal((Y, Y), (t.Speaker, t.Beckoning(G)));
            Assert.Null(t.Beckoning(Y));
            Assert.Equal("Psst, move me out of the way", t.Line(true, G));
            t.Update(After(t.Round, M(Y, Direction.Up)), 1, false, 12f);
            Assert.Equal(G, t.Speaker);
            Assert.Equal("All clear! Now me", t.Line(true, Y));
            t.Update(After(t.Round, M(Y, Direction.Right), M(G, Direction.Up)), 2, false, 13f);
            Assert.Equal("Tricky! Try Reset, then move me first", t.Line(true, G));
        }

        [Fact]
        public void LessonFive_ShowMe_AsksForEachRobot()
        {
            TutorialState t = At(5);
            t.ShowMe();
            t.Update(t.Round.Robots, 0, false, 30f);
            Assert.False(t.CanShowMe);
            Assert.Equal(Y, t.Hint?.Robot);
            Assert.Equal("I can help! Tap\u00A0me", t.Line(true, G));
            Assert.StartsWith("Send me ", t.Line(true, Y));
            t.Update(After(t.Round, M(Y, Direction.Up)), 1, false, 31f);
            Assert.Equal(M(G, Direction.Right), t.Hint);
            Assert.Equal("My turn! Tap\u00A0me", t.Line(true, Y));
            Assert.Equal("Send me right\u00A0(D)", t.Line(false, G));
        }

        [Fact]
        public void LessonSix_AnyRobot_OnlyBlueGoesStraightIn()
        {
            TutorialState t = At(6);
            RobotColor blue = RobotColor.Blue;
            Assert.Null(t.Round.Target.Robot);
            Assert.Equal(new[] { M(blue, Direction.Up) }, Assert.Single(Shortest(t.Round, OnBoard(t.Round), 1)));
            Assert.Equal(R, t.Speaker);
            Assert.Equal("Big board! Rainbow means any of us. Who needs 1\u00A0move?", t.Line(true, R));
            Assert.Null(t.Beckoning(R));
            t.Update(t.Round.Robots, 0, false, 11f);
            Assert.Equal((blue, blue), (t.Speaker, t.Beckoning(R)));
            Assert.Equal("Psst, I can get there!", t.Line(true, R));

            t.ShowMe();
            t.Update(t.Round.Robots, 0, false, 21f);
            Assert.Equal(M(blue, Direction.Up), t.Hint);
            Assert.Equal("I can help! Tap\u00A0me", t.Line(true, R));
            Assert.Equal("Send me up\u00A0(W)", t.Line(false, blue));
            t.Update(After(t.Round, M(blue, Direction.Up)), 1, true, 22f);
            Assert.Equal(blue, t.Speaker);
            Assert.Equal("1\u00A0move! Can’t\u00A0beat\u00A0that", t.Line(true, blue));
            t.Update(After(t.Round, M(blue, Direction.Up)), 3, true, 22f);
            Assert.Equal("Solved in 3! Best\u00A0is\u00A01\u00A0move", t.Line(true, blue));
        }

        [Fact]
        public void SolvedLong_OffersShowMe_SolvedBest_DoesNot()
        {
            TutorialState t = At(5);
            t.Update(t.Round.Robots, 2, true, 60f);
            Assert.Equal("2\u00A0moves! Can’t\u00A0beat\u00A0that", t.Line(true));
            Assert.False(t.CanShowMe);
            t.Update(t.Round.Robots, 4, true);
            Assert.Equal("Solved in 4! Best\u00A0is\u00A02\u00A0moves", t.Line(true));
            Assert.True(t.CanShowMe);
        }

        [Fact]
        public void AfterTheLastLesson_TheDoneScreen()
        {
            TutorialState t = At(TutorialState.LessonCount + 1);
            Assert.True(t.IsDone);
            Assert.Null(t.Round);
            Assert.Equal("Fewest moves wins!", t.Line(true));
        }

        [Fact]
        public void TheChime_ANotePerRobot_ThenAChord()
        {
            List<RankFanfare.Note> notes = TutorialChime.Notes();
            Assert.Equal(notes.OrderBy(n => n.At), notes);
            Assert.Equal(new[] { R, RobotColor.Blue, G, Y }, notes.Take(4).Select(n => n.Robot));
            Assert.All(notes, n => Assert.InRange(n.Pitch, BoardScale.Lowest, BoardScale.Highest));
            Assert.All(notes.Skip(4), n => Assert.True(n.At >= TutorialChime.AllHop));
        }

        // "Press Tab" must land on the robot that asks for it.
        [Theory]
        [InlineData(4, 1)]
        [InlineData(5, 1)]
        [InlineData(6, 1)]
        public void Tab_PicksTheRobotThatAsks(int lesson, int presses)
        {
            TutorialState t = At(lesson);
            var board = new BoardSession();
            board.Load(t.Round, practice: true);
            if (lesson == 4)
                t.Update(After(t.Round, M(G, Direction.Right)), 1, false);
            else
                t.ShowMe();
            t.Update(t.Round.Robots, 0, false);
            for (int i = 0; i < presses; i++)
                board.SelectNext();
            Assert.Equal(t.Hint?.Robot, board.Selected);
        }

        [Fact]
        public void Session_NeverSelectsARobotOffTheBoard()
        {
            var board = new BoardSession();
            board.Load(TutorialState.Board(5), practice: true);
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
