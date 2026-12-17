using System;
using Ricochet.Client.Game;
using SharedLogic;
using Xunit;

namespace ClientLogic.Tests
{
    public class HomeDailyTests
    {
        // Wednesday 2026-12-16 is No. 61; launch-era days before Monday aren't in this calendar.
        private static DailyDay Day(int number, string date, int shortest, int best) =>
            new DailyDay { Number = number, Date = date, ShortestLength = shortest, Opened = best != 0, BestMoves = best };

        private static HomeDaily Home(int todayBest, int mondayBest = 5, int tuesdayBest = 8, int sundayBest = 16)
        {
            var home = new HomeDaily();
            home.OnCalendar(new DailyCalendar
            {
                Today = 61,
                Days = new[]
                {
                    Day(58, "2026-12-13", 15, sundayBest),
                    Day(59, "2026-12-14", 5, mondayBest),
                    Day(60, "2026-12-15", 7, tuesdayBest),
                    Day(61, "2026-12-16", 8, todayBest),
                },
            });
            return home;
        }

        [Fact]
        public void Week_RunsMondayToSunday_WithResultsTodayAndWhatsToCome()
        {
            WeekBar[] week = Home(todayBest: 0).Week();
            Assert.Equal(new[] { "M", "T", "W", "T", "F", "S", "S" }, Array.ConvertAll(week, b => b.Letter));
            Assert.Equal(WeekBarKind.Perfect, week[0].Kind);
            Assert.Equal(WeekBarKind.Solved, week[1].Kind);
            Assert.Equal(WeekBarKind.Today, week[2].Kind);
            Assert.True(week[2].IsToday);
            Assert.All(week[3..], b => Assert.Equal(WeekBarKind.Future, b.Kind));
            // Heights: the puzzle's own length when known, else the weekday's usual one (Thursday 10-11 -> 11, Sunday 15-16 -> 16).
            Assert.Equal(new[] { 5, 7, 8, 11, 13, 15, 16 }, Array.ConvertAll(week, b => b.Moves));
        }

        [Fact]
        public void UnsolvedToday_ShowsTheRange_AndHowOthersDid()
        {
            HomeDaily home = Home(todayBest: 0);
            Assert.Equal("DAILY · WED, DEC 16", home.Kicker);
            Assert.Equal("8–9 moves", home.Headline);
            Assert.Equal("Harder each day to Sunday", home.Subline);
            Assert.Equal("", home.Corner); // leaderboard not loaded yet
            home.OnLeaderboard(new DailyLeaderboard { Number = 61, Players = 0, Top = new DailyLeaderboardEntry[0] });
            Assert.Equal("No solves yet", home.Corner);
            home.OnLeaderboard(new DailyLeaderboard { Number = 61, Players = 14, Top = new[] { new DailyLeaderboardEntry { Moves = 8 } } });
            Assert.Equal("14 solved · best 8", home.Corner);
            // Not solved today yet: the streak still counts up to yesterday (Sunday, Monday, Tuesday).
            Assert.Equal(3, home.Streak);
        }

        [Fact]
        public void SolvedToday_ShowsTheResult_RankAndStreak()
        {
            HomeDaily home = Home(todayBest: 9);
            home.OnLeaderboard(new DailyLeaderboard
            {
                Number = 61, Players = 15, MyRank = 6,
                Top = new[] { new DailyLeaderboardEntry { Moves = 8 }, new DailyLeaderboardEntry { Moves = 9, Seconds = 134, IsMe = true } },
            });
            Assert.Equal("Solved in 9", home.Headline);
            Assert.Equal("Best 8 · 2:14 · 4-day streak", home.Subline);
            Assert.Equal("You: 6th of 15", home.Corner);
            Assert.Equal(WeekBarKind.TodaySolved, home.Week()[2].Kind);
        }

        [Fact]
        public void PerfectToday_SaysSo()
        {
            HomeDaily home = Home(todayBest: 8);
            Assert.True(home.Perfect);
            Assert.Equal("Perfect · 4-day streak", home.Subline);
            Assert.Equal(WeekBarKind.TodayPerfect, home.Week()[2].Kind);
        }

        [Fact]
        public void AMissedDay_EndsTheStreak_AndShowsAsMissed()
        {
            HomeDaily home = Home(todayBest: 9, mondayBest: 0);
            Assert.Equal(WeekBarKind.Missed, home.Week()[0].Kind);
            Assert.Equal(2, home.Streak); // Tuesday and today
        }

        [Fact]
        public void ALeaderboardForAnotherDay_IsIgnored()
        {
            HomeDaily home = Home(todayBest: 0);
            home.OnLeaderboard(new DailyLeaderboard { Number = 60, Players = 9, Top = new[] { new DailyLeaderboardEntry { Moves = 7 } } });
            Assert.Equal("", home.Corner);
        }

        [Fact]
        public void Ordinals()
        {
            Assert.Equal("1st", HomeDaily.Ordinal(1));
            Assert.Equal("2nd", HomeDaily.Ordinal(2));
            Assert.Equal("3rd", HomeDaily.Ordinal(3));
            Assert.Equal("11th", HomeDaily.Ordinal(11));
            Assert.Equal("22nd", HomeDaily.Ordinal(22));
        }

        [Fact]
        public void NoCalendar_NoCard()
        {
            var home = new HomeDaily();
            Assert.False(home.HasData);
            Assert.All(home.Week(), Assert.Null);
            Assert.Equal("DAILY", home.Kicker);
        }

        [Fact]
        public void WeekdayLengths_ComeFromSharedRules()
        {
            Assert.Equal((5, 5), DailyRules.Lengths(DayOfWeek.Monday));
            Assert.Equal((15, 16), DailyRules.Lengths(DayOfWeek.Sunday));
        }
    }
}
