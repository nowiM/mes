using Dapper;

namespace MesServer.Data;

public record SessionRow(string UserId, DateTime ExpiresAt);

public class SessionRepository
{
    private readonly Db _db;

    public SessionRepository(Db db) => _db = db;

    public async Task InsertAsync(string sessionId, string userId, DateTime createdAt, DateTime expiresAt, string? clientIp)
    {
        await using var conn = await _db.OpenAsync();
        await conn.ExecuteAsync(
            @"INSERT INTO user_session (session_id, user_id, created_at, expires_at, client_ip)
              VALUES (@sessionId, @userId, @createdAt, @expiresAt, @clientIp)",
            new { sessionId, userId, createdAt, expiresAt, clientIp });
    }

    public async Task<SessionRow?> FindAsync(string sessionId)
    {
        await using var conn = await _db.OpenAsync();
        return await conn.QuerySingleOrDefaultAsync<SessionRow>(
            "SELECT user_id AS UserId, expires_at AS ExpiresAt FROM user_session WHERE session_id = @sessionId",
            new { sessionId });
    }

    public async Task DeleteAsync(string sessionId)
    {
        await using var conn = await _db.OpenAsync();
        await conn.ExecuteAsync("DELETE FROM user_session WHERE session_id = @sessionId", new { sessionId });
    }
}
