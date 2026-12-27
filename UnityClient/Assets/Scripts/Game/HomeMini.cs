using SharedLogic;

namespace Ricochet.Client.Game
{
    /// <summary>What Home's mini card says.</summary>
    public sealed class HomeMini
    {
        private MiniStatus _status = new MiniStatus();

        public bool Solved => _status.BestMoves > 0;
        public bool Perfect => Solved && _status.Perfect;
        public int Streak => _status.Streak;
        public MiniStatus Status => _status;

        /// <param name="today">Today's number (0 = unknown): what was kept from an earlier day says nothing about today.</param>
        public void OnStatus(MiniStatus status, int today)
        {
            if (status != null && (today <= 0 || status.Number == today))
                _status = status;
            else if (_status.Number != today)
                _status = new MiniStatus();
        }

        /// <summary>The mini as it's being played.</summary>
        public void OnToday(DailyState mini)
        {
            if (mini.Number <= 0 || mini.Number < _status.Number)
                return;
            _status = new MiniStatus
            {
                Number = mini.Number, BestMoves = mini.BestMoves, BestSeconds = mini.BestSeconds, Perfect = mini.IsPerfect, Streak = mini.Streak,
            };
        }

        // Phones: beside "Keep going" there's only room for the short title, so the line under it has the result.
        public string Title(bool narrow) => Solved && (Perfect || !narrow) ? $"Mini solved in {_status.BestMoves}" : "Mini daily";

        public string Subline(bool narrow) => Perfect ? $"Perfect · {DailyState.Clock(_status.BestSeconds)}"
            : Solved ? (narrow ? $"Solved in {_status.BestMoves}" : "It can be shorter") : narrow ? "Three robots" : "Small board, three robots";

        public string StreakLine => Streak == 1 ? "1 day" : $"{Streak} days";
    }
}
