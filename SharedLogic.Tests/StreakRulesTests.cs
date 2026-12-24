using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace SharedLogic.Tests;

public class StreakRulesTests
{
    // Puzzle 1 is Monday, January 4, 2027.
    private static readonly DateTime Monday = new(2027, 1, 4);

    private static StreakInfo On(int today, params int[] solved) => StreakRules.Count(solved, today, Monday.AddDays(today - 1));

    [Fact]
    public void AMissedDay_IsCoveredOnceAWeek_AndDoesntCount()
    {
        StreakInfo friday = On(5, 1, 2, 3, 5); // Thursday missed
        Assert.Equal(4, friday.Current);
        Assert.Equal(new[] { 4 }, friday.Frozen);
        Assert.False(friday.FreezeReady);
        Assert.Equal(4, friday.Longest);

        StreakInfo sunday = On(7, 1, 2, 3, 5); // Saturday missed too: this week's freeze is gone
        Assert.Equal(0, sunday.Current);
        Assert.Empty(sunday.Frozen);
        Assert.False(sunday.FreezeReady);
        Assert.Equal(4, sunday.Longest);
    }

    [Fact]
    public void ANewFreezeComesOnMonday()
    {
        Assert.False(On(7, 1, 2, 3, 5, 6, 7).FreezeReady);
        Assert.True(On(8, 1, 2, 3, 5, 6, 7).FreezeReady); // Monday
        StreakInfo wednesday = On(10, 1, 2, 3, 5, 6, 7, 8, 10); // Tuesday missed as well
        Assert.Equal(8, wednesday.Current);
        Assert.Equal(new[] { 4, 9 }, wednesday.Frozen);
    }

    [Fact]
    public void TodayIsntMissedUntilItsOver()
    {
        StreakInfo info = On(3, 1, 2);
        Assert.Equal(2, info.Current);
        Assert.True(info.FreezeReady);
        Assert.Empty(info.Frozen);
        Assert.Equal(3, On(3, 1, 2, 3).Current);
    }

    [Fact]
    public void NoStreak_NoFreeze()
    {
        Assert.False(On(3).FreezeReady);
        Assert.Equal(0, On(3).Current);
        Assert.Equal(1, On(3, 3).Current);
        Assert.Equal(0, On(9, 1).Current); // Tuesday was covered, Wednesday wasn't
    }

    [Fact]
    public void StreaksLostBeforeFreezesExisted_StayLost()
    {
        DateTime before = StreakRules.FreezeStart.AddDays(-7);
        StreakInfo info = StreakRules.Count(new[] { 1, 2, 4 }, 4, before.AddDays(3));
        Assert.Equal(1, info.Current);
        Assert.Equal(2, info.Longest);
        Assert.False(info.FreezeReady);
        Assert.Equal(DayOfWeek.Monday, StreakRules.FreezeStart.DayOfWeek);
    }

    [Fact]
    public void WithoutMisses_ItsTheDaysInARow()
    {
        StreakInfo info = On(20, Enumerable.Range(1, 20).ToArray());
        Assert.Equal(20, info.Current);
        Assert.Equal(20, info.Longest);
        Assert.True(info.FreezeReady);
    }
}
