using System;
using Ricochet.Client.Game;
using SharedLogic;
using Xunit;

namespace ClientLogic.Tests
{
    public class BoardSessionTests
    {
        private static readonly RoundSetup Round = BoardGenerator.GenerateRound(new Random(42));
        private static readonly Move[] Shortest = Solver.Solve(Round).Moves;

        private static BoardSession Loaded(bool practice = false)
        {
            var board = new BoardSession();
            board.Load(Round, practice, practice ? 42 : 0);
            return board;
        }

        private static void Play(BoardSession board, Move[] moves)
        {
            foreach (Move move in moves)
            {
                board.Select(move.Robot);
                Assert.True(board.TryMove(move.Direction));
            }
        }

        // The end tune is played from these: jumping to the last move used to leave the others out.
        [Fact]
        public void Stops_HaveEveryMove_AlsoWhenTheReplayJumped()
        {
            BoardSession played = Loaded(practice: true);
            Play(played, Shortest);
            var stops = played.Stops();
            Assert.Equal(Shortest.Length, stops.Count);
            Assert.Equal(Round.Target.Position, stops[^1].At);

            BoardSession board = Loaded(practice: true);
            board.BeginReplay(new ReplaySegment("Your solution", Shortest, 0.6f, isPerfect: true), controllable: true);
            board.SeekReplay(Shortest.Length);
            Assert.Equal(stops, board.Stops());
        }

        [Fact]
        public void ARainbowMini_StartsOnARobotThatIsThere()
        {
            for (int seed = 0; seed < 200; seed++)
            {
                RoundSetup mini = MiniBoard.Generate(new Random(seed), RobotColor.Red);
                if (mini.Target.Robot != null)
                    continue;
                var board = new BoardSession();
                board.Load(mini, practice: true);
                Assert.True(board.IsOnBoard(board.Selected));
                return;
            }
            Assert.Fail("No rainbow target in 200 boards.");
        }

        [Fact]
        public void SelectNext_GoesAlongTheBoard_LeftToRight_TopFirstInAColumn()
        {
            BoardSession board = Loaded();
            RobotPositions robots = board.Robots;
            var expected = new[] { RobotColor.Red, RobotColor.Blue, RobotColor.Green, RobotColor.Yellow };
            Array.Sort(expected, (a, b) => robots[a].X != robots[b].X ? robots[a].X.CompareTo(robots[b].X) : robots[b].Y.CompareTo(robots[a].Y));

            board.Select(expected[0]);
            for (int i = 1; i <= 4; i++)
            {
                board.SelectNext();
                Assert.Equal(expected[i % 4], board.Selected); // wraps from the rightmost to the leftmost
            }
            board.SelectNext(-1);
            Assert.Equal(expected[3], board.Selected);
            board.SelectNext(-1);
            Assert.Equal(expected[2], board.Selected);
        }

        [Fact]
        public void Load_PracticeOrRound()
        {
            BoardSession board = Loaded(practice: true);
            Assert.Equal(BoardMode.Practice, board.Mode);
            Assert.Equal(42, board.Seed);
            Assert.True(board.AcceptsInput);
            Assert.Equal(Round.Target.Robot ?? RobotColor.Red, board.Selected);

            board.Load(Round, practice: false);
            Assert.Equal(BoardMode.Round, board.Mode);
            Assert.Equal(0, board.Seed);
        }

        [Fact]
        public void PlayingTheSolution_SolvesTheBoard_AndUndoUnsolvesIt()
        {
            BoardSession board = Loaded();
            Play(board, Shortest);
            Assert.True(board.IsSolved);
            Assert.Equal(Shortest, board.Moves);
            Assert.False(board.TryMove(Direction.Up)); // nothing more once solved

            Assert.True(board.Undo());
            Assert.False(board.IsSolved);
            Assert.Equal(Shortest.Length - 1, board.Moves.Count);

            board.Reset();
            Assert.Empty(board.Moves);
            Assert.Equal(Round.Robots, board.Robots);
            Assert.False(board.Undo());
        }

        [Fact]
        public void Undo_SelectsTheRobotItMovesBack()
        {
            BoardSession board = Loaded();
            Play(board, Shortest);
            Move last = Shortest[Shortest.Length - 1];
            board.Select((RobotColor)(((int)last.Robot + 1) % Robot.Count));

            Assert.True(board.Undo());
            Assert.Equal(last.Robot, board.Selected);
        }

