using System;
using System.Linq;
using Xunit;
using Xunit.Abstractions;

namespace SharedLogic.Tests;

public class RatingRulesTests
{
    private readonly ITestOutputHelper _output;
    public RatingRulesTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void GlickosOwnExample()
    {
        // One of the three games in glicko.pdf's example: 1500 (200) beats 1400 (30), expected 0.639.
        Assert.Equal(0.639, RatingRules.Expected(new Rating(1500, 200), new Rating(1400, 30)), 3);
        Assert.Equal(0.432, RatingRules.Expected(new Rating(1500, 200), new Rating(1550, 100)), 3);
    }

    [Theory]
    [InlineData(0, 6, RatedOutcome.GaveUp)]
    [InlineData(6, 6, RatedOutcome.Shortest)]
    [InlineData(7, 6, RatedOutcome.OneOver)]
    [InlineData(8, 6, RatedOutcome.TwoOver)]
    [InlineData(9, 6, RatedOutcome.Long)]
    public void Outcomes(int moves, int shortest, RatedOutcome expected) => Assert.Equal(expected, RatingRules.Outcome(moves, shortest));

    // Fast shortest, slow shortest, 1 over fast and slow, 2 over fast, 3+, gave up.
    [Theory]
    [InlineData(700, 20, 13, 8, 6, 3, -10, -20)]
    [InlineData(1100, 20, 12, 8, 6, -4, -10, -20)]
    [InlineData(1500, 20, 10, 5, 4, -6, -12, -20)]
    [InlineData(2000, 20, 10, 3, 2, -8, -14, -20)]
    [InlineData(2500, 20, 10, -2, -2, -8, -14, -20)]
    public void AnEvenBoard(int rating, int fast, int slow, int oneOver, int oneOverSlow, int twoOver, int longer, int gaveUp)
    {
        int Change(int board, RatedOutcome o, double speed = 1) =>
            RatingRules.After(new Rating(rating, RatingRules.MinPlayerDeviation), new Rating(board, RatingRules.BoardDeviation), o, speed).Shown - rating;
        Assert.Equal(new[] { fast, slow, oneOver, oneOverSlow, twoOver, longer, gaveUp }, new[]
        {
            Change(rating, RatedOutcome.Shortest), Change(rating, RatedOutcome.Shortest, 0), Change(rating, RatedOutcome.OneOver), Change(rating, RatedOutcome.OneOver, 0),
            Change(rating, RatedOutcome.TwoOver), Change(rating, RatedOutcome.Long), Change(rating, RatedOutcome.GaveUp),
        });
        // Harder boards give more and take less; however easy, the shortest gives something.
        Assert.True(Change(rating + 200, RatedOutcome.Shortest) > fast && Change(rating + 200, RatedOutcome.GaveUp) > gaveUp);
        Assert.True(Change(rating - 200, RatedOutcome.Shortest) < fast && Change(rating - 200, RatedOutcome.GaveUp) < gaveUp);
        Assert.True(Change(100, RatedOutcome.Shortest, 0) >= 1);
    }

    [Fact]
    public void EarlyBoardsCountForMore_ButSkipNoRank()
    {
        Rating climber = RatingRules.NewPlayer;
        for (int i = 0; i < 5; i++)
            climber = RatingRules.After(climber, new Rating(climber.Value, RatingRules.BoardDeviation), RatedOutcome.Shortest, 1, i);
        Assert.InRange(climber.Shown, 480, 600);
    }

    [Theory]
    [InlineData(700, 0.65, 0.3)]
    [InlineData(1500, 0.25, 0.2)]
    public void TheFirst24Boards_KeepTheirOwnPace(int rating, double slowShare, double oneOver)
    {
        var board = new Rating(rating, RatingRules.BoardDeviation);
        double Gain(int played, RatedOutcome outcome, double speed) =>
            RatingRules.After(new Rating(rating, RatingRules.MinPlayerDeviation), board, outcome, speed, played).Value - rating;
        for (int played = 0; played < 24; played++)
        {
            double even = 10 * Math.Pow((130 - 70 * played / 30.0) / 60, 2);
            Assert.Equal(even, Gain(played, RatedOutcome.Shortest, 1), 6);
            Assert.Equal(even * slowShare, Gain(played, RatedOutcome.Shortest, 0), 6);
            Assert.Equal(even * oneOver, Gain(played, RatedOutcome.OneOver, 1), 6);
            Assert.Equal(-even, Gain(played, RatedOutcome.GaveUp, 1), 6);
        }
        foreach (int played in new[] { 24, 30, 500 })
            Assert.Equal(20, Gain(played, RatedOutcome.Shortest, 1), 6);
    }

