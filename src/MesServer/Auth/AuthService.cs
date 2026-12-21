using System.Security.Cryptography;
using MesServer.Data;
using MesServer.Logging;
using Microsoft.AspNetCore.WebUtilities;

namespace MesServer.Auth;

public enum LoginFailure { IdMissing, PwMissing, UnknownId, PwMismatch }

public class AuthService
{
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(12);

    private readonly UserRepository _users;
    private readonly SessionRepository _sessions;
    private readonly Func<DateTime> _now;

    public AuthService(UserRepository users, SessionRepository sessions, Func<DateTime> now)
    {
        _users = users;
        _sessions = sessions;
        _now = now;
    }

    public async Task<(string? SessionId, LoginFailure? Failure)> LoginAsync(string? id, string? pw, string clientIp)
    {
        if (string.IsNullOrEmpty(id)) return (null, LoginFailure.IdMissing);
        if (string.IsNullOrEmpty(pw)) return (null, LoginFailure.PwMissing);

        var stored = await _users.FindPasswordAsync(id);
        if (stored is null) return (null, LoginFailure.UnknownId);
        if (!string.Equals(stored, pw, StringComparison.Ordinal)) return (null, LoginFailure.PwMismatch);

        var sessionId = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var now = _now();
        await _sessions.InsertAsync(sessionId, id, now, now + SessionLifetime, clientIp);
        return (sessionId, null);
    }

    /// <summary>Returns the user_id for a live session; null if missing or expired (an expired row is deleted).</summary>
    public async Task<string?> ValidateAsync(string sessionId)
    {
        var row = await _sessions.FindAsync(sessionId);
        if (row is null) return null;
        if (_now() >= row.ExpiresAt)
        {
            await _sessions.DeleteAsync(sessionId);
            return null;
        }
        return row.UserId;
    }

    public Task LogoutAsync(string sessionId) => _sessions.DeleteAsync(sessionId);
}
