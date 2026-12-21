using FakePlc.Core;
using MesServer.Data;

namespace MesServer.Tests.Data;

[Collection("Db")]
public class PlanRepositoryTests
{
    [DbFact]
    public async Task PlanRepository_GetAsync_maps_default_plan_including_end_24()
    {
        var db = await TestDb.ResetAsync();
        await new DbInitializer(db).InitializeAsync();

        Assert.Equal(DefaultPlan.Rows, await new PlanRepository(db).GetAsync());
    }

    [DbFact]
    public async Task PlanRepository_ReplaceAsync_replaces_all_rows_atomically()
    {
        var db = await TestDb.ResetAsync();
        await new DbInitializer(db).InitializeAsync();
        var repo = new PlanRepository(db);

        var plan = new[] { new PlanRow(0, 600, 2, 100), new PlanRow(600, 1440, 0, 1) };
        await repo.ReplaceAsync(plan, new DateTime(2026, 12, 21, 10, 0, 0));
        Assert.Equal(plan, await repo.GetAsync());

        // 2번째 행이 start_hour(TINYINT UNSIGNED, 최대 255) 범위를 넘겨 INSERT 도중 실패 → 롤백
        var bad = new[] { new PlanRow(0, 60, 1, 10), new PlanRow(300 * 60, 300 * 60 + 1, 1, 10) };
        await Assert.ThrowsAnyAsync<Exception>(() => repo.ReplaceAsync(bad, new DateTime(2026, 12, 21, 11, 0, 0)));
        Assert.Equal(plan, await repo.GetAsync());
    }
}