    [Fact]
    public void Levels()
    {
        Assert.Equal("Novice", RatingRules.LevelOf(150).Name);
        Assert.Equal("Skilled", RatingRules.LevelOf(1399).Name);
        Assert.Equal("Expert", RatingRules.LevelOf(1400).Name);
        Assert.Equal("Grandmaster", RatingRules.LevelOf(2500).Name);
        for (int i = 1; i < RatingRules.LevelCount; i++) // no gaps between the levels' boards
            Assert.InRange(RatingRules.Level(i).MinMoves, RatingRules.Level(i - 1).MinMoves + 1, RatingRules.Level(i - 1).MaxMoves);
        Assert.Equal(new[] { "Novice 1", "Novice 1", "Novice 2", "Novice 3", "Apprentice 1", "Skilled 2", "Master 3", "Grandmaster" },
            new[] { 150, 399, 400, 599, 600, 1100, 2199, 2200 }.Select(RatingRules.RankName));
    }

    [Fact]
    public void ExpertAndUp_AreEnteredWithAShortestSolution()
    {
        foreach (int line in new[] { 1400, 1800, 2200 })
        {
            Rating player = new Rating(line - 1.4, 130), hard = new Rating(line + 300, RatingRules.BoardDeviation);
            Assert.True(RatingRules.After(player, hard, RatedOutcome.OneOver, 1, 0).Shown < line);
            Assert.True(RatingRules.After(player, hard, RatedOutcome.Shortest, 0, 0).Shown >= line);
        }
        Assert.True(RatingRules.After(new Rating(949, 60), new Rating(949, 120), RatedOutcome.OneOver).Shown >= 950); // not the early ones
    }

    [Theory]
    [InlineData(300, 0, 300)]
    [InlineData(120, 0, 300)] // below every rank
    [InlineData(399, 0, 300)]
    [InlineData(400, 300, 400)]
    [InlineData(340, 400, 400)]
    [InlineData(339, 400, 300)]
    [InlineData(1340, 1400, 1400)]
    [InlineData(1339, 1400, 1250)]
    [InlineData(1339, 0, 1250)]
    [InlineData(2140, 2200, 2200)]
    [InlineData(2139, 2200, 2066)]
    [InlineData(2900, 1250, 2200)]
    public void ARank_IsKeptALittleBelowItsStart(int rating, int held, int rank)
    {
        Assert.Equal(rank, RatingRules.RankAt(rating, held));
        Assert.Equal(rank, RatingRules.RankAt(rank)); // a rank's start is in that rank
    }

    [Fact]
    public void NearALine_BoardsOfBothLevelsAreDealt()
    {
        Assert.Equal((2, 3), RatingRules.DealMoves(300));
        Assert.Equal((5, 8), RatingRules.DealMoves(1200));
        Assert.Equal((5, 12), RatingRules.DealMoves(1399));
        Assert.Equal((5, 12), RatingRules.DealMoves(1400));
        Assert.Equal((12, 17), RatingRules.DealMoves(2200));
        Assert.Equal((15, 17), RatingRules.DealMoves(2350));
    }

    [Fact]
    public void LongerBoards_AndMoreRobots_StartHigher()
    {
        for (int length = 2; length < 18; length++)
            Assert.True(RatingRules.Estimate(length + 1, 1).Value > RatingRules.Estimate(length, 1).Value);
        Assert.True(RatingRules.Estimate(8, 3).Value > RatingRules.Estimate(8, 2).Value);
        Assert.True(RatingRules.Estimate(8, 2, ways: 1).Value > RatingRules.Estimate(8, 2, ways: 100).Value);
        // The point of it: a rating doesn't give the length away.
        Assert.True(RatingRules.Estimate(6, 3, ways: 1).Value > RatingRules.Estimate(8, 1, ways: 60).Value);
    }

    [Fact]
    public void Speed_ShrinksTheGain_ButTheShortestAlwaysBeatsAFastLongerOne()
    {
        Assert.Equal((10, 60), RatingRules.SpeedWindow(100));
        Assert.Equal((20, 180), RatingRules.SpeedWindow(1000));
        Assert.Equal((30, 360), RatingRules.SpeedWindow(1700));
        Assert.Equal(RatingRules.SpeedWindow(2200), RatingRules.SpeedWindow(2900));
        Assert.Equal(1, RatingRules.SpeedLeft(1000, 15));
        Assert.Equal(0.5, RatingRules.SpeedLeft(1000, 100), 6);
        Assert.Equal(0, RatingRules.SpeedLeft(1000, 5000));
        foreach (double deviation in new[] { 60.0, 250 })
        foreach (int rating in new[] { 700, 1000, 1500, 2000, 2400 })
            for (int board = 100; board <= 2700; board += 100)
            {
                Rating player = new Rating(rating, deviation), its = new Rating(board, RatingRules.BoardDeviation);
                double fast = RatingRules.After(player, its, RatedOutcome.Shortest, 1).Value, slow = RatingRules.After(player, its, RatedOutcome.Shortest, 0).Value;
                Assert.True(fast >= slow && slow > player.Value);
                Assert.True(fast > slow || board < rating - RatingRules.Reach); // far easier boards give the least there is either way
                Assert.True(slow >= RatingRules.After(player, its, RatedOutcome.OneOver, 1).Value);
                Assert.True(RatingRules.After(player, its, RatedOutcome.OneOver, 1).Value >= RatingRules.After(player, its, RatedOutcome.OneOver, 0).Value);
            }
    }

