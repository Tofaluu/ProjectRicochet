namespace Ricochet.Client.Game
{
    /// <summary>What this device can do about notifications.</summary>
    public enum PushSupport
    {
        /// <summary>No notifications here (an old browser, the desktop app).</summary>
        None = 0,
        CanAsk = 1,
        Allowed = 2,
        /// <summary>The player (or their browser) said no; only their browser's settings can undo it.</summary>
        Blocked = 3,
        /// <summary>iPhone and iPad: only once the game is on the Home Screen.</summary>
        NeedsHomeScreen = 4,
    }

    public enum ReminderWay { None, Push, HomeScreen, Email }

    /// <summary>How the daily reminder can reach this player, and how it's put to them.</summary>
    public static class ReminderOffer
    {
        /// <summary>The best way there is: notifications, the Home Screen first on an iPhone, else email.</summary>
        public static ReminderWay Way(PushSupport push, bool serverPushes, bool serverEmails)
        {
            if (serverPushes && (push == PushSupport.CanAsk || push == PushSupport.Allowed))
                return ReminderWay.Push;
            if (serverPushes && push == PushSupport.NeedsHomeScreen)
                return ReminderWay.HomeScreen;
            return serverEmails ? ReminderWay.Email : ReminderWay.None;
        }

        /// <summary>"6 PM".</summary>
        public static string Hour(int hour) => $"{(hour % 12 == 0 ? 12 : hour % 12)} {(hour < 12 ? "AM" : "PM")}";
    }
}
