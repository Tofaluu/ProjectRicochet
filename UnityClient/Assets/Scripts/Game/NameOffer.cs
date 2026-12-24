namespace Ricochet.Client.Game
{
    /// <summary>When the leaderboards ask a player without a name for one.</summary>
    public static class NameOffer
    {
        /// <summary>Once they're on a leaderboard.</summary>
        public static bool Asks(string name, bool listed) => listed && string.IsNullOrEmpty(name);

        /// <summary>One question at a time: the reminder offer waits on the day of the first ask.</summary>
        /// <param name="askedOn">The daily puzzle's number that day; 0 = not asked yet.</param>
        public static bool ReminderWaits(string name, int askedOn, int today) =>
            string.IsNullOrEmpty(name) && (askedOn == 0 || askedOn == today);
    }
}
