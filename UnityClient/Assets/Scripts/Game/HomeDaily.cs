using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SharedLogic;

namespace Ricochet.Client.Game
{
    /// <summary>How one day of Home's week looks: its result, or that it's today or still to come.</summary>
    public enum WeekBarKind
    {
        /// <summary>No puzzle that day (before the launch, or the server has none).</summary>
        None,
        Missed,
        Solved,
        Perfect,
        Today,
        TodaySolved,
        TodayPerfect,
        Future,
        /// <summary>Missed, but the week's freeze kept the streak.</summary>
        Frozen,
    }

    /// <summary>One day of the "still going" card's strip.</summary>
    public sealed class StreakDay
    {
        public string Letters;
        public bool Solved, Frozen;
    }

    public sealed class WeekBar
    {
        public string Letter;
        /// <summary>The day's length: its puzzle's shortest when known, else the weekday's usual one.</summary>
        public int Moves;
        public WeekBarKind Kind;
        public bool IsToday => Kind == WeekBarKind.Today || Kind == WeekBarKind.TodaySolved || Kind == WeekBarKind.TodayPerfect;
    }

    /// <summary>
    /// Home's daily card: today's number, the week as bars (height = how hard, fill = the player's result), how many
    /// solved it and the player's result. Built from the calendar and today's leaderboard, which (unlike opening the
    /// puzzle) don't start the player's clock; today's puzzle opened this visit overrides them with fresher numbers.
    /// Plain C#: AppUI shows it.
    /// </summary>
    public sealed class HomeDaily
    {
        private static readonly string[] Letters = { "M", "T", "W", "T", "F", "S", "S" };

        private DailyCalendar _calendar;
        private DailyLeaderboard _leaderboard;
        private int _ownMoves, _ownRank, _ownPlayers, _ownStreak = -1;
        private double _ownSeconds;

        /// <summary>Enough to draw the card: today's number and date (worked out locally until the server's calendar comes).</summary>
        public bool HasData => Number > 0 && Date != DateTime.MinValue;

        /// <summary>The server's calendar has arrived (until then the card is drawn from <see cref="Predict"/> and the cache).</summary>
        public bool IsLive { get; private set; }

        // Puzzle No. 1's day; a new puzzle every midnight in Toronto (the server's DailyOptions.LaunchDate and TimeZone).
        private static readonly DateTime Launch = new DateTime(2026, 10, 17);
        public int Number { get; private set; }
        public DateTime Date { get; private set; }
        public int Shortest { get; private set; }

        /// <summary>The player's best today (0 = not solved yet) and its time (0 = unknown).</summary>
        public int MyMoves => _ownMoves > 0 ? _ownMoves : Today?.BestMoves ?? 0;
        public double MySeconds => _ownMoves > 0 ? _ownSeconds : MyEntry?.Seconds ?? 0;
        public bool Solved => MyMoves > 0;
        public bool Perfect => Solved && Shortest > 0 && MyMoves <= Shortest;
        public int Players => Math.Max(_ownPlayers, _leaderboard?.Players ?? 0);
        public int Rank => _ownRank > 0 ? _ownRank : _leaderboard?.MyRank ?? 0;
        /// <summary>Anyone's fewest moves today (0 = no one has solved it yet).</summary>
        public int TopMoves => _leaderboard?.Top != null && _leaderboard.Top.Length > 0 ? _leaderboard.Top[0].Moves : 0;
        public int Streak => _ownStreak >= 0 ? _ownStreak : StreakNow().Current;

        private DailyDay Today => Find(Number);

        /// <summary>How many rows today's leaderboard has once this player is on it; 0 if it isn't known.</summary>
        public int Listed => _leaderboard?.Top == null ? 0 : _leaderboard.Top.Length + (MyEntry == null ? 1 : 0);

        private DailyLeaderboardEntry MyEntry
        {
            get
            {
                if (_leaderboard?.Top == null)
                    return null;
                foreach (DailyLeaderboardEntry entry in _leaderboard.Top)
                    if (entry.IsMe)
                        return entry;
                return null;
            }
        }

        /// <summary>
        /// Today's number and date worked out on this device, so the card is whole from the first frame instead of filling in
        /// when the server answers. A calendar from an earlier visit (<paramref name="cached"/>) gives the past days' results.
        /// </summary>
        public void Predict(DateTime utcNow, DailyCalendar cached = null)
        {
            if (IsLive)
                return;
            if (cached != null)
                SetCalendar(cached);
            DateTime date = PuzzleDate(utcNow);
            int number = (date - Launch).Days + 1;
            if (number > Number)
            {
                Number = number;
                Date = date;
                Shortest = Today?.ShortestLength ?? 0;
            }
        }

