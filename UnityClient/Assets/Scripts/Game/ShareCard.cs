using System;
using System.Globalization;
using SharedLogic;

namespace Ricochet.Client.Game
{
    /// <summary>
    /// What the daily share image shows: today's board as it starts (never the solution: it stays secret until midnight),
    /// the result and the move squares. Plain data for the page's script to draw (Plugins/WebGL/Share.jslib).
    /// </summary>
    public sealed class ShareCard
    {
        public string Title, Score, Badge, Detail, Link;
        /// <summary>The robot of each move of the best solution (RobotColor as a number), for the squares.</summary>
        public int[] Moves;
        public int Size;
        /// <summary>Each cell's <see cref="Walls"/> flags, row by row from the bottom (y up, as the game's grid).</summary>
        public int[] Walls;
        /// <summary>x, y, robot per target (robot -1 = any robot).</summary>
        public int[] Targets;
        public int Active;
        /// <summary>x, y per robot, in RobotColor order.</summary>
        public int[] Robots;
        /// <summary>Robot colours as #rrggbb, in RobotColor order (set by the view, which owns the theme).</summary>
        public string[] Colors;

        public static ShareCard ForDaily(DailyState daily, string link)
        {
            RoundSetup round = daily.Round;
            GridState grid = round.Grid;
            var card = new ShareCard
            {
                Title = daily.Day != DateTime.MinValue
                    ? $"No. {daily.Number} · {daily.Day.ToString("ddd, MMM d", CultureInfo.InvariantCulture)}"
                    : $"No. {daily.Number}",
                Score = $"{daily.BestMoves}/{daily.ShortestLength}",
                Badge = daily.IsPerfect ? "Perfect" : "",
                Detail = DailyState.Clock(daily.BestSeconds) + (daily.Streak > 0 ? $" · {daily.Streak}-day streak" : ""),
                Link = StripScheme(link),
                Moves = Array.ConvertAll(daily.BestSolution, m => (int)m.Robot),
                Size = grid.Width,
                Walls = new int[grid.Width * grid.Height],
                Targets = new int[grid.Targets.Count * 3],
                Active = round.TargetIndex,
                Robots = new int[8],
            };
            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                    card.Walls[y * grid.Width + x] = (int)grid.GetWalls(new GridPos(x, y));
            for (int i = 0; i < grid.Targets.Count; i++)
            {
                Target target = grid.Targets[i];
                card.Targets[i * 3] = target.Position.X;
                card.Targets[i * 3 + 1] = target.Position.Y;
                card.Targets[i * 3 + 2] = target.Robot.HasValue ? (int)target.Robot.Value : -1;
            }
            for (int r = 0; r < 4; r++)
            {
                GridPos at = round.Robots[(RobotColor)r];
                card.Robots[r * 2] = at.X;
                card.Robots[r * 2 + 1] = at.Y;
            }
            return card;
        }

        private static string StripScheme(string link)
        {
            int at = link.IndexOf("://", StringComparison.Ordinal);
            return at >= 0 ? link.Substring(at + 3) : link;
        }
    }
}
