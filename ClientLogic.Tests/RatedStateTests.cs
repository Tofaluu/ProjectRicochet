using System;
using System.Linq;
using Ricochet.Client.Game;
using SharedLogic;
using Xunit;

namespace ClientLogic.Tests
{
    public class RatedStateTests
    {
        private static readonly RoundSetup Setup = BoardGenerator.GenerateRound(new Random(3));
        private static readonly Move[] Best = Solver.Solve(Setup).Moves;

        private static RatedState Playing()
        {
            var state = new RatedState();
            state.BeginLoading();
            state.OnBoard(new RatedBoard { Id = 7, Board = BoardCodec.Encode(Setup), SecondsPlayed = 12, Status = Status(1252, 1252) }, 10f);
            return state;
        }

        private static RatingStatus Status(int rating, int best) => new RatingStatus { Rating = rating, Best = best, Played = 5, History = new[] { 1180, rating } };

        private static RatedResult Result(int moves, int rating, int best, int bestBefore) => new RatedResult
        {
            Id = 7, Moves = moves, Shortest = MoveCodec.Encode(Best), Change = 9, SpeedPoints = moves == Best.Length ? 4 : 0, Seconds = 42, BoardRating = 1180, BestBefore = bestBefore, Status = Status(rating, best),
        };

        [Fact]
        public void OnlyTheFirstSolutionCounts()
        {
            RatedState state = Playing();
            Assert.Equal(RatedStage.Playing, state.Stage);
            Assert.True(state.Finish(Best, 30f));
            Assert.False(state.Finish(Best, 30f));
            state.OnResult(new RatedResult { Id = 6 }); // another board's answer, late
            Assert.Equal(RatedStage.Sending, state.Stage);
            state.OnResult(Result(Best.Length, 1261, 1261, 1252));
            Assert.Equal(RatedStage.Done, state.Stage);
            Assert.Equal(1261, state.Status.Rating);
            Assert.Null(state.NewLevel);
            Assert.EndsWith("The shortest!", state.Headline);
            Assert.False(state.Finish(Best, 30f));
        }

        [Fact]
        public void AFailedSend_IsSentAgain_AFailedLoadIsnt()
        {
            RatedState state = Playing();
            state.Finish(Best, 30f);
            state.OnFailed("offline");
            Assert.True(state.Resend());
            Assert.Equal(Best, state.Moves);
            state.BeginLoading();
            state.OnFailed("offline");
            Assert.False(state.Resend());
        }

        [Fact]
        public void TheClock_RunsOnlyInSight()
        {
            RatedState state = Playing();
            Assert.True(state.ClockRunning);
            Assert.Equal(1f, state.SpeedLeft(18f)); // 20 s in: nothing gone yet
            Assert.Equal(32, state.Elapsed(30f), 3);
            float left = state.SpeedLeft(30f);
            Assert.InRange(left, 0.5f, 0.999f);
            state.Pause(30f);
            Assert.Equal(left, state.SpeedLeft(9000f));
            state.Resume(9000f);
            state.SyncClock(35, 9001f);
            Assert.Equal(40, state.Elapsed(9006f), 3);
            Assert.Equal(0f, state.SpeedLeft(20000f));
        }

        [Fact]
        public void ANewLevel_IsTheFirstTimeOnly()
        {
            RatedState state = Playing();
            state.Finish(Best, 30f);
            state.OnResult(Result(Best.Length, 1403, 1403, 1394));
            Assert.Equal("Expert", state.NewLevel.Name);
            state = Playing();
            state.Finish(Best, 30f);
            state.OnResult(Result(Best.Length, 1403, 1410, 1410)); // been there before
            Assert.Null(state.NewLevel);
        }

        [Fact]
        public void WhatItSays()
        {
            RatedState state = Playing();
            state.Finish(new Move[0], 30f);
            state.OnResult(Result(0, 1244, 1252, 1252));
            Assert.Equal("Not this one", state.Headline);
            Assert.Equal($"The shortest was {Best.Length}.", state.Detail);
            state = Playing();
            state.Finish(Best, 30f);
            state.OnResult(Result(Best.Length + 1, 1255, 1255, 1252));
            Assert.Equal($"The shortest was {Best.Length}. So close.", state.Detail);
            Assert.Equal("Board rated 1,180 · 0:42", state.Facts);
            state = Playing();
            state.Finish(Best, 30f);
            state.OnResult(Result(Best.Length, 1261, 1261, 1252));
            Assert.Equal("Board rated 1,180 · 0:42 · +4 for speed", state.Facts);

            Assert.Equal("Skilled 3 · 148 to Expert 1", RatedState.LevelLine(Status(1252, 1252)));
            Assert.Equal("Skilled 2 · 170 to Skilled 3", RatedState.LevelLine(Status(1080, 1120))); // the rank stays
            Assert.Equal("Grandmaster", RatedState.LevelLine(Status(2210, 2210)));
            Assert.Equal(0.5f, RatedState.Progress(1325, 1325), 2);
            Assert.Equal(0f, RatedState.Progress(1080, 1120));
            Assert.Equal(1f, RatedState.Progress(2180, 2210));
            Assert.Equal("1,240", RatedState.Number(1240));

            state = Playing();
            state.Finish(Best, 30f);
            state.OnResult(Result(Best.Length + 1, 1255, 1255, 1245)); // a new division: no new level, but said
            Assert.Null(state.NewLevel);
            Assert.Equal("You're Skilled 3 now!", state.Detail);
            Assert.Equal(new[] { "+3", "\u22128", "0" }, new[] { 3, -8, 0 }.Select(RatedState.Signed));
            Assert.Equal(72, RatedState.RecentChange(Status(1252, 1252)));
        }

        [Theory]
        [InlineData(PushSupport.CanAsk, true, true, ReminderWay.Push)]
        [InlineData(PushSupport.Allowed, true, false, ReminderWay.Push)]
        [InlineData(PushSupport.NeedsHomeScreen, true, true, ReminderWay.HomeScreen)]
        [InlineData(PushSupport.Blocked, true, true, ReminderWay.Email)]
        [InlineData(PushSupport.CanAsk, false, true, ReminderWay.Email)]
        [InlineData(PushSupport.None, true, false, ReminderWay.None)]
        public void TheReminderComesTheBestWayThereIs(PushSupport push, bool pushes, bool emails, ReminderWay way) =>
            Assert.Equal(way, ReminderOffer.Way(push, pushes, emails));

        [Fact]
        public void Hours() => Assert.Equal(new[] { "12 AM", "9 AM", "12 PM", "6 PM" }, new[] { 0, 9, 12, 18 }.Select(ReminderOffer.Hour));
    }
}