        /// <summary>The puzzle's day at <paramref name="utc"/>: the date in Toronto (Eastern time, daylight saving included).</summary>
        public static DateTime PuzzleDate(DateTime utc)
        {
            int year = utc.Year;
            // Daylight saving: from the second Sunday of March, 2:00 (7:00 UTC), to the first Sunday of November, 2:00 (6:00 UTC).
            DateTime start = NthSunday(year, 3, 2).AddHours(7), end = NthSunday(year, 11, 1).AddHours(6);
            int offset = utc >= start && utc < end ? -4 : -5;
            return utc.AddHours(offset).Date;
        }

        private static DateTime NthSunday(int year, int month, int n)
        {
            var first = new DateTime(year, month, 1);
            return first.AddDays((7 - (int)first.DayOfWeek) % 7 + 7 * (n - 1));
        }

        public void OnCalendar(DailyCalendar calendar)
        {
            IsLive = calendar != null;
            SetCalendar(calendar);
        }

        private void SetCalendar(DailyCalendar calendar)
        {
            _calendar = calendar;
            Number = calendar?.Today ?? 0;
            DailyDay today = Today;
            Date = today != null ? ParseDate(today.Date) : DateTime.MinValue;
            Shortest = today?.ShortestLength ?? 0;
            if (_leaderboard != null && _leaderboard.Number != Number)
                _leaderboard = null;
        }

        public void OnLeaderboard(DailyLeaderboard leaderboard)
        {
            if (leaderboard != null && (Number == 0 || leaderboard.Number == Number))
                _leaderboard = leaderboard;
        }

        /// <summary>Today's puzzle as the daily screen knows it (opened this visit): its numbers are newer.</summary>
        public void OnToday(DailyState state)
        {
            if (state == null || state.Number <= 0 || state.Number != Number)
                return;
            _ownMoves = state.BestMoves;
            _ownSeconds = state.BestSeconds;
            _ownRank = state.Rank;
            _ownPlayers = state.Players;
            _ownStreak = state.Streak;
            if (state.Leaderboard != null)
                OnLeaderboard(state.Leaderboard);
            if (state.ShortestLength > 0)
                Shortest = state.ShortestLength;
        }

        /// <summary>Monday to Sunday of today's week.</summary>
        public WeekBar[] Week()
        {
            var week = new WeekBar[7];
            if (!HasData)
                return week;
            StreakInfo streak = StreakNow();
            DateTime monday = Date.AddDays(-(((int)Date.DayOfWeek + 6) % 7));
            for (int i = 0; i < 7; i++)
            {
                DateTime date = monday.AddDays(i);
                (int min, int max) = DailyRules.Lengths(date.DayOfWeek);
                var bar = new WeekBar { Letter = Letters[i], Moves = (min + max + 1) / 2 };
                if (date > Date)
                    bar.Kind = WeekBarKind.Future;
                else if (date == Date)
                {
                    // Today's best possible stays hidden until it's solved: until then the weekday's usual height.
                    bar.Moves = Solved && Shortest > 0 ? Shortest : bar.Moves;
                    bar.Kind = Perfect ? WeekBarKind.TodayPerfect : Solved ? WeekBarKind.TodaySolved : WeekBarKind.Today;
                }
                else
                {
                    DailyDay day = FindOn(date);
                    if (day == null)
                        bar.Kind = WeekBarKind.None;
                    else
                    {
                        bar.Moves = day.ShortestLength > 0 ? day.ShortestLength : bar.Moves;
                        bar.Kind = day.BestMoves <= 0 ? streak.Frozen.Contains(day.Number) ? WeekBarKind.Frozen : WeekBarKind.Missed
                            : day.BestMoves <= day.ShortestLength ? WeekBarKind.Perfect : WeekBarKind.Solved;
                    }
                }
                week[i] = bar;
            }
            return week;
        }

        /// <summary>"DAILY · WED, DEC 16".</summary>
        public string Kicker => HasData ? "DAILY · " + Date.ToString("ddd, MMM d", CultureInfo.InvariantCulture).ToUpperInvariant() : "DAILY";

