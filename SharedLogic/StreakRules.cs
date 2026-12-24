using System;
using System.Collections.Generic;

namespace SharedLogic
{
    /// <summary>A player's daily streak, worked out from the days they solved.</summary>
    public sealed class StreakInfo
    {
        /// <summary>Days solved in the streak going now (days a freeze covered keep it alive but don't count).</summary>
        public int Current { get; set; }

        public int Longest { get; set; }

        /// <summary>This week's freeze is still unused: missing a day before Monday won't end the streak.</summary>
        public bool FreezeReady { get; set; }

        /// <summary>The current streak's days a freeze covered, oldest first.</summary>
        public List<int> Frozen { get; } = new List<int>();
    }

    /// <summary>
    /// Streaks with a freeze: each week (Monday to Sunday) covers one missed day of a running streak, by itself. Nothing is
    /// stored: the same solved days always give the same streak, so the server and the game agree.
    /// </summary>
    public static class StreakRules
    {
        /// <summary>The first day a freeze can cover (a Monday): streaks lost before it stay lost.</summary>
        public static readonly DateTime FreezeStart = new DateTime(2026, 12, 21);

        /// <param name="solved">Numbers of the puzzles solved on their day.</param>
        /// <param name="today">Today's number; an unsolved today isn't missed yet.</param>
        /// <param name="todayDate">Today's date.</param>
        public static StreakInfo Count(ICollection<int> solved, int today, DateTime todayDate)
        {
            var info = new StreakInfo();
            int first = int.MaxValue;
            foreach (int number in solved)
                if (number <= today)
                    first = Math.Min(first, number);
            DateTime usedWeek = DateTime.MinValue;
            for (int day = first; day <= today && first != int.MaxValue; day++)
            {
                if (solved.Contains(day))
                {
                    info.Current++;
                    info.Longest = Math.Max(info.Longest, info.Current);
                    continue;
                }
                if (day == today || info.Current == 0)
                    continue;
                DateTime date = todayDate.AddDays(day - today), week = WeekOf(date);
                if (date >= FreezeStart && week != usedWeek)
                {
                    usedWeek = week;
                    info.Frozen.Add(day);
                }
                else
                {
                    info.Current = 0;
                    info.Frozen.Clear();
                }
            }
            if (info.Current == 0)
                info.Frozen.Clear();
            info.FreezeReady = info.Current > 0 && todayDate >= FreezeStart && WeekOf(todayDate) != usedWeek;
            return info;
        }

        /// <summary>The Monday of the date's week.</summary>
        public static DateTime WeekOf(DateTime date) => date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
    }
}
