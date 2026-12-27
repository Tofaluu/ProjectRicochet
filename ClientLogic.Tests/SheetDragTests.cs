using Ricochet.Client.Game;
using Xunit;

namespace ClientLogic.Tests
{
    /// <summary>The phone panel's handle: 400 units between down (y 500) and up (y 100).</summary>
    public class SheetDragTests
    {
        private static bool Drag(bool wasUp, float by, float seconds, int steps = 10)
        {
            float from = wasUp ? 100f : 500f;
            var drag = new SheetDrag(from, 0f, wasUp ? 1f : 0f, wasUp, 400f);
            for (int i = 1; i <= steps; i++)
                drag.Move(from + by * i / steps, seconds * i / steps);
            return drag.EndsUp(from + by, seconds);
        }

        [Theory]
        [InlineData(false, 0f, 0.1f, true)] // taps flip it
        [InlineData(true, 3f, 0.1f, false)]
        [InlineData(false, -30f, 0.08f, true)] // short flicks
        [InlineData(true, 30f, 0.08f, false)]
        [InlineData(false, -35f, 0.18f, true)] // a gentle one
        [InlineData(true, 35f, 0.18f, false)]
        [InlineData(true, -30f, 0.08f, true)] // a flick towards where it already is
        [InlineData(false, 30f, 0.08f, false)]
        [InlineData(false, -80f, 2f, true)] // slow drags past the first bit
        [InlineData(true, 80f, 2f, false)]
        [InlineData(false, -30f, 2f, false)] // too little, too slow
        [InlineData(true, 30f, 2f, true)]
        public void EndsWhereItWasSent(bool wasUp, float by, float seconds, bool up) => Assert.Equal(up, Drag(wasUp, by, seconds));

        [Fact]
        public void AFlickWithoutAMoveBetweenIsNotATap()
        {
            Assert.True(new SheetDrag(100f, 0f, 1f, true, 400f).EndsUp(60f, 0.02f));
            Assert.False(new SheetDrag(500f, 0f, 0f, false, 400f).EndsUp(540f, 0.02f));
        }

        [Fact]
        public void TheLastDirectionWins()
        {
            var drag = new SheetDrag(500f, 0f, 0f, false, 400f);
            Assert.Equal(0.75f, drag.Move(200f, 0.5f), 3);
            drag.Move(200f, 0.8f);
            drag.Move(220f, 0.85f);
            Assert.False(drag.EndsUp(240f, 0.9f));
        }
    }
}