        [Fact]
        public void Replay_LocksTheBoardUntilTheNextOne()
        {
            BoardSession board = Loaded();
            board.TryMove(Direction.Up);
            board.BeginReplay(new ReplaySegment("Bob's solution", Shortest, 1f));
            Assert.Equal(BoardMode.PlayerReplay, board.Mode);
            Assert.Empty(board.Moves); // starts from the round's start
            Assert.False(board.AcceptsInput);

            while (board.ReplayStep < Shortest.Length)
                board.ReplayNextMove();
            Assert.Equal(Shortest, board.Moves);

            board.BeginReplay(new ReplaySegment("Shortest possible", Shortest, 0.6f, isShortest: true));
            Assert.Equal(BoardMode.ShortestReplay, board.Mode);
            board.FinishReplays(lockUntilNextBoard: true);
            Assert.True(board.ReplayFinished);
            Assert.Equal(BoardMode.ShortestReplay, board.Mode);
            Assert.False(board.AcceptsInput);

            board.Load(Round, practice: false);
            Assert.Equal(BoardMode.Round, board.Mode);
            Assert.True(board.AcceptsInput);
        }

        [Fact]
        public void SeekReplay_GoesToAnyMove_AlongTheReplaysPath()
        {
            BoardSession board = Loaded(practice: true);
            board.BeginReplay(new ReplaySegment("Your solution", Shortest, 0.6f), controllable: true);
            RobotPositions[] path = board.ReplayPath();
            Assert.Equal(Shortest.Length + 1, path.Length);
            foreach (int step in new[] { Shortest.Length, 1, Shortest.Length - 1, 0, 2 })
            {
                board.SeekReplay(step);
                Assert.Equal(step, board.ReplayStep);
                Assert.Equal(step, board.Moves.Count);
                Assert.Equal(step == Shortest.Length, board.ReplayFinished);
                for (int r = 0; r < Robot.Count; r++)
                    Assert.Equal(path[step][(RobotColor)r], board.Robots[(RobotColor)r]);
            }
        }

        [Fact]
        public void OnlyAReplayThatDoesNotLockCanBeStopped()
        {
            BoardSession board = Loaded();
            board.BeginReplay(new ReplaySegment("Your solution", Shortest, 0.6f), controllable: true);
            Assert.True(board.CanStopReplay);
            board.BeginReplay(new ReplaySegment("Your solution", Shortest, 0.6f), controllable: true, locksAtEnd: true);
            Assert.False(board.CanStopReplay);
            board.BeginReplay(new ReplaySegment("Bob's solution", Shortest, 1f));
            Assert.False(board.CanStopReplay);
        }

        [Theory]
        [InlineData(0, 0, 8, 8, 0)] // all fit
        [InlineData(0, 8, 8, 8, 0)]
        [InlineData(0, 4, 30, 10, 0)]
        [InlineData(0, 10, 30, 10, 1)] // at the end: on by one, so the next move shows
        [InlineData(5, 6, 30, 10, 4)]
        [InlineData(0, 30, 30, 10, 20)]
        [InlineData(20, 0, 30, 10, 0)]
        public void FirstShown_FollowsTheMove(int first, int step, int count, int room, int expected) =>
            Assert.Equal(expected, ReplaySegment.FirstShown(first, step, count, room));

        [Theory]
        [InlineData("Your solution", false, "your solution")]
        [InlineData("Bob's solution", false, "Bob's solution")]
        [InlineData("Shortest possible", true, "shortest solution")]
        public void ReplayName_ReadsAfterReplay(string label, bool shortest, string expected) =>
            Assert.Equal(expected, new ReplaySegment(label, Shortest, 1f, shortest).Name);

        [Fact]
        public void UnlockedReplay_StaysShown_ThenTheFirstMoveStartsFresh()
        {
            BoardSession board = Loaded(practice: true);
            board.BeginReplay(new ReplaySegment("Shortest solution", Shortest, 0.6f, isShortest: true));
            while (board.ReplayStep < Shortest.Length)
                board.ReplayNextMove();
            board.FinishReplays(lockUntilNextBoard: false);
            Assert.Equal(BoardMode.ShortestReplay, board.Mode);
            Assert.True(board.AcceptsInput);

            // The replayed moves aren't the player's: the first move starts again from the round's start.
            Assert.True(board.TryMove(Direction.Up));
            Assert.Equal(BoardMode.Practice, board.Mode);
            Assert.Single(board.Moves);
            Assert.False(board.IsSolved);
        }

