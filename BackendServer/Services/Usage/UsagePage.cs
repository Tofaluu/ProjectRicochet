using System.Net;
using System.Text;

namespace BackendServer.Services
{
    /// <summary>The private stats page (<c>/api/stats?key=...</c>): plain HTML, no scripts or outside resources.</summary>
    public static class UsagePage
    {
        public static string Render(UsageSummary summary, IReadOnlyList<FeedbackRecord>? feedback = null, TimeZoneInfo? zone = null,
            IReadOnlyDictionary<string, string>? names = null, PuzzleSummary? puzzles = null,
            IReadOnlyList<BlockedNameRecord>? blocked = null, string? key = null)
        {
            IReadOnlyList<UsageDay> days = summary.Days;
            UsageDay today = days[0];
            UsageDay? yesterday = days.Count > 1 ? days[1] : null;
            zone ??= TimeZoneInfo.FindSystemTimeZoneById("America/Toronto");
            var html = new StringBuilder();
            html.Append("""
                <!doctype html><html lang="en"><head><meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1"><meta name="robots" content="noindex">
                <title>Rocade usage</title>
                <style>
                  :root { color-scheme: dark; --bg: #1f1914; --panel: #2b231c; --track: #382e25; --line: #4a3d31; --text: #fbf0d9; --muted: #c8b697; --new: #4a80ec; --back: #bd8a10; }
                  * { box-sizing: border-box; }
                  body { font: 15px/1.45 system-ui, sans-serif; margin: 0 auto; max-width: 1080px; padding: 24px 16px 48px; background: var(--bg); color: var(--text); }
                  h1 { font-size: 24px; margin: 0 0 16px; } h2 { font-size: 17px; margin: 0 0 2px; }
                  p { margin: 0 0 14px; color: var(--muted); font-size: 14px; }
                  section { background: var(--panel); border-radius: 10px; padding: 18px; margin-top: 16px; min-width: 0; }
                  .tiles { display: grid; grid-template-columns: repeat(4, 1fr); gap: 16px; }
                  .tiles section { margin: 0; padding: 14px 18px; }
                  .tiles b { display: block; font-size: 34px; line-height: 1.15; }
                  .tiles small { color: var(--muted); font-size: 13px; }
                  .pair { display: grid; grid-template-columns: 1fr 1fr; gap: 0 16px; }
                  .key { display: inline-block; width: 10px; height: 10px; border-radius: 3px; margin: 0 6px 0 0; } .key + span { margin-right: 14px; }
                  .new { background: var(--new); } .back { background: var(--back); }
                  .chart { display: flex; align-items: flex-end; height: 190px; border-bottom: 1px solid var(--line); }
                  .chart div { flex: 1; height: 100%; display: flex; flex-direction: column; justify-content: flex-end; align-items: center; min-width: 0; }
                  .chart div:hover { background: var(--track); }
                  .chart i { display: block; width: 60%; max-width: 24px; } .chart i + i { margin-top: 2px; }
                  .chart i:first-of-type { border-radius: 4px 4px 0 0; }
                  .chart b { font-size: 13px; margin-bottom: 3px; }
                  .days { display: flex; color: var(--muted); font-size: 12px; margin-top: 5px; } .days span { flex: 1; text-align: center; min-width: 0; }
                  .bar { display: grid; grid-template-columns: 124px 1fr 34px; gap: 10px; align-items: center; margin: 9px 0; }
                  .bar .track { height: 16px; } .bar i { display: block; height: 100%; min-width: 2px; border-radius: 0 4px 4px 0; background: var(--new); }
                  .bar b { text-align: right; } .bar small { grid-column: 2 / 4; margin-top: -8px; color: var(--muted); }
                  .big { display: flex; gap: 32px; margin-bottom: 8px; } .big b { display: block; font-size: 28px; line-height: 1.2; }
                  .big small { color: var(--muted); font-size: 13px; }
                  .message { background: var(--track); border-radius: 8px; padding: 10px 14px; margin-top: 10px; } .message div { white-space: pre-wrap; overflow-wrap: anywhere; }
                  .message small { color: var(--muted); }
                  details { margin-top: 10px; } summary { cursor: pointer; font-weight: 600; }
                  .visit { background: var(--track); border-radius: 8px; padding: 10px 14px; margin-top: 8px; }
                  .visit em { font-style: normal; font-size: 12px; font-weight: 600; border-radius: 4px; padding: 1px 6px; margin-left: 6px; color: #fff; }
                  .visit em.back { color: #1f1914; }
                  .visit div { display: grid; grid-template-columns: 74px 1fr; font-size: 14px; font-variant-numeric: tabular-nums; } .visit div small { color: var(--muted); font-size: 13px; }
                  form { display: flex; gap: 8px; margin-top: 10px; align-items: center; } form b { flex: 1; overflow-wrap: anywhere; }
                  input { flex: 1; min-width: 0; max-width: 320px; } input, button { font: inherit; padding: 9px 12px; border-radius: 8px; border: 1px solid var(--line); background: var(--track); color: var(--text); } button { cursor: pointer; font-weight: 600; }
                  table { border-collapse: collapse; font-size: 14px; font-variant-numeric: tabular-nums; }
                  th, td { padding: 6px 10px; text-align: right; border-bottom: 1px solid var(--line); white-space: nowrap; }
                  th:first-child, td:first-child { text-align: left; position: sticky; left: 0; background: var(--panel); }
                  th { color: var(--muted); font-weight: 600; white-space: normal; vertical-align: bottom; }
                  tr.total td, tr.all td { font-weight: 700; }
                  .wrap { overflow-x: auto; }
                  .o0 { background: #a9c4ff; } .o1 { background: #6f9af5; } .o2 { background: #4570cf; } .o3 { background: #2f4c91; } .o4 { background: #85786a; }
                  .split { display: flex; gap: 2px; width: 200px; height: 16px; } .split i { min-width: 2px; }
                  .puzzles h3 { font-size: 15px; margin: 18px 0 2px; } .puzzles th { white-space: nowrap; } .puzzles .key + span { white-space: nowrap; } .puzzles td small { color: var(--muted); font-size: 12px; margin-left: 5px; }
                  @media (max-width: 760px) { .tiles { grid-template-columns: 1fr 1fr; gap: 12px; } .pair { grid-template-columns: 1fr; } .split { width: 90px; } .days span:nth-child(even) { visibility: hidden; } }
                </style></head><body>
                <h1>Rocade usage</h1>

                """);

            html.Append("<div class=\"tiles\">");
            Tile(html, "Online now", summary.OnlineNow, today.PeakOnline > 0 ? $"most today: {today.PeakOnline}" : "");
            Tile(html, "Players today", today.Players, Was(yesterday?.Players));
            Tile(html, "New today", today.NewPlayers, Was(yesterday?.NewPlayers));
            Tile(html, "Daily solves today", today.DailySolves, Was(yesterday?.DailySolves));
            html.Append("</div>\n");

            html.Append("<section><h2>Players per day</h2><p><i class=\"key back\"></i><span>Returning</span><i class=\"key new\"></i><span>New</span></p>");
            PlayersChart(html, days);
            html.Append("</section>\n<div class=\"pair\">");

            html.Append("<section><h2>Do new players come back?</h2>");
            html.Append("<p>Players who were new in the last ").Append(days.Count).Append(" days, once the time was up.</p><div class=\"big\">");
            Back(html, "the next day", days, d => d.BackNextDay);
            Back(html, "within a week", days, d => d.BackWithinWeek);
            html.Append("</div></section>\n");

            html.Append("<section><h2>Daily reminders</h2><p>Last ").Append(days.Count).Append(" days.</p><div class=\"big\">");
            Big(html, summary.RemindersOn.Players.ToString(), "players turned them on");
            Big(html, summary.ReminderOpens.Times.ToString(), $"visits from one, by {Count(summary.ReminderOpens.Players, "player")}");
            html.Append("</div></section>\n");

            html.Append("<section><h2>What they play</h2><p>Different players in the last ").Append(days.Count).Append(" days.</p>");
            string[] units = { "solve", "solve", "puzzle", "lobby join", "solve" };
            int most = Math.Max(1, summary.Modes.Select(m => m.Players).DefaultIfEmpty(0).Max());
            for (int i = 0; i < summary.Modes.Count; i++)
                Bar(html, summary.Modes[i], most, Count(summary.Modes[i].Times, units[i]));
            html.Append("</section>\n");

            html.Append("<section><h2>Where new players stop</h2><p>Players who started the tutorial in the last ").Append(days.Count).Append(" days.</p>");
            int started = Math.Max(1, summary.Tutorial.Select(t => t.Players).DefaultIfEmpty(0).First());
            foreach (UsageShare step in summary.Tutorial)
                Bar(html, step, started, null);
            html.Append("</section></div>\n");
            Loading(html, summary.Loads, days);

            if (puzzles != null)
                Puzzles(html, puzzles, days.Count);
            Activity(html, summary.Visits, names ?? new Dictionary<string, string>(), zone);
            if (key != null)
                Names(html, blocked ?? Array.Empty<BlockedNameRecord>(), key);
            Feedback(html, feedback ?? Array.Empty<FeedbackRecord>(), zone);

            html.Append("""
                <section><h2>Every day</h2>
                <p>Toronto time. Your own devices (?internal=1) are left out. A player is a device that has ever tapped, clicked or
                pressed a key; the rest are under "Never touched", like link checkers. Online = the game open and visible in the
                last 2 minutes. In the totals, someone back on 5 days counts once, and peak is the busiest day's.</p>
                <div class="wrap"><table>
                <tr><th>Day</th><th>Peak online</th><th>Players</th><th>New</th><th>Returning</th><th>Never touched</th><th>Visits</th>
                <th>Daily opened</th><th>Daily solved</th><th>Puzzles</th><th>Practice solves</th><th>Lobby joins</th>
                <th>Tutorial started</th><th>Tutorial finished</th><th>Tutorial skipped</th>
                <th>Reminders on</th><th>From a reminder</th><th>New accounts</th><th>Sign-ins</th></tr>

                """);
            foreach (UsageDay d in days)
                Row(html, "", d.Day.ToString("ddd MMM d"), d.PeakOnline > 0 ? d.PeakOnline : null, d.Players, d.NewPlayers, d.ReturningPlayers, d.Untouched, d.Visits,
                    d.DailyOpens, d.DailySolves, d.RatedBoards, d.PracticeSolves, d.LobbyJoins, d.TutorialStarts, d.TutorialFinishes, d.TutorialSkips,
                    d.RemindersOn, d.ReminderOpens, d.NewAccounts, d.SignIns);
            Total(html, $"Last {days.Count} days", summary.Recent, "total");
            Total(html, "All time", summary.AllTime, "all");
            html.Append("</table></div></section></body></html>");
            return html.ToString();
        }

