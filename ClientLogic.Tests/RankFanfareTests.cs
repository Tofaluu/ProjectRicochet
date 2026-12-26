using System.Linq;
using Ricochet.Client.Game;
using SharedLogic;
using Xunit;

namespace ClientLogic.Tests
{
    public class RankFanfareTests
    {
        // The badge leaves the board at these (AppUI.RankMoment).
        private const float RankLeaves = 2.9f, DivisionLeaves = 2.2f;

        [Fact]
        public void EveryRankPlaysInOrderInRangeAndBeforeTheBadgeLeaves()
        {
            for (int level = 1; level < RatingRules.LevelCount; level++)
                Check(RankFanfare.Rank(level), RankLeaves);
            for (int level = 1; level < RatingRules.LevelCount - 1; level++)
                for (int stars = 1; stars <= RatingRules.Divisions; stars++)
                    Check(RankFanfare.Division(level, stars), DivisionLeaves);
        }

        private static void Check(System.Collections.Generic.List<RankFanfare.Note> notes, float leaves)
        {
            Assert.NotEmpty(notes);
            Assert.Equal(notes.Select(n => n.At).OrderBy(at => at), notes.Select(n => n.At));
            Assert.All(notes, n => Assert.InRange(n.Pitch, BoardScale.Lowest, BoardScale.Highest));
            Assert.All(notes, n => Assert.InRange(n.At, 0f, leaves - 0.5f));
            Assert.Contains(notes, n => n.At == RankFanfare.Pop);
        }

        [Fact]
        public void RanksSoundDifferentAndGrow()
        {
            var ranks = Enumerable.Range(1, RatingRules.LevelCount - 1).Select(RankFanfare.Rank).ToList();
            Assert.Equal(ranks.Select(r => r.Count).OrderBy(c => c), ranks.Select(r => r.Count));
            Assert.Equal(ranks.Count, ranks.Select(r => string.Join(" ", r.Select(n => n.Pitch))).Distinct().Count());
            Assert.All(ranks[0], n => Assert.Equal(RobotColor.Green, n.Robot));
            Assert.Equal(4, ranks[3].Select(n => n.Robot).Distinct().Count());
        }

        [Fact]
        public void ADivisionPlaysItsStars()
        {
            for (int stars = 1; stars <= 3; stars++)
                Assert.Equal(stars, RankFanfare.Division(2, stars).Count(n => n.Pitch == 10));
            Assert.All(RankFanfare.Division(1, 2), n => Assert.Equal(RobotColor.Green, n.Robot));
        }
    }
}