        [Fact]
        public void UnlockedReplay_UndoOrReset_GoesBackToTheStart()
        {
            BoardSession board = Loaded(practice: true);
            board.BeginReplay(new ReplaySegment("Shortest solution", Shortest, 0.6f, isShortest: true));
            while (board.ReplayStep < Shortest.Length)
                board.ReplayNextMove();
            board.FinishReplays(lockUntilNextBoard: false);

            Assert.True(board.Undo());
            Assert.Equal(BoardMode.Practice, board.Mode);
            Assert.Empty(board.Moves);
            Assert.Equal(Round.Robots, board.Robots);
        }

        [Fact]
        public void ControllableReplay_StepsBackAndForth()
        {
            BoardSession board = Loaded(practice: true);
            board.BeginReplay(new ReplaySegment("Shortest solution", Shortest, 0.6f, isShortest: true), controllable: true);
            Assert.True(board.CanControlReplay);
            Assert.False(board.ReplayStepBack()); // nothing before the start

            board.SetReplayPaused(true);
            Assert.True(board.ReplayPaused);
            Assert.True(board.ReplayStepForward());
            Assert.True(board.ReplayStepForward());
            RobotPositions afterTwo = board.Robots;
            Assert.True(board.ReplayStepForward());
            Assert.True(board.ReplayStepBack());
            Assert.Equal(2, board.ReplayStep);
            Assert.Equal(afterTwo, board.Robots);
            Assert.Equal(2, board.Moves.Count);
            Assert.Equal(Shortest[1].Robot, board.Selected);

            // To the end: finished and held like a replay that played out, so a move starts the player's own try.
            while (board.ReplayStepForward()) { }
            Assert.True(board.ReplayFinished);
            Assert.True(board.IsHoldingReplay);
            Assert.Equal(Shortest, board.Moves);

            // Back from the end: into the replay again (not held, no input until it's finished).
            Assert.True(board.ReplayStepBack());
            Assert.False(board.ReplayFinished);
            Assert.False(board.AcceptsInput);
            while (board.ReplayStepBack()) { }
            Assert.Equal(Round.Robots, board.Robots);
            Assert.Empty(board.Moves);
        }

        [Fact]
        public void ControllableLockedReplay_StaysLockedWhenSteppedToTheEnd()
        {
            // E.g. the player's own perfect daily solution: steppable, but the board never takes moves again.
            BoardSession board = Loaded();
            board.BeginReplay(new ReplaySegment("Your solution", Shortest, 0.6f), controllable: true, locksAtEnd: true);
            while (board.ReplayStepForward()) { }
            Assert.True(board.ReplayFinished);
            Assert.False(board.IsHoldingReplay);
            Assert.False(board.AcceptsInput);
            Assert.True(board.CanControlReplay);
            Assert.True(board.ReplayStepBack()); // still steppable
        }

        [Fact]
        public void LockedReplay_CantBeControlled()
        {
            BoardSession board = Loaded();
            board.BeginReplay(new ReplaySegment("Bob's solution", Shortest, 1f));
            Assert.False(board.CanControlReplay);
            board.SetReplayPaused(true);
            Assert.False(board.ReplayPaused);
            Assert.False(board.ReplayStepForward());
            board.ReplayNextMove();
            Assert.False(board.ReplayStepBack());
            Assert.Equal(1, board.ReplayStep);
        }

        [Fact]
        public void Countdown_BlocksInputUntilTheNextBoard()
        {
            BoardSession board = Loaded();
            board.StartCountdown(now: 5f, seconds: 3f, caption: "Round 2 starts in");
            Assert.False(board.AcceptsInput);
            Assert.Equal(1f, board.CountdownLeft(7f));
            Assert.Equal(0f, board.CountdownLeft(9f));

            board.Load(Round, practice: false);
            Assert.False(board.IsCountingDown);
            Assert.True(board.AcceptsInput);
        }

        [Fact]
        public void EndedRound_IsLockedWithoutAReplay()
        {
            BoardSession board = Loaded();
            board.EndRound();
            Assert.Equal(BoardMode.RoundOver, board.Mode);
            Assert.False(board.AcceptsInput);

            board.BeginReplay(new ReplaySegment("Bob's solution", Shortest, 1f));
            Assert.Equal(BoardMode.PlayerReplay, board.Mode); // a replay shows over it

            board.Load(Round, practice: false);
            Assert.Equal(BoardMode.Round, board.Mode);
        }
    }
}
