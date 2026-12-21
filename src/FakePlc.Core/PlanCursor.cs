namespace FakePlc.Core;

public static class PlanCursor
{
    public static int FindRowIndexAt(IReadOnlyList<PlanRow> rows, int minuteOfDay)
    {
        for (int i = 0; i < rows.Count; i++)
            if (rows[i].StartMin <= minuteOfDay && minuteOfDay < rows[i].EndMin) return i;
        return -1;
    }

    public static int NextProductionIndex(IReadOnlyList<PlanRow> rows, int fromIndex)
    {
        int n = rows.Count;
        for (int step = 1; step <= n; step++)
        {
            int i = ((fromIndex + step) % n + n) % n;
            if (rows[i].IsProduction) return i;
        }
        return -1;
    }

    public static int NextProductionIndexAfterTime(IReadOnlyList<PlanRow> rows, int minuteOfDay)
    {
        int after = -1, first = -1;
        for (int i = 0; i < rows.Count; i++)
        {
            if (!rows[i].IsProduction) continue;
            if (first < 0 || rows[i].StartMin < rows[first].StartMin) first = i;
            if (rows[i].StartMin > minuteOfDay && (after < 0 || rows[i].StartMin < rows[after].StartMin)) after = i;
        }
        return after >= 0 ? after : first;
    }
}
