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

        [Fact]
        public void Stakes_SayWhatALongerSolveCosts()
        {
            Assert.Equal("Your first solve counts. 3 or more moves over the shortest loses points", RatedState.Stakes(Status(300, 300)));
            Assert.Equal("Your first solve counts. Only the shortest wins points", RatedState.Stakes(Status(2300, 2300)));
        }

        private static RatedState Playing()
        {
            var state = new RatedState();
            state.BeginLoading();
            state.OnBoard(new RatedBoard { Id = 7, Board = BoardCodec.Encode(Setup), SecondsPlayed = 12, Status = Status(1252, 1252) }, 10f);
            return state;
        }

        private static RatingStatus Status(int rating, int best, int held = 0) => new RatingStatus { Rating = rating, Best = best, RankFrom = RatingRules.RankAt(rating, held), Played = 5, History = new[] { 1180, rating } };

        private static RatedResult Result(int moves, int rating, int best, int bestBefore, int held = 1250) => new RatedResult
        {
            Id = 7, Moves = moves, Shortest = MoveCodec.Encode(Best), Change = 9, SpeedPoints = moves == Best.Length ? 4 : 0, Seconds = 42, BoardRating = 1180, BestBefore = bestBefore, RankBefore = held, Status = Status(rating, best, held),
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
            Assert.Equal(1, state.RankMove);
            Assert.Equal("You're Expert 1 now!", state.Detail);
        }

        [Theory]
        [InlineData(300, 400, 409, 396, false)] // a Novice division: on the card
        [InlineData(300, 600, 603, 594, true)] // any new rank
        [InlineData(600, 716, 720, 711, true)] // from Apprentice on, divisions too
        [InlineData(950, 1100, 1103, 1094, true)]
        [InlineData(950, 1100, 1103, 1130, false)] // been there before
        [InlineData(1933, 2066, 2070, 2061, true)]
        [InlineData(1100, 950, 1066, 1130, false)] // down
        public void ABigMoment_IsAFirstRank_OrAFirstDivisionFromApprenticeOn(int before, int from, int rating, int best, bool big)
        {
            RatedState state = Playing();
            state.Finish(Best, 30f);
            RatedResult result = Result(Best.Length, rating, Math.Max(rating, best), best);
            (result.RankBefore, result.Status.RankFrom) = (before, from);
            state.OnResult(result);
            Assert.Equal(big, state.IsBigMoment);
        }

        [Fact]
        public void ARankIsLost_ALittleBelowItsStart()
        {
            RatedState state = Playing();
            state.Finish(new Move[0], 30f);
            state.OnResult(Result(0, 1341, 1410, 1410, held: 1400));
            Assert.Equal(0, state.RankMove);
            Assert.Equal("Expert 1 \u00b7 192 to go", RatedState.LevelLine(state.Status));
            Assert.Equal("", RatedState.BestLine(state.Status));
            state = Playing();
            state.Finish(new Move[0], 30f);
            state.OnResult(Result(0, 1339, 1410, 1410, held: 1400));
            Assert.Equal(-1, state.RankMove);
            Assert.Null(state.NewLevel);
            Assert.Equal($"The shortest was {Best.Length}.", state.Detail);
            Assert.Equal("Skilled 3 \u00b7 61 to Expert", RatedState.LevelLine(state.Status));
            Assert.Equal("Best: Expert 1", RatedState.BestLine(state.Status));
        }

        [Fact]
        public void AStatusFromBeforeRanksCouldBeLost_GetsOne()
        {
            var state = new RatedState();
            state.OnStatus(new RatingStatus { Rating = 1120, Best = 1500 });
            Assert.Equal(1100, state.Status.RankFrom);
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

            Assert.Equal("Skilled 3 · 148 to Expert", RatedState.LevelLine(Status(1252, 1252)));
            Assert.Equal("Skilled 2 · 170 to go", RatedState.LevelLine(Status(1080, 1120, 1100))); // the rank stays
            Assert.Equal("Grandmaster", RatedState.LevelLine(Status(2210, 2210)));
            Assert.Equal(0.5f, RatedState.Progress(1325, 1250), 2);
            Assert.Equal(0f, RatedState.Progress(1080, 1100));
            Assert.Equal(1f, RatedState.Progress(2180, 2200));
            Assert.Equal("1,240", RatedState.Number(1240));

            state = Playing();
            state.Finish(Best, 30f);
            state.OnResult(Result(Best.Length + 1, 1255, 1255, 1245, held: 1100)); // a new division: no new level, but said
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
