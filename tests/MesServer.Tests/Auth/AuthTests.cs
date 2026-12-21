using System.Net;
using System.Net.Http.Json;
using Dapper;
using MesServer.Data;
using MesServer.Logging;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MesServer.Tests.Auth;

public sealed class FakeLog : IMesLog
{
    public List<(LogKind Kind, string Message)> Lines { get; } = new();
    public void Write(LogKind kind, string message) { lock (Lines) Lines.Add((kind, message)); }
    public string[] Messages(LogKind kind) { lock (Lines) return Lines.Where(l => l.Kind == kind).Select(l => l.Message).ToArray(); }
}

public sealed class TestClock { public DateTime Now = new(2026, 1, 1, 9, 0, 0); }

[Collection("Db")]
public class AuthTests : IAsyncLifetime
{
    // The brief's "200" for a protected request maps to "passes the auth middleware" (status != 401);
    // /api/equipment/latest is 404 until Task 14 adds it.
    const string Protected = "/api/equipment/latest";

    readonly TestClock _clock = new();
    readonly FakeLog _log = new();
    WebApplicationFactory<Program> _factory = null!;
    HttpClient _client = null!;
    Db _db = null!;

    public async Task InitializeAsync()
    {
        _db = await TestDb.ResetAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Mes", TestDb.ConnectionString!);
            b.ConfigureTestServices(s =>
            {
                s.RemoveAll<Func<DateTime>>();
                s.AddSingleton<Func<DateTime>>(() => _clock.Now);
                s.RemoveAll<IMesLog>();
                s.AddSingleton<IMesLog>(_log);
            });
        });
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        await using var c = await _db.OpenAsync();
        await c.ExecuteAsync("INSERT INTO admin_user(user_id, password) VALUES ('admin','pw1234'),('홍 길동','비 밀')");
    }

    public Task DisposeAsync() { _client.Dispose(); _factory.Dispose(); return Task.CompletedTask; }

    static string? CookieValue(HttpResponseMessage r)
    {
        if (!r.Headers.TryGetValues("Set-Cookie", out var v)) return null;
        var line = v.FirstOrDefault(x => x.StartsWith("mes_session="));
        return line?.Split(';')[0]["mes_session=".Length..];
    }

    Task<HttpResponseMessage> Login(string? id, string? pw) =>
        _client.PostAsJsonAsync("/api/auth/login", new { id, pw });

    async Task<string> LoginOk(string id = "admin", string pw = "pw1234")
    {
        var r = await Login(id, pw);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return CookieValue(r)!;
    }

    Task<HttpResponseMessage> Get(string path, string? session)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, path);
        if (session != null) req.Headers.Add("Cookie", $"mes_session={session}");
        return _client.SendAsync(req);
    }

    async Task AssertPassesAuth(string? session) =>
        Assert.NotEqual(HttpStatusCode.Unauthorized, (await Get(Protected, session)).StatusCode);

    async Task AssertRejected(string? session) =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(Protected, session)).StatusCode);

    async Task<int> SessionCount()
    {
        await using var c = await _db.OpenAsync();
        return await c.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM user_session");
    }

    [DbFact]
    public async Task Login_ok_sets_httponly_samesite_strict_cookie_and_no_token_in_body()
    {
        var r = await Login("admin", "pw1234");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var cookie = r.Headers.GetValues("Set-Cookie").Single(x => x.StartsWith("mes_session="));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secure", cookie, StringComparison.OrdinalIgnoreCase); // test server is http
        var token = CookieValue(r)!;
        Assert.DoesNotContain(token, await r.Content.ReadAsStringAsync());
        await AssertPassesAuth(token);
    }

    [DbFact]
    public async Task Login_empty_id_400_and_logs_ID_미입력()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Login("", "pw1234")).StatusCode);
        Assert.Contains(_log.Messages(LogKind.Client), m => m.Contains("로그인 실패 원인=ID 미입력"));
    }

    [DbFact]
    public async Task Login_empty_pw_400_and_logs_PW_미입력()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Login("admin", "")).StatusCode);
        Assert.Contains(_log.Messages(LogKind.Client), m => m.Contains("로그인 실패 원인=PW 미입력"));
    }

    [DbFact]
    public async Task Login_unknown_id_401_logs_존재하지_않는_ID()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login("nobody", "x")).StatusCode);
        Assert.Contains(_log.Messages(LogKind.Client), m => m.Contains("로그인 실패 원인=존재하지 않는 ID"));
    }

    [DbFact]
    public async Task Login_wrong_pw_401_logs_PW_불일치()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login("admin", "wrong")).StatusCode);
        Assert.Contains(_log.Messages(LogKind.Client), m => m.Contains("로그인 실패 원인=PW 불일치"));
    }

    [DbFact]
    public async Task Protected_endpoint_without_cookie_401() => await AssertRejected(null);

    [DbFact]
    public async Task Logout_deletes_session_then_401()
    {
        var s = await LoginOk();
        await AssertPassesAuth(s);
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        req.Headers.Add("Cookie", $"mes_session={s}");
        var r = await _client.SendAsync(req);
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        Assert.Equal(0, await SessionCount());
        await AssertRejected(s);
    }

    [DbFact]
    public async Task Session_expires_after_12_hours()
    {
        var s = await LoginOk();
        _clock.Now = _clock.Now.AddHours(11).AddMinutes(59);
        await AssertPassesAuth(s);
        _clock.Now = new DateTime(2026, 1, 1, 21, 0, 0);
        await AssertRejected(s);
        Assert.Equal(0, await SessionCount());
    }

    [DbFact]
    public async Task Deleting_session_row_in_db_forces_401_on_next_request()
    {
        var s = await LoginOk();
        await AssertPassesAuth(s);
        await using (var c = await _db.OpenAsync())
            await c.ExecuteAsync("DELETE FROM user_session");
        await AssertRejected(s);
    }

    [DbFact]
    public async Task Login_with_sql_injection_string_fails()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login("' OR 1=1 --", "x")).StatusCode);
        Assert.Equal(0, await SessionCount());
        var s = await LoginOk("홍 길동", "비 밀");
        await AssertPassesAuth(s);
    }

    [DbFact]
    public async Task Session_ids_are_unique_and_unpredictable_length()
    {
        var ids = new HashSet<string>();
        for (var i = 0; i < 100; i++)
        {
            var s = await LoginOk();
            Assert.True(s.Length >= 40);
            Assert.True(ids.Add(s));
        }
    }
}
