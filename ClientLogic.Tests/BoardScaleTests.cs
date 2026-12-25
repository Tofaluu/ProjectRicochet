using System;
using Ricochet.Client.Game;
using SharedLogic;
using Xunit;

namespace ClientLogic.Tests
{
    public class BoardScaleTests
    {
        [Fact]
        public void EveryTileOfEveryBoardIsInRange_AndTheTargetIsHome()
        {
            for (int target = 0; target < 256; target++)
            {
                var home = new GridPos(target % 16, target / 16);
                double octaves = Math.Log(BoardScale.Frequency(BoardScale.Note(home, home)) / 196, 2);
                Assert.Equal(Math.Round(octaves), octaves, 9);
                for (int cell = 0; cell < 256; cell++)
                    Assert.InRange(BoardScale.Note(new GridPos(cell % 16, cell / 16), home), BoardScale.Lowest, BoardScale.Highest);
            }
        }

        [Fact]
        public void NotesRiseUpAndToTheRight()
        {
            var home = new GridPos(4, 11);
            for (int i = 0; i < 14; i++)
            {
                int note = BoardScale.Note(new GridPos(i, 3), home);
                Assert.Equal(note + 1, BoardScale.Note(new GridPos(i + 2, 3), home));
                Assert.Equal(BoardScale.Note(new GridPos(3, i), home) + 1, BoardScale.Note(new GridPos(3, i + 2), home));
            }
            for (int note = BoardScale.Lowest; note < BoardScale.Highest; note++)
                Assert.True(BoardScale.Frequency(note) < BoardScale.Frequency(note + 1));
        }
    }
}
