using System;

namespace SharedLogic
{
    /// <summary>The daily puzzle's rules both sides need: how long each weekday's puzzle is.</summary>
    public static class DailyRules
    {
        /// <summary>
        /// The shortest solution's length on each weekday, easy on Monday and hardest on Sunday (user, 2026-11-04). The
        /// server picks one of the day's lengths for its puzzle; Home draws the week from them.
        /// </summary>
        public static (int Min, int Max) Lengths(DayOfWeek day)
        {
            switch (day)
            {
                case DayOfWeek.Monday: return (5, 5);
                case DayOfWeek.Tuesday: return (6, 7);
                case DayOfWeek.Wednesday: return (8, 9);
                case DayOfWeek.Thursday: return (10, 11);
                case DayOfWeek.Friday: return (12, 13);
                case DayOfWeek.Saturday: return (14, 15);
                default: return (15, 16);
            }
        }
    }
}
