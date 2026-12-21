using Dapper;
using FakePlc.Core;

namespace MesServer.Data;

public class PlanRepository
{
    internal const string InsertSql =
        @"INSERT INTO production_plan (row_no, start_hour, start_minute, end_hour, end_minute, product_code, target_qty, updated_at)
          VALUES (@rowNo, @sh, @sm, @eh, @em, @product, @qty, @now)";

    private readonly Db _db;

    public PlanRepository(Db db) => _db = db;

    /// <summary>PlanRow → production_plan 행 파라미터(row_no는 1부터). 종료 24:00 = 24시 0분.</summary>
    internal static IEnumerable<object> ToParams(IReadOnlyList<PlanRow> rows, DateTime now) =>
        rows.Select((r, i) => new
        {
            rowNo = i + 1,
            sh = r.StartMin / 60,   // 24:00 시작은 입력 단계에서 00:00으로 정규화됨 [RF-1]
            sm = r.StartMin % 60,
            eh = r.EndMin / 60,
            em = r.EndMin % 60,
            product = (int)r.ProductCode,
            qty = (int)r.TargetQty,
            now,
        });

    public async Task<IReadOnlyList<PlanRow>> GetAsync()
    {
        await using var conn = await _db.OpenAsync();
        var rows = await conn.QueryAsync<(int Sh, int Sm, int Eh, int Em, int Product, int Qty)>(
            @"SELECT start_hour, start_minute, end_hour, end_minute, product_code, target_qty
              FROM production_plan ORDER BY row_no");
        return rows.Select(r => new PlanRow(r.Sh * 60 + r.Sm, r.Eh * 60 + r.Em, (ushort)r.Product, (ushort)r.Qty)).ToList();
    }

    /// <summary>전체 교체(DELETE + INSERT)를 한 트랜잭션으로. 실패하면 롤백되어 기존 행이 남는다.</summary>
    public async Task ReplaceAsync(IReadOnlyList<PlanRow> rows, DateTime now)
    {
        await using var conn = await _db.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            await conn.ExecuteAsync("DELETE FROM production_plan", transaction: tx);
            await conn.ExecuteAsync(InsertSql, ToParams(rows, now), tx);
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }
}