    [Fact]
    public void TimeAway_MakesARatingLessSure_NeverMoreThanNew()
    {
        var player = new Rating(1200, 60);
        Assert.Equal(60, RatingRules.Rested(player, 0).Deviation, 6);
        Assert.InRange(RatingRules.Rested(player, 40).Deviation, 70, 90);
        Assert.Equal(RatingRules.StartDeviation, RatingRules.Rested(player, 5000).Deviation, 6);
    }

    /// <summary>
    /// Simulated players, by the length they find the shortest of half the time: they end up in the rank meant for them and then
    /// stay put, so a rating that rises means getting better, not just playing more.
    /// </summary>
    [Fact]
    public void SimulatedPlayers_ReachTheirRank_AndDontDrift()
    {
        double previous = 0;
        foreach ((int skill, string rank) in new[] { (5, "Skilled"), (9, "Expert"), (13, "Master"), (16, "Grandmaster") })
        {
            double[] early = new double[40], late = new double[40];
            for (int i = 0; i < 40; i++)
                (early[i], late[i]) = Simulate(skill, null, i);
            _output.WriteLine($"{skill} moves: {early.Average():0}, later {late.Average():0}");
            Assert.Equal(rank, RatingRules.LevelOf((int)late.Average()).Name);
            Assert.InRange(late.Average() - early.Average(), -25, 25);
            Assert.True(late.Average() > previous + 100);
            previous = late.Average();
        }
        Assert.InRange(Simulate(0, RatedOutcome.OneOver, 1).Late, 1300, 1399.5); // never the shortest: never an Expert
        Assert.True(Simulate(0, RatedOutcome.TwoOver, 1).Late < 1000);
    }

    [Theory]
    [InlineData(300, 2, 1, 1, -2)]
    [InlineData(700, 2, 1, 1, -2)]
    [InlineData(1000, 2, 1, -1, -2)]
    [InlineData(1500, 2, 1, -1, -2)]
    [InlineData(1900, 2, 1, -1, -2)]
    [InlineData(2300, 2, -1, -1, -2)]
    public void Worth_MatchesWhatTheRatingDoes(int rating, params int[] worth)
    {
        var player = new Rating(rating, 60);
        var board = new Rating(rating, RatingRules.BoardDeviation);
        for (int over = 0; over < worth.Length; over++)
        {
            RatedOutcome outcome = RatedOutcome.Shortest - over;
            Assert.Equal(worth[over], RatingRules.Worth(rating, outcome));
            Assert.Equal(Math.Sign(worth[over]), Math.Sign(RatingRules.After(player, board, outcome).Value - rating));
        }
    }

    // The average rating over plays 1000-1500 and 2500-3000.
    private static (double Early, double Late) Simulate(int skill, RatedOutcome? always, int seed)
    {
        var random = new Random(seed);
        double Chance(double x) => 1 / (1 + Math.Exp(-x));
        Rating player = RatingRules.NewPlayer;
        double early = 0, late = 0;
        for (int play = 0; play < 3000; play++)
        {
            (int min, int max) = RatingRules.DealMoves(player.Value);
            double wanted = RatingRules.Deal(player.Value, random.NextDouble());
            (int length, double rating) = Enumerable.Range(min, max - min + 1)
                .Select(l => (l, RatingRules.Estimate(l, random.Next(1, 4)).Value)).MinBy(b => Math.Abs(b.Value - wanted));
            RatedOutcome outcome = always ?? (random.NextDouble() < Chance((skill - length) / 1.3) ? RatedOutcome.Shortest
                : random.NextDouble() > Chance((skill + 4 - length) / 1.5) ? RatedOutcome.GaveUp
                : random.NextDouble() switch { < 0.4 => RatedOutcome.OneOver, < 0.65 => RatedOutcome.TwoOver, _ => RatedOutcome.Long });
            player = RatingRules.After(player, new Rating(rating, RatingRules.BoardDeviation), outcome, random.NextDouble(), play);
            if (play >= 1000 && play < 1500) early += player.Value / 500;
            if (play >= 2500) late += player.Value / 500;
        }
        return (early, late);
    }
}
