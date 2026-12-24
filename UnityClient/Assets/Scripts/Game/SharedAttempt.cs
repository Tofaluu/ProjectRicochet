using System;
using System.Threading.Tasks;

namespace Ricochet.Client.Game
{
    /// <summary>
    /// Callers that need the same slow thing at once (a lobby link and the daily both need the connection at startup)
    /// share the attempt already under way instead of starting another, which would cancel the first.
    /// </summary>
    public sealed class SharedAttempt
    {
        private Task _running;
        private string _key;

        /// <summary>Joins the attempt for <paramref name="key"/> if one is under way, else starts one.</summary>
        public Task Run(string key, Func<Task> start)
        {
            if (!IsRunning(key))
            {
                _key = key;
                _running = start();
            }
            return _running;
        }

        public bool IsRunning(string key) => _running != null && !_running.IsCompleted && _key == key;
    }
}
