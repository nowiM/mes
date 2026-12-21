using Dapper;
using FakePlc.Core;
using MesServer.Data;

namespace MesServer.Tests.Data;

[Collection("Db")]
public class SettingRepositoryTests
{
    [DbFact]
    public async Task SettingRepository_SaveAsync_inserts_when_missing()
    {
        var db = await TestDb.ResetAsync();
        await new DbInitializer(db).InitializeAsync();
        await using (var c = await db.OpenAsync())
            await c.ExecuteAsync("DELETE FROM equipment_setting");
        var repo = new SettingRepository(db);
        var t = new DateTime(2026, 12, 21, 10, 7, 0);

        await repo.SaveAsync(1, new PlcSettings(3, 10, 2, 120), t);
        Assert.Equal(new PlcSettings(3, 10, 2, 120), await repo.GetAsync(1));

        await repo.SaveAsync(1, new PlcSettings(1000, 1440, 1440, 60000), t.AddMinutes(1));
        Assert.Equal(new PlcSettings(1000, 1440, 1440, 60000), await repo.GetAsync(1));

        await using var conn = await db.OpenAsync();
        Assert.Equal(1, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM equipment_setting"));
        Assert.Equal(t.AddMinutes(1), await conn.ExecuteScalarAsync<DateTime>("SELECT updated_at FROM equipment_setting WHERE equipment_code = 1"));
    }

    [DbFact]
    public async Task SettingRepository_GetAsync_returns_default_seed()
    {
        var db = await TestDb.ResetAsync();
        await new DbInitializer(db).InitializeAsync();
        Assert.Equal(PlcSettings.Default, await new SettingRepository(db).GetAsync(1));
    }
}