        private static readonly string[] Outcomes = { "Shortest", "1 over", "2 over", "3+ over" };

        private static void Puzzles(StringBuilder html, PuzzleSummary puzzles, int days)
        {
            html.Append("<section class=\"puzzles\"><h2>Puzzles</h2><p>How close players get, and how long it takes. Times are the middle one, ")
                .Append("counted only while the puzzle is on screen. Anyone who has played on one of your own devices is left out.</p><p>");
            for (int i = 0; i <= Outcomes.Length; i++)
                html.Append($"<i class=\"key o{i}\"></i><span>").Append(i < Outcomes.Length ? Outcomes[i] : "Gave up or not solved").Append("</span>");
            html.Append("</p>");
            PuzzleTable(html, "Rated puzzles", "All time, by the player's rank at the time.", "Rank", "Gave up", "Before giving up", puzzles.Ranks, players: true);
            PuzzleTable(html, "Daily puzzles", $"Last {days} days, each player's best on the day.", "Puzzle", "Not solved", "Without solving", puzzles.Dailies, players: false);
            html.Append("</section>\n");
        }

        private static void PuzzleTable(StringBuilder html, string title, string note, string label, string unsolved, string unsolvedTime,
            IReadOnlyList<PuzzleRow> rows, bool players)
        {
            html.Append("<h3>").Append(title).Append("</h3><p>").Append(note).Append("</p>");
            if (rows.Count == 0)
            {
                html.Append("<p>Nothing yet.</p>");
                return;
            }
            html.Append("<div class=\"wrap\"><table><tr><th>").Append(label).Append("</th><th></th><th>Played</th>").Append(players ? "<th>Players</th>" : "");
            foreach (string head in Outcomes.Concat(new[] { unsolved, "Time to solve", unsolvedTime }))
                html.Append("<th>").Append(head).Append("</th>");
            html.Append("</tr>\n");
            foreach (PuzzleRow row in rows)
            {
                int[] counts = { row.Shortest, row.OneOver, row.TwoOver, row.Long, row.Unsolved };
                html.Append("<tr><td>").Append(row.Label).Append("</td><td><div class=\"split\">");
                for (int i = 0; i < counts.Length; i++)
                    if (counts[i] > 0)
                        html.Append($"<i class=\"o{i}\" style=\"flex:{counts[i]}\" title=\"{(i < Outcomes.Length ? Outcomes[i] : unsolved)}: {counts[i]}\"></i>");
                html.Append("</div></td><td>").Append(row.Results).Append("</td>").Append(players ? $"<td>{row.Players}</td>" : "");
                foreach (int n in counts)
                    html.Append("<td>").Append(n).Append(n > 0 ? $"<small>{Math.Round(100.0 * n / row.Results)}%</small>" : "").Append("</td>");
                html.Append("<td>").Append(Clock(row.SolveSeconds)).Append("</td><td>").Append(Clock(row.UnsolvedSeconds)).Append("</td></tr>\n");
            }
            html.Append("</table></div>");
        }

