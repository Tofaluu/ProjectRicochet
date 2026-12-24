namespace BackendServer.Services
{
    /// <summary>Daily reminder settings (config section <c>Reminders</c>).</summary>
    public class ReminderOptions
    {
        /// <summary>
        /// The key pair browsers' push services know this server by (VAPID, base64url), made with
        /// <c>dotnet run --project BackendServer -- --make-push-keys</c>. The private one only in the server's environment.
        /// Without them notifications are off (in Development a pair is made at each start).
        /// </summary>
        public string? PushPublicKey { get; set; }
        public string? PushPrivateKey { get; set; }

        /// <summary>The game's address, for links in emails and as the push services' contact.</summary>
        public string SiteUrl { get; set; } = "https://ricochet.thomasliu.dev";

        /// <summary>Reminder emails a day at most, so sign-in codes always have room in the mail provider's limit.</summary>
        public int MaxEmailsPerDay { get; set; } = 60;

        /// <summary>Reminders in a row without the daily being opened after which they stop.</summary>
        public int StopAfterIgnored { get; set; } = 7;
    }

    /// <summary>A player's daily reminder (the <c>reminders</c> table).</summary>
    public class ReminderRecord
    {
        public string GuestId { get; set; } = "";
        public bool On { get; set; }

        /// <summary>0-23 in <see cref="TimeZone"/>.</summary>
        public int Hour { get; set; } = 18;
        public string TimeZone { get; set; } = "";
        public bool ByEmail { get; set; }

        /// <summary>The last day (where the player lives) this reminder was dealt with: sent, or not needed.</summary>
        public DateOnly? LastDay { get; set; }
        public DateTime? LastSentUtc { get; set; }

        /// <summary>Sent in a row without the daily being opened since.</summary>
        public int Ignored { get; set; }

        /// <summary>Secret of the "stop" link in emails.</summary>
        public string StopToken { get; set; } = "";
    }

    /// <summary>A browser that shows the player's notifications (the <c>reminder_devices</c> table).</summary>
    public class ReminderDeviceRecord
    {
        /// <summary>The browser's push address; whoever has it and the keys can notify that browser, so it stays private.</summary>
        public string Endpoint { get; set; } = "";
        public string GuestId { get; set; } = "";
        public string P256dh { get; set; } = "";
        public string Auth { get; set; } = "";
        public DateTime CreatedUtc { get; set; }
    }
}
