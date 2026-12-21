using FakePlc.Core;
using Xunit;

namespace FakePlc.Tests;

public class PlanCursorTests
{
    private static IReadOnlyList<PlanRow> P => DefaultPlan.Rows;

    [Fact] public void FindRowIndexAt_10_00_is_row0() => Assert.Equal(0, PlanCursor.FindRowIndexAt(P, 10 * 60));
    [Fact] public void FindRowIndexAt_12_30_is_lunch_row1() => Assert.Equal(1, PlanCursor.FindRowIndexAt(P, 12 * 60 + 30));
    [Fact] public void FindRowIndexAt_02_00_is_last_row5() => Assert.Equal(5, PlanCursor.FindRowIndexAt(P, 2 * 60));
    [Fact] public void FindRowIndexAt_00_00_is_row5() => Assert.Equal(5, PlanCursor.FindRowIndexAt(P, 0));
    [Fact] public void FindRowIndexAt_24h_boundary_09_00_is_row0() => Assert.Equal(0, PlanCursor.FindRowIndexAt(P, 9 * 60));

    [Fact] public void NextProductionIndex_from_row0_skips_lunch_returns_row2() => Assert.Equal(2, PlanCursor.NextProductionIndex(P, 0));
    [Fact] public void NextProductionIndex_from_last_wraps_to_row0() => Assert.Equal(0, PlanCursor.NextProductionIndex(P, 5));
    [Fact] public void NextProductionIndex_single_production_row_returns_itself()
    {
        var rows = new PlanRow[] { new(0, 60, 0, 0), new(60, 120, 7, 100) };
        Assert.Equal(1, PlanCursor.NextProductionIndex(rows, 1));
    }
    [Fact] public void NextProductionIndex_no_production_rows_returns_minus1()
    {
        var rows = new PlanRow[] { new(0, 60, 0, 0), new(60, 120, 0, 0) };
        Assert.Equal(-1, PlanCursor.NextProductionIndex(rows, 0));
    }

    [Fact] public void NextProductionIndexAfterTime_12_30_returns_row2() => Assert.Equal(2, PlanCursor.NextProductionIndexAfterTime(P, 12 * 60 + 30));
    [Fact] public void NextProductionIndexAfterTime_after_last_start_wraps_to_first() => Assert.Equal(5, PlanCursor.NextProductionIndexAfterTime(P, 20 * 60));
}