        private static string Clock(double? seconds)
        {
            if (seconds is not double s)
                return "–";
            var time = TimeSpan.FromSeconds(Math.Round(s));
            return time.TotalHours >= 1 ? $"{(int)time.TotalHours}h {time.Minutes}m" : $"{time.Minutes}:{time.Seconds:00}";
        }

        private static DateTime Local(DateTime utc, TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);

        // A day at a time, today and yesterday open. Names are the players' own: always encoded.
        private static void Activity(StringBuilder html, IReadOnlyList<UsageVisit> visits, IReadOnlyDictionary<string, string> names, TimeZoneInfo zone)
        {
            html.Append("<section><h2>Activity</h2><p>Who came by and what they did, in Toronto time. A new visit starts after 30 quiet minutes. ")
                .Append("Players who never picked a name have their leaderboard nickname.</p>");
            if (visits.Count == 0)
                html.Append("<p>Nobody yet.</p>");
            int day = 0;
            foreach (IGrouping<DateTime, UsageVisit> on in visits.GroupBy(v => Local(v.Steps[0].AtUtc, zone).Date))
            {
                html.Append(day++ < 2 ? "<details open>" : "<details>").Append($"<summary>{on.Key:ddd MMM d} · {Count(on.Count(), "visit")}</summary>");
                foreach (UsageVisit visit in on)
                {
                    html.Append("<div class=\"visit\"><b>").Append(WebUtility.HtmlEncode(names.GetValueOrDefault(visit.GuestId, "Player"))).Append("</b>")
                        .Append(visit.IsNew ? "<em class=\"new\">new</em>" : "<em class=\"back\">returning</em>")
                        .Append(visit.Device == null ? "" : $" <small>{visit.Device}</small>");
                    foreach (UsageStep step in visit.Steps)
                    {
                        string until = $"{Local(step.LastUtc, zone):h:mm tt}", from = $"{Local(step.AtUtc, zone):h:mm tt}";
                        html.Append("<div><small>").Append(from).Append("</small><span>").Append(Did(step.Kind, step.Times))
                            .Append(until == from ? "" : $" <small>(last {until})</small>").Append("</span></div>");
                    }
                    html.Append("</div>");
                }
                html.Append("</details>");
            }
            html.Append("</section>\n");
        }