        /// <summary>How hard the day is before solving ("Medium": the move count stays hidden until then), "Solved in 9" after.</summary>
        public string Headline => Solved ? $"Solved in {MyMoves}" : Difficulty(Date.DayOfWeek);

        public static string Difficulty(DayOfWeek day)
        {
            switch (day)
            {
                case DayOfWeek.Monday:
                case DayOfWeek.Tuesday: return "Easy";
                case DayOfWeek.Wednesday:
                case DayOfWeek.Thursday: return "Medium";
                case DayOfWeek.Friday:
                case DayOfWeek.Saturday: return "Hard";
                default: return "Hardest";
            }
        }

        public string Subline
        {
            get
            {
                if (!Solved)
                    return ""; // the bars already say how hard it is
                // Someone else's better result only: their own would just repeat the headline.
                string first = Perfect ? "Perfect" : TopMoves > 0 && TopMoves < MyMoves ? $"Best {TopMoves}" : null;
                string time = MySeconds > 0 ? DailyState.Clock(MySeconds) : null;
                return string.Join(" · ", new[] { first, time }.Where(part => part != null));
            }
        }

        /// <summary>Top right: "14 solved" before solving (their best would give the puzzle's length away), "You: 6th of 15" after.</summary>
        public string Corner
        {
            get
            {
                if (!HasData)
                    return "";
                if (Solved)
                    return Rank > 0 && Players > 0 ? $"You: {Ordinal(Rank)} of {Players}" : "";
                if (Players == 0)
                    return _leaderboard != null ? "No solves yet" : "";
                return $"{Players} solved";
            }
        }

        public static string Ordinal(int n)
        {
            int last2 = n % 100, last = n % 10;
            string suffix = last2 >= 11 && last2 <= 13 ? "th" : last == 1 ? "st" : last == 2 ? "nd" : last == 3 ? "rd" : "th";
            return n + suffix;
        }

        /// <summary>The streak from the calendar, by the same rules as the server's.</summary>
        private StreakInfo StreakNow()
        {
            var solved = new HashSet<int>();
            if (HasData && _calendar?.Days != null)
                foreach (DailyDay day in _calendar.Days)
                    if (day.BestMoves > 0)
                        solved.Add(day.Number);
            if (MyMoves > 0)
                solved.Add(Number);
            return HasData ? StreakRules.Count(solved, Number, Date) : new StreakInfo();
        }

        /// <summary>After the streak: "1 freeze ready", or when the next one comes; empty without a streak.</summary>
        public string FreezeLine
        {
            get
            {
                StreakInfo streak = StreakNow();
                return streak.Current == 0 || Date < StreakRules.FreezeStart ? "" : streak.FreezeReady ? "1 freeze ready" : "next freeze Monday";
            }
        }

        /// <summary>Yesterday was missed and a freeze covered it: the player hears about it until they solve today's.</summary>
        public bool JustSaved
        {
            get
            {
                List<int> frozen = StreakNow().Frozen;
                return !Solved && frozen.Count > 0 && frozen[frozen.Count - 1] == Number - 1;
            }
        }

        public string SavedLine => $"Your freeze covered {Date.AddDays(-1).DayOfWeek}. " +
            (Date.DayOfWeek == DayOfWeek.Monday ? "This week's is ready too." : "You get a new one on Monday.");

        /// <summary>The last seven days, today last.</summary>
        public StreakDay[] LastDays()
        {
            var days = new StreakDay[7];
            StreakInfo streak = StreakNow();
            for (int i = 0; i < 7; i++)
            {
                int number = Number - 6 + i;
                days[i] = new StreakDay
                {
                    Letters = Date.AddDays(i - 6).DayOfWeek.ToString().Substring(0, 2),
                    Solved = number == Number ? Solved : (Find(number)?.BestMoves ?? 0) > 0,
                    Frozen = streak.Frozen.Contains(number),
                };
            }
            return days;
        }

        private DailyDay Find(int number)
        {
            if (_calendar?.Days == null)
                return null;
            foreach (DailyDay day in _calendar.Days)
                if (day.Number == number)
                    return day;
            return null;
        }

        private DailyDay FindOn(DateTime date)
        {
            if (_calendar?.Days == null)
                return null;
            string key = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            foreach (DailyDay day in _calendar.Days)
                if (day.Date == key)
                    return day;
            return null;
        }

        private static DateTime ParseDate(string date) =>
            DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed)
                ? parsed : DateTime.MinValue;
    }
}
