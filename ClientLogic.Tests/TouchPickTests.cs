using Ricochet.Client.Game;
using Xunit;

namespace ClientLogic.Tests
{
    public class TouchPickTests
    {
        private static readonly (float, float)[] Spots = { (2.5f, 2.5f), (4.5f, 2.5f), (2.5f, 9.5f) };

        [Theory]
        [InlineData(2.5f, 2.5f, 0)]
        [InlineData(3.4f, 3.1f, 0)] // a square off
        [InlineData(3.7f, 2.5f, 1)] // between two: the nearer one
        [InlineData(2.6f, 6f, -1)]  // empty wood
        public void ATap_PicksTheNearestSpotInReach(float x, float y, int expected) =>
            Assert.Equal(expected, TouchPick.Nearest(x, y, Spots, TouchPick.Reach(22f)));

        [Fact]
        public void SmallSquares_ForgiveMore()
        {
            Assert.InRange(TouchPick.Reach(22f), 1.1f, 1.3f);  // the full board on a phone
            Assert.Equal(0.75f, TouchPick.Reach(42f));         // a mini board
            Assert.True(TouchPick.SwipeFrom(22f) > TouchPick.SwipeFrom(42f));
        }
    }
}
