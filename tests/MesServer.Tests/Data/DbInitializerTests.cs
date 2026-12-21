using Dapper;
using MesServer.Data;

namespace MesServer.Tests.Data;

[Collection("Db")]
public class DbInitializerTests
{
    [DbFact]
    public async Task Initialize_inserts_default_codes_plan_setting()
    {
        var db = await TestDb.ResetAsync();
        await new DbInitializer(db).InitializeAsync();

        await using var conn = await db.OpenAsync();
        var codes = (await conn.QueryAsync<(string Type, int Value, string Name, string? PartNo)>(
            "SELECT code_type, code_value, name, part_no FROM code_master ORDER BY code_type, code_value")).ToList();
        Assert.Equal(5, codes.Count);
        Assert.Contains(("EQUIPMENT", 1, "1500T", (string?)null), codes);
        Assert.Contains(("PRODUCT", 1, "NE FR DR INR", "PN-0001"), codes);
        Assert.Contains(("PRODUCT", 4, "QX RR DS INR", "PN-0004"), codes);
        Assert.DoesNotContain(codes, c => c.Value == 0);

        var plan = (await conn.QueryAsync<(int RowNo, int Sh, int Sm, int Eh, int Em, int Product, int Qty)>(
            "SELECT row_no, start_hour, start_minute, end_hour, end_minute, product_code, target_qty FROM production_plan ORDER BY row_no")).ToList();
        Assert.Equal(6, plan.Count);
        Assert.Equal((1, 9, 0, 12, 0, 1, 5000), plan[0]);
        Assert.Equal((5, 18, 0, 24, 0, 3, 10000), plan[4]);
        Assert.Equal((6, 0, 0, 9, 0, 4, 20000), plan[5]);

        var s = await conn.QuerySingleAsync<(int N, int M, int K, int Spm)>(
            "SELECT increase_per_sec, run_minutes, stop_minutes, target_spm FROM equipment_setting WHERE equipment_code = 1");
        Assert.Equal((1, 5, 1, 60), s);
    }

    [DbFact]
    public async Task Initialize_twice_does_not_duplicate_or_overwrite()
    {
        var db = await TestDb.ResetAsync();
        var init = new DbInitializer(db);
        await init.InitializeAsync();

        await using var conn = await db.OpenAsync();
        await conn.ExecuteAsync("UPDATE code_master SET name = 'Changed' WHERE code_type = 'PRODUCT' AND code_value = 1");
        await conn.ExecuteAsync("UPDATE equipment_setting SET increase_per_sec = 7 WHERE equipment_code = 1");

        await init.InitializeAsync();

        Assert.Equal(5, await conn.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM code_master"));
        Assert.Equal(6, await conn.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM production_plan"));
        Assert.Equal(1, await conn.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM equipment_setting"));
        Assert.Equal("Changed", await conn.ExecuteScalarAsync<string>("SELECT name FROM code_master WHERE code_type = 'PRODUCT' AND code_value = 1"));
        Assert.Equal(7, await conn.ExecuteScalarAsync<int>("SELECT increase_per_sec FROM equipment_setting WHERE equipment_code = 1"));
    }
}
