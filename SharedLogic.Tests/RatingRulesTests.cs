using System;
using System.Collections.Generic;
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
    [InlineData(7, 6, RatedOutcome.Close)]
    [InlineData(8, 6, RatedOutcome.Close)]
    [InlineData(9, 6, RatedOutcome.Long)]
    public void Outcomes(int moves, int shortest, RatedOutcome expected) => Assert.Equal(expected, RatingRules.Outcome(moves, shortest));

    [Fact]
    public void AnEvenBoard_ShortestGains_CloseHolds_LongAndGivingUpLose()
    {
        var player = new Rating(1200, RatingRules.MinPlayerDeviation);
        var board = new Rating(1200, 60);
        int Change(RatedOutcome o) => RatingRules.After(player, board, o).Shown - player.Shown;
        Assert.InRange(Change(RatedOutcome.Shortest), 8, 12);
        Assert.InRange(Change(RatedOutcome.Close), -1, 1);
        Assert.InRange(Change(RatedOutcome.Long), -7, -2);
        Assert.InRange(Change(RatedOutcome.GaveUp), -12, -8);
        // Early boards count for more, but no rank is skipped in a few.
        Rating climber = RatingRules.NewPlayer;
        for (int i = 0; i < 5; i++)
            climber = RatingRules.After(climber, new Rating(climber.Value, RatingRules.BoardDeviation), RatedOutcome.Shortest, 1, i);
        Assert.InRange(climber.Shown, 480, 600);
        // What the player takes, the board gives - unless they're still climbing.
        Assert.Equal(board, RatingRules.BoardAfter(board, player, RatedOutcome.Shortest, played: 5));
        Assert.True(RatingRules.BoardAfter(board, player, RatedOutcome.Shortest).Value < board.Value);
        Assert.True(RatingRules.BoardAfter(board, player, RatedOutcome.GaveUp).Value > board.Value);
    }

    [Fact]
    public void Levels()
    {
        Assert.Equal("Novice", RatingRules.LevelOf(150).Name);
        Assert.Equal("Skilled", RatingRules.LevelOf(1099).Name);
        Assert.Equal("Expert", RatingRules.LevelOf(1100).Name);
        Assert.Equal("Grandmaster", RatingRules.LevelOf(2000).Name);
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
        Assert.Equal((30, 360), RatingRules.SpeedWindow(2500));
        Assert.Equal(1, RatingRules.SpeedLeft(1000, 15));
        Assert.Equal(0.5, RatingRules.SpeedLeft(1000, 100), 6);
        Assert.Equal(0, RatingRules.SpeedLeft(1000, 5000));
        foreach (double deviation in new[] { 60.0, 250 })
            for (int board = 100; board <= 2000; board += 100)
            {
                Rating player = new Rating(1000, deviation), its = new Rating(board, RatingRules.BoardDeviation);
                double fast = RatingRules.After(player, its, RatedOutcome.Shortest, 1).Value, slow = RatingRules.After(player, its, RatedOutcome.Shortest, 0).Value;
                Assert.True(fast > slow && slow > player.Value);
                Assert.True(slow >= RatingRules.After(player, its, RatedOutcome.Close, 1).Value);
                Assert.Equal(RatingRules.After(player, its, RatedOutcome.Close, 1).Value, RatingRules.After(player, its, RatedOutcome.Close, 0).Value);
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
    /// Simulated players of fixed strength on a pool whose estimates are off: their ratings settle by strength and then stay
    /// put, so a rating that rises means getting better, not just playing more.
    /// </summary>
    [Fact]
    public void SimulatedPlayers_SettleByStrength_AndDontDrift()
    {
        var random = new Random(11);
        var truth = new List<double>();
        var boards = new List<Rating>();
        for (int length = 2; length <= 15; length++)
            for (int i = 0; i < 60; i++)
            {
                Rating start = RatingRules.Estimate(length, random.Next(1, 4));
                boards.Add(start);
                truth.Add(start.Value + 100 * Gaussian(random)); // the estimate is about 100 off
            }
        double startMean = boards.Average(b => b.Value);

        double[] skills = Enumerable.Range(0, 60).Select(i => 400 + 1200.0 * i / 59).ToArray();
        Rating[] players = skills.Select(_ => RatingRules.NewPlayer).ToArray();
        var played = skills.Select(_ => new HashSet<int>()).ToArray();
        double[] early = new double[skills.Length], late = new double[skills.Length];
        var climb = new int[skills.Length]; // boards until within 150 of their strength
        const int Plays = 400;
        for (int play = 0; play < Plays; play++)
            for (int p = 0; p < skills.Length; p++)
            {
                double wanted = Math.Clamp(players[p].Value + RatingRules.Reach * (2 * random.NextDouble() - 1), 250, 1900);
                int[] near = Enumerable.Range(0, boards.Count).Where(b => !played[p].Contains(b))
                    .OrderBy(b => Math.Abs(boards[b].Value - wanted)).Take(6).ToArray();
                int board = near[random.Next(near.Length)];
                played[p].Add(board);
                // The further above the board, by skill or luck, the closer to the shortest (against an even board: half the points).
                double u = random.NextDouble(), form = skills[p] - truth[board] + 400 / Math.Log(10) * Math.Log(u / (1 - u));
                RatedOutcome outcome = form > 135 ? RatedOutcome.Shortest : form > -35 ? RatedOutcome.Close
                    : form > -155 ? RatedOutcome.Long : RatedOutcome.GaveUp;
                double speed = random.NextDouble();
                (players[p], boards[board]) = (RatingRules.After(players[p], boards[board], outcome, speed, play),
                    RatingRules.BoardAfter(boards[board], players[p], outcome, speed, play));
                if (climb[p] == 0 && players[p].Value > skills[p] - 150)
                    climb[p] = play + 1;
                if (play >= 100 && play < 200) early[p] += players[p].Value / 100;
                if (play >= Plays - 100) late[p] += players[p].Value / 100;
            }

        double drift = late.Average() - early.Average(), boardDrift = boards.Average(b => b.Value) - startMean;
        double error = skills.Zip(late, (s, r) => r - s).Select(e => e - (late.Average() - skills.Average())).Select(Math.Abs).Average();
        _output.WriteLine($"players drift {drift:0.0}, boards drift {boardDrift:0.0}, offset {late.Average() - skills.Average():0.0}, spread error {error:0.0}");
        foreach (int p in new[] { 0, 20, 40, 59 })
            _output.WriteLine($"strength {skills[p]:0}: early {early[p]:0}, late {late[p]:0}, there after {climb[p]}");
        Assert.InRange(late.Average() - skills.Average(), -80, 40); // slow solves earn less, so everyone sits a little lower
        Assert.InRange(drift, -40, 40);
        Assert.InRange(boardDrift, -40, 40);
        Assert.InRange(error, 0, 60);
        Assert.True(climb.Average() < 80 && climb.Max() < 300, // slow on purpose: ranks should feel earned
            $"climb {climb.Average():0} on average, {climb.Max()} at most");
        Assert.True(late.Skip(40).Average() > late.Take(20).Average() + 300);
    }

    private static double Gaussian(Random random) =>
        Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
}
