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
            // Heights: a past puzzle's own length, else the weekday's usual one (Wednesday 8-9 -> 9, Sunday 15-16 -> 16) -
            // today's too while unsolved: its length stays hidden until it's solved.
            Assert.Equal(new[] { 5, 7, 9, 11, 13, 15, 16 }, Array.ConvertAll(week, b => b.Moves));
        }

        [Fact]
        public void UnsolvedToday_ShowsTheRange_AndHowOthersDid()
        {
            HomeDaily home = Home(todayBest: 0);
            Assert.Equal("DAILY · WED, DEC 16", home.Kicker);
            Assert.Equal("Medium", home.Headline); // how hard, not how many moves
            Assert.Equal("", home.Subline); // the bars say how hard it is
            Assert.Equal("", home.Corner); // leaderboard not loaded yet
            home.OnLeaderboard(new DailyLeaderboard { Number = 61, Players = 0, Top = new DailyLeaderboardEntry[0] });
            Assert.Equal("No solves yet", home.Corner);
            home.OnLeaderboard(new DailyLeaderboard { Number = 61, Players = 14, Top = new[] { new DailyLeaderboardEntry { Moves = 8 } } });
            Assert.Equal(2, home.Listed); // theirs, and this player's once solved
            Assert.Equal("14 solved", home.Corner); // others' best would give the length away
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
            Assert.Equal(2, home.Listed);
            Assert.Equal("Solved in 9", home.Headline);
            Assert.Equal("Best 8 · 2:14", home.Subline);
            Assert.Equal("You: 6th of 15", home.Corner);
            Assert.Equal(WeekBarKind.TodaySolved, home.Week()[2].Kind);
        }

        [Fact]
        public void SolvedToday_AsTheDaysBest_DoesntRepeatIt()
        {
            HomeDaily home = Home(todayBest: 9);
            home.OnLeaderboard(new DailyLeaderboard { Number = 61, Players = 1, MyRank = 1,
                Top = new[] { new DailyLeaderboardEntry { Moves = 9, Seconds = 134, IsMe = true } } });
            Assert.Equal("Solved in 9", home.Headline);
            Assert.Equal("2:14", home.Subline);
        }

        [Fact]
        public void PerfectToday_SaysSo()
        {
            HomeDaily home = Home(todayBest: 8);
            Assert.True(home.Perfect);
            Assert.Equal("Perfect", home.Subline);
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

        [Theory]
        // Winter (UTC-5): midnight in Toronto is 5:00 UTC.
        [InlineData("2026-12-17T04:59:00", "2026-12-16")]
        [InlineData("2026-12-17T05:00:00", "2026-12-17")]
        // Summer (UTC-4), and both changeovers.
        [InlineData("2026-07-01T03:59:00", "2026-06-30")]
        [InlineData("2026-07-01T04:00:00", "2026-07-01")]
        [InlineData("2026-03-08T06:59:00", "2026-03-08")]
        [InlineData("2026-11-01T05:30:00", "2026-11-01")]
        public void PuzzleDate_IsTorontosDate(string utc, string expected)
        {
            DateTime at = DateTime.Parse(utc, System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(DateTime.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), HomeDaily.PuzzleDate(at));
        }

        [Fact]
        public void Predict_DrawsTheWholeCard_BeforeTheServerAnswers()
        {
            var home = new HomeDaily();
            home.Predict(new DateTime(2026, 12, 17, 15, 0, 0)); // launch 2026-10-17 = No. 1
            Assert.True(home.HasData);
            Assert.False(home.IsLive);
            Assert.Equal(62, home.Number);
            Assert.Equal("Medium", home.Headline);
            WeekBar[] week = home.Week();
            Assert.Equal(WeekBarKind.Today, week[3].Kind);
            Assert.Equal(11, week[3].Moves);
        }

        [Fact]
        public void Predict_WithYesterdaysCache_KeepsThePastResults_AndMovesToToday()
        {
            var cached = new DailyCalendar { Today = 61, Days = new[] { Day(61, "2026-12-16", 8, 9), Day(60, "2026-12-15", 7, 7) } };
            var home = new HomeDaily();
            home.Predict(new DateTime(2026, 12, 17, 15, 0, 0), cached);
            Assert.Equal(62, home.Number);
            WeekBar[] week = home.Week();
            Assert.Equal(WeekBarKind.Perfect, week[1].Kind);
            Assert.Equal(WeekBarKind.Solved, week[2].Kind);
            Assert.Equal(WeekBarKind.Today, week[3].Kind);
            Assert.Equal(2, home.Streak);
            // The server's calendar then takes over, and a later prediction no longer changes anything.
            home.OnCalendar(new DailyCalendar { Today = 62, Days = new[] { Day(62, "2026-12-17", 10, 0) } });
            Assert.True(home.IsLive);
            home.Predict(new DateTime(2026, 12, 18, 15, 0, 0));
            Assert.Equal(62, home.Number);
            Assert.Equal(11, home.Week()[3].Moves); // unsolved: Thursday's usual height, not the puzzle's 10
        }

        [Fact]
        public void WeekdayLengths_ComeFromSharedRules()
        {
            Assert.Equal((5, 5), DailyRules.Lengths(DayOfWeek.Monday));
            Assert.Equal((15, 16), DailyRules.Lengths(DayOfWeek.Sunday));
        }

        [Fact]
        public void AFreeze_KeepsTheStreak_AndSaysSoTheNextDay()
        {
            // Friday 2027-01-08 is No. 84; Thursday was missed.
            var home = new HomeDaily();
            DailyDay[] days = { Day(80, "2027-01-04", 5, 5), Day(81, "2027-01-05", 6, 7), Day(82, "2027-01-06", 8, 8), Day(83, "2027-01-07", 10, 0), Day(84, "2027-01-08", 12, 0) };
            home.OnCalendar(new DailyCalendar { Today = 84, Days = days });
            Assert.Equal(3, home.Streak);
            Assert.True(home.JustSaved);
            Assert.Equal("next freeze Monday", home.FreezeLine);
            Assert.Equal("Your freeze covered Thursday. You get a new one on Monday.", home.SavedLine);
            Assert.Equal(WeekBarKind.Frozen, home.Week()[3].Kind);
            StreakDay[] last = home.LastDays();
            Assert.Equal("Th", last[5].Letters);
            Assert.True(last[5].Frozen && !last[5].Solved && last[4].Solved && !last[6].Solved && !last[6].Frozen);

            days[4].BestMoves = 13;
            home.OnCalendar(new DailyCalendar { Today = 84, Days = days });
            Assert.False(home.JustSaved);
            Assert.Equal(4, home.Streak);
        }

        [Fact]
        public void AFreezeWaits_WhileNothingWasMissed()
        {
            var home = new HomeDaily();
            home.OnCalendar(new DailyCalendar { Today = 81, Days = new[] { Day(80, "2027-01-04", 5, 5), Day(81, "2027-01-05", 6, 0) } });
            Assert.Equal("1 freeze ready", home.FreezeLine);
            Assert.False(home.JustSaved);
            home.OnCalendar(new DailyCalendar { Today = 81, Days = new[] { Day(81, "2027-01-05", 6, 0) } });
            Assert.Equal("", home.FreezeLine);
        }
    }
}
