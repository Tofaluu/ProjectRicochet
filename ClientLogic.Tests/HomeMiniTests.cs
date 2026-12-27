using Ricochet.Client.Game;
using SharedLogic;
using Xunit;

namespace ClientLogic.Tests
{
    public class HomeMiniTests
    {
        private static MiniStatus Status(int number, int moves, bool perfect, int streak = 3) =>
            new MiniStatus { Number = number, BestMoves = moves, BestSeconds = 41, Perfect = perfect, Streak = streak };

        [Fact]
        public void SaysHowTodayWent()
        {
            var home = new HomeMini();
            Assert.Equal(("Mini daily", "Small board, three robots", "Three robots"), (home.Title(false), home.Subline(false), home.Subline(true)));
            home.OnStatus(Status(70, 7, false), 0);
            Assert.Equal(("Mini solved in 7", "It can be shorter", false), (home.Title(false), home.Subline(false), home.Perfect));
            Assert.Equal(("Mini daily", "Solved in 7"), (home.Title(true), home.Subline(true)));
            home.OnStatus(Status(70, 6, true), 0);
            Assert.Equal(("Mini solved in 6", "Perfect · 0:41", "3 days"), (home.Title(true), home.Subline(true), home.StreakLine));
        }

        [Fact]
        public void WhatWasKeptFromYesterday_SaysNothingAboutToday()
        {
            var home = new HomeMini();
            home.OnStatus(Status(69, 6, true), 70);
            Assert.False(home.Solved);
            home.OnStatus(Status(70, 6, true), 70);
            Assert.True(home.Solved);
            home.OnStatus(null, 70);
            Assert.True(home.Solved);
        }

        [Fact]
        public void FollowsTheMiniBeingPlayed()
        {
            var home = new HomeMini();
            home.OnStatus(Status(70, 0, false, streak: 2), 0);
            var mini = new DailyState();
            home.OnToday(mini);
            Assert.Equal(2, home.Streak);
            RoundSetup board = MiniBoard.Generate(new System.Random(1), RobotColor.Red);
            mini.OnLoaded(new DailyPuzzleInfo { Number = 70, Date = "2026-12-25", Board = BoardCodec.Encode(board), ShortestLength = 5, Streak = 2 }, 0f);
            mini.OnSubmitted(new DailyResult { BestMoves = 5, BestSeconds = 30, ShortestLength = 5, Streak = 3, Improved = true });
            home.OnToday(mini);
            Assert.Equal((true, 3, "Perfect · 0:30"), (home.Perfect, home.Streak, home.Subline(false)));
        }
    }
}
