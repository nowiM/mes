using Dapper;
using MesServer.Plc;

namespace MesServer.Data;

public class ReadingRepository
{
    private readonly Db _db;

    public ReadingRepository(Db db) => _db = db;

    /// <summary>수신 이력 INSERT + equipment_status UPSERT를 한 트랜잭션으로.</summary>
    public async Task InsertAsync(DateTime receivedAt, PlcReading r)
    {
        await using var conn = await _db.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await conn.ExecuteAsync(
            @"INSERT INTO equipment_reading
                (received_at, equipment_code, current_product_code, next_product_code, production_qty, target_qty,
                 running, current_spm, target_spm)
              VALUES (@receivedAt, @eq, @cur, @next, @qty, @targetQty, @running, @spm, @targetSpm)",
            new
            {
                receivedAt, eq = (int)r.Equipment, cur = (int)r.CurrentProduct, next = (int)r.NextProduct,
                qty = (int)r.Qty, targetQty = (int)r.TargetQty, running = r.Running,
                spm = (int)r.CurrentSpm, targetSpm = (int)r.TargetSpm,
            }, tx);
        await conn.ExecuteAsync(
            @"INSERT INTO equipment_status (equipment_code, last_received_at) VALUES (@eq, @receivedAt)
              ON DUPLICATE KEY UPDATE last_received_at = VALUES(last_received_at)",
            new { eq = (int)r.Equipment, receivedAt }, tx);
        await tx.CommitAsync();
    }

    public async Task<DateTime?> GetLastReceivedAtAsync(ushort equipmentCode)
    {
        await using var conn = await _db.OpenAsync();
        return await conn.ExecuteScalarAsync<DateTime?>(
            "SELECT last_received_at FROM equipment_status WHERE equipment_code = @eq", new { eq = (int)equipmentCode });
    }
}
