using Ricochet.Client.Game;
using Xunit;

namespace ClientLogic.Tests
{
    public class NameOfferTests
    {
        [Theory]
        [InlineData("", true, true)]
        [InlineData("", false, false)]
        [InlineData("Sam", true, false)]
        public void AsksOnceOnALeaderboard(string name, bool listed, bool asks) => Assert.Equal(asks, NameOffer.Asks(name, listed));

        [Theory]
        [InlineData("", 0, 68, true)]
        [InlineData("", 68, 68, true)]
        [InlineData("", 67, 68, false)] // ignored it yesterday
        [InlineData("Sam", 68, 68, false)]
        public void TheReminderWaitsForTheFirstAsk(string name, int askedOn, int today, bool waits) =>
            Assert.Equal(waits, NameOffer.ReminderWaits(name, askedOn, today));
    }
}
