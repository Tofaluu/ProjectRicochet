using System;
using System.Collections.Generic;
using System.Linq;
using Ricochet.Client.Game;
using SharedLogic;
using Xunit;

namespace ClientLogic.Tests
{
    public class SolveTuneTests
    {
        // Any slides at all: the tune only cares which way and how far.
        private static List<(RobotColor, GridPos, GridPos)> Slides(Random random, int count, int width)
        {
            var moves = new List<(RobotColor, GridPos, GridPos)>();
            while (moves.Count < count)
            {
                int line = random.Next(width), from = random.Next(width), to = random.Next(width);
                if (from == to)
                    continue;
                bool across = random.Next(2) == 0;
                moves.Add(((RobotColor)random.Next(4), across ? new GridPos(from, line) : new GridPos(line, from),
                    across ? new GridPos(to, line) : new GridPos(line, to)));
            }
            return moves;
        }

        [Fact]
        public void EveryTune_IsInRange_MovesInSmallSteps_AndComesHome()
        {
            var random = new Random(1);
            for (int count = 1; count <= 24; count++)
                for (int i = 0; i < 200; i++)
                {
                    int width = i % 2 == 0 ? 16 : 8;
                    var target = new GridPos(random.Next(width), random.Next(width));
                    List<SolveTune.Note> notes = SolveTune.Of(Slides(random, count, width), target, width);
                    Assert.All(notes, note => Assert.InRange(note.Pitch, BoardScale.Lowest, BoardScale.Highest));
                    Assert.Equal(notes.OrderBy(note => note.At).Select(note => note.At), notes.Select(note => note.At));

                    List<SolveTune.Note> tune = notes.Where(note => note.Move >= 0).ToList();
                    Assert.Equal(Enumerable.Range(0, count), tune.Select(note => note.Move));
                    Assert.Equal(0, tune[^1].Pitch % 5);
                    for (int n = 1; n < count; n++)
                        Assert.InRange(Math.Abs(tune[n].Pitch - tune[n - 1].Pitch), 1, 3);
                }
        }

        [Fact]
        public void TheChordFollowsTheLastMove_InTheTunesOwnTime()
        {
            for (int count = 2; count <= 17; count++)
            {
                List<SolveTune.Note> notes = SolveTune.Of(Slides(new Random(count), count, 16), new GridPos(4, 9), 16);
                List<float> moves = notes.Where(note => note.Move >= 0).Select(note => note.At).ToList();
                float beat = moves[^1] - moves[^2];
                Assert.Equal(new[] { 0.5f, 1f, 1.5f }, notes.TakeLast(3).Select(note => (float)Math.Round((note.At - moves[^1]) / beat, 3)));
                for (int i = 1; i < count; i++)
                    Assert.Contains((float)Math.Round((moves[i] - moves[i - 1]) / beat, 2), new[] { 1f, 2f });
            }
        }

        [Fact]
        public void ShortSolvesTakeTheirTime_AndLongOnesDontDrag()
        {
            float Lands(int count) => SolveTune.Of(Slides(new Random(3), count, 16), new GridPos(4, 9), 16).Last(note => note.Move >= 0).At;
            Assert.InRange(Lands(4), 0.7f, 0.75f);
            Assert.InRange(Lands(15), 2.3f, 2.5f);
        }

        [Fact]
        public void DifferentSolvesSoundDifferent()
        {
            var random = new Random(5);
            var tunes = new HashSet<string>();
            for (int i = 0; i < 300; i++)
                tunes.Add(string.Join(" ", SolveTune.Of(Slides(random, 10, 16), new GridPos(4, 9), 16).Select(note => note.Pitch)));
            Assert.True(tunes.Count > 270, tunes.Count.ToString());
        }
    }
}
