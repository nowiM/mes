using Dapper;
using FakePlc.Core;

namespace MesServer.Data;

public class SettingRepository
{
    private readonly Db _db;

    public SettingRepository(Db db) => _db = db;

    public async Task<PlcSettings> GetAsync(ushort equipmentCode)
    {
        await using var conn = await _db.OpenAsync();
        var s = await conn.QuerySingleAsync<(int N, int M, int K, int Spm)>(
            @"SELECT increase_per_sec, run_minutes, stop_minutes, target_spm
              FROM equipment_setting WHERE equipment_code = @eq", new { eq = (int)equipmentCode });
        return new PlcSettings((ushort)s.N, (ushort)s.M, (ushort)s.K, (ushort)s.Spm);
    }

    /// <summary>있으면 갱신, 없으면 추가.</summary>
    public async Task SaveAsync(ushort equipmentCode, PlcSettings s, DateTime now)
    {
        await using var conn = await _db.OpenAsync();
        await conn.ExecuteAsync(
            @"INSERT INTO equipment_setting (equipment_code, increase_per_sec, run_minutes, stop_minutes, target_spm, updated_at)
              VALUES (@eq, @n, @m, @k, @spm, @now)
              ON DUPLICATE KEY UPDATE increase_per_sec = VALUES(increase_per_sec), run_minutes = VALUES(run_minutes),
                stop_minutes = VALUES(stop_minutes), target_spm = VALUES(target_spm), updated_at = VALUES(updated_at)",
            new { eq = (int)equipmentCode, n = (int)s.N, m = (int)s.M, k = (int)s.K, spm = (int)s.TargetSpm, now });
    }
}