        private static void Loading(StringBuilder html, IReadOnlyList<UsageLoads> loads, IReadOnlyList<UsageDay> days)
        {
            html.Append("<section><h2>Who leaves while it loads</h2><p>Last ").Append(days.Count)
                .Append(" days. Tablets count as phones. Link checkers that run the page are in here too. ")
                .Append(Count(days.Sum(d => d.Untouched), "time")).Append(" someone got in and never touched anything.</p>");
            if (loads.Count == 0)
                html.Append("<p>Nothing yet.</p></section>\n");
            else
            {
                html.Append("<div class=\"wrap\"><table><tr><th></th><th>Opened the page</th><th>Got in</th><th>Left</th><th>Usual wait</th></tr>\n");
                foreach (UsageLoads l in loads)
                    html.Append($"<tr><td>{l.Label}</td><td>{l.Opened}</td><td>{l.Loaded}</td><td>{l.Opened - l.Loaded} ({Math.Round(100.0 * (l.Opened - l.Loaded) / l.Opened)}%)</td>")
                        .Append(l.Seconds is double s ? $"<td>{Math.Round(s)} s</td>" : "<td>–</td>").Append("</tr>\n");
                html.Append("</table></div></section>\n");
            }
        }

        private static string Did(string kind, int times)
        {
            string many = times == 1 ? "" : $" {times} times";
            switch (kind)
            {
                case "visit": return "Opened the game" + many;
                case "first_tap": return "Played";
                case "daily_open": return "Opened the daily" + many;
                case "daily_solve": return "Solved the daily";
                case "mini_open": return "Opened the mini" + many;
                case "mini_solve": return "Solved the mini";
                case "rated_board": return "Finished " + Count(times, "puzzle");
                case "practice_solve": return "Solved " + Count(times, "practice board");
                case "lobby_join": return "Joined a lobby" + many;
                case "tutorial_start": return "Started the tutorial" + many;
                case "tutorial_finish": return "Finished the tutorial";
                case "tutorial_skip": return "Skipped the tutorial";
                case "reminder_on": return "Turned on the daily reminder";
                case "reminder_open": return "Came from a reminder";
                case UsageService.AccountNew: return "Made an account";
                case UsageService.SignIn: return "Signed in";
                default: return kind.StartsWith("tutorial_lesson_") ? "Finished tutorial lesson " + kind["tutorial_lesson_".Length..] : kind;
            }
        }

