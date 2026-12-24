using System.Net;

namespace BackendServer.Services
{
    /// <summary>The page behind an email's "stop" link.</summary>
    public static class ReminderPage
    {
        public static string Ask(string? token) => Page("Stop the daily reminder?",
            $"<form method=\"post\" action=\"/api/reminders/stop?token={WebUtility.UrlEncode(token ?? "")}\"><button>Stop the emails</button></form>");

        public static string Done(bool stopped) => stopped
            ? Page("Done. No more emails.", "<p>You can turn it back on in the game's settings.</p>")
            : Page("This link no longer works.", "<p>You can turn the reminder off in the game's settings.</p>");

        private static string Page(string title, string body) => $$"""
            <!DOCTYPE html>
            <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>Ricochet</title>
            <style>body{margin:0;padding:64px 20px;background:#1f1914;color:#fbf0d9;font:16px/1.6 system-ui,sans-serif;text-align:center}
            h1{font-size:26px}p{color:#c8b697}button{padding:12px 22px;border:2px solid #fbf0d9;border-radius:9px;background:#26914f;color:#fff;font:inherit;font-weight:700;cursor:pointer}
            a{color:#ffd466}</style></head>
            <body><h1>{{title}}</h1>{{body}}<p><a href="/">Back to Ricochet</a></p></body></html>
            """;
    }
}
