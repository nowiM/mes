namespace FakePlc.Core;

public static class DefaultPlan
{
    public static IReadOnlyList<PlanRow> Rows { get; } = new PlanRow[]
    {
        new(9 * 60, 12 * 60, 1, 5000),
        new(12 * 60, 13 * 60, 0, 0),
        new(13 * 60, 17 * 60, 2, 6000),
        new(17 * 60, 18 * 60, 0, 0),
        new(18 * 60, 24 * 60, 3, 10000),
        new(0, 9 * 60, 4, 20000), // 24:00 시작은 00:00으로 정규화 [RF-1]
    };
}