        private static void Names(StringBuilder html, IReadOnlyList<BlockedNameRecord> blocked, string key)
        {
            string start = "<form method=\"post\" action=\"/api/stats/names\"><input type=\"hidden\" name=\"key\" value=\"" + WebUtility.HtmlEncode(key) + "\">";
            html.Append("<section id=\"names\"><h2>Blocked names</h2><p>Whoever has the name goes back to a nickname, and nobody can pick it or a lookalike again.</p>")
                .Append(start).Append("<input name=\"block\" maxlength=\"20\" required placeholder=\"Name\" aria-label=\"Name to block\"><button>Block</button></form>");
            foreach (BlockedNameRecord name in blocked)
                html.Append(start).Append("<b>").Append(WebUtility.HtmlEncode(name.Name)).Append("</b><button name=\"allow\" value=\"")
                    .Append(WebUtility.HtmlEncode(name.Key)).Append("\">Allow again</button></form>");
            html.Append("</section>\n");
        }

        // Written by strangers: always encoded.
        private static void Feedback(StringBuilder html, IReadOnlyList<FeedbackRecord> feedback, TimeZoneInfo zone)
        {
            html.Append("<section><h2>Feedback</h2>");
            if (feedback.Count == 0)
                html.Append("<p>No messages yet.</p>");
            foreach (FeedbackRecord f in feedback)
            {
                DateTime at = Local(f.AtUtc, zone);
                string from = string.Join(" · ", new[] { at.ToString("ddd MMM d, h:mm tt"), f.Device, f.Internal ? "your device" : "", f.Email ?? "" }.Where(s => s.Length > 0));
                html.Append("<div class=\"message\"><small>").Append(WebUtility.HtmlEncode(from)).Append("</small><div>")
                    .Append(WebUtility.HtmlEncode(f.Text)).Append("</div></div>");
            }
            html.Append("</section>\n");
        }

