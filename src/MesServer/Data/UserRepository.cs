using Dapper;

namespace MesServer.Data;

public class UserRepository
{
    private readonly Db _db;

    public UserRepository(Db db) => _db = db;

    /// <summary>Returns the stored (plain-text) password for the id, or null when the id does not exist.</summary>
    public async Task<string?> FindPasswordAsync(string userId)
    {
        await using var conn = await _db.OpenAsync();
        return await conn.QuerySingleOrDefaultAsync<string?>(
            "SELECT password FROM admin_user WHERE user_id = @userId", new { userId });
    }
}
