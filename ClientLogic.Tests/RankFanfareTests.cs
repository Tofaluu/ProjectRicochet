using System;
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
        public void TheBigMomentsAreOnTheSolvesBeat()
        {
            foreach (RankFanfare.Tune tune in Ranks.Concat(Divisions))
            {
                float bars = tune.Finish / (2 * SolveChime.Beat);
                Assert.Equal(Math.Round(bars), bars, 3);
                // The scene's clock only ever runs forward, and is right at the hits.
                for (float t = -0.35f; t < tune.Leaves + 0.5f; t += 0.01f)
                    Assert.True(tune.Drawn(t + 0.01f) > tune.Drawn(t));
                Assert.InRange(tune.Drawn(-0.35f), -0.6f, 0.05f);
            }
            Assert.Equal(RankFanfare.Knocks[1], RankFanfare.Rank(1).Drawn(1.6f), 4);
            Assert.Equal(RankFanfare.StampsTogether[1], RankFanfare.Rank(4).Drawn(2 * 0.8f + 0.4f + SolveChime.LateHalf), 4);
            Assert.Equal(RankFanfare.Clash, RankFanfare.Division(3, 3).Drawn(0.8f), 4);
            Assert.Equal(RankFanfare.StarStamps(3)[2], RankFanfare.Division(4, 3).Drawn(0.8f), 4);
        }

        [Fact]
        public void EachSoundsLikeItself()
        {
            List<RankFanfare.Tune> all = Ranks.Concat(Divisions).ToList();
            Assert.Equal(all.Count, all.Select(t => string.Join(" ", t.Notes.Select(n => n.Pitch))).Distinct().Count());
            Assert.All(RankFanfare.Rank(1).Notes, n => Assert.True(n.Robot == RobotColor.Green || n.Pitch <= 3 && n.Robot == RobotColor.Blue)); // blue has the bass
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
                    Assert.Equal(tune.Drawn(tune.Finish), RankFanfare.Lights(tune, stars - 1), 3);
                }
            Assert.Equal(Ranks.Max(t => t.Leaves), RankFanfare.Rank(RatingRules.LevelCount - 1).Leaves);
        }
    }
}
