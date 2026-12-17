using System;
using Ricochet.Client.Game;
using SharedLogic;
using Xunit;

namespace ClientLogic.Tests
{
    public class ShareCardTests
    {
        private static readonly RoundSetup Round = BoardGenerator.GenerateRound(new Random(3));

        private static DailyState Solved(int moves, int shortest, int streak)
        {
            var solution = new Move[moves];
            for (int i = 0; i < moves; i++)
                solution[i] = new Move(i % 2 == 0 ? RobotColor.Red : RobotColor.Blue, Direction.Up);
            var daily = new DailyState();
            daily.OnLoaded(new DailyPuzzleInfo
            {
                Number = 62, Date = "2026-12-17", Board = BoardCodec.Encode(Round), ShortestLength = shortest,
                SecondsUntilNext = 3600, BestMoves = moves, BestSeconds = 134, BestSolution = MoveCodec.Encode(solution), Streak = streak,
            }, now: 0f);
            return daily;
        }

        [Fact]
        public void ReadsTheResult()
        {
            ShareCard card = ShareCard.ForDaily(Solved(9, 9, 5), "https://ricochet.thomasliu.dev");
            Assert.Equal("No. 62 · Thu, Dec 17", card.Title);
            Assert.Equal("9/9", card.Score);
            Assert.Equal("Perfect", card.Badge);
            Assert.Equal("2:14 · 5-day streak", card.Detail);
            Assert.Equal("ricochet.thomasliu.dev", card.Link);
            Assert.Equal(new[] { 0, 1, 0, 1, 0, 1, 0, 1, 0 }, card.Moves);
        }

        [Fact]
        public void NotPerfect_HasNoBadge()
        {
            ShareCard card = ShareCard.ForDaily(Solved(11, 9, 0), "https://ricochet.thomasliu.dev");
            Assert.Equal("11/9", card.Score);
            Assert.Equal("", card.Badge);
            Assert.Equal("2:14", card.Detail);
        }

        [Fact]
        public void CarriesTheStartingBoard()
        {
            ShareCard card = ShareCard.ForDaily(Solved(9, 9, 1), "x");
            Assert.Equal(16, card.Size);
            Assert.Equal(Round.Grid.Targets.Count * 3, card.Targets.Length);
            Assert.Equal(Round.TargetIndex, card.Active);
            GridPos blue = Round.Robots[RobotColor.Blue];
            Assert.Equal(blue.X, card.Robots[2]);
            Assert.Equal(blue.Y, card.Robots[3]);
            GridPos target = Round.Target.Position;
            Assert.Equal((int)Round.Grid.GetWalls(target), card.Walls[target.Y * 16 + target.X]);
        }
    }
}
