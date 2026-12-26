using System.Collections.Generic;
using System.Linq;
using Ricochet.Client.Game;
using SharedLogic;
using Xunit;

namespace ClientLogic.Tests
{
    public class RankFanfareTests
    {
        private static IEnumerable<RankFanfare.Tune> Ranks => Enumerable.Range(1, RatingRules.LevelCount - 1).Select(RankFanfare.Rank);
        private static IEnumerable<RankFanfare.Tune> Divisions =>
            from level in Enumerable.Range(1, RatingRules.LevelCount - 2) from stars in new[] { 2, 3 } select RankFanfare.Division(level, stars);

        [Fact]
        public void EveryTunePlaysInOrder_InRange_AndEndsOnItsRingingChord()
        {
            foreach (RankFanfare.Tune tune in Ranks.Concat(Divisions))
            {
                Assert.Equal(tune.Notes.Select(n => n.At).OrderBy(at => at), tune.Notes.Select(n => n.At));
                Assert.Equal(tune.Booms.Select(b => b.At).OrderBy(at => at), tune.Booms.Select(b => b.At));
                Assert.All(tune.Notes, n => Assert.InRange(n.Pitch, BoardScale.Lowest, BoardScale.Highest));
                Assert.All(tune.Notes, n => Assert.InRange(n.At, 0f, tune.Finish + 0.2f));
                Assert.True(tune.Pop < tune.Finish && tune.Finish + 1f < tune.Leaves);
                // Nothing is tacked on after the last chord, and it isn't cut short.
                List<RankFanfare.Note> last = tune.Notes.Where(n => n.At >= tune.Finish - 0.001f).ToList();
                Assert.True(last.Count >= 3);
                Assert.All(last, n => Assert.True(n.Rings));
            }
        }

        [Fact]
        public void EachSoundsLikeItself()
        {
            List<RankFanfare.Tune> all = Ranks.Concat(Divisions).ToList();
            Assert.Equal(all.Count, all.Select(t => string.Join(" ", t.Notes.Select(n => n.Pitch))).Distinct().Count());
            Assert.All(RankFanfare.Rank(1).Notes, n => Assert.Equal(RobotColor.Green, n.Robot));
            Assert.All(RankFanfare.Rank(2).Notes, n => Assert.Equal(RobotColor.Blue, n.Robot));
            Assert.Equal(new[] { RobotColor.Red, RobotColor.Blue }, RankFanfare.Rank(3).Notes.Select(n => n.Robot).Distinct().OrderBy(r => r));
            Assert.Equal(4, RankFanfare.Rank(4).Notes.Select(n => n.Robot).Distinct().Count());
        }

        [Fact]
        public void ADivisionIsShorterThanItsRank_AndTheTopRankTheLongest()
        {
            for (int level = 1; level < RatingRules.LevelCount - 1; level++)
                foreach (int stars in new[] { 2, 3 })
                {
                    RankFanfare.Tune tune = RankFanfare.Division(level, stars);
                    Assert.True(tune.Leaves < RankFanfare.Rank(level).Leaves - 1f);
                    Assert.Equal(tune.Finish, RankFanfare.Lights(tune, stars - 1), 3);
                }
            Assert.Equal(Ranks.Max(t => t.Leaves), RankFanfare.Rank(RatingRules.LevelCount - 1).Leaves);
        }
    }
}
