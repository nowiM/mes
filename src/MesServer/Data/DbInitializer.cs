using Dapper;
using FakePlc.Core;

namespace MesServer.Data;

public class DbInitializer
{
    private readonly Db _db;

    public DbInitializer(Db db) => _db = db;

    public async Task InitializeAsync()
    {
        await using var conn = await _db.OpenAsync();

        var schema = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "schema.sql"));
        foreach (var stmt in schema.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            await conn.ExecuteAsync(stmt);

        if (await conn.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM code_master") == 0)
        {
            var codes = new[]
            {
                new { type = "EQUIPMENT", value = 1, name = "1500T", partNo = (string?)null },
                new { type = "PRODUCT", value = 1, name = "NE FR DR INR", partNo = (string?)"PN-0001" },
                new { type = "PRODUCT", value = 2, name = "NE RR DR INR", partNo = (string?)"PN-0002" },
                new { type = "PRODUCT", value = 3, name = "QX FR DS INR", partNo = (string?)"PN-0003" },
                new { type = "PRODUCT", value = 4, name = "QX RR DS INR", partNo = (string?)"PN-0004" },
            };
            await conn.ExecuteAsync(
                "INSERT INTO code_master (code_type, code_value, name, part_no) VALUES (@type, @value, @name, @partNo)", codes);
        }

        if (await conn.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM production_plan") == 0)
        {
            // 24:00 시작은 DefaultPlan에서 이미 00:00 [RF-1]
            await conn.ExecuteAsync(PlanRepository.InsertSql, PlanRepository.ToParams(DefaultPlan.Rows, DateTime.Now));
        }

        if (await conn.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM equipment_setting WHERE equipment_code = 1") == 0)
        {
            var s = PlcSettings.Default;
            await conn.ExecuteAsync(
                @"INSERT INTO equipment_setting (equipment_code, increase_per_sec, run_minutes, stop_minutes, target_spm, updated_at)
                  VALUES (1, @n, @m, @k, @spm, @now)",
                new { n = (int)s.N, m = (int)s.M, k = (int)s.K, spm = (int)s.TargetSpm, now = DateTime.Now });
        }
    }
}