        private static string Count(int n, string unit) => $"{n} {unit}{(n == 1 ? "" : "s")}";

        private static string Was(int? yesterday) => yesterday is int n ? $"yesterday: {n}" : "";

        private static void Tile(StringBuilder html, string label, int value, string note) =>
            html.Append("<section><small>").Append(label).Append("</small><b>").Append(value).Append("</b><small>").Append(note).Append("</small></section>");

        // Oldest first, returning on top of new.
        private static void PlayersChart(StringBuilder html, IReadOnlyList<UsageDay> days)
        {
            int top = Math.Max(1, days.Max(d => d.Players));
            html.Append("<div class=\"chart\">");
            foreach (UsageDay d in days.Reverse())
            {
                html.Append($"<div title=\"{d.Day:ddd MMM d}: {Count(d.Players, "player")}, {d.NewPlayers} new, {d.ReturningPlayers} returning\">");
                if (d.Players > 0)
                    html.Append("<b>").Append(d.Players).Append("</b>");
                foreach ((int n, string css) in new[] { (d.ReturningPlayers, "back"), (d.NewPlayers, "new") })
                    if (n > 0)
                        html.Append($"<i class=\"{css}\" style=\"height:{150 * n / top}px\"></i>");
                html.Append("</div>");
            }
            html.Append("</div><div class=\"days\">");
            foreach (UsageDay d in days.Reverse())
                html.Append("<span>").Append(d.Day.ToString("MMM d")).Append("</span>");
            html.Append("</div>");
        }

        private static void Back(StringBuilder html, string when, IReadOnlyList<UsageDay> days, Func<UsageDay, int?> back)
        {
            List<UsageDay> over = days.Where(d => back(d) != null).ToList();
            int came = over.Sum(d => back(d)!.Value), of = over.Sum(d => d.NewPlayers);
            Big(html, of > 0 ? $"{Math.Round(100.0 * came / of)}%" : "–", of > 0 ? $"{when} ({came} of {of})" : $"{when} (no data yet)");
        }

        private static void Big(StringBuilder html, string value, string label) =>
            html.Append("<div><b>").Append(value).Append("</b><small>").Append(label).Append("</small></div>");

        private static void Bar(StringBuilder html, UsageShare share, int top, string? note)
        {
            html.Append("<div class=\"bar\"><span>").Append(share.Label).Append("</span><div class=\"track\">");
            if (share.Players > 0)
                html.Append($"<i style=\"width:{Math.Min(100, 100 * share.Players / top)}%\"></i>");
            html.Append("</div><b>").Append(share.Players).Append("</b>");
            if (note != null)
                html.Append("<small>").Append(note).Append("</small>");
            html.Append("</div>");
        }

        private static void Total(StringBuilder html, string label, UsageTotals t, string cssClass) =>
            Row(html, cssClass, label, t.PeakOnline > 0 ? t.PeakOnline : null, t.Players, t.NewPlayers, null, null, t.Visits,
                t.DailyOpens, t.DailySolves, t.RatedBoards, t.PracticeSolves, t.LobbyJoins, t.TutorialStarts, t.TutorialFinishes, t.TutorialSkips,
                t.RemindersOn, t.ReminderOpens, t.NewAccounts, t.SignIns);

        private static void Row(StringBuilder html, string cssClass, string label, params int?[] values)
        {
            html.Append("<tr class=\"").Append(cssClass).Append("\"><td>").Append(label).Append("</td>");
            foreach (int? v in values)
                html.Append("<td>").Append(v?.ToString() ?? "").Append("</td>");
            html.Append("</tr>\n");
        }
    }
}
