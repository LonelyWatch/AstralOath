using System.Globalization;
using AstralOath.Server.Arena;
using AstralOath.Server.BattleRecords;
using Xunit;

public sealed class BattleRecordTests
{
    [Theory]
    [InlineData(1UL, "00000001")]
    [InlineData(99999999UL, "99999999")]
    [InlineData(100000000UL, "100000000")]
    [InlineData(ulong.MaxValue, "18446744073709551615")]
    public void NumbersExpandWithoutTruncationOrCulture(ulong id, string expected)
    {
        var old = CultureInfo.CurrentCulture;
        try { CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA"); Assert.Equal(expected, BattleRecordRules.Number(id)); }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Theory]
    [InlineData(0)] [InlineData(-1)] [InlineData(51)]
    public void ListsRejectUnboundedSizes(int size) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => BattleRecordRules.Limit(size));

    [Fact]
    public void DefaultPageAndCursorAreBoundedAndStrict()
    {
        Assert.Equal(20, BattleRecordRules.Limit(null));
        Assert.Equal(50, BattleRecordRules.Limit(50));
        Assert.Null(BattleRecordRules.Cursor(null));
        Assert.Equal(123UL, BattleRecordRules.Cursor("00000123"));
        foreach (var bad in new[] { "0", "-1", " 1", "+1", "1 ", "18446744073709551616", "1;DROP" })
            Assert.Throws<ArgumentException>(() => BattleRecordRules.Cursor(bad));
    }

    [Fact]
    public void WaitingUsesActingSeatsReadyInsteadOfOpponentsLateReadiness()
    {
        var clock = new ArenaBattleTurnClock(1, 3, "actor", 1000, 15, 30);
        clock.Ready(true, 1, 3, "actor", 2000);
        clock.Ready(false, 1, 3, "actor", 7000);
        Assert.Equal(6000, clock.DecisionElapsed(true, 8000));
        Assert.Equal(1000, clock.DecisionElapsed(false, 8000));
        Assert.Equal(7000, clock.TotalElapsed(8000));
        // Repeated readiness cannot reset the recorded decision clock.
        clock.Ready(true, 1, 3, "actor", 7800);
        Assert.Equal(6000, clock.DecisionElapsed(true, 8000));
    }

    [Fact]
    public void ExpiredAndEarlyTurnsRecordHonestNonnegativeDurations()
    {
        var clock = new ArenaBattleTurnClock(1, 3, "actor", 1000, 15, 30);
        Assert.Equal(0, clock.DecisionElapsed(true, 1500));
        Assert.Equal(500, clock.TotalElapsed(1500));
        clock.Advance(31000);
        Assert.Equal(15000, clock.DecisionElapsed(true, 46000));
        Assert.Equal(45000, clock.TotalElapsed(46000));
    }

    [Fact]
    public void ReadinessAfterPresentationFallbackIsRecordedWithoutExtendingDeadline()
    {
        var clock=new ArenaBattleTurnClock(1,3,"actor",1000,15,30);
        clock.Advance(31000);
        long? originalDeadline=clock.DeadlineUnixMilliseconds;
        Assert.True(clock.Ready(true,1,3,"actor",32000));
        Assert.Equal(1000,clock.DecisionElapsed(true,33000));
        Assert.Equal(originalDeadline,clock.DeadlineUnixMilliseconds);
    }
}
