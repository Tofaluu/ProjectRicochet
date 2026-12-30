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
                    Assert.All(notes, note => Assert.InRange(note.Pitch, note.Rings ? BoardScale.LowestBass : BoardScale.Lowest, BoardScale.Highest));
                    Assert.Equal(notes.OrderBy(note => note.At).Select(note => note.At), notes.Select(note => note.At));

                    List<SolveTune.Note> tune = notes.Where(note => note.Move >= 0).ToList();
                    Assert.Equal(Enumerable.Range(0, count), tune.Select(note => note.Move));
                    Assert.Equal(0, tune[^1].Pitch % 5);
                    for (int n = 1; n < count; n++)
                        Assert.InRange(Math.Abs(tune[n].Pitch - tune[n - 1].Pitch), 1, 3);
                }
        }

        [Theory]
        [InlineData(2, 2)]
        [InlineData(3, 4)]
        [InlineData(4, 4)]
        [InlineData(5, 4)]
        [InlineData(8, 4)]
        [InlineData(10, 4)]
        [InlineData(15, 6)]
        [InlineData(24, 6)]
        public void TheBurstAndTheRingingChordAreOnStrongBeats_WithTheBeatsBetweenPlayed(int count, int beats)
        {
            List<SolveTune.Note> notes = SolveTune.Of(Slides(new Random(count), count, 16), new GridPos(4, 9), 16);
            Assert.Equal((0f, -1), (notes[0].At, notes[0].Move));
            Assert.Equal(beats * 0.4f, notes.Last(note => note.Move >= 0).At, 3);
            float end = notes.Last().At;
            // Spread out: never two neighbours of the scale at once.
            int[] chord = notes.Where(note => note.At == end).Select(note => note.Pitch).OrderBy(pitch => pitch).ToArray();
            Assert.InRange(chord.Length, 5, 6);
            for (int i = 1; i < chord.Length; i++)
                Assert.InRange(chord[i] - chord[i - 1], 2, 8);
            Assert.All(notes, note => Assert.Equal(note.At == end, note.Rings));
            for (int beat = count < beats ? beats - count + 1 : 1; beat < beats; beat++)
                Assert.Contains(notes, note => note.Move >= 0 && Math.Abs(note.At - beat * 0.4f) < 0.001f);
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
