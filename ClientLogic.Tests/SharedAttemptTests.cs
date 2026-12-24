using System;
using System.Threading.Tasks;
using Ricochet.Client.Game;
using Xunit;

namespace ClientLogic.Tests
{
    public class SharedAttemptTests
    {
        private readonly SharedAttempt _attempt = new SharedAttempt();
        private int _starts;

        private Func<Task> Start(TaskCompletionSource<bool> done) => () =>
        {
            _starts++;
            return done.Task;
        };

        [Fact]
        public async Task CallersDuringAnAttempt_ShareIt()
        {
            var done = new TaskCompletionSource<bool>();
            Task lobby = _attempt.Run("server", Start(done));
            Task daily = _attempt.Run("server", Start(done));

            Assert.Equal(1, _starts);
            Assert.False(daily.IsCompleted);
            done.SetResult(true);
            await Task.WhenAll(lobby, daily);
        }

        [Fact]
        public async Task AFailure_ReachesEveryCaller_AndTheNextCallTriesAgain()
        {
            var fails = new TaskCompletionSource<bool>();
            Task lobby = _attempt.Run("server", Start(fails));
            Task daily = _attempt.Run("server", Start(fails));
            fails.SetException(new InvalidOperationException());
            await Assert.ThrowsAsync<InvalidOperationException>(() => lobby);
            await Assert.ThrowsAsync<InvalidOperationException>(() => daily);

            await _attempt.Run("server", () => { _starts++; return Task.CompletedTask; });
            Assert.Equal(2, _starts);
        }

        [Fact]
        public void AnotherServer_GetsItsOwnAttempt()
        {
            _attempt.Run("one", Start(new TaskCompletionSource<bool>()));
            _attempt.Run("two", Start(new TaskCompletionSource<bool>()));
            Assert.Equal(2, _starts);
        }
    }
}
