using FakePlc.Core;
using Xunit;

namespace FakePlc.Tests;

public class DutyCycleClockTests
{
    [Fact]
    public void Running_during_first_5_minutes()
    {
        var c = new DutyCycleClock(5, 1);
        c.AdvanceSeconds(299);
        Assert.True(c.IsRunning);
        c.AdvanceSeconds(1);
        Assert.False(c.IsRunning);
    }

    [Fact]
    public void Stopped_between_5_and_6_minutes()
    {
        var c = new DutyCycleClock(5, 1);
        c.AdvanceSeconds(359);
        Assert.False(c.IsRunning);
        c.AdvanceSeconds(1);
        Assert.True(c.IsRunning);
    }

    [Fact]
    public void Cycle_repeats()
    {
        var c = new DutyCycleClock(5, 1);
        c.AdvanceSeconds(660);
        Assert.False(c.IsRunning);
        c.AdvanceSeconds(59);
        Assert.False(c.IsRunning);
        c.AdvanceSeconds(1);
        Assert.True(c.IsRunning);
    }

    [Fact]
    public void Reset_restarts_from_run_phase()
    {
        var c = new DutyCycleClock(5, 1);
        c.AdvanceSeconds(310);
        Assert.False(c.IsRunning);
        c.Reset(5, 1);
        Assert.True(c.IsRunning);
    }
}
