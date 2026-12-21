using Dapper;
using MySqlConnector;

namespace MesServer.Data;

public record CodeItem(string CodeType, ushort CodeValue, string? Name, string? PartNo);

public class CodeRepository
{
    private readonly Db _db;

    public CodeRepository(Db db) => _db = db;

    public async Task<IReadOnlyList<CodeItem>> ListAsync(string? type)
    {
        await using var conn = await _db.OpenAsync();
        var rows = await conn.QueryAsync<Row>(
            @"SELECT code_type AS CodeType, code_value AS CodeValue, name AS Name, part_no AS PartNo
              FROM code_master
              WHERE @type IS NULL OR code_type = @type
              ORDER BY code_type, code_value",
            new { type });
        return rows.Select(r => new CodeItem(r.CodeType, (ushort)r.CodeValue, r.Name, r.PartNo)).ToList();
    }

    public async Task<bool> InsertAsync(CodeItem item)
    {
        await using var conn = await _db.OpenAsync();
        try
        {
            await conn.ExecuteAsync(
                "INSERT INTO code_master (code_type, code_value, name, part_no) VALUES (@CodeType, @CodeValue, @Name, @PartNo)",
                item);
            return true;
        }
        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
        {
            return false;
        }
    }

    public async Task<bool> UpdateAsync(CodeItem item)
    {
        await using var conn = await _db.OpenAsync();
        // A no-op update (same values) must still count as found, so use the matched-rows semantic
        // via a follow-up existence check only when 0 rows were changed.
        var changed = await conn.ExecuteAsync(
            "UPDATE code_master SET name = @Name, part_no = @PartNo WHERE code_type = @CodeType AND code_value = @CodeValue",
            item);
        if (changed > 0) return true;
        return await conn.ExecuteScalarAsync<long>(
            "SELECT COUNT(*) FROM code_master WHERE code_type = @CodeType AND code_value = @CodeValue", item) > 0;
    }

    public async Task<bool> DeleteAsync(string type, ushort value)
    {
        await using var conn = await _db.OpenAsync();
        return await conn.ExecuteAsync(
            "DELETE FROM code_master WHERE code_type = @type AND code_value = @value",
            new { type, value = (int)value }) > 0;
    }

    private sealed class Row
    {
        public string CodeType { get; set; } = "";
        public int CodeValue { get; set; }
        public string? Name { get; set; }
        public string? PartNo { get; set; }
    }
}
