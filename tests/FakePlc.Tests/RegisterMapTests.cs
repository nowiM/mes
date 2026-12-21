using FakePlc.Core;
using Xunit;

namespace FakePlc.Tests;

public class RegisterMapTests
{
    [Fact]
    public void PlanRowAddress_row1_is_101_row12_is_167()
    {
        Assert.Equal((ushort)101, Reg.PlanRowAddress(1));
        Assert.Equal((ushort)167, Reg.PlanRowAddress(12));
        Assert.Equal(172, Reg.PlanBase + Reg.MaxPlanRows * Reg.PlanRowSize - 1);
    }
}
